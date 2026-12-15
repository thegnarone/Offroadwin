using System;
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
    /// Sits on the map's Terrain. Makes a Play-mode copy of the terrain (so driving never changes the
    /// saved map), keeps the live ground in a GroundGrid, applies stamps and pushes changed areas back
    /// into the Unity terrain once per physics step.
    /// Soil types come from the terrain's paint layers: paint mud in the editor and it drives like mud.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(UnityEngine.Terrain))]
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class DeformableTerrain : MonoBehaviour
    {
        public static DeformableTerrain Instance { get; private set; }

        [Tooltip("Soil for each terrain paint layer, in the same order as the terrain's layers.")]
        public SoilType[] layerSoils;
        [Tooltip("Firm soil under the soft layers.")]
        public SoilType baseSoil;
        [Tooltip("Seconds between full terrain refreshes (distant detail levels) while the ground is changing.")]
        public float lodRefreshInterval = 1f;

        /// <summary>Raised for every stamp applied. Networking will hook in here later.</summary>
        public event Action<TerrainStamp> StampApplied;

        public GroundGrid Grid { get; private set; }
        public TerrainCollider Collider { get; private set; }

        UnityEngine.Terrain terrain;
        TerrainData data;
        float baseY, sizeY;
        SoilParams[] layerParams;
        SoilParams baseParams;
        float[] weights;
        bool lodPending;
        float lodTimer;

        void Awake()
        {
            Instance = this;
            terrain = GetComponent<UnityEngine.Terrain>();
            Collider = GetComponent<TerrainCollider>();

            // Work on a copy so Play mode never edits the saved map asset.
            data = Instantiate(terrain.terrainData);
            terrain.terrainData = data;
            Collider.terrainData = data;

            int res = data.heightmapResolution;
            float size = data.size.x;
            baseY = transform.position.y;
            sizeY = data.size.y;
            int layers = data.alphamapLayers;
            Grid = new GroundGrid(res, size, new Vector2(transform.position.x, transform.position.z), data.alphamapResolution, layers);

            float[,] hm = data.GetHeights(0, 0, res, res);
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
                Grid.Height[z * res + x] = baseY + hm[z, x] * sizeY;

            float[,,] am = data.GetAlphamaps(0, 0, Grid.AlphaRes, Grid.AlphaRes);
            for (int z = 0; z < Grid.AlphaRes; z++)
            for (int x = 0; x < Grid.AlphaRes; x++)
            for (int l = 0; l < layers; l++)
                Grid.Alpha[(z * Grid.AlphaRes + x) * layers + l] = am[z, x, l];

            layerParams = new SoilParams[layers];
            RefreshSoils();
            weights = new float[layers];

            // Firm base height under every sample = surface minus the painted layers' depth.
            float[] w = new float[layers];
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float wx = Grid.Origin.x + x * Grid.Cell, wz = Grid.Origin.y + z * Grid.Cell;
                Grid.SampleWeights(wx, wz, w);
                float depth = 0f, total = 0f;
                for (int l = 0; l < layers; l++)
                {
                    SoilType st = l < layerSoils.Length ? layerSoils[l] : null;
                    depth += w[l] * (st != null ? st.layerDepth : 0f);
                    total += w[l];
                }
                if (total > 0f) depth /= total;
                int i = z * res + x;
                Grid.Hardpan[i] = Grid.Height[i] - depth;
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Re-read the soil assets (call after changing their numbers while playing).</summary>
        public void RefreshSoils()
        {
            for (int l = 0; l < layerParams.Length; l++)
            {
                SoilType st = l < layerSoils.Length ? layerSoils[l] : null;
                layerParams[l] = (st != null ? st : baseSoil).ToParams();
                Grid.RutRepaint[l] = st != null ? st.rutRepaintLayer : -1;
            }
            baseParams = baseSoil.ToParams();
        }

        public bool IsMyCollider(Collider c) => c == Collider;

        public float SampleHeight(Vector3 world) => Grid.SampleHeight(world.x, world.z);

        public SoilSample SampleSoil(Vector3 world)
        {
            Grid.SampleWeights(world.x, world.z, weights);
            int best = 0;
            for (int l = 1; l < weights.Length; l++) if (weights[l] > weights[best]) best = l;

            int i = Grid.NearestIndex(world.x, world.z);
            float toBase = Mathf.Max(0f, Grid.Height[i] - Grid.Hardpan[i]);
            SoilParams soft = SoilParams.Blend(layerParams, weights, weights.Length);
            // Close to the firm base the tyre starts to feel it.
            float baseShare = 1f - Mathf.Clamp01(toBase / 0.08f);
            SoilType bestType = best < layerSoils.Length ? layerSoils[best] : null;
            return new SoilSample
            {
                Soil = SoilParams.Lerp(soft, baseParams, baseShare),
                Packed = Grid.Packed[i],
                DepthToBase = toBase,
                Name = baseShare > 0.9f ? baseSoil.name : (bestType != null ? bestType.name : baseSoil.name),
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
                    for (int l = 0; l < layers; l++) block[z, x, l] = Grid.Alpha[b + l];
                }
                data.SetAlphamaps(r.x, r.y, block);
            }
            Grid.ClearDirty();
        }
    }
}
