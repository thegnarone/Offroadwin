using System;
using System.Collections.Generic;
using Offroad.Soil;
using UnityEngine;

namespace Offroad.Terrain
{
    /// <summary>What the ground is like at one spot, as a tyre sees it.</summary>
    public struct SoilSample
    {
        public SoilParams Soil;
        /// <summary>How far this spot has already been pressed down (m).</summary>
        public float Packed;
        /// <summary>Soft soil left above the firm base (m).</summary>
        public float DepthToBase;
        /// <summary>Name of the strongest soil here, for the debug readout.</summary>
        public string Name;
    }

    /// <summary>
    /// Sits on one Unity Terrain (a map can have several side by side: tiles). Keeps the live ground in a
    /// GroundGrid, applies stamps and pushes changed areas back into the Unity terrain once per physics step.
    ///
    /// Soil lives in its own map. A map built in code hands one over (soilMap + soilPalette); otherwise the
    /// soil at each spot is the soil of its strongest paint layer (layerSoils), so painting mud in the editor
    /// still makes mud. Use the static helpers (At, HeightAt, ApplyStampAll) rather than one tile directly.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(UnityEngine.Terrain))]
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class DeformableTerrain : MonoBehaviour
    {
        static readonly List<DeformableTerrain> tiles = new List<DeformableTerrain>();
        public static IReadOnlyList<DeformableTerrain> All => tiles;
        /// <summary>The first tile. Old single-terrain code; prefer At(position).</summary>
        public static DeformableTerrain Instance => tiles.Count > 0 ? tiles[0] : null;

        [Tooltip("Soil for each terrain paint layer, in the same order as the terrain's layers. Used when there is no soil map.")]
        public SoilType[] layerSoils;
        [Tooltip("Firm soil under the soft layers, for soils that don't name their own.")]
        public SoilType baseSoil;
        [Tooltip("Soils the soil map points at (maps built in code).")]
        public SoilType[] soilPalette;
        [Tooltip("Work on a copy of the terrain data, so Play mode never edits a saved map asset.")]
        public bool copyTerrainData = true;
        [Tooltip("Seconds between full terrain refreshes (distant detail levels) while the ground is changing.")]
        public float lodRefreshInterval = 1f;

        /// <summary>Soil palette index per paint texel (alphamap size squared), from a map built in code.</summary>
        [NonSerialized] public byte[] soilMap;
        /// <summary>Called before a reset to put the original ground back into the terrain data (maps built in code).</summary>
        [NonSerialized] public Action<DeformableTerrain> rebuildSource;

        /// <summary>Raised for every stamp applied. Networking will hook in here later.</summary>
        public event Action<TerrainStamp> StampApplied;

        public GroundGrid Grid { get; private set; }
        public TerrainCollider Collider { get; private set; }
        public UnityEngine.Terrain UnityTerrain => terrain;
        /// <summary>The soils this tile knows, by soil map index.</summary>
        public SoilType[] Soils { get; private set; } = new SoilType[0];

        UnityEngine.Terrain terrain;
        TerrainData data, source;
        float baseY, sizeY;
        bool lodPending;
        float lodTimer;

        // ------------------------------------------------------------ finding the ground

        /// <summary>The tile under a point, or null off the map.</summary>
        public static DeformableTerrain At(float x, float z)
        {
            foreach (var t in tiles) if (t.Grid != null && t.Grid.Contains(x, z)) return t;
            return null;
        }

        public static DeformableTerrain At(Vector3 p) => At(p.x, p.z);

        /// <summary>The tile a collider belongs to, or null.</summary>
        public static DeformableTerrain ForCollider(Collider c)
        {
            if (c == null) return null;
            foreach (var t in tiles) if (t.Collider == c) return t;
            return null;
        }

        /// <summary>Ground height under a point, or `fallback` off the map.</summary>
        public static float HeightAt(Vector3 p, float fallback = float.NegativeInfinity)
        {
            var t = At(p.x, p.z);
            return t != null ? t.SampleHeight(p) : fallback;
        }

        /// <summary>Applies a stamp to every tile it touches, so changes near a tile edge match on both sides.</summary>
        public static void ApplyStampAll(in TerrainStamp stamp, float reach = 4f)
        {
            foreach (var t in tiles)
                if (t.Grid != null && t.Grid.Contains(stamp.Center.x, stamp.Center.z, reach)) t.ApplyStamp(stamp);
        }

        /// <summary>Puts every tile's ground back the way the map was built (ruts, digging and dumped soil gone).</summary>
        public static void ResetAll()
        {
            foreach (var t in tiles) t.ResetGround();
        }

        /// <summary>Every soil used on the map, once each.</summary>
        public static List<SoilType> AllSoils()
        {
            var list = new List<SoilType>();
            foreach (var t in tiles)
                foreach (var s in t.Soils)
                    if (s != null && !list.Contains(s)) list.Add(s);
            return list;
        }

        // ------------------------------------------------------------ setup

        void Awake()
        {
            terrain = GetComponent<UnityEngine.Terrain>();
            Collider = GetComponent<TerrainCollider>();
            source = terrain.terrainData;
            tiles.Add(this);
            Load();
        }

        void OnDestroy()
        {
            tiles.Remove(this);
        }

        /// <summary>Puts this tile's ground back the way the map was built.</summary>
        public void ResetGround()
        {
            rebuildSource?.Invoke(this);
            Load();
        }

        void Load()
        {
            if (copyTerrainData)
            {
                // Work on a copy so Play mode never edits the saved map asset.
                if (data != null && data != source) Destroy(data);
                data = Instantiate(source);
            }
            else data = source;
            terrain.terrainData = data;
            Collider.terrainData = data;

            int res = data.heightmapResolution;
            float size = data.size.x;
            baseY = transform.position.y;
            sizeY = data.size.y;
            int layers = data.alphamapLayers;
            Grid = new GroundGrid(res, size, new Vector2(transform.position.x, transform.position.z), data.alphamapResolution, layers);

            float[,] hm = data.GetHeights(0, 0, res, res);
            var grid = Grid;
            System.Threading.Tasks.Parallel.For(0, res, z =>
            {
                for (int x = 0; x < res; x++) grid.Height[z * res + x] = baseY + hm[z, x] * sizeY;
            });
            hm = null;

            int ar = Grid.AlphaRes;
            float[,,] am = data.GetAlphamaps(0, 0, ar, ar);
            bool ownSoil = soilMap == null;
            System.Threading.Tasks.Parallel.For(0, ar, z =>
            {
            for (int x = 0; x < ar; x++)
            {
                int best = 0;
                for (int l = 0; l < layers; l++)
                {
                    float v = am[z, x, l];
                    grid.Alpha[(z * ar + x) * layers + l] = (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
                    if (v > am[z, x, best]) best = l;
                }
                if (ownSoil) grid.Soil[z * ar + x] = (byte)best;
            }
            });
            am = null;

            if (soilMap != null && soilPalette != null && soilPalette.Length > 0)
            {
                Soils = soilPalette;
                Array.Copy(soilMap, Grid.Soil, Mathf.Min(soilMap.Length, Grid.Soil.Length));
            }
            else
            {
                Soils = new SoilType[layers];
                for (int l = 0; l < layers; l++) Soils[l] = l < layerSoils.Length && layerSoils[l] != null ? layerSoils[l] : baseSoil;
            }
            RefreshSoils();

            // Firm base height under every sample = surface minus the soft layer's depth.
            System.Threading.Tasks.Parallel.For(0, res, z =>
            {
                for (int x = 0; x < res; x++)
                {
                    int i = z * res + x;
                    grid.Hardpan[i] = grid.Height[i] - grid.SampleSoilDepth(grid.Origin.x + x * grid.Cell, grid.Origin.y + z * grid.Cell);
                }
            });
            lodPending = false;
        }

        /// <summary>Re-read the soil assets (call after changing their numbers while playing).</summary>
        public void RefreshSoils()
        {
            int n = Soils.Length;
            var top = new SoilParams[n];
            var bottom = new SoilParams[n];
            var depth = new float[n];
            var names = new string[n];
            for (int i = 0; i < n; i++)
            {
                SoilType st = Soils[i] != null ? Soils[i] : baseSoil;
                SoilType under = st.baseSoil != null ? st.baseSoil : (baseSoil != null ? baseSoil : st);
                top[i] = st.ToParams();
                bottom[i] = under.ToParams();
                depth[i] = Mathf.Max(0f, st.layerDepth);
                names[i] = st.name;
            }
            Grid.SetPalette(top, bottom, depth, names);
            for (int l = 0; l < Grid.Layers; l++)
            {
                // Ruts repaint by paint layer: the layer's own soil says what it turns into (grass -> dirt).
                SoilType st = layerSoils != null && l < layerSoils.Length ? layerSoils[l] : null;
                if (st == null && soilPalette != null)
                    foreach (var s in soilPalette) if (s != null && s.textureLayer == l && s.rutRepaintLayer >= 0) { st = s; break; }
                Grid.RutRepaint[l] = st != null ? st.rutRepaintLayer : -1;
            }
        }

        /// <summary>Index of a soil in this tile's soil map, or -1.</summary>
        public int SoilIndex(SoilType s) => Array.IndexOf(Soils, s);

        public bool IsMyCollider(Collider c) => c == Collider;

        public float SampleHeight(Vector3 world) => Grid.SampleHeight(world.x, world.z);

        public SoilSample SampleSoil(Vector3 world)
        {
            Grid.SampleSoil(world.x, world.z, out SoilParams top, out SoilParams under, out _, out int best);
            int i = Grid.NearestIndex(world.x, world.z);
            float toBase = Mathf.Max(0f, Grid.Height[i] - Grid.Hardpan[i]);
            // Close to the firm base the tyre starts to feel it.
            float baseShare = 1f - Mathf.Clamp01(toBase / 0.08f);
            SoilType bestType = Soils[best];
            string name = bestType != null ? bestType.name : "ground";
            if (baseShare > 0.9f && bestType != null && bestType.layerDepth > 0.08f)
            {
                SoilType b = bestType.baseSoil != null ? bestType.baseSoil : baseSoil;
                if (b != null) name = b.name;
            }
            return new SoilSample
            {
                Soil = SoilParams.Lerp(top, under, baseShare),
                Packed = Grid.Packed[i],
                DepthToBase = toBase,
                Name = name,
            };
        }

        public void ApplyStamp(in TerrainStamp stamp)
        {
            Grid.Apply(stamp);
            StampApplied?.Invoke(stamp);
        }

        void FixedUpdate() => Flush();

        void Update()
        {
            if (!lodPending) return;
            lodTimer += Time.deltaTime;
            if (lodTimer >= lodRefreshInterval)
            {
                data.SyncHeightmap();
                lodPending = false;
                lodTimer = 0f;
            }
        }

        /// <summary>Copies changed areas into the Unity terrain (heights, collider and paint).</summary>
        public void Flush()
        {
            if (Grid.HeightsDirty)
            {
                RectInt r = Grid.DirtyHeights;
                var block = new float[r.height, r.width];
                for (int z = 0; z < r.height; z++)
                for (int x = 0; x < r.width; x++)
                    block[z, x] = Mathf.Clamp01((Grid.Height[(r.y + z) * Grid.Res + r.x + x] - baseY) / sizeY);
                data.SetHeightsDelayLOD(r.x, r.y, block);
                lodPending = true;
            }
            if (Grid.AlphaDirty)
            {
                RectInt r = Grid.DirtyAlpha;
                int layers = Grid.Layers;
                var block = new float[r.height, r.width, layers];
                for (int z = 0; z < r.height; z++)
                for (int x = 0; x < r.width; x++)
                {
                    int b = ((r.y + z) * Grid.AlphaRes + r.x + x) * layers;
                    for (int l = 0; l < layers; l++) block[z, x, l] = Grid.Alpha[b + l] * (1f / 255f);
                }
                data.SetAlphamaps(r.x, r.y, block);
            }
            Grid.ClearDirty();
        }
    }
}
