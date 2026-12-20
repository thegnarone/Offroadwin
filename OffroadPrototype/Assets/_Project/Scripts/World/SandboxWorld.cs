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
    public partial class SandboxWorld : MonoBehaviour
    {
        [Tooltip("Soils in SandboxLayout.S order.")]
        public SoilType[] soils = new SoilType[SandboxLayout.SoilCount];
        [Tooltip("Firm base for soft soils that don't name their own.")]
        public SoilType baseSoil;
        [Tooltip("Paint layers in SandboxLayout.T order.")]
        public TerrainLayer[] layers = new TerrainLayer[SandboxLayout.TextureCount];
        public Material terrainMaterial;
        public Material bark, leavesA, leavesB, post;
        [Tooltip("Kickers, step-ups and other built objects.")]
        public Material ramp;
        public Material water, boulder;

        [Tooltip("Build the whole valley around the sandbox (the sandbox becomes its proving ground, next to town). Off: the 1 km sandbox on its own.")]
        public bool valley;

        /// <summary>Seconds the last build took (for tests and the log).</summary>
        public static float LastBuildSeconds { get; private set; }
        /// <summary>True while the valley map is loaded.</summary>
        public static bool ValleyLoaded { get; private set; }

        void Awake()
        {
            var watch = Stopwatch.StartNew();
            SandboxLayout.Rim = !valley;
            ValleyLoaded = valley;
            var holder = new GameObject("Terrain tiles");
            holder.SetActive(false);
            for (int tz = 0; tz < 2; tz++)
            for (int tx = 0; tx < 2; tx++)
                MakeTile(holder.transform, tx, tz);
            int tiles = 4;
            float tSandbox = (float)watch.Elapsed.TotalSeconds;
            if (valley) tiles += MakeValleyTiles(holder.transform);
            float tValley = (float)watch.Elapsed.TotalSeconds;
            holder.SetActive(true); // tiles wake up now, with their soil maps in place
            float tWake = (float)watch.Elapsed.TotalSeconds;
            UnityEngine.Terrain.SetConnectivityDirty();
            SetUpNature();
            PlaceTrees();
            PlacePosts();
            PlaceDrop2Props();
            SandboxTown.Build(transform);
            SandboxYard.Build(transform);
            AddWater();
            if (valley) BuildValley();
            else AddEdgeWalls();
            RegisterPlaces();
            if (valley) RegisterValleyPlaces();
            natureRoot.gameObject.AddComponent<Birds>();
            LastBuildSeconds = (float)watch.Elapsed.TotalSeconds;
            Debug.Log($"[Sandbox] built {tiles} tiles in {LastBuildSeconds:0.0} s" + (valley ? " (valley)" : "") +
                      $" (sandbox ground {tSandbox:0.0} s, valley ground {tValley - tSandbox:0.0} s, fill {FillSeconds:0.0} s of which heights {HeightSeconds:0.0} s, waking tiles {tWake - tValley:0.0} s, the rest {LastBuildSeconds - tWake:0.0} s)");
        }

        // ------------------------------------------------------------ terrain

        /// <summary>A map's ground: height and soil at any spot.</summary>
        public delegate void Sampler(float x, float z, out float height, out SandboxLayout.S soil);

        /// <summary>One terrain tile: where it sits, how fine it is, and the height band it covers.</summary>
        public struct TileSpec
        {
            public string name;
            public Vector2 origin;
            public float size, baseY, sizeY;
            public int heightRes, alphaRes;
            /// <summary>Metres between height points of a coarser tile to the west, east, south and north (0 = no coarser one there).</summary>
            public Vector4 coarser;
            /// <summary>Valley land: steep ground shows rock and the cliffs' ledges grow over. Off for the proving ground, whose ramps stay plain.</summary>
            public bool wild;
            public Sampler sample;
        }

        void MakeTile(Transform parent, int tx, int tz) => MakeTile(parent, new TileSpec
        {
            name = $"Tile {tx},{tz}",
            origin = new Vector2(tx * SandboxLayout.TileSize, tz * SandboxLayout.TileSize),
            size = SandboxLayout.TileSize, baseY = 0f, sizeY = SandboxLayout.MaxHeight,
            heightRes = SandboxLayout.TileHeightRes, alphaRes = SandboxLayout.TileAlphaRes,
            sample = SandboxLayout.Sample,
        });

        TerrainLayer[] wildLayers;

        /// <summary>Out in the valley there is no pavement, so its place in the paint is the forest floor.</summary>
        TerrainLayer[] WildLayers()
        {
            if (wildLayers != null) return wildLayers;
            wildLayers = (TerrainLayer[])layers.Clone();
            var leaves = Resources.Load<TerrainLayer>("Nature/Layer_Leaves");
            if (leaves != null) wildLayers[ForestFloor] = leaves;
            return wildLayers;
        }

        const int ForestFloor = (int)SandboxLayout.T.Pavement;

        static double FillSeconds, HeightSeconds;

        void MakeTile(Transform parent, TileSpec spec)
        {
            var data = new TerrainData();
            data.heightmapResolution = spec.heightRes;
            data.size = new Vector3(spec.size, spec.sizeY, spec.size);
            data.alphamapResolution = spec.alphaRes;
            data.baseMapResolution = Mathf.Min(1024, Mathf.Max(256, spec.alphaRes * 2));
            data.terrainLayers = spec.wild ? WildLayers() : layers;
            var fillWatch = Stopwatch.StartNew();
            byte[] soilMap = Fill(data, spec);
            FillSeconds += fillWatch.Elapsed.TotalSeconds;

            var go = UnityEngine.Terrain.CreateTerrainGameObject(data);
            go.name = spec.name;
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(spec.origin.x, spec.baseY, spec.origin.y);
            var terrain = go.GetComponent<UnityEngine.Terrain>();
            terrain.materialTemplate = terrainMaterial;
            terrain.heightmapPixelError = 3f;
            terrain.basemapDistance = 260f;   // further off, one blended picture: the repeating ground texture showed as rows of dots
            // Instanced terrain draws with no lighting normals in built games on this Unity version (no sun, black patches), so it stays off.
            terrain.drawInstanced = false;
            terrain.groupingID = 7;
            terrain.allowAutoConnect = true;

            var deform = go.AddComponent<DeformableTerrain>();
            deform.copyTerrainData = false;
            deform.soilPalette = soils;
            deform.baseSoil = baseSoil;
            deform.layerSoils = new SoilType[0];
            deform.soilMap = soilMap;
            deform.rebuildSource = tile => Fill(data, spec);
        }

        static float AlongCoarse(TileSpec spec, float x, float z, bool northSouth, float step)
        {
            float start = northSouth ? spec.origin.y : spec.origin.x, t = ((northSouth ? z : x) - start) / step, a = Mathf.Floor(t + 1e-4f);
            float p = start + a * step, q = p + step;
            float ha, hb;
            if (northSouth) { spec.sample(x, p, out ha, out _); spec.sample(x, q, out hb, out _); }
            else { spec.sample(p, z, out ha, out _); spec.sample(q, z, out hb, out _); }
            return Mathf.Lerp(ha, hb, t - a);
        }

        /// <summary>Writes the layout's heights and paint into a tile's terrain data; returns its soil map.</summary>
        static byte[] Fill(TerrainData data, TileSpec spec)
        {
            int res = spec.heightRes, ar = spec.alphaRes, layers = SandboxLayout.TextureCount;
            float cell = spec.size / (res - 1), acell = spec.size / ar;
            float inv = 1f / spec.sizeY, baseY = spec.baseY;
            Vector2 origin = spec.origin;
            var sample = spec.sample;

            var heightWatch = Stopwatch.StartNew();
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
                        sample(origin.x + x * cell, wz, out float h, out _);
                        // Beside a coarser tile this edge follows that tile's straight runs, so no crack shows between them.
                        if (x == 0 && spec.coarser.x > 0f || x == res - 1 && spec.coarser.y > 0f) h = AlongCoarse(spec, origin.x + x * cell, wz, true, x == 0 ? spec.coarser.x : spec.coarser.y);
                        else if (z0 + j == 0 && spec.coarser.z > 0f || z0 + j == res - 1 && spec.coarser.w > 0f) h = AlongCoarse(spec, origin.x + x * cell, wz, false, z0 + j == 0 ? spec.coarser.z : spec.coarser.w);
                        heights[j, x] = Mathf.Clamp01((h - baseY) * inv);
                    }
                });
                data.SetHeightsDelayLOD(0, z0, heights);
            }
            data.SyncHeightmap();
            HeightSeconds += heightWatch.Elapsed.TotalSeconds;

            // Soil at each paint texel, and the paint layer it shows as.
            var soil = new byte[ar * ar];
            var tex = new byte[ar * ar];
            var high = new float[ar * ar];
            Parallel.For(0, ar, z =>
            {
                float wz = origin.y + (z + 0.5f) * acell;
                for (int x = 0; x < ar; x++)
                {
                    float wx = origin.x + (x + 0.5f) * acell;
                    sample(wx, wz, out float wh, out var s);
                    high[z * ar + x] = wh;
                    soil[z * ar + x] = (byte)s;
                    var t = SandboxLayout.SoilTexture[(int)s];
                    // Grass gets worn, bare patches (looks only).
                    if (t == SandboxLayout.T.Grass && SandboxLayout.Noise(wx / 25f, wz / 25f, 31) > 0.22f) t = SandboxLayout.T.Dirt;
                    tex[z * ar + x] = (byte)t;
                }
            });

            // Too steep to hold any earth: bare rock.
            if (spec.wild)
                Parallel.For(1, ar - 1, z =>
                {
                    for (int x = 1; x < ar - 1; x++)
                    {
                        float sx = high[z * ar + x + 1] - high[z * ar + x - 1], sz = high[(z + 1) * ar + x] - high[(z - 1) * ar + x];
                        if (sx * sx + sz * sz > 4f * acell * acell * 1.1f) { soil[z * ar + x] = (byte)SandboxLayout.S.Rock; tex[z * ar + x] = (byte)SandboxLayout.T.Rock; }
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
                        PaintNaturally(alpha, k, x, z, ar, acell, origin, high, (SandboxLayout.S)soil[z * ar + x], spec.wild);
                    }
                });
                data.SetAlphamaps(0, z0, alpha);
            }
            return soil;
        }

        /// <summary>Looks only (soil stays as it is): breaks up flat colour with a second ground mixed in, and shows rock where it is steep.</summary>
        static void PaintNaturally(float[,,] a, int k, int x, int z, int ar, float cell, Vector2 origin, float[] high, SandboxLayout.S soil, bool wild)
        {
            const int Grass = (int)SandboxLayout.T.Grass, Dirt = (int)SandboxLayout.T.Dirt, Gravel = (int)SandboxLayout.T.Gravel, Rock = (int)SandboxLayout.T.Rock, Snow = (int)SandboxLayout.T.Snow, Sand = (int)SandboxLayout.T.Sand;
            float wx = origin.x + (x + 0.5f) * cell, wz = origin.y + (z + 0.5f) * cell;
            void Mix(int to, float share)
            {
                if (share <= 0f) return;
                share = Mathf.Min(share, 1f);
                for (int i = 0; i < SandboxLayout.TextureCount; i++) a[k, x, i] *= 1f - share;
                a[k, x, to] += share;
            }
            float n = SandboxLayout.Noise(wx / 34f, wz / 34f, 221) + 0.6f * SandboxLayout.Noise(wx / 11f, wz / 11f, 222) + 0.35f * SandboxLayout.Noise(wx / 4.5f, wz / 4.5f, 223);
            float some = Mathf.Clamp01(n * 0.9f + 0.1f) * 0.5f;
            switch (soil)
            {
                case SandboxLayout.S.Grass: Mix(Dirt, some * 0.7f); break;
                case SandboxLayout.S.FirmDirt: case SandboxLayout.S.LooseDirt: if (wild) { Mix(Grass, some); Mix(Gravel, Mathf.Clamp01(-n) * 0.5f); } break;
                case SandboxLayout.S.Gravel: if (wild) Mix(n > 0f ? Dirt : Rock, Mathf.Abs(n) * 0.5f); break;
                case SandboxLayout.S.Rock: if (wild) Mix(Gravel, some * 1.2f); break;
                case SandboxLayout.S.Sand: if (wild) Mix(Dirt, some * 0.6f); break;
                case SandboxLayout.S.Snow: if (wild) Mix(Rock, Mathf.Max(0f, some - 0.3f)); break;
            }
            if (!wild) return;
            if (soil == SandboxLayout.S.Grass || soil == SandboxLayout.S.FirmDirt || soil == SandboxLayout.S.LooseDirt)
            {
                int wood = ValleyLayout.LegAt(wx);
                float floor = wood == 2 ? 1f : wood == 6 ? 0.6f : wood == 1 || wood == 3 ? 0.35f : 0f;
                if (floor > 0f) Mix(ForestFloor, floor * Mathf.Clamp01(Clump(wx, wz) * 1.1f + n * 0.5f) * 0.9f);
            }
            int x0 = Mathf.Max(0, x - 1), x1 = Mathf.Min(ar - 1, x + 1), z0 = Mathf.Max(0, z - 1), z1 = Mathf.Min(ar - 1, z + 1);
            float sx = (high[z * ar + x1] - high[z * ar + x0]) / ((x1 - x0) * cell), sz = (high[z1 * ar + x] - high[z0 * ar + x]) / ((z1 - z0) * cell);
            float slope = Mathf.Sqrt(sx * sx + sz * sz) + n * 0.12f;
            float h = high[z * ar + x];
            bool onWall = wz < ValleyLayout.SouthEdge(wx) - 6f || wz > ValleyLayout.NorthEdge(wx) + 6f || wx < -6f || wx > ValleyLayout.EastEnd + 6f;
            if (onWall)
            {
                // Ledges hold soil: green low down, bare higher, snow on top.
                float ledge = 1f - SandboxLayout.Smooth(0.6f, 1.05f, slope);
                int leg = ValleyLayout.LegAt(wx);
                if (h > 1020f + n * 70f) Mix(Snow, ledge);
                else Mix(leg == 5 ? Sand : n > 0.16f ? Dirt : leg == 3 || leg == 4 ? Gravel : Grass, ledge * 0.9f);
            }
            float bare = soil == SandboxLayout.S.Snow ? SandboxLayout.Smooth(0.95f, 1.35f, slope) : SandboxLayout.Smooth(0.62f, 0.98f, slope);
            Mix(Rock, bare);
        }

        // ------------------------------------------------------------ props

        void PlaceTrees()
        {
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
                rng.NextDouble();
                float yaw = (float)rng.NextDouble() * 360f;
                bool gold = rng.NextDouble() >= 0.5;
                for (int c = 0; c < 6; c++) rng.NextDouble();   // rolls the old trees used: keeps every tree where it was
                Plant(gold && placed % 3 == 0 ? Tree.Gold : Tree.Broadleaf, new Vector3(x, y - 0.15f, z), height, yaw, placed);
                placed++;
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
            if (x > 100f && x < 240f && z > 430f && z < 570f) return false;           // skidpad
            if (x > 80f && x < 460f && z > 80f && z < 430f) return false;             // cold corner, articulation, dig pit
            if (x > 550f && x < 920f && z > 90f && z < 430f) return false;            // ford, wet zone, gravel
            if (x > 550f && x < 910f && z > 580f && z < 905f) return false;           // jump park
            if (x > 635f && x < 765f && z > 440f && z < 560f) return false;           // town
            if (SandboxLayout.InYard(x, z, 6f)) return false;                         // the junkyard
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
            p.AddComponent<Offroad.Vehicle.WinchAnchor>().tiePoint = new Vector3(0f, 0.6f, 0f);
        }

        // ------------------------------------------------------------ drop 2: built objects

        /// <summary>
        /// Kickers, step-ups and winch anchors are solid objects, not ground: ground can't hold a sharp
        /// lip, and ruts would slowly wear them away.
        /// </summary>
        void PlaceDrop2Props()
        {
            var parent = new GameObject("Built objects").transform;
            Material mat = ramp != null ? ramp : post;

            // Jump park kickers: a ramp up to the lip with a straight drop behind it.
            for (int i = 0; i < SandboxLayout.KickerHeights.Length; i++)
            {
                float hgt = SandboxLayout.KickerHeights[i];
                float len = hgt / Mathf.Tan(SandboxLayout.KickerAngles[i] * Mathf.Deg2Rad);
                var go = Solid(parent, $"Kicker {hgt:0} m", Wedge(SandboxLayout.KickerHalfWidth * 2f, len, hgt), mat);
                go.transform.position = new Vector3(SandboxLayout.JumpLaneX[i], SandboxLayout.Base - 0.05f, SandboxLayout.KickerZ);
            }

            // Articulation step-ups: blocks you climb onto and drop off.
            for (int i = 0; i < SandboxLayout.StepHeights.Length; i++)
            {
                float hgt = SandboxLayout.StepHeights[i];
                var go = Solid(parent, $"Step-up {hgt:0.0} m", Box(SandboxLayout.StepHalfWidth * 2f, SandboxLayout.StepLength, hgt + 0.3f), mat);
                go.transform.position = new Vector3(SandboxLayout.StepX, SandboxLayout.Base - 0.3f, SandboxLayout.StepZ(i));
            }

            // Recovery hole winch anchors, north of the hole: a stump, a post, a rock.
            for (int i = 0; i < SandboxLayout.AnchorDistances.Length; i++)
            {
                float x = SandboxLayout.HoleX, z = SandboxLayout.HoleZ + SandboxLayout.AnchorDistances[i];
                float y = SandboxLayout.Height(x, z);
                GameObject a;
                if (i == 0)
                {
                    a = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    a.name = "Anchor: stump (15 m)";
                    a.transform.localScale = new Vector3(0.9f, 0.4f, 0.9f);
                    a.transform.position = new Vector3(x, y + 0.3f, z);
                    a.GetComponent<MeshRenderer>().sharedMaterial = bark;
                }
                else if (i == 1)
                {
                    a = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    a.name = "Anchor: post (30 m)";
                    a.transform.localScale = new Vector3(0.45f, 0.9f, 0.45f);
                    a.transform.position = new Vector3(x, y + 0.6f, z);
                    a.GetComponent<MeshRenderer>().sharedMaterial = post;
                }
                else
                {
                    a = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    a.name = "Anchor: rock (45 m)";
                    a.transform.localScale = new Vector3(2.4f, 1.6f, 2.0f);
                    a.transform.position = new Vector3(x, y + 0.3f, z);
                    a.GetComponent<MeshRenderer>().sharedMaterial = boulder != null ? boulder : mat;
                }
                a.transform.SetParent(parent, true);
                a.AddComponent<Offroad.Vehicle.WinchAnchor>().tiePoint = new Vector3(0f, i == 2 ? 0.4f : 0.6f, 0f);
            }
        }

        static GameObject Solid(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        /// <summary>A ramp rising along +z from height 0 to <paramref name="h"/> over <paramref name="l"/>, with a vertical back.</summary>
        static Mesh Wedge(float w, float l, float h)
        {
            float x = w * 0.5f;
            var v = new List<Vector3>();
            var t = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }
            Quad(new Vector3(-x, 0, 0), new Vector3(-x, h, l), new Vector3(x, h, l), new Vector3(x, 0, 0)); // ramp face
            Quad(new Vector3(-x, 0, l), new Vector3(x, 0, l), new Vector3(x, h, l), new Vector3(-x, h, l)); // back
            Tri(new Vector3(-x, 0, 0), new Vector3(-x, 0, l), new Vector3(-x, h, l));                        // left
            Tri(new Vector3(x, 0, 0), new Vector3(x, h, l), new Vector3(x, 0, l));                           // right
            Quad(new Vector3(-x, 0, 0), new Vector3(x, 0, 0), new Vector3(x, 0, l), new Vector3(-x, 0, l)); // bottom
            return Finish("Kicker", v, t);
        }

        /// <summary>A box w wide (x), l long (z), h tall, sitting on y 0 and starting at z 0.</summary>
        static Mesh Box(float w, float l, float h)
        {
            float x = w * 0.5f;
            var v = new List<Vector3>();
            var t = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            Vector3 P(float px, float py, float pz) => new Vector3(px, py, pz);
            Quad(P(-x, h, 0), P(-x, h, l), P(x, h, l), P(x, h, 0));   // top
            Quad(P(-x, 0, 0), P(-x, h, 0), P(x, h, 0), P(x, 0, 0));   // south face
            Quad(P(x, 0, l), P(x, h, l), P(-x, h, l), P(-x, 0, l));   // north face
            Quad(P(-x, 0, l), P(-x, h, l), P(-x, h, 0), P(-x, 0, 0)); // west
            Quad(P(x, 0, 0), P(x, h, 0), P(x, h, l), P(x, 0, l));     // east
            return Finish("Step-up", v, t);
        }

        static Mesh Finish(string name, List<Vector3> v, List<int> t)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            // Simple box-projected texture coordinates, 1 per metre.
            var uv = new List<Vector2>();
            m.RecalculateNormals();
            var n = m.normals;
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 a = new Vector3(Mathf.Abs(n[i].x), Mathf.Abs(n[i].y), Mathf.Abs(n[i].z));
                uv.Add(a.y >= a.x && a.y >= a.z ? new Vector2(v[i].x, v[i].z) : a.x >= a.z ? new Vector2(v[i].z, v[i].y) : new Vector2(v[i].x, v[i].y));
            }
            m.SetUVs(0, uv);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        /// <summary>The ford's water: drag for trucks, and a flat surface to see.</summary>
        /// <summary>Walls just outside the map's raised rim, so trucks can't drive off the edge.</summary>
        void AddEdgeWalls()
        {
            var holder = new GameObject("Edge walls").transform;
            const float size = SandboxLayout.Size, thick = 2f, bottom = 0f, top = 34f;
            void Wall(string name, Vector3 centre, Vector3 scale)
            {
                var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
                w.name = name;
                w.transform.SetParent(holder, false);
                w.transform.position = centre;
                w.transform.localScale = scale;
                if (ramp != null) w.GetComponent<Renderer>().sharedMaterial = ramp;
            }
            float cy = (bottom + top) * 0.5f, h = top - bottom, len = size + thick * 2f;
            Wall("West wall", new Vector3(-thick * 0.5f, cy, size * 0.5f), new Vector3(thick, h, len));
            Wall("East wall", new Vector3(size + thick * 0.5f, cy, size * 0.5f), new Vector3(thick, h, len));
            Wall("South wall", new Vector3(size * 0.5f, cy, -thick * 0.5f), new Vector3(len, h, thick));
            Wall("North wall", new Vector3(size * 0.5f, cy, size + thick * 0.5f), new Vector3(len, h, thick));
        }

        void AddWater()
        {
            Offroad.Terrain.Water.Clear();
            Offroad.Terrain.Water.Add(SandboxLayout.FordX0, SandboxLayout.FordZ0, SandboxLayout.FordX1, SandboxLayout.FordZ1, SandboxLayout.WaterSurface);
            if (water == null) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Ford water";
            Destroy(go.GetComponent<Collider>());
            go.transform.position = new Vector3((SandboxLayout.FordX0 + SandboxLayout.FordX1) * 0.5f, SandboxLayout.WaterSurface, (SandboxLayout.FordZ0 + SandboxLayout.FordZ1) * 0.5f);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(SandboxLayout.FordX1 - SandboxLayout.FordX0, SandboxLayout.FordZ1 - SandboxLayout.FordZ0, 1f);
            var r = go.GetComponent<MeshRenderer>();
            var pond = NatureView.Mat("Pond");
            r.sharedMaterial = pond != null ? pond : water;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------ places

        void RegisterPlaces()
        {
            MapPoints.Clear();
            const float N = 0f, E = 90f, S = 180f, W = 270f;

            MapPoints.AddTeleport("Hub", "Hub (spawn)", 500f, 500f, W);
            MapPoints.AddArea("Hub", "Spawn. Strips to the west, roads north, south and east to the loop. Small town 200 m east.", SandboxLayout.HubMin, SandboxLayout.HubMin, SandboxLayout.HubMax, SandboxLayout.HubMax);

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
            RegisterDrop2Places();
            SandboxTown.RegisterPlaces();
            SandboxYard.RegisterPlaces();
        }

        void RegisterDrop2Places()
        {
            const float N = 0f, E = 90f;

            // Jump park
            const string jumps = "Jump park (60 m run-up, heading north)";
            for (int i = 0; i < SandboxLayout.KickerHeights.Length; i++)
            {
                float lx = SandboxLayout.JumpLaneX[i], hgt = SandboxLayout.KickerHeights[i];
                MapPoints.AddTeleport(jumps, $"Kicker {hgt:0} m", lx, SandboxLayout.JumpZ0, N);
                MapPoints.AddArea($"Jump: {hgt:0} m kicker", $"Solid kicker, {SandboxLayout.KickerAngles[i]:0}° face, flat landing." + (i == 2 ? " A flat landing from this one hurts." : ""),
                                  lx - SandboxLayout.JumpLaneHalf, SandboxLayout.JumpZ0, lx + SandboxLayout.JumpLaneHalf, SandboxLayout.JumpZ1, 2);
            }
            MapPoints.AddTeleport(jumps, "Tabletop (downhill landing)", SandboxLayout.JumpLaneX[3], SandboxLayout.JumpZ0, N);
            MapPoints.AddArea("Jump: tabletop", "3 m up at 25°, 15 m table, 14° downhill landing. Clear the table to land soft.",
                              SandboxLayout.JumpLaneX[3] - 12f, SandboxLayout.JumpZ0, SandboxLayout.JumpLaneX[3] + 12f, SandboxLayout.JumpZ1, 2);
            MapPoints.AddArea("Jump park", "Four lanes: 1 m, 2 m and 4 m kickers, and a tabletop.", 560f, 590f, 900f, 900f, 0);

            // Articulation
            const string art = "Articulation course (heading north)";
            MapPoints.AddTeleport(art, "Axle twisters", SandboxLayout.TwistX, SandboxLayout.ArtZ0 - 3f, N);
            MapPoints.AddTeleport(art, "Ditches", SandboxLayout.DitchX, SandboxLayout.ArtZ0 - 3f, N);
            MapPoints.AddTeleport(art, "Step-ups", SandboxLayout.StepX, SandboxLayout.ArtZ0 - 3f, N);
            MapPoints.AddArea("Axle twisters", "Half-metre mounds under one wheel, then the other, every 3 m. Watch the body twist.",
                              SandboxLayout.TwistX - 10f, SandboxLayout.ArtZ0, SandboxLayout.TwistX + 10f, SandboxLayout.ArtZ1, 2);
            MapPoints.AddArea("Ditches", "1 m deep, 4 m wide. First one at 45° (cross it at an angle), then two straight on: a stock bumper hits the far side.",
                              SandboxLayout.DitchX - 12f, SandboxLayout.ArtZ0, SandboxLayout.DitchX + 12f, SandboxLayout.ArtZ1, 2);
            MapPoints.AddArea("Step-ups", "Solid steps: 0.3 m, 0.6 m, 0.9 m. Go slow in 4L.",
                              SandboxLayout.StepX - 12f, SandboxLayout.ArtZ0, SandboxLayout.StepX + 12f, SandboxLayout.ArtZ1, 2);
            MapPoints.AddArea("Articulation course", "Wheel travel, body twist, lifting wheels.", 95f, 255f, 285f, 415f, 0);

            // Dig pit and recovery
            const string dig = "Dig pit and recovery";
            MapPoints.AddTeleport(dig, "Dig pit", SandboxLayout.PitX, SandboxLayout.PitZ - SandboxLayout.PitHalf - 10f, N);
            MapPoints.AddTeleport(dig, "Stuck in the recovery hole", SandboxLayout.HoleX, SandboxLayout.HoleZ, N);
            MapPoints.AddArea("Dig pit", "30 x 30 m of loose dirt, 2 m deep. T for the dig tool.",
                              SandboxLayout.PitX - SandboxLayout.PitHalf, SandboxLayout.PitZ - SandboxLayout.PitHalf, SandboxLayout.PitX + SandboxLayout.PitHalf, SandboxLayout.PitZ + SandboxLayout.PitHalf, 2);
            MapPoints.AddArea("Recovery hole", "Sticky clay pocket. Winch anchors north: stump 15 m, post 30 m, rock 45 m. R hooks the nearest one ahead, hold F to reel in.",
                              SandboxLayout.HoleX - 6f, SandboxLayout.HoleZ - 7f, SandboxLayout.HoleX + 6f, SandboxLayout.HoleZ + 50f, 2);

            // Wet zone
            const string wet = "Wet zone";
            MapPoints.AddTeleport(wet, "Mud bog", SandboxLayout.BogX0 - 20f, (SandboxLayout.BogZ0 + SandboxLayout.BogZ1) * 0.5f, E);
            MapPoints.AddTeleport(wet, "Deep clay", SandboxLayout.ClayX0 - 20f, (SandboxLayout.ClayZ0 + SandboxLayout.ClayZ1) * 0.5f, E);
            MapPoints.AddTeleport(wet, "Gravel fix-it (mud patch)", SandboxLayout.PatchX0 - 12f, (SandboxLayout.PatchZ0 + SandboxLayout.PatchZ1) * 0.5f, E);
            MapPoints.AddArea("Mud bog", "60 x 40 m of mud, soft layer 0.6 m deep.", SandboxLayout.BogX0, SandboxLayout.BogZ0, SandboxLayout.BogX1, SandboxLayout.BogZ1, 2);
            MapPoints.AddArea("Deep clay", "40 x 30 m of clay, soft layer 0.9 m deep. The hardest soft ground.", SandboxLayout.ClayX0, SandboxLayout.ClayZ0, SandboxLayout.ClayX1, SandboxLayout.ClayZ1, 2);
            MapPoints.AddArea("Gravel fix-it", "Mud patch next to a gravel pile. T for the dig tool, G to fill with gravel, then drive across.",
                              570f, 225f, 655f, 270f, 2);

            // Ford
            const string ford = "Water ford (heading north)";
            for (int i = 0; i < SandboxLayout.FordLaneX.Length; i++)
            {
                float lx = SandboxLayout.FordLaneX[i], d = SandboxLayout.FordLaneDepth[i];
                MapPoints.AddTeleport(ford, $"{d:0.0} m deep lane", lx, SandboxLayout.FordZ0 - 25f, N);
                MapPoints.AddArea($"Ford: {d:0.0} m lane", d >= 1f ? "Deep: slow and steady, it will crawl." : "Gravel floor. Water drags, tyres grip a little less.",
                                  lx - SandboxLayout.FordLaneHalf, SandboxLayout.FordZ0, lx + SandboxLayout.FordLaneHalf, SandboxLayout.FordZ1, 2);
            }
            MapPoints.AddArea("Water ford", "Outside the marked lanes the channel is 2.4 m deep.", SandboxLayout.FordX0, SandboxLayout.FordZ0, SandboxLayout.FordX1, SandboxLayout.FordZ1, 1);

            // Skidpad
            MapPoints.AddTeleport("Skidpad and cold corner", "Skidpad", SandboxLayout.SkidX, SandboxLayout.SkidZ - SandboxLayout.SkidR + 3f, E);
            MapPoints.AddArea("Skidpad", "100 m circle: north half pavement, south half hardpack. Cornering grip and body roll.",
                              SandboxLayout.SkidX - SandboxLayout.SkidR, SandboxLayout.SkidZ - SandboxLayout.SkidR, SandboxLayout.SkidX + SandboxLayout.SkidR, SandboxLayout.SkidZ + SandboxLayout.SkidR, 1);

            // Cold corner
            MapPoints.AddTeleport("Skidpad and cold corner", "Snow field", (SandboxLayout.SnowX0 + SandboxLayout.SnowX1) * 0.5f, SandboxLayout.SnowZ0 - 8f, N);
            MapPoints.AddTeleport("Skidpad and cold corner", "Ice pad", (SandboxLayout.IceX0 + SandboxLayout.IceX1) * 0.5f, SandboxLayout.IceZ0 - 8f, N);
            MapPoints.AddArea("Snow field", Feel(SandboxLayout.S.Snow) + " Flat, then an 8° climb.", SandboxLayout.SnowX0, SandboxLayout.SnowZ0, SandboxLayout.SnowX1, SandboxLayout.SnowZ1, 2);
            MapPoints.AddArea("Ice pad", Feel(SandboxLayout.S.Ice), SandboxLayout.IceX0, SandboxLayout.IceZ0, SandboxLayout.IceX1, SandboxLayout.IceZ1, 2);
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
                SandboxLayout.S.BogMud => "Mud (deep bog)",
                SandboxLayout.S.BogClay => "Deep clay (0.9 m)",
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
