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
        /// <summary>Timing, for the HUD and tests: milliseconds spent pushing ground changes into Unity, and how many full refreshes.</summary>
        public static double FlushMs, SyncMs, HeightPushMs, PaintPushMs;
        public static long HeightCells, PaintCells;
        public static int SyncCount, FlushCount;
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
        public float lodRefreshInterval = 2f;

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
        float lodTimer, lodWaited;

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
            ApplyHere(stamp, reach);
            StampMade?.Invoke(stamp);
        }

        /// <summary>Co-op sets this: it hears every ground change this PC makes, to send it to the other players.</summary>
        public static System.Action<TerrainStamp> StampMade;

        /// <summary>A ground change another player made: applied here without being sent on again.</summary>
        public static void ApplyFromNetwork(in TerrainStamp stamp) => ApplyHere(stamp, 4f);

        static void ApplyHere(in TerrainStamp stamp, float reach)
        {
            foreach (var t in tiles)
                if (t.Grid != null && t.Grid.Contains(stamp.Center.x, stamp.Center.z, reach)) t.ApplyStamp(stamp);
        }

        /// <summary>All the ground was just put back the way it was built.</summary>
        public static System.Action GroundReset;

        /// <summary>Puts every tile's ground back the way the map was built (ruts, digging and dumped soil gone).</summary>
        public static void ResetAll()
        {
            foreach (var t in tiles) t.ResetGround();
            GroundReset?.Invoke();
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
            if (paintPatch != null) Destroy(paintPatch);
        }

        /// <summary>Index of a soil in this tile's soil list by asset name, or -1.</summary>
        public int SoilIndex(string soilName)
        {
            for (int i = 0; i < Soils.Length; i++)
                if (Soils[i] != null && Soils[i].name == soilName) return i;
            return -1;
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
            var origin = new Vector2(transform.position.x, transform.position.z);
            // Reuse the arrays on a reset: a tile's grid is a few hundred MB, and throwing it away
            // leaves the garbage collector a huge heap to sweep, which shows up as hitches.
            if (Grid != null && Grid.Res == res && Grid.AlphaRes == data.alphamapResolution && Grid.Layers == layers && Grid.Origin == origin)
            {
                Array.Clear(Grid.Packed, 0, Grid.Packed.Length);
                Grid.ClearDirty();
            }
            else Grid = new GroundGrid(res, size, origin, data.alphamapResolution, layers);
            var grid = Grid;

            // Read in bands of rows, so the temporary arrays stay small (a whole tile at once is
            // 67 MB of heights and 134 MB of paint, all garbage the moment it's copied).
            const int Band = 256;
            for (int z0 = 0; z0 < res; z0 += Band)
            {
                int rows = Mathf.Min(Band, res - z0);
                float[,] hm = data.GetHeights(0, z0, res, rows);
                System.Threading.Tasks.Parallel.For(0, rows, j =>
                {
                    int z = z0 + j;
                    for (int x = 0; x < res; x++) grid.Height[z * res + x] = baseY + hm[j, x] * sizeY;
                });
            }

            int ar = Grid.AlphaRes;
            bool ownSoil = soilMap == null;
            for (int z0 = 0; z0 < ar; z0 += Band)
            {
                int rows = Mathf.Min(Band, ar - z0);
                float[,,] am = data.GetAlphamaps(0, z0, ar, rows);
                System.Threading.Tasks.Parallel.For(0, rows, j =>
                {
                    int z = z0 + j;
                    for (int x = 0; x < ar; x++)
                    {
                        int best = 0;
                        for (int l = 0; l < layers; l++)
                        {
                            float v = am[j, x, l];
                            grid.Alpha[(z * ar + x) * layers + l] = (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
                            if (v > am[j, x, best]) best = l;
                        }
                        if (ownSoil) grid.Soil[z * ar + x] = (byte)best;
                    }
                });
            }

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
            lodWaited += Time.deltaTime;
            // Also refresh while the ground never stops changing (two trucks driving), or it would never catch up.
            if (lodTimer >= lodRefreshInterval || lodWaited >= 8f)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                data.SyncHeightmap();
                SyncMs += sw.Elapsed.TotalMilliseconds; SyncCount++;
                lodPending = false;
                lodTimer = 0f;
                lodWaited = 0f;
            }
        }

        /// <summary>Seconds between paint updates. Ruts change colour ten times a second, which reads
        /// as continuous, while heights (and so the collider) still update every physics step.</summary>
        public float paintInterval = 0.1f;
        float paintTimer;
        Texture2D paintPatch;

        /// <summary>Copies changed areas into the Unity terrain (heights, collider and paint).</summary>
        public void Flush() => Flush(false);

        public void Flush(bool force)
        {
            paintTimer += Time.fixedDeltaTime;
            bool paintDue = Grid.AlphaDirty && (force || paintTimer >= paintInterval);
            if (!Grid.HeightsDirty && !paintDue) return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            FlushCount++;
            if (Grid.HeightsDirty)
            {
                RectInt r = Grid.DirtyHeights;
                var block = new float[r.height, r.width];
                for (int z = 0; z < r.height; z++)
                for (int x = 0; x < r.width; x++)
                    block[z, x] = Mathf.Clamp01((Grid.Height[(r.y + z) * Grid.Res + r.x + x] - baseY) / sizeY);
                var hw = System.Diagnostics.Stopwatch.StartNew();
                data.SetHeightsDelayLOD(r.x, r.y, block);
                HeightPushMs += hw.Elapsed.TotalMilliseconds; HeightCells += r.width * r.height;
                // The level-of-detail rebuild covers the whole tile (about 23 ms), so it waits until
                // the ground has stopped changing for a moment instead of hitching while you drive.
                lodPending = true;
                lodTimer = 0f;
                Grid.HeightsDirty = false;
            }
            if (paintDue)
            {
                RectInt r = Grid.DirtyAlpha;
                var pw = System.Diagnostics.Stopwatch.StartNew();
                if (!PushPaintOnGpu(r)) PushPaintOnCpu(r);
                PaintPushMs += pw.Elapsed.TotalMilliseconds; PaintCells += r.width * r.height;
                Grid.AlphaDirty = false;
                paintTimer = 0f;
            }
            FlushMs += watch.Elapsed.TotalMilliseconds;
        }

        /// <summary>
        /// SetAlphamaps re-uploads and re-processes the whole 2048x2048 paint texture: about 11 ms
        /// for a patch the size of a tyre, many times a second. Instead, write the patch into a small
        /// texture and copy just that rectangle into the terrain's paint textures on the graphics card.
        /// </summary>
        static bool warnedPaintFormat;

        bool PushPaintOnGpu(RectInt r)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return false;
            if (SystemInfo.copyTextureSupport == UnityEngine.Rendering.CopyTextureSupport.None) return false;
            int layers = Grid.Layers, ar = Grid.AlphaRes, textures = (layers + 3) / 4;
            var targets = data.alphamapTextures;
            if (targets.Length < textures) return false;
            foreach (var tex in targets)
                if (tex.format != TextureFormat.RGBA32 || tex.mipmapCount > 1)
                {
                    if (!warnedPaintFormat) Debug.Log($"[Terrain] paint texture is {tex.format} with {tex.mipmapCount} mips: using the slower CPU upload");
                    warnedPaintFormat = true;
                    return false;
                }
            if (paintPatch == null || paintPatch.width < r.width || paintPatch.height < r.height)
            {
                if (paintPatch != null) Destroy(paintPatch);
                int w = Mathf.NextPowerOfTwo(Mathf.Max(r.width, 64)), h = Mathf.NextPowerOfTwo(Mathf.Max(r.height, 64));
                paintPatch = new Texture2D(w, h, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point };
            }
            var pixels = paintPatch.GetPixelData<Color32>(0);
            int pw = paintPatch.width;
            for (int t = 0; t < textures; t++)
            {
                int l0 = t * 4;
                for (int z = 0; z < r.height; z++)
                for (int x = 0; x < r.width; x++)
                {
                    int b = ((r.y + z) * ar + r.x + x) * layers + l0;
                    pixels[z * pw + x] = new Color32(
                        Grid.Alpha[b],
                        l0 + 1 < layers ? Grid.Alpha[b + 1] : (byte)0,
                        l0 + 2 < layers ? Grid.Alpha[b + 2] : (byte)0,
                        l0 + 3 < layers ? Grid.Alpha[b + 3] : (byte)0);
                }
                paintPatch.Apply(false);
                // Copy just the patch into the terrain's paint texture, on the graphics card. (This used to go
                // through a render texture, which came out empty in built games: torn-up ground drew black.)
                Graphics.CopyTexture(paintPatch, 0, 0, 0, 0, r.width, r.height, targets[t], 0, 0, r.x, r.y);
            }
            return true;
        }

        void PushPaintOnCpu(RectInt r)
        {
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
    }
}
