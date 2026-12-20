using System.Collections.Generic;
using Offroad.Terrain;
using Offroad.Vehicle.Parts;
using UnityEngine;
using S = Offroad.World.SandboxLayout.S;

namespace Offroad.World
{
    /// <summary>
    /// What has grown over the land near town, and what stands along its roads. The roads, lots and broken spots are
    /// placed by hand (ValleyLayout.Trails); everything here is scattered round them by a table of rules from fixed
    /// seeds. Three sizes: grass and sticks you flatten (GroundCover), brush and saplings you push through at a cost
    /// (Wild.Brush), and trees, logs and boulders that stop you till you deal with them. It is thin by town and by the
    /// roads, thick away from them, with open meadows between.
    /// </summary>
    public partial class SandboxWorld
    {
        enum Grows { Bush, Broad, Gold, Pine, Dead, Tree, GoldTree, PineTree, DeadTree, Log, Rock }

        /// <summary>One line of the scatter table.</summary>
        struct Rule
        {
            public Grows what;
            /// <summary>How much of it there is next to the others.</summary>
            public float share;
            /// <summary>Only where it is at least this thick (0 thin .. 1 thicket).</summary>
            public float from;
            /// <summary>Size from and to: metres tall (trees, bushes), metres wide (rocks), times 6 m (logs).</summary>
            public float min, max;
            /// <summary>0 dry ground only, 1 wet ground only, 2 both.</summary>
            public int ground;
            public float steepest;
        }

        static readonly Rule[] ClutterRules =
        {
            new Rule { what = Grows.Bush,     share = 34f, from = 0f,    min = 1.3f, max = 2.3f, ground = 2, steepest = 0.9f },
            new Rule { what = Grows.Broad,    share = 15f, from = 0.1f,  min = 2.2f, max = 4f,   ground = 0, steepest = 0.8f },
            new Rule { what = Grows.Gold,     share = 5f,  from = 0.1f,  min = 2.2f, max = 3.8f, ground = 0, steepest = 0.8f },
            new Rule { what = Grows.Pine,     share = 11f, from = 0.1f,  min = 1.8f, max = 4f,   ground = 0, steepest = 0.9f },
            new Rule { what = Grows.Dead,     share = 14f, from = 0f,    min = 1.8f, max = 3.2f, ground = 1, steepest = 0.8f },
            new Rule { what = Grows.Tree,     share = 9f,  from = 0.22f, min = 7f,   max = 13f,  ground = 0, steepest = 0.8f },
            new Rule { what = Grows.GoldTree, share = 3f,  from = 0.22f, min = 7f,   max = 12f,  ground = 0, steepest = 0.8f },
            new Rule { what = Grows.PineTree, share = 6f,  from = 0.25f, min = 8f,   max = 16f,  ground = 0, steepest = 0.85f },
            new Rule { what = Grows.DeadTree, share = 6f,  from = 0.15f, min = 6f,   max = 11f,  ground = 1, steepest = 0.8f },
            new Rule { what = Grows.Log,      share = 5f,  from = 0.35f, min = 0.7f, max = 1.35f, ground = 2, steepest = 0.5f },
            new Rule { what = Grows.Rock,     share = 5f,  from = 0.2f,  min = 0.5f, max = 1.7f, ground = 0, steepest = 0.9f },
        };

        NatureView.Kind[] bushes;

        /// <summary>Brush and saplings on the map (for the log and tests).</summary>
        public static int BrushCount { get; private set; }

        /// <summary>
        /// How overgrown it is here: 0 open, 1 thicket. Nothing on the roads and lots; thicker the further you go from
        /// them and from town; meadows and the river's edge stay open.
        /// </summary>
        public static float Overgrown(float x, float z)
        {
            if (x <= ValleyLayout.WildX0 || x >= ValleyLayout.WildX1) return 0f;
            float road = ValleyLayout.TrailDistance(x, z), lot = ValleyLayout.LotDistance(x, z);
            if (road < 1f || lot < 2f) return 0f;
            float meadow = SandboxLayout.Smooth(-0.3f, 0.22f, SandboxLayout.Noise(x / 95f, z / 95f, 171) + 0.4f * SandboxLayout.Noise(x / 34f, z / 34f, 172));
            float t = Mathf.Lerp(0.45f, 1f, SandboxLayout.Smooth(1000f, 1350f, x)) * (1f - SandboxLayout.Smooth(1620f, 1795f, x));
            t *= Mathf.Lerp(0.3f, 1f, SandboxLayout.Smooth(1f, 14f, road)) * SandboxLayout.Smooth(2f, 16f, lot) * meadow;
            // Round a broken spot it is always thick: the way round costs you something.
            foreach (var b in ValleyLayout.BrokenSpots)
            {
                float d = Vector2.Distance(b.at, new Vector2(x, z));
                if (d < 45f) t = Mathf.Max(t, 0.75f * (1f - SandboxLayout.Smooth(20f, 45f, d)));
            }
            return t * SandboxLayout.Smooth(6f, 26f, FromWater(x, z));
        }

        void PlaceClutter()
        {
            BrushCount = 0;
            bushes = new NatureView.Kind[3];
            for (int i = 0; i < bushes.Length; i++)
            {
                var leaf = new[] { new NatureView.Part(NatureMeshes.Bush(i + 2), NatureView.Mat(i == 2 ? "LeavesGold" : "Leaves")) };
                bushes[i] = nature.AddKind("Brush", 45f, 45f, leaf, null);
            }
            var r = new System.Random(83);
            var count = new int[ClutterRules.Length];
            const float Step = 4f;
            for (float gx = ValleyLayout.WildX0; gx < ValleyLayout.WildX1; gx += Step)
            {
                float south = ValleyLayout.SouthEdge(gx) + 6f, north = ValleyLayout.NorthEdge(gx) - 6f;
                for (float gz = south; gz < north; gz += Step)
                {
                    // Same number of rolls whatever happens, so one change doesn't move everything else.
                    float x = gx + R(r, 0f, Step), z = gz + R(r, 0f, Step), roll = R(r, 0f, 1f), pick = R(r, 0f, 1f), k = R(r, 0f, 1f), yaw = R(r, 0f, 360f), tone = R(r, 0f, 1f);
                    int variant = r.Next(6), seed = r.Next();
                    float thick = Overgrown(x, z);
                    if (thick <= 0.02f || roll > thick * 0.95f) continue;
                    ValleyLayout.Sample(x, z, out float y, out var soil);
                    if (soil == S.Ice || soil == S.Pavement || soil == S.Gravel || soil == S.Rock) continue;
                    bool wet = soil == S.Mud || soil == S.BogMud || soil == S.Clay || soil == S.BogClay;
                    float slope = Slope(x, z, y), total = 0f;
                    bool Fits(in Rule q) => thick >= q.from && slope <= q.steepest && (q.ground == 2 || q.ground == 1 == wet);
                    foreach (var q in ClutterRules) if (Fits(q)) total += q.share;
                    if (total <= 0f) continue;
                    pick *= total;
                    for (int i = 0; i < ClutterRules.Length; i++)
                    {
                        var q = ClutterRules[i];
                        if (!Fits(q)) continue;
                        pick -= q.share;
                        if (pick > 0f) continue;
                        if (Grow(q.what, x, y, z, Mathf.Lerp(q.min, q.max, q.what == Grows.Rock ? k * k : k), yaw, variant, tone, seed)) count[i]++;
                        break;
                    }
                }
            }
            GrowOverTrails();
            var text = new System.Text.StringBuilder("[Nature] clutter near town:");
            for (int i = 0; i < count.Length; i++) text.Append($" {count[i]} {ClutterRules[i].what},");
            Debug.Log(text.Append($" {BrushCount} of them brush you can push through").ToString());
        }

        bool Grow(Grows what, float x, float y, float z, float size, float yaw, int variant, float tone, int seed)
        {
            var p = new Vector3(x, y, z);
            switch (what)
            {
                case Grows.Bush: return Brush(bushes[tone < 0.12f ? 2 : variant % 2], p, yaw, size, size, false, false);
                case Grows.Broad: return Brush(broadleaf[variant % broadleaf.Length], p, yaw, size, size / 10f, true, false);
                case Grows.Gold: return Brush(goldLeaf[variant % goldLeaf.Length], p, yaw, size, size / 10f, true, false);
                case Grows.Pine: return Brush(pines[variant % pines.Length], p, yaw, size, size / 10f, true, false);
                case Grows.Dead: return Brush(deadTrees[variant % deadTrees.Length], p, yaw, size, size / 10f, true, true);
                case Grows.Log: return PutLog(x, z, yaw, size, variant, tone < 0.45f, 0f);
                case Grows.Rock:
                    if (!Clear(x, z, size * 0.6f)) return false;
                    PutRock(p, size, 0.2f, new System.Random(seed), true);
                    return true;
                default:
                    if (!Clear(x, z, 0.8f)) return false;
                    Plant(what == Grows.Tree ? Tree.Broadleaf : what == Grows.GoldTree ? Tree.Gold : what == Grows.PineTree ? Tree.Pine : Tree.Dead, p - Vector3.up * 0.15f, size, yaw, variant);
                    return true;
            }
        }

        bool Brush(NatureView.Kind kind, Vector3 p, float yaw, float size, float scale, bool sapling, bool dead)
        {
            if (Offroad.Salvage.ScrapSites.Near(p.x, p.z, 0f) || x1640(p)) return false;
            p.y -= 0.05f;
            var rot = Quaternion.Euler(0f, yaw, 0f);
            // Young trees are bushier for their height than old ones.
            Vector3 s = sapling && !dead ? new Vector3(scale * 1.25f, scale, scale * 1.25f) : Vector3.one * scale;
            kind.Add(p, rot, s, size);
            wild.AddBrush(kind, p, rot, s, size, sapling, dead);
            BrushCount++;
            return true;

            // The last stretch before the first mud belt keeps its old line open.
            static bool x1640(Vector3 at) => at.x > 1640f && ValleyLayout.TrackDistance(at.x, at.z, 8f) < 5f;
        }

        /// <summary>The side trails have been let go: brush growing in them, and here and there a log across.</summary>
        void GrowOverTrails()
        {
            var r = new System.Random(89);
            foreach (var t in ValleyLayout.Trails)
            {
                if (t.main) continue;
                float nextLog = R(r, 60f, 130f);
                for (int i = 3; i < t.Points.Count - 3; i++)
                {
                    Vector2 a = t.Points[i], d = (t.Points[i + 1] - a).normalized;
                    float off = R(r, -1.6f, 1.6f), roll = R(r, 0f, 1f), size = R(r, 0f, 1f), yaw = R(r, 0f, 360f), turn = R(r, -20f, 20f), k = R(r, 0.65f, 0.95f), old = R(r, 0f, 1f);
                    Vector2 p = a + new Vector2(-d.y, d.x) * off;
                    if (FromWater(p.x, p.y) < 10f || ValleyLayout.LotDistance(p.x, p.y) < 8f || MainRoad(p) < 5f) continue;
                    float y = ValleyLayout.Height(p.x, p.y);
                    if (roll < 0.17f) Grow(size < 0.5f ? Grows.Broad : Grows.Pine, p.x, y, p.y, 1.6f + size * 1.1f, yaw, i, 0.5f, i);
                    else if (roll < 0.42f) Grow(Grows.Bush, p.x, y, p.y, 1.2f + size * 0.6f, yaw, i, 0.5f, i);
                    if (i * 6f < nextLog) continue;
                    nextLog = i * 6f + R(r, 110f, 220f);
                    PutLog(a.x, a.y, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg + 90f + turn, k, i, old < 0.5f, 0f, true);
                }
            }
        }

        static float MainRoad(Vector2 p)
        {
            float best = 99f;
            foreach (var t in ValleyLayout.Trails)
                if (t.main)
                    foreach (var q in t.Points) best = Mathf.Min(best, (q - p).magnitude - t.Half);
            return best;
        }

        // ------------------------------------------------------------ roads: signs, lots, broken spots

        void PlaceRoadThings(Transform root)
        {
            var parent = new GameObject("Roads near town").transform;
            parent.SetParent(root, false);
            Color ink = new Color(0.95f, 0.93f, 0.85f), green = new Color(0.12f, 0.3f, 0.2f), amber = new Color(0.8f, 0.5f, 0.08f), black = new Color(0.08f, 0.08f, 0.08f);

            // A board at the start of each road, read as you leave town.
            foreach (var t in ValleyLayout.Trails)
            {
                if (!t.main) continue;
                Vector2 a = t.Points[4], d = (t.Points[5] - t.Points[3]).normalized;
                SignPost(parent, t.name.ToUpperInvariant(), a + new Vector2(d.y, -d.x) * 5.2f, d, 2.8f, green, ink);
            }
            foreach (var b in ValleyLayout.BrokenSpots)
            {
                var line = System.Array.Find(ValleyLayout.Trails, t => t.name == b.road).Points;
                int near = 0;
                for (int i = 1; i < line.Count; i++) if ((line[i] - b.at).sqrMagnitude < (line[near] - b.at).sqrMagnitude) near = i;
                for (int side = -1; side <= 1; side += 2)
                {
                    // Beside the road about 35 m short of it, on your right as you come.
                    int i = Mathf.Clamp(near + side * 6, 1, line.Count - 2);
                    Vector2 d = (line[i + 1] - line[i - 1]).normalized * -side;
                    SignPost(parent, "ROAD OUT", line[i] + new Vector2(d.y, -d.x) * 5f, d, 1.7f, black, amber);
                }
            }
            foreach (var l in ValleyLayout.Lots)
            {
                for (int k = 0; k < 4; k++)
                {
                    float x = l.at.x + ((k & 1) == 0 ? -l.half : l.half), z = l.at.y + ((k & 2) == 0 ? -l.half : l.half);
                    Block(parent, "Lot post", new Vector3(x, ValleyLayout.Height(x, z) - 0.4f, z), new Vector3(0.16f, 1.5f, 0.16f), new Vector3(0f, k * 23f, k * 2f - 3f), LmWood);
                }
                // Towards the road it belongs to.
                Vector2 road = l.at; float best = 99f;
                foreach (var t in ValleyLayout.Trails) foreach (var q in t.Points) if ((q - l.at).magnitude < best) { best = (q - l.at).magnitude; road = q; }
                Vector2 to = (road - l.at).normalized;
                SignPost(parent, "EMPTY LOT", l.at + to * Mathf.Min(l.half - 2f, best - 6f), -to, 2f, black, ink);
            }

            var r = new System.Random(97);
            foreach (var b in ValleyLayout.BrokenSpots)
            {
                Vector2 across = new Vector2(b.along.y, -b.along.x);
                float yaw = Mathf.Atan2(across.x, across.y) * Mathf.Rad2Deg;
                if (b.kind == ValleyLayout.BrokenKind.Slide)
                    for (int i = 0; i < 11; i++)
                    {
                        Vector2 p = b.at + across * ((i - 5) * 1.35f) + b.along * R(r, -2.2f, 2.2f);
                        PutRock(new Vector3(p.x, Top(p.x, p.y), p.y), R(r, 0.75f, 1.2f), 0.16f, r, true);
                    }
                else if (b.kind == ValleyLayout.BrokenKind.Deadfall)
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 p = b.at + b.along * ((i - 1.5f) * 2.4f) + across * R(r, -1.5f, 1.5f);
                        PutLog(p.x, p.y, yaw + R(r, -14f, 14f), R(r, 1.35f, 1.7f), i, false, 0f, true);
                    }
            }
            parent.gameObject.AddComponent<RoadWatch>();
        }

        static void SignPost(Transform parent, string text, Vector2 at, Vector2 heading, float width, Color ink, Color board)
        {
            float y = ValleyLayout.Height(at.x, at.y);
            float yaw = Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg;
            var rot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 p = new Vector3(at.x, y, at.y);
            for (int s = -1; s <= 1; s += 2)
                Block(parent, "Sign post", p + rot * new Vector3(s * width * 0.38f, -0.4f, 0.06f), new Vector3(0.1f, 2.5f, 0.1f), new Vector3(0f, yaw, 0f), LmWood);
            var sign = SandboxTown.Sign(parent, text, p + Vector3.up * 1.8f, width, false, ink, board);
            sign.transform.rotation = rot;
            float tall = sign.transform.localScale.y;
            Block(parent, "Sign board", p + rot * new Vector3(0f, 1.8f - tall * 0.5f, 0.025f), new Vector3(width, tall, 0.03f), new Vector3(0f, yaw, 0f), LmWood);
        }

        static void RegisterTrailPlaces()
        {
            float Yaw(Vector2 d) => Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
            foreach (var t in ValleyLayout.Trails)
            {
                int i = t.main ? 2 : 1;
                MapPoints.AddTeleport(t.main ? "Near town: main roads" : "Near town: side trails", t.name, t.Points[i].x, t.Points[i].y, Yaw(t.Points[i + 1] - t.Points[i]));
            }
            foreach (var b in ValleyLayout.BrokenSpots)
            {
                Vector2 p = b.at - b.along * 26f;
                MapPoints.AddTeleport("Near town: broken roads", $"{b.road}: {b.what.ToLowerInvariant()}", p.x, p.y, Yaw(b.along));
                MapPoints.AddArea($"{b.road}: {b.what.ToLowerInvariant()}", b.fix, b.at.x - 28f, b.at.y - 28f, b.at.x + 28f, b.at.y + 28f, 3);
            }
            foreach (var l in ValleyLayout.Lots)
            {
                MapPoints.AddTeleport("Near town: empty lots", l.name, l.at.x, l.at.y, 90f);
                MapPoints.AddArea(l.name, "Flat, cleared ground. Nothing here yet.", l.at.x - l.half, l.at.y - l.half, l.at.x + l.half, l.at.y + l.half, 2);
            }
        }
    }
}
