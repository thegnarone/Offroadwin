using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Offroad.Soil;
using Offroad.Terrain;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Offroad.World
{
    /// <summary>
    /// Builds the dev sandbox when the scene starts: four 500 m terrain tiles made from SandboxLayout,
    /// each with its own soil map, plus trees, winch posts and the named places for the HUD and the
    /// dev menu's teleports. Nothing big is saved in the project; the layout code is the map.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public class SandboxWorld : MonoBehaviour
    {
        [Tooltip("Soils in SandboxLayout.S order.")]
        public SoilType[] soils = new SoilType[SandboxLayout.SoilCount];
        [Tooltip("Firm base for soft soils that don't name their own.")]
        public SoilType baseSoil;
        [Tooltip("Paint layers in SandboxLayout.T order.")]
        public TerrainLayer[] layers = new TerrainLayer[SandboxLayout.TextureCount];
        public Material terrainMaterial;
        public Material bark, leavesA, leavesB, post;

        /// <summary>Seconds the last build took (for tests and the log).</summary>
        public static float LastBuildSeconds { get; private set; }

        void Awake()
        {
            var watch = Stopwatch.StartNew();
            var holder = new GameObject("Terrain tiles");
            holder.SetActive(false);
            for (int tz = 0; tz < 2; tz++)
            for (int tx = 0; tx < 2; tx++)
                MakeTile(holder.transform, tx, tz);
            holder.SetActive(true); // tiles wake up now, with their soil maps in place
            UnityEngine.Terrain.SetConnectivityDirty();
            PlaceTrees();
            PlacePosts();
            RegisterPlaces();
            LastBuildSeconds = (float)watch.Elapsed.TotalSeconds;
            Debug.Log($"[Sandbox] built 4 tiles in {LastBuildSeconds:0.0} s");
        }

        // ------------------------------------------------------------ terrain

        void MakeTile(Transform parent, int tx, int tz)
        {
            var data = new TerrainData();
            data.heightmapResolution = SandboxLayout.TileHeightRes;
            data.size = new Vector3(SandboxLayout.TileSize, SandboxLayout.MaxHeight, SandboxLayout.TileSize);
            data.alphamapResolution = SandboxLayout.TileAlphaRes;
            data.baseMapResolution = 1024;
            data.terrainLayers = layers;
            Vector2 origin = new Vector2(tx * SandboxLayout.TileSize, tz * SandboxLayout.TileSize);
            byte[] soilMap = Fill(data, origin);

            var go = UnityEngine.Terrain.CreateTerrainGameObject(data);
            go.name = $"Tile {tx},{tz}";
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(origin.x, 0f, origin.y);
            var terrain = go.GetComponent<UnityEngine.Terrain>();
            terrain.materialTemplate = terrainMaterial;
            terrain.heightmapPixelError = 3f;
            terrain.basemapDistance = 250f;
            terrain.drawInstanced = true;
            terrain.groupingID = 7;
            terrain.allowAutoConnect = true;

            var deform = go.AddComponent<DeformableTerrain>();
            deform.copyTerrainData = false;
            deform.soilPalette = soils;
            deform.baseSoil = baseSoil;
            deform.layerSoils = new SoilType[0];
            deform.soilMap = soilMap;
            deform.rebuildSource = tile => Fill(data, origin);
        }

        /// <summary>Writes the layout's heights and paint into a tile's terrain data; returns its soil map.</summary>
        static byte[] Fill(TerrainData data, Vector2 origin)
        {
            int res = SandboxLayout.TileHeightRes, ar = SandboxLayout.TileAlphaRes, layers = SandboxLayout.TextureCount;
            float cell = SandboxLayout.TileSize / (res - 1), acell = SandboxLayout.TileSize / ar;
            float inv = 1f / SandboxLayout.MaxHeight;

            // Written in bands of rows so the temporary arrays stay small (see DeformableTerrain.Load).
            const int Band = 256;
            for (int z0 = 0; z0 < res; z0 += Band)
            {
                int rows = Mathf.Min(Band, res - z0);
                var heights = new float[rows, res];
                Parallel.For(0, rows, j =>
                {
                    float wz = origin.y + (z0 + j) * cell;
                    for (int x = 0; x < res; x++)
                    {
                        SandboxLayout.Sample(origin.x + x * cell, wz, out float h, out _);
                        heights[j, x] = Mathf.Clamp01(h * inv);
                    }
                });
                data.SetHeightsDelayLOD(0, z0, heights);
            }
            data.SyncHeightmap();

            // Soil at each paint texel, and the paint layer it shows as.
            var soil = new byte[ar * ar];
            var tex = new byte[ar * ar];
            Parallel.For(0, ar, z =>
            {
                float wz = origin.y + (z + 0.5f) * acell;
                for (int x = 0; x < ar; x++)
                {
                    float wx = origin.x + (x + 0.5f) * acell;
                    SandboxLayout.Sample(wx, wz, out _, out var s);
                    soil[z * ar + x] = (byte)s;
                    var t = SandboxLayout.SoilTexture[(int)s];
                    // Grass gets worn, bare patches (looks only).
                    if (t == SandboxLayout.T.Grass && SandboxLayout.Noise(wx / 25f, wz / 25f, 31) > 0.22f) t = SandboxLayout.T.Dirt;
                    tex[z * ar + x] = (byte)t;
                }
            });

            // Paint: a 3x3 blur of the layer choice, so borders are soft.
            for (int z0 = 0; z0 < ar; z0 += Band)
            {
                int rows = Mathf.Min(Band, ar - z0);
                var alpha = new float[rows, ar, layers];
                Parallel.For(0, rows, k =>
                {
                    int z = z0 + k;
                    for (int x = 0; x < ar; x++)
                    {
                        for (int j = -1; j <= 1; j++)
                        for (int i = -1; i <= 1; i++)
                        {
                            int sx = Mathf.Clamp(x + i, 0, ar - 1), sz = Mathf.Clamp(z + j, 0, ar - 1);
                            alpha[k, x, tex[sz * ar + sx]] += 1f / 9f;
                        }
                    }
                });
                data.SetAlphamaps(0, z0, alpha);
            }
            return soil;
        }

        // ------------------------------------------------------------ props

        void PlaceTrees()
        {
            if (bark == null) return;
            var parent = new GameObject("Trees").transform;
            var rng = new System.Random(7);
            int placed = 0;
            for (int tries = 0; tries < 20000 && placed < 320; tries++)
            {
                float x = 40f + (float)rng.NextDouble() * (SandboxLayout.Size - 80f);
                float z = 40f + (float)rng.NextDouble() * (SandboxLayout.Size - 80f);
                if (!ClearForTree(x, z)) continue;
                if (SandboxLayout.Noise(x / 60f, z / 60f, 41) < -0.05f) continue; // clumps, not an even scatter
                SandboxLayout.Sample(x, z, out float y, out var s);
                if (s != SandboxLayout.S.Grass) continue;

                float height = 7f + (float)rng.NextDouble() * 5f;
                float trunkR = 0.22f + (float)rng.NextDouble() * 0.15f;
                var tree = new GameObject("Tree");
                tree.transform.SetParent(parent);
                tree.transform.position = new Vector3(x, y - 0.2f, z);
                tree.transform.rotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
                var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                trunk.transform.SetParent(tree.transform, false);
                trunk.transform.localPosition = new Vector3(0, height * 0.5f, 0);
                trunk.transform.localScale = new Vector3(trunkR * 2f, height * 0.5f, trunkR * 2f);
                trunk.GetComponent<MeshRenderer>().sharedMaterial = bark;
                var leaf = rng.NextDouble() < 0.5 ? leavesA : leavesB;
                for (int c = 0; c < 3; c++)
                {
                    var crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Destroy(crown.GetComponent<Collider>());
                    crown.transform.SetParent(tree.transform, false);
                    float sc = (3.6f - c * 0.9f) * (height / 10f);
                    crown.transform.localPosition = new Vector3(((float)rng.NextDouble() - 0.5f) * 0.8f, height * (0.62f + c * 0.14f), ((float)rng.NextDouble() - 0.5f) * 0.8f);
                    crown.transform.localScale = new Vector3(sc * 1.1f, sc, sc * 1.1f);
                    crown.GetComponent<MeshRenderer>().sharedMaterial = leaf;
                }
                placed++;
            }
            MergeMeshes(parent);
        }

        /// <summary>
        /// Hundreds of separate trunk and crown spheres cost a draw (and a shadow draw) each, which the
        /// editor in particular pays for heavily. Merge them into one mesh per material; the trunk
        /// colliders stay where they are.
        /// </summary>
        static void MergeMeshes(Transform parent)
        {
            var byMaterial = new Dictionary<Material, List<CombineInstance>>();
            foreach (var r in parent.GetComponentsInChildren<MeshRenderer>())
            {
                var mf = r.GetComponent<MeshFilter>();
                if (!byMaterial.TryGetValue(r.sharedMaterial, out var list)) byMaterial[r.sharedMaterial] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mf.sharedMesh, transform = parent.worldToLocalMatrix * r.transform.localToWorldMatrix });
                Destroy(r);
                Destroy(mf);
            }
            foreach (var pair in byMaterial)
            {
                var mesh = new Mesh { name = "Trees " + pair.Key.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                var go = new GameObject(mesh.name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = pair.Key;
            }
        }

        static bool ClearForTree(float x, float z)
        {
            // Keep trees off the loop, the roads and the zones.
            if (x > 25f && x < 105f) return false;                       // loop west side and bypass
            if (x > 895f && x < 985f) return false;
            if (z > 25f && z < 95f) return false;
            if (z > 905f && z < 975f) return false;
            if (Mathf.Abs(x - 500f) < 14f || Mathf.Abs(z - 500f) < 14f) return false; // spokes
            if (x > 200f && x < 480f && z > 410f && z < 590f) return false;           // hub and strips
            if (x > 440f && x < 560f && z > 440f && z < 560f) return false;
            if (x > 50f && x < 440f && z > 570f && z < 850f) return false;            // hill climb
            return true;
        }

        void PlacePosts()
        {
            if (post == null) return;
            var parent = new GameObject("Winch posts").transform;
            for (int k = 0; k < 4; k++)
            {
                Post(parent, SandboxLayout.SouthRampX(k) + 8.5f, SandboxLayout.HillZ0 + 3f);
                Post(parent, SandboxLayout.HillX1 - 3f, SandboxLayout.EastRampZ(k) + 8.5f);
            }
        }

        void Post(Transform parent, float x, float z)
        {
            var p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            p.name = "Winch post";
            p.transform.SetParent(parent);
            float y = SandboxLayout.Height(x, z);
            p.transform.position = new Vector3(x, y + 0.6f, z);
            p.transform.localScale = new Vector3(0.45f, 0.9f, 0.45f);
            p.GetComponent<MeshRenderer>().sharedMaterial = post;
        }

        // ------------------------------------------------------------ places

        void RegisterPlaces()
        {
            MapPoints.Clear();
            const float N = 0f, E = 90f, S = 180f, W = 270f;

            MapPoints.AddTeleport("Hub", "Hub (spawn)", 500f, 500f, W);
            MapPoints.AddArea("Hub", "Spawn. Strips to the west, roads north, south and east to the loop.", SandboxLayout.HubMin, SandboxLayout.HubMin, SandboxLayout.HubMax, SandboxLayout.HubMax);

            for (int i = 0; i < SandboxLayout.Strips.Length; i++)
            {
                var s = SandboxLayout.Strips[i];
                string name = SoilName(s);
                float c = SandboxLayout.StripCentre(i);
                MapPoints.AddTeleport("Soil test strips (35 m run-up, then a 5° climb)", name, SandboxLayout.StripEast + 6f, c, W);
                MapPoints.AddArea("Soil strip: " + name, Feel(s), SandboxLayout.StripWest, c - SandboxLayout.StripHalf, SandboxLayout.StripEast, c + SandboxLayout.StripHalf, 2);
            }
            MapPoints.AddArea("Soil test strips", "Same truck, same slope, only the soil changes.", 220f, 440f, SandboxLayout.StripEast, 560f, 1);

            MapPoints.AddTeleport("Loop track", "Pavement", 300f, 60f, E);
            MapPoints.AddTeleport("Loop track", "Gravel", 940f, 150f, N);
            MapPoints.AddTeleport("Loop track", "Washboard", 940f, 515f, N);
            MapPoints.AddTeleport("Loop track", "Hardpack", 860f, 940f, W);
            MapPoints.AddTeleport("Loop track", "Sand dunes", 560f, 940f, W); // on the hardpack just before, so you hit the sand with some speed
            MapPoints.AddTeleport("Loop track", "Loose dirt", 60f, 900f, S);
            MapPoints.AddTeleport("Loop track", "Mud", 60f, 770f, S);
            MapPoints.AddTeleport("Loop track", "Gravel bypass", 80f, 745f, S);
            MapPoints.AddTeleport("Loop track", "Grass two-track", 60f, 530f, S);
            MapPoints.AddArea("Loop: pavement", Feel(SandboxLayout.S.Pavement), 40f, 40f, 960f, 100f);
            MapPoints.AddArea("Loop: gravel", Feel(SandboxLayout.S.Gravel), 900f, 100f, 960f, 500f);
            MapPoints.AddArea("Loop: washboard", Feel(SandboxLayout.S.Washboard), 900f, 500f, 960f, 960f);
            MapPoints.AddArea("Loop: hardpack", Feel(SandboxLayout.S.Hardpack), 500f, 900f, 900f, 960f);
            MapPoints.AddArea("Loop: sand dunes", Feel(SandboxLayout.S.Sand), 40f, 900f, 500f, 960f);
            MapPoints.AddArea("Loop: loose dirt", Feel(SandboxLayout.S.LooseDirt), 40f, 740f, 100f, 900f);
            MapPoints.AddArea("Loop: mud", Feel(SandboxLayout.S.Mud) + " Gravel bypass on your left.", 40f, 540f, 70f, 740f);
            MapPoints.AddArea("Gravel bypass", "The way round the mud.", 70f, 500f, 92f, 780f, 1);
            MapPoints.AddArea("Loop: grass two-track", Feel(SandboxLayout.S.Grass), 40f, 100f, 100f, 540f);

            for (int k = 0; k < 4; k++)
            {
                float a = SandboxLayout.RampAngles[k], len = SandboxLayout.RampLength(k);
                float sx = SandboxLayout.SouthRampX(k), ez = SandboxLayout.EastRampZ(k);
                MapPoints.AddTeleport("Hill climb: dirt ramps (south face)", $"Dirt {a:0}°", sx, SandboxLayout.HillZ0 - len - 25f, N);
                MapPoints.AddTeleport("Hill climb: rock ramps (east face)", $"Rock {a:0}°", SandboxLayout.HillX1 + len + 25f, ez, W);
                string dirtNote = k == 3 ? "Hardpack, 20 m up. Meant to fail: winch practice (post at the top)." : $"Hardpack, 20 m up, {len:0} m long. Winch post at the top.";
                string rockNote = k == 3 ? "Rock, 20 m up. Just possible in 4L on low pressure." : $"Rock, 20 m up, {len:0} m long. Winch post at the top.";
                MapPoints.AddArea($"Dirt ramp {a:0}°", dirtNote, sx - 7f, SandboxLayout.HillZ0 - len - 2f, sx + 7f, SandboxLayout.HillZ0, 3);
                MapPoints.AddArea($"Rock ramp {a:0}°", rockNote, SandboxLayout.HillX1, ez - 7f, SandboxLayout.HillX1 + len + 2f, ez + 7f, 3);
            }
            MapPoints.AddTeleport("Hill climb: dirt ramps (south face)", "Top of the hill", 250f, 750f, S);
            MapPoints.AddArea("Hill climb: top", "20 m up. Gentle 10° way down on the west side.", SandboxLayout.HillX0, SandboxLayout.HillZ0, SandboxLayout.HillX1, SandboxLayout.HillZ1, 3);
            MapPoints.AddArea("Hill climb: way down (10°)", "Hardpack.", 70f, SandboxLayout.DriveDownZ - 7f, SandboxLayout.HillX0, SandboxLayout.DriveDownZ + 7f, 3);
            MapPoints.AddArea("Hill climb", "Dirt ramps on the south face, rock ramps on the east face: 15°, 25°, 35°, 45°.", 60f, 590f, 420f, 830f, 0);
        }

        string SoilName(SandboxLayout.S s)
        {
            var soil = soils[(int)s];
            return s switch
            {
                SandboxLayout.S.LooseDirt => "Loose dirt",
                SandboxLayout.S.Grass => "Grass",
                SandboxLayout.S.Mud => "Mud",
                SandboxLayout.S.Clay => "Deep clay",
                _ => soil != null ? soil.name : s.ToString(),
            };
        }

        string Feel(SandboxLayout.S s)
        {
            var soil = soils[(int)s];
            return soil != null ? soil.feel : "";
        }
    }
}
