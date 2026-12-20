using System;
using System.Collections.Generic;
using UnityEngine;
using S = Offroad.World.SandboxLayout.S;

namespace Offroad.World
{
    /// <summary>
    /// The roads and trails near town: the hand-placed bones the wild grows round. Three old main roads (rough, but
    /// you can drive them), overgrown side trails off them, empty lots kept clear for later shops and camps, and one
    /// broken spot on each main road. More are added further out as the game grows: add a line to Trails.
    /// A road is cut into the land along its own smoothed height, so it has banks and dips instead of lying on top.
    /// Pure functions, like the rest of the layout.
    /// </summary>
    public static partial class ValleyLayout
    {
        public class Trail
        {
            public string name;
            public bool main;
            public Vector2[] through;
            public float Half => main ? 3.2f : 1.7f;
            // Worked out from `through`: points every few metres, each with the road's height there.
            internal Vector2[] at;
            internal float[] height;
            public IReadOnlyList<Vector2> Points { get { TrailMap.Ready(); return at; } }
        }

        public struct Lot
        {
            public string name;
            public Vector2 at;
            public float half;
        }

        public enum BrokenKind { Washout, Slide, Deadfall }

        /// <summary>Where a main road is cut: `along` is the way the road runs there.</summary>
        public struct Broken
        {
            public BrokenKind kind;
            public string road, what, fix;
            public Vector2 at, along;
        }

        /// <summary>The part of the valley the trails and the thick clutter cover so far.</summary>
        public const float WildX0 = 1000f, WildX1 = 1800f;

        static Vector2 P(float x, float z) => new Vector2(x, z);

        public static readonly Trail[] Trails =
        {
            new Trail { name = "Swamp Road", main = true, through = new[] { P(1000, 520), P(1180, 587), P(1340, 640), P(1460, 692), P(1545, 702), P(1680, 745), P(1765, 772) } },
            new Trail { name = "Bridge Road", main = true, through = new[] { P(1000, 760), P(1090, 850), P(1190, 964), P(1296, 1072), P(1300, 1130), P(1300, 1330), P(1303, 1395), P(1440, 1452), P(1600, 1510), P(1765, 1566) } },
            new Trail { name = "Timber Road", main = true, through = new[] { P(1062, 543), P(1120, 445), P(1220, 345), P(1340, 292), P(1480, 270), P(1620, 288), P(1765, 330) } },
            new Trail { name = "Old fence trail", through = new[] { P(1340, 640), P(1372, 520), P(1345, 400), P(1340, 292) } },
            new Trail { name = "Creek trail", through = new[] { P(1090, 850), P(1200, 785), P(1330, 832), P(1430, 788), P(1500, 735) } },
            new Trail { name = "Ridge trail", through = new[] { P(1480, 270), P(1592, 400), P(1566, 540), P(1545, 702) } },
            new Trail { name = "Far bank trail", through = new[] { P(1303, 1395), P(1190, 1470), P(1112, 1560), P(1070, 1670) } },
            new Trail { name = "Hollow trail", through = new[] { P(1440, 1452), P(1482, 1590), P(1600, 1672), P(1712, 1655) } },
        };

        /// <summary>Flat, cleared ground beside a road, with nothing on it yet. The crossroads camp pad is the fifth.</summary>
        public static readonly Lot[] Lots =
        {
            new Lot { name = "Creekside lot", at = P(1122, 936), half = 22f },
            new Lot { name = "Timber lot", at = P(1262, 284), half = 24f },
            new Lot { name = "Far landing lot", at = P(1338, 1447), half = 22f },
            new Lot { name = "Swamp edge lot", at = P(1628, 688), half = 24f },
        };

        public static readonly Broken[] BrokenSpots =
        {
            new Broken { kind = BrokenKind.Washout, road = "Bridge Road", what = "Washed out", fix = "Fill the gully with dirt, or lay timbers over it.", at = P(1243, 1018), along = P(0.7f, 0.714f) },
            new Broken { kind = BrokenKind.Slide, road = "Swamp Road", what = "Rock slide", fix = "Winch the boulders out, or split them.", at = P(1690, 748), along = P(0.953f, 0.303f) },
            new Broken { kind = BrokenKind.Deadfall, road = "Timber Road", what = "Trees down", fix = "Cut them up, or drag them off.", at = P(1172, 393), along = P(0.707f, -0.707f) },
        };

        /// <summary>Metres from the edge of the nearest road or trail (negative on it), 40 or more if none is close.</summary>
        public static float TrailDistance(float x, float z)
        {
            float best = 40f;
            var list = TrailMap.Around(x, z);
            if (list != null)
                foreach (var s in list) best = Mathf.Min(best, TrailMap.Distance(s, x, z, out _) - Trails[s.trail].Half);
            return best;
        }

        /// <summary>Metres from the nearest empty lot's edge (negative on it).</summary>
        public static float LotDistance(float x, float z)
        {
            float best = 100f;
            foreach (var l in Lots) best = Mathf.Min(best, Mathf.Max(Mathf.Abs(x - l.at.x), Mathf.Abs(z - l.at.y)) - l.half);
            foreach (var c in Camps) best = Mathf.Min(best, Mathf.Max(Mathf.Abs(x - c.x), Mathf.Abs(z - c.y)) - CampHalf);
            return best;
        }

        /// <summary>Cuts the roads and lots into the plain land.</summary>
        static void Roads(float x, float z, ref float h, ref S soil)
        {
            if (x < WildX0 || x > WildX1 || z < 0f || z > 2000f) return;
            // Nothing is built in the river or on its banks: the bridge does that part.
            RiverShape(x, out float rw, out _, out _, out float run);
            float bank = Mathf.Abs(z - RiverZ(x)) / RiverSkew(x) - rw - run;
            if (bank <= 0f) return;
            float dry = SandboxLayout.Smooth(0f, 8f, bank);

            for (int i = 0; i < Lots.Length; i++)
            {
                float d = Mathf.Max(Mathf.Abs(x - Lots[i].at.x), Mathf.Abs(z - Lots[i].at.y)) - Lots[i].half;
                if (d > 16f) continue;
                h = Mathf.Lerp(TrailMap.LotHeights[i], h, SandboxLayout.Smooth(0f, 16f, d));
                if (d < 0f) soil = SandboxLayout.Noise(x / 13f, z / 13f, 162) > 0.12f ? S.Gravel : S.Hardpack;
                else if (d < 2f) soil = S.FirmDirt;
            }

            var list = TrailMap.Around(x, z);
            if (list != null)
            {
                // Where roads meet, their heights are shared out by how near each is.
                float sum = 0f, total = 0f, most = 0f, near = 99f, nearRun = 0f;
                int on = -1;
                Span<float> best = stackalloc float[Trails.Length], high = stackalloc float[Trails.Length], s = stackalloc float[Trails.Length];
                for (int i = 0; i < best.Length; i++) best[i] = 99f;
                foreach (var g in list)
                {
                    float d = TrailMap.Distance(g, x, z, out float t);
                    if (d >= best[g.trail]) continue;
                    best[g.trail] = d; s[g.trail] = (g.i + t) * TrailMap.Step;
                    high[g.trail] = Mathf.Lerp(Trails[g.trail].height[g.i], Trails[g.trail].height[g.i + 1], t);
                }
                for (int i = 0; i < best.Length; i++)
                {
                    if (best[i] > 90f) continue;
                    float half = Trails[i].Half, w = 1f - SandboxLayout.Smooth(half, half + (Trails[i].main ? 9f : 5f), best[i]);
                    if (w <= 0f) continue;
                    sum += high[i] * w; total += w; most = Mathf.Max(most, w);
                    if (best[i] - half < near) { near = best[i] - half; on = i; nearRun = s[i]; }
                }
                if (on >= 0)
                {
                    float bed = sum / total + SandboxLayout.Noise(x / 3.1f, z / 3.1f, 163) * (Trails[on].main ? 0.05f : 0.11f);
                    h = Mathf.Lerp(h, bed, most * dry);
                    if (near < 0.8f && dry > 0.5f)
                    {
                        float n = SandboxLayout.Noise(x / 16f, z / 16f, 164);
                        if (Trails[on].main) soil = near > 0f ? S.FirmDirt : n > 0.26f ? S.Gravel : n < -0.34f ? S.LooseDirt : S.Hardpack;
                        else if (near <= 0.3f) soil = TrailMap.Dip(nearRun, on) > 0.5f ? S.Mud : n > 0.3f ? soil : n < -0.2f ? S.LooseDirt : S.FirmDirt;   // in places the grass has it back
                    }
                }
            }

            foreach (var b in BrokenSpots)
            {
                float dx = x - b.at.x, dz = z - b.at.y;
                if (dx * dx + dz * dz > 900f) continue;
                float along = dx * b.along.x + dz * b.along.y, across = dx * b.along.y - dz * b.along.x;
                if (b.kind == BrokenKind.Washout)
                {
                    // A gully straight through the road. It runs out either side: the way round is through the brush.
                    float a = Mathf.Abs(along + SandboxLayout.Noise(across / 7f, 3.3f, 165) * 2f);
                    float cut = (1f - SandboxLayout.Smooth(1.1f, 3.3f, a)) * (1f - SandboxLayout.Smooth(13f, 24f, Mathf.Abs(across)));
                    h -= 1.9f * cut;
                    if (cut > 0.15f) soil = cut > 0.8f ? S.Gravel : S.LooseDirt;
                }
                else if (b.kind == BrokenKind.Slide)
                {
                    float m = (1f - SandboxLayout.Smooth(2f, 8f, Mathf.Abs(along))) * (1f - SandboxLayout.Smooth(5f, 13f, Mathf.Abs(across)));
                    h += m * (0.8f + SandboxLayout.Noise(x / 4f, z / 4f, 166) * 0.7f);
                    if (m > 0.3f) soil = S.Gravel;
                }
            }
        }

        /// <summary>The roads as short pieces in a grid, so finding the near ones is quick. In its own class so it is worked out after the land it lies on.</summary>
        static class TrailMap
        {
            public struct Piece { public int trail, i; public float ax, az, dx, dz, inv; }
            public const float Step = 6f;
            const float Cell = 16f, Reach = 44f;
            const int NX = (int)((WildX1 - WildX0) / Cell) + 1, NZ = (int)(2000f / Cell) + 1;

            static readonly Piece[][] grid = Make();
            public static readonly float[] LotHeights = Array.ConvertAll(Lots, l =>
            {
                float sum = 0f;
                for (int i = -2; i <= 2; i++) for (int k = -2; k <= 2; k++) { Plain(l.at.x + i * l.half * 0.45f, l.at.y + k * l.half * 0.45f, out float h, out _); sum += h; }
                return sum / 25f;
            });

            public static void Ready() { if (grid == null) throw new InvalidOperationException(); }

            public static Piece[] Around(float x, float z)
            {
                if (x < WildX0 || x >= WildX1 || z < 0f || z >= 2000f) return null;
                return grid[(int)(z / Cell) * NX + (int)((x - WildX0) / Cell)];
            }

            public static float Distance(in Piece s, float x, float z, out float t)
            {
                t = Mathf.Clamp01(((x - s.ax) * s.dx + (z - s.az) * s.dz) * s.inv);
                float cx = s.ax + s.dx * t - x, cz = s.az + s.dz * t - z;
                return Mathf.Sqrt(cx * cx + cz * cz);
            }

            /// <summary>0..1: how far down in a wet dip a side trail is, `s` metres along it.</summary>
            public static float Dip(float s, int trail) => SandboxLayout.Smooth(0.16f, 0.36f, SandboxLayout.Noise(s / 21f, trail * 7.7f, 167));

            static Piece[][] Make()
            {
                var cells = new List<Piece>[NX * NZ];
                for (int n = 0; n < Trails.Length; n++)
                {
                    var t = Trails[n];
                    t.at = Line(t, n);
                    var raw = new float[t.at.Length];
                    for (int i = 0; i < raw.Length; i++) Plain(t.at[i].x, t.at[i].y, out raw[i], out _);
                    t.height = new float[raw.Length];
                    int w = t.main ? 6 : 2;
                    for (int i = 0; i < raw.Length; i++)
                    {
                        float sum = 0f;
                        for (int k = -w; k <= w; k++) sum += raw[Mathf.Clamp(i + k, 0, raw.Length - 1)];
                        t.height[i] = sum / (2 * w + 1) - (t.main ? 0.25f : 0.1f + 0.65f * Dip(i * Step, n));
                    }
                    for (int i = 0; i < raw.Length - 1; i++)
                    {
                        Vector2 a = t.at[i], b = t.at[i + 1];
                        var s = new Piece { trail = n, i = i, ax = a.x, az = a.y, dx = b.x - a.x, dz = b.y - a.y };
                        s.inv = 1f / Mathf.Max(1e-4f, s.dx * s.dx + s.dz * s.dz);
                        int x0 = Mathf.Max(0, (int)((Mathf.Min(a.x, b.x) - Reach - WildX0) / Cell)), x1 = Mathf.Min(NX - 1, (int)((Mathf.Max(a.x, b.x) + Reach - WildX0) / Cell));
                        int z0 = Mathf.Max(0, (int)((Mathf.Min(a.y, b.y) - Reach) / Cell)), z1 = Mathf.Min(NZ - 1, (int)((Mathf.Max(a.y, b.y) + Reach) / Cell));
                        for (int z = z0; z <= z1; z++)
                            for (int x = x0; x <= x1; x++)
                                (cells[z * NX + x] ??= new List<Piece>()).Add(s);
                    }
                }
                return Array.ConvertAll(cells, c => c?.ToArray());
            }

            /// <summary>A smooth line through the trail's points, wandering a little like old roads do (side trails more), evenly spaced.</summary>
            static Vector2[] Line(Trail t, int n)
            {
                var p = t.through;
                var fine = new List<Vector2>();
                for (int i = 0; i < p.Length - 1; i++)
                {
                    Vector2 a = p[Mathf.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Mathf.Min(p.Length - 1, i + 2)];
                    for (int k = 0; k < 40; k++)
                    {
                        float u = k / 40f;
                        fine.Add(0.5f * (2f * b + (c - a) * u + (2f * a - 5f * b + 4f * c - d) * (u * u) + (3f * b - a - 3f * c + d) * (u * u * u)));
                    }
                }
                fine.Add(p[p.Length - 1]);
                float length = 0f;
                for (int i = 1; i < fine.Count; i++) length += (fine[i] - fine[i - 1]).magnitude;
                int count = Mathf.Max(2, Mathf.RoundToInt(length / Step));
                var at = new Vector2[count + 1];
                float run = 0f; int j = 1;
                for (int i = 0; i <= count; i++)
                {
                    float want = length * i / count;
                    while (j < fine.Count - 1 && run + (fine[j] - fine[j - 1]).magnitude < want) { run += (fine[j] - fine[j - 1]).magnitude; j++; }
                    Vector2 d = fine[j] - fine[j - 1];
                    float m = Mathf.Max(1e-4f, d.magnitude);
                    Vector2 q = fine[j - 1] + d * Mathf.Clamp01((want - run) / m), side = new Vector2(-d.y, d.x) / m;
                    float ends = SandboxLayout.Smooth(0f, 45f, want) * SandboxLayout.Smooth(0f, 45f, length - want);
                    // Straight at the bridge.
                    if (Mathf.Abs(q.x - BridgeX) < 40f) ends *= SandboxLayout.Smooth(150f, 230f, Mathf.Abs(q.y - RiverZ(q.x)));
                    at[i] = q + side * (SandboxLayout.Noise(want / 60f, n * 5.3f, 168) * (t.main ? 9f : 18f) * ends);
                }
                return at;
            }
        }
    }
}
