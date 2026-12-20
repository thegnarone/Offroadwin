using System.Collections.Generic;
using Offroad.Terrain;
using UnityEngine;
using S = Offroad.World.SandboxLayout.S;

namespace Offroad.World
{
    /// <summary>
    /// Plants and rocks: what stands where. Pines in the foothills and up high, broadleaf trees on the flats, dead
    /// trees in the wetlands, boulders along the river and under the cliffs, crags on the walls, fallen logs, waterfalls.
    /// Worked out from fixed seeds, so every PC in co-op has the same tree in the same place. Nothing solid stands on
    /// the faint tracks, camps, crossings or salvage.
    /// </summary>
    public partial class SandboxWorld
    {
        NatureView nature;
        NatureView.Kind[] pines, snowPines, broadleaf, goldLeaf, deadTrees, rocks, logs;
        Mesh[] rockShapes;
        NatureView.Kind[] crags;
        static Material cragStone;
        Transform natureRoot;
        Offroad.Wilderness.Wild wild;
        readonly Dictionary<int, GameObject> trunks = new Dictionary<int, GameObject>();

        /// <summary>Trees, boulders and logs standing on the map (for the log and tests).</summary>
        public static int TreeCount { get; private set; }
        public static int RockCount { get; private set; }

        void SetUpNature()
        {
            TreeCount = RockCount = 0;
            natureRoot = new GameObject("Nature").transform;
            nature = natureRoot.gameObject.AddComponent<NatureView>();
            natureRoot.gameObject.AddComponent<GroundCover>();
            wild = natureRoot.gameObject.AddComponent<Offroad.Wilderness.Wild>();

            Material M(string n) => NatureView.Mat(n);
            NatureView.Part P(Mesh mesh, string mat) => new NatureView.Part(mesh, M(mat));
            var farPine = NatureMeshes.FarTree(2.5f);
            var farBroad = NatureMeshes.FarTree(4.8f);

            pines = new NatureView.Kind[3]; snowPines = new NatureView.Kind[3]; broadleaf = new NatureView.Kind[3]; goldLeaf = new NatureView.Kind[3];
            for (int i = 0; i < 3; i++)
            {
                NatureMeshes.Pine(i, out var wood, out var green);
                pines[i] = nature.AddKind("Pine", 11f, 420f, new[] { P(wood, "Trunk"), P(green, "Pine") }, new[] { P(farPine, "FarPine") });
                snowPines[i] = nature.AddKind("Snowy pine", 11f, 420f, new[] { P(wood, "Trunk"), P(green, "PineSnow") }, new[] { P(farPine, "FarPineSnow") });
                NatureMeshes.Broadleaf(i, out wood, out green);
                broadleaf[i] = nature.AddKind("Broadleaf", 12f, 420f, new[] { P(wood, "Trunk"), P(green, "Leaves") }, new[] { P(farBroad, "FarBroad") });
                goldLeaf[i] = nature.AddKind("Golden broadleaf", 12f, 420f, new[] { P(wood, "Trunk"), P(green, "LeavesGold") }, new[] { P(farBroad, "FarBroadGold") });
            }
            deadTrees = new NatureView.Kind[2]; logs = new NatureView.Kind[2];
            for (int i = 0; i < 2; i++)
            {
                var dead = P(NatureMeshes.DeadTree(i), "DeadWood");
                deadTrees[i] = nature.AddKind("Dead tree", 60f, 60f, new[] { dead }, null);
                var log = P(NatureMeshes.Log(i), "DeadWood");
                logs[i] = nature.AddKind("Log", 40f, 40f, new[] { log }, null);
            }
            // The big rock in the cliffs is the same stone seen larger, so its pattern does not repeat all over it.
            if (cragStone == null)
            {
                cragStone = new Material(NatureView.Mat("Stone")) { name = "Crag stone" };
                cragStone.SetFloat("_TexWorldScale", cragStone.GetFloat("_TexWorldScale") * 0.3f);
            }
            rocks = new NatureView.Kind[6]; rockShapes = new Mesh[rocks.Length]; crags = new NatureView.Kind[rocks.Length];
            for (int i = 0; i < rocks.Length; i++)
            {
                rockShapes[i] = NatureMeshes.Rock(i, 2);
                rocks[i] = nature.AddKind("Rock", 26f, 190f, new[] { P(NatureMeshes.Rock(i, 4), "Stone") }, new[] { P(rockShapes[i], "Stone") });
                crags[i] = nature.AddKind("Crag", 26f, 190f, new[] { new NatureView.Part(NatureMeshes.Rock(i, 4), cragStone) }, new[] { new NatureView.Part(rockShapes[i], cragStone) });
            }
        }

        // ------------------------------------------------------------ planting

        enum Tree { Pine, SnowPine, Broadleaf, Gold, Dead }

        /// <summary>Stands a tree here: what you see, and a trunk you can hit.</summary>
        void Plant(Tree what, Vector3 p, float height, float yaw, int variant)
        {
            var set = what == Tree.Pine ? pines : what == Tree.SnowPine ? snowPines : what == Tree.Broadleaf ? broadleaf : what == Tree.Gold ? goldLeaf : deadTrees;
            float k = height / 10f;
            set[variant % set.Length].Add(p, Quaternion.Euler(0f, yaw, 0f), new Vector3(k, k, k), height);
            int key = Mathf.FloorToInt(p.x / 250f) * 64 + Mathf.FloorToInt(p.z / 250f);
            if (!trunks.TryGetValue(key, out var go))
            {
                trunks[key] = go = new GameObject("Trunks");
                go.transform.SetParent(natureRoot, false);
            }
            var c = go.AddComponent<CapsuleCollider>();
            c.radius = 0.24f * k;
            c.height = height * 0.6f;
            c.center = p + Vector3.up * (height * 0.28f);
            wild.Add(Offroad.Wilderness.WildKind.Tree, set[variant % set.Length], p, Quaternion.Euler(0f, yaw, 0f), new Vector3(k, k, k), height, p.y + 0.15f, what == Tree.Dead, c);
            TreeCount++;
        }

        /// <summary>Lays a boulder here, part sunk. size is about how wide it is.</summary>
        void PutRock(Vector3 p, float size, float sink, System.Random r, bool solid, bool slab = false)
        {
            int i = r.Next(rocks.Length);
            var rot = slab ? Quaternion.Euler(R(r, -12f, 12f), R(r, -25f, 25f), R(r, -14f, 14f)) : Quaternion.Euler(R(r, -18f, 18f), R(r, 0f, 360f), R(r, -18f, 18f));
            Vector3 scale = slab ? new Vector3(1.5f, 1.35f, 0.8f) * size : Vector3.one * size;
            float ground = p.y;
            p.y += size * (0.34f - sink);
            rocks[i].Add(p, rot, scale, size);
            RockCount++;
            if (!solid) return;
            var go = new GameObject("Boulder");
            go.transform.SetParent(natureRoot, false);
            go.transform.SetPositionAndRotation(p, rot);
            go.transform.localScale = scale;
            var c = go.AddComponent<MeshCollider>();
            c.convex = true;
            c.sharedMesh = rockShapes[i];
            // Crags and the biggest outcrops are part of the hill; the rest is a boulder you can do something about.
            if (!slab && size <= 3.2f) wild.Add(Offroad.Wilderness.WildKind.Rock, rocks[i], p, rot, scale, size, ground, false, c);
        }

        static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        /// <summary>How steep the ground is here (metres up per metre along).</summary>
        static float Slope(float x, float z, float h, float step = 3f)
        {
            float dx = ValleyLayout.Height(x + step, z) - h, dz = ValleyLayout.Height(x, z + step) - h;
            return Mathf.Sqrt(dx * dx + dz * dz) / step;
        }

        /// <summary>Nothing solid on the ways through, the camps, the salvage or the landmarks.</summary>
        static bool Clear(float x, float z, float room)
        {
            if (ValleyLayout.InProvingGround(x + 40f, z + 40f) || ValleyLayout.InProvingGround(x - 40f, z - 40f)) return false;
            // Near town the real roads and trails are what is kept clear; further out, the faint tracks.
            if (ValleyLayout.TrailDistance(x, z) < 1.2f + room || ValleyLayout.LotDistance(x, z) < 2f + room) return false;
            if ((x > 1640f || x < ValleyLayout.WildX0 || z > 2000f) && ValleyLayout.TrackDistance(x, z, 10f + room) < 7.5f + room) return false;
            if (NearCamp(x, z)) return false;
            foreach (float cx in new[] { ValleyLayout.BridgeX, ValleyLayout.Ford1X, ValleyLayout.Gap2X, ValleyLayout.Creek3X })
                if (Mathf.Abs(x - cx) < (cx == ValleyLayout.Ford1X ? 100f : 45f) && Mathf.Abs(z - ValleyLayout.RiverZ(x)) < 160f) return false;
            foreach (var s in Offroad.Salvage.ValleySalvage.Spots)
                if (Mathf.Abs(s.x - x) < 9f + room && Mathf.Abs(s.z - z) < 9f + room) return false;
            if (Offroad.Salvage.ScrapSites.Near(x, z, room)) return false;
            bool By(Vector2 p, float d) => (x - p.x) * (x - p.x) + (z - p.y) * (z - p.y) < (d + room) * (d + room);
            if (By(ValleyLayout.QuarryPit, 45f) || By(ValleyLayout.Plane, 45f) || By(ValleyLayout.Lookout, 34f) || By(ValleyLayout.Goal, 65f)) return false;
            return !By(new Vector2(ValleyLayout.Gap2X + 45f, ValleyLayout.RiverZ(ValleyLayout.Gap2X) - 75f), 25f);
        }

        /// <summary>Distance from the river's edge (negative in the water).</summary>
        static float FromWater(float x, float z)
        {
            ValleyLayout.RiverShape(x, out float hw, out _, out _, out _);
            return Mathf.Abs(z - ValleyLayout.RiverZ(x)) / ValleyLayout.RiverSkew(x) - hw;
        }

        /// <summary>Share of 13 m squares with a tree, by leg.</summary>
        static readonly float[] TreeShare = { 0.055f, 0.07f, 0.4f, 0.17f, 0.14f, 0.015f, 0.22f, 0.1f };

        /// <summary>Where trees gather: 0 in the clearings, 1 in the thick of it.</summary>
        static float Clump(float x, float z) =>
            SandboxLayout.Smooth(-0.2f, 0.25f, SandboxLayout.Noise(x / 140f, z / 140f, 43) + 0.4f * SandboxLayout.Noise(x / 45f, z / 45f, 44));

        /// <summary>A bit of woodland and some stones by town, so a new start has timber and stone within a walk.</summary>
        void PlantTown()
        {
            var r = new System.Random(77);
            for (int i = 0; i < 34; i++)
            {
                float a = R(r, 0f, 6.283f), d = 30f * Mathf.Sqrt((float)r.NextDouble()), x = WoodX + Mathf.Cos(a) * d, z = WoodZ + Mathf.Sin(a) * d, tall = R(r, 0f, 1f), pick = R(r, 0f, 1f), yaw = R(r, 0f, 360f);
                int variant = r.Next(6);
                var p = new Vector3(x, 0f, z);
                p.y = DeformableTerrain.HeightAt(p, SandboxLayout.Base) - 0.15f;
                Plant(pick < 0.5f ? Tree.Pine : pick < 0.8f ? Tree.Broadleaf : pick < 0.9f ? Tree.Gold : Tree.Dead, p, 6.5f + tall * 7f, yaw, variant);
            }
            for (int i = 0; i < 16; i++)
            {
                float x = WoodX - 62f + R(r, -16f, 16f), z = WoodZ + R(r, -14f, 14f), q = (float)r.NextDouble();
                var p = new Vector3(x, 0f, z);
                p.y = DeformableTerrain.HeightAt(p, SandboxLayout.Base);
                PutRock(p, 0.36f + q * q * 1.3f, 0.2f, r, true);
            }
        }

        public const float WoodX = 850f, WoodZ = 415f;

        void PlantValley()
        {
            var r = new System.Random(11);
            const float Step = 13f;
            for (float gx = 20f; gx < 12100f; gx += Step)
            {
                float south = ValleyLayout.SouthEdge(gx) - 150f, north = ValleyLayout.NorthEdge(gx) + 150f;
                for (float gz = south; gz < north; gz += Step)
                {
                    // Same number of rolls whatever happens, so one change doesn't move every other tree.
                    float x = gx + R(r, 0f, Step), z = gz + R(r, 0f, Step), roll = R(r, 0f, 1f), pick = R(r, 0f, 1f), tall = R(r, 0f, 1f), yaw = R(r, 0f, 360f);
                    int variant = r.Next(6), leg = ValleyLayout.LegAt(x + SandboxLayout.Noise(x / 90f, z / 90f, 46) * 300f);
                    float clump = Clump(x, z);
                    if (roll > TreeShare[leg] * 2.2f * clump) continue;
                    float bank = FromWater(x, z);
                    if (bank < 9f || !Clear(x, z, 0.6f)) continue;
                    ValleyLayout.Sample(x, z, out float y, out var soil);
                    if (soil == S.Ice || soil == S.Pavement || soil == S.Gravel && leg < 3) continue;
                    bool wet = soil == S.Mud || soil == S.BogMud || soil == S.Clay || soil == S.BogClay;
                    if (wet && leg != 1) continue;
                    if (soil == S.Rock && pick > 0.5f || Slope(x, z, y) > 0.85f) continue;
                    Tree what = leg switch
                    {
                        0 => pick < 0.2f ? Tree.Gold : Tree.Broadleaf,
                        1 => wet || pick < 0.25f ? Tree.Dead : pick < 0.5f ? Tree.Gold : Tree.Broadleaf,
                        2 => pick < 0.12f ? Tree.Gold : pick < 0.16f ? Tree.Dead : Tree.Pine,
                        5 => Tree.Dead,
                        6 => pick < 0.1f ? Tree.Gold : Tree.Pine,
                        7 => Tree.SnowPine,
                        _ => pick < 0.08f ? Tree.Dead : Tree.Pine,
                    };
                    if (what == Tree.Pine && y > 1130f) what = Tree.SnowPine;
                    float height = what == Tree.Pine ? 9f + tall * 10f : what == Tree.SnowPine ? 6f + tall * 8f : what == Tree.Dead ? 7f + tall * 5f : 8f + tall * 6f;
                    Plant(what, new Vector3(x, y - 0.15f, z), height, yaw, variant);
                }
            }
        }

        void PlaceRocks()
        {
            var r = new System.Random(23);
            void Try(float x, float z, float size, float sink, bool solid, float steepest = 9f, bool slab = false)
            {
                if (x < 1060f && z < 1060f || !Clear(x, z, size * 0.6f)) return;
                float y = ValleyLayout.Height(x, z);
                if (steepest < 9f && Slope(x, z, y) > steepest) return;
                PutRock(new Vector3(x, y, z), size, sink, r, solid, slab);
            }

            // Crags on the walls, and broken rock piled at their foot.
            for (float x = 1060f; x < 12100f; x += 30f)
                for (int side = -1; side <= 1; side += 2)
                {
                    float edge = side < 0 ? ValleyLayout.SouthEdge(x) : ValleyLayout.NorthEdge(x);
                    for (int k = 0; k < 5; k++)
                    {
                        float q = (float)r.NextDouble(), e = R(r, 16f, 230f), at = x + R(r, -15f, 15f), size = 8f + q * q * 26f;
                        if (SandboxLayout.Noise(at / 110f, e / 60f, 231 + side) > -0.12f && NearFalls(at) > 14f + size * 0.7f) Try(at, edge + side * e, size, 0.4f, e < 45f, 9f, true);
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        float q = (float)r.NextDouble(), at = x + R(r, -15f, 15f);
                        Try(at, edge + side * R(r, -34f, 16f), 0.9f + q * q * q * 6f, 0.2f, true);
                    }
                }

            // Boulders along the banks.
            for (float x = 1500f; x < 12000f; x += 11f)
                for (int side = -1; side <= 1; side += 2)
                {
                    float at = x + R(r, -5f, 5f), q = (float)r.NextDouble(), clump = SandboxLayout.Noise(at / 60f, side * 7.3f, 211), off = R(r, -5f, 13f);
                    if (clump < -0.08f) continue;
                    ValleyLayout.RiverShape(at, out float hw, out _, out _, out _);
                    Try(at, ValleyLayout.RiverZ(at) + side * (hw + off) * ValleyLayout.RiverSkew(at), 0.6f + q * q * 2.8f, 0.22f, true);
                }

            // Outcrops: a big one with its children, where the ground is rock. And lone stones all over the upper valley.
            for (int i = 0; i < 2600; i++)
            {
                float x = R(r, 1500f, 12000f), z = Mathf.Lerp(ValleyLayout.SouthEdge(x), ValleyLayout.NorthEdge(x), (float)r.NextDouble()), q = (float)r.NextDouble();
                if (FromWater(x, z) < 12f) continue;
                ValleyLayout.Sample(x, z, out _, out var soil);
                bool wet = soil == S.Mud || soil == S.BogMud || soil == S.Clay || soil == S.BogClay || soil == S.Ice;
                if (wet) continue;
                if (soil == S.Rock && q < 0.45f)
                {
                    float size = R(r, 2.2f, 6.5f);
                    Try(x, z, size, 0.3f, true);
                    int n = r.Next(2, 6);
                    for (int k = 0; k < n; k++)
                    {
                        float a = R(r, 0f, 6.283f), d = size * R(r, 0.6f, 1.5f);
                        Try(x + Mathf.Cos(a) * d, z + Mathf.Sin(a) * d, size * R(r, 0.15f, 0.45f), 0.2f, true);
                    }
                }
                else if (x > 3000f || q < 0.25f) Try(x, z, 0.5f + q * q * 2.2f, 0.18f, true, 0.8f);
            }
            // The rock gardens get real rocks either side of the way through.
            foreach (var b in ValleyLayout.Barriers)
            {
                if (b.kind != ValleyLayout.BarrierKind.Rocks) continue;
                for (int i = 0; i < 70; i++)
                {
                    float z = Mathf.Lerp(ValleyLayout.SouthEdge(b.x), ValleyLayout.NorthEdge(b.x), (float)r.NextDouble()), x = ValleyLayout.BarrierX(b, z) + R(r, -b.size, b.size), q = (float)r.NextDouble();
                    if (FromWater(x, z) > 6f) Try(x, z, 0.8f + q * q * b.hard, 0.25f, true);
                }
            }
        }

        void PlaceLogs()
        {
            var r = new System.Random(37);
            for (int i = 0; i < 900; i++)
            {
                double w = r.NextDouble();
                float x = w < 0.6 ? R(r, 3000f, 4600f) : w < 0.85 ? R(r, 1500f, 3000f) : R(r, 9000f, 10500f);
                float z = Mathf.Lerp(ValleyLayout.SouthEdge(x), ValleyLayout.NorthEdge(x), (float)r.NextDouble()), yaw = R(r, 0f, 360f), k = R(r, 0.6f, 1.25f);
                if (SandboxLayout.Noise(x / 140f, z / 140f, 43) < 0f || !Clear(x, z, 4f) || FromWater(x, z) < 6f) continue;
                Vector3 d = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (2.4f * k);
                Vector3 a = new Vector3(x - d.x, ValleyLayout.Height(x - d.x, z - d.z), z - d.z), b = new Vector3(x + d.x, ValleyLayout.Height(x + d.x, z + d.z), z + d.z);
                if (Mathf.Abs(a.y - b.y) > 2.2f) continue;
                Vector3 mid = (a + b) * 0.5f;
                mid.y = Mathf.Max(mid.y, ValleyLayout.Height(x, z)) + 0.14f * k;
                var rot = Quaternion.LookRotation((b - a).normalized, Vector3.up);
                logs[i % logs.Length].Add(mid, rot, Vector3.one * k, 6f * k);
                var go = new GameObject("Log");
                go.transform.SetParent(natureRoot, false);
                go.transform.SetPositionAndRotation(mid, rot);
                var c = go.AddComponent<CapsuleCollider>();
                c.direction = 2; c.radius = 0.24f * k; c.height = 6f * k;
                bool rotten = r.NextDouble() < 0.4;
                wild.Add(Offroad.Wilderness.WildKind.Log, logs[i % logs.Length], mid, rot, Vector3.one * k, 6f * k, mid.y - 0.14f * k, rotten, c);
            }
        }

        // ------------------------------------------------------------ waterfalls

        static float NearFalls(float x)
        {
            float d = float.MaxValue;
            for (int i = ValleyLayout.FirstPool; i < ValleyLayout.Ponds.Length; i++) d = Mathf.Min(d, Mathf.Abs(x - ValleyLayout.Ponds[i].x));
            return d;
        }

        /// <summary>A stream down the wall into each plunge pool, drawn just over the ground.</summary>
        void AddFalls(Transform root)
        {
            var mat = NatureView.Mat("Falls");
            if (mat == null) return;
            var flow = new Material(mat) { name = "Falls (flowing)" };
            for (int i = ValleyLayout.FirstPool; i < ValleyLayout.Ponds.Length; i++)
            {
                Vector3 pool = ValleyLayout.Ponds[i];
                bool north = pool.y > ValleyLayout.RiverZ(pool.x);
                float side = north ? 1f : -1f, level = ValleyLayout.PondSurface(i), run = 0f;
                var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                Vector3 last = Vector3.zero;
                for (float d = pool.z * 0.55f; d < 240f; d += 3f)
                {
                    float z = pool.y + side * d, half = Mathf.Lerp(4.2f, 2.4f, d / 240f);
                    float y = float.NaN;
                    for (int s = -1; s <= 1; s++) { float at = DeformableTerrain.HeightAt(new Vector3(pool.x + s * half, 0f, z), float.NaN); y = float.IsNaN(y) ? at : Mathf.Max(y, at); }
                    if (float.IsNaN(y)) break;
                    var p = new Vector3(pool.x, Mathf.Max(y, level) + 0.4f, z);
                    if (v.Count > 0) run += (p - last).magnitude;
                    last = p;
                    int n = v.Count;
                    v.Add(p - Vector3.right * half); v.Add(p + Vector3.right * half);
                    uv.Add(new Vector2(0f, run / 22f)); uv.Add(new Vector2(1f, run / 22f));
                    if (n > 0)
                    {
                        if (north) t.AddRange(new[] { n - 2, n, n - 1, n - 1, n, n + 1 });
                        else t.AddRange(new[] { n - 2, n - 1, n, n - 1, n + 1, n });
                    }
                }
                WaterMesh(root, "Waterfall", v, uv, t, flow);
            }
            root.gameObject.AddComponent<Flow>().Set(flow, new Vector2(0f, 0.32f));
        }

        /// <summary>Slides a material's picture along, so water looks like it moves.</summary>
        class Flow : MonoBehaviour
        {
            Material mat;
            Vector2 speed, at;
            public void Set(Material m, Vector2 perSecond) { mat = m; speed = perSecond; }
            void Update()
            {
                at += speed * Time.deltaTime;
                at.x = Mathf.Repeat(at.x, 1f); at.y = Mathf.Repeat(at.y, 1f);
                mat.SetTextureOffset("_BaseColorMap", at);
            }
        }
    }
}
