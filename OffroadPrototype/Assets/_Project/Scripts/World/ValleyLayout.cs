using UnityEngine;
using S = Offroad.World.SandboxLayout.S;

namespace Offroad.World
{
    /// <summary>
    /// The valley: a rough first version of the whole game map, as maths (see the "Valley blockout spec" in the
    /// project files). 12 km long and about 3 km wide, climbing from the river flats at the west end to a snowy
    /// pass in the east, in eight 1.5 km legs. Pure functions with no Unity objects, safe on many threads,
    /// the same answer every time, so every player in co-op builds the same ground.
    ///
    /// Coordinates are the game's own: metres, x runs east up the valley, z runs north, y is height. The old
    /// 1 km sandbox sits unchanged at x 0..1000, z 0..1000 as the proving ground, with the town on its east side,
    /// so everything placed in the sandbox (and every test) keeps its position. Its flat ground is 10 m up.
    ///
    /// The spec measures across the valley from the other wall (its Z runs south); here z = 2700 - Z.
    /// </summary>
    public static partial class ValleyLayout
    {
        public const float Length = 12000f;
        public const float WestEnd = 0f, EastEnd = 12150f;
        /// <summary>Tiles cover x -1000..13000, z -1000..3000 in 1 km squares (the walls run past the floor).</summary>
        public const float TileSize = 1000f, TilesX0 = -1000f, TilesZ0 = -1000f;
        public const int TilesX = 14, TilesZ = 4;
        /// <summary>The first region (legs 1 to 3 and the start of 4) gets 1 m ground; the valley floor past it 2 m; the walls 4 m.</summary>
        public const float DetailEndX = 5000f;
        public const int DetailHeightRes = 1025, DetailAlphaRes = 512, MidHeightRes = 513, MidAlphaRes = 256, RoughHeightRes = 257, RoughAlphaRes = 128;
        public const float DetailMaxHeight = 1000f, RoughMaxHeight = 2000f;
        /// <summary>The sandbox square, and how far outside it the ground blends into the valley.</summary>
        public const float ProvingSize = SandboxLayout.Size, Blend = 80f;

        public static bool InProvingGround(float x, float z) => x >= 0f && z >= 0f && x <= ProvingSize && z <= ProvingSize;

        // ------------------------------------------------------------ legs

        public static readonly string[] LegNames =
        {
            "Town and river flats", "Wetlands", "Forest foothills", "Old quarry", "River gorge", "Dry high bench", "Alpine meadows", "Snowy pass",
        };
        public static int LegAt(float x) => Mathf.Clamp((int)(x / 1500f), 0, 7);

        /// <summary>Valley floor height along the valley, before hills (metres above sea; town is at 10).</summary>
        static readonly Vector2[] FloorTable =
        {
            new Vector2(0, 0), new Vector2(1000, 0), new Vector2(1500, 10), new Vector2(3000, 30), new Vector2(4500, 250),
            new Vector2(6000, 420), new Vector2(7500, 600), new Vector2(9000, 780), new Vector2(10500, 1000), new Vector2(12000, 1200),
        };

        // Where the floor meets the walls: south and north edges (z) along the valley. Narrow in the gorge.
        static readonly Vector2[] SouthTable = { new Vector2(0, 0), new Vector2(6000, 0), new Vector2(7500, 1000), new Vector2(8700, 1000), new Vector2(9300, 950), new Vector2(12000, 850) };
        static readonly Vector2[] NorthTable = { new Vector2(0, 2500), new Vector2(6000, 2500), new Vector2(7500, 1700), new Vector2(8700, 1700), new Vector2(9300, 2050), new Vector2(12000, 1850) };

        // ------------------------------------------------------------ the river

        /// <summary>The river's general line; it winds around this (see MeanderTable).</summary>
        static readonly Vector2[] RiverTable =
        {
            new Vector2(0, 1230), new Vector2(1800, 1230), new Vector2(3100, 1450), new Vector2(4800, 1050), new Vector2(6300, 1350),
            new Vector2(7500, 1350), new Vector2(9000, 1500), new Vector2(10200, 1300), new Vector2(12000, 1350),
        };
        /// <summary>How far the river swings to either side of its line (m).</summary>
        static readonly Vector2[] MeanderTable = { new Vector2(0, 15), new Vector2(1500, 20), new Vector2(2200, 60), new Vector2(4800, 90), new Vector2(6000, 70), new Vector2(6600, 25), new Vector2(8700, 25), new Vector2(9300, 50), new Vector2(12000, 40) };
        /// <summary>Half the river's width, how far its surface sits below the ground beside it, and its depth.</summary>
        static readonly Vector2[] HalfWidthTable = { new Vector2(0, 65), new Vector2(1800, 65), new Vector2(3500, 52), new Vector2(6000, 40), new Vector2(8700, 28), new Vector2(9400, 16), new Vector2(12000, 12) };
        static readonly Vector2[] DropTable = { new Vector2(0, 5.5f), new Vector2(1500, 5.5f), new Vector2(2500, 5), new Vector2(3400, 7), new Vector2(6000, 7), new Vector2(9000, 5), new Vector2(12000, 3.5f) };
        static readonly Vector2[] DepthTable = { new Vector2(0, 2.2f), new Vector2(6000, 2.6f), new Vector2(9000, 1.6f), new Vector2(12000, 0.8f) };

        public const float Ford1X = 2500f, Gap2X = 6900f, Creek3X = 10200f;
        public const float GorgeX0 = 6000f, GorgeX1 = 8700f;
        /// <summary>The old town bridge (leg 1), and half the gap at the broken bridge (crossing 2).</summary>
        public const float BridgeX = 1300f, GapHalf = 12.5f;
        public static readonly Vector2 Lookout = new Vector2(3800f, 2440f), Plane = new Vector2(8100f, 1620f);

        /// <summary>The river at a point along the valley: half width, how far its surface sits below the floor, depth, bank run.</summary>
        public static void RiverShape(float x, out float halfWidth, out float drop, out float depth, out float bankRun)
        {
            halfWidth = Table(HalfWidthTable, x);
            depth = Table(DepthTable, x);
            drop = Table(DropTable, x);
            bankRun = 8f + drop * 3.2f;
            // Into the gorge the river cuts down 45 m between rock walls.
            float gorge = SandboxLayout.Smooth(GorgeX0, GorgeX0 + 500f, x) * (1f - SandboxLayout.Smooth(GorgeX1, GorgeX1 + 400f, x));
            drop = Mathf.Lerp(drop, 45f, gorge);
            bankRun = Mathf.Lerp(bankRun, 38f, gorge);
            // The three crossings. The water stays at its own level; what changes is how shallow it is and how gently the banks come down.
            float f1 = 1f - SandboxLayout.Smooth(45f, 130f, Mathf.Abs(x - Ford1X));
            halfWidth = Mathf.Lerp(halfWidth, 72f, f1); depth = Mathf.Lerp(depth, 0.5f, f1); bankRun = Mathf.Lerp(bankRun, 50f, f1);
            float g2 = 1f - SandboxLayout.Smooth(25f, 90f, Mathf.Abs(x - Gap2X));
            halfWidth = Mathf.Lerp(halfWidth, 17f, g2); bankRun = Mathf.Lerp(bankRun, 8f, g2);   // a pinch with sheer walls: where a bridge would go
            float c3 = 1f - SandboxLayout.Smooth(20f, 70f, Mathf.Abs(x - Creek3X));
            depth = Mathf.Lerp(depth, 0.45f, c3); bankRun = Mathf.Lerp(bankRun, 34f, c3);
        }

        public static float RiverSurface(float x) { RiverShape(x, out _, out float drop, out _, out _); return Floor(x) - drop; }

        /// <summary>1 at the bridge and the three crossings, 0 away from them: the banks stay even there.</summary>
        static float AtCrossing(float x)
        {
            float d = Mathf.Min(Mathf.Min(Mathf.Abs(x - BridgeX), Mathf.Abs(x - Ford1X)), Mathf.Min(Mathf.Abs(x - Gap2X), Mathf.Abs(x - Creek3X)));
            return 1f - SandboxLayout.Smooth(60f, 160f, d);
        }

        // ------------------------------------------------------------ everything that only depends on x, worked out once

        const float LineStep = 5f, LineX0 = -1000f;
        const int LineCount = 2801;
        struct Line { public float floor, riverZ, riverSlope, south, north; }
        static readonly Line[] Lines = MakeLines();

        static Line[] MakeLines()
        {
            var l = new Line[LineCount];
            for (int i = 0; i < LineCount; i++)
            {
                float x = LineX0 + i * LineStep;
                // Averaged along the valley, so the climb eases in and the river has no corners.
                float f = 0f, r = 0f;
                const int N = 10;
                for (int k = -N; k <= N; k++) { f += Table(FloorTable, x + k * 15f); r += Table(RiverTable, x + k * 25f); }
                l[i].floor = SandboxLayout.Base + f / (2 * N + 1);
                l[i].riverZ = r / (2 * N + 1) + Table(MeanderTable, x) * (0.8f * Mathf.Sin(x * 0.0072f + 0.6f) + 0.2f * Mathf.Sin(x * 0.0151f));

                // The walls wander: spurs pushing in and side bays cut back out of them. Steady beside the proving ground and in the gorge.
                float wander = SandboxLayout.Smooth(1100f, 1700f, x) * (1f - 0.85f * SandboxLayout.Smooth(6200f, 7000f, x) * (1f - SandboxLayout.Smooth(8800f, 9600f, x)));
                float sn = SandboxLayout.Noise(x / 420f, 3.5f, 121) * 2f, nn = SandboxLayout.Noise(x / 420f, 9.5f, 122) * 2f;
                l[i].south = Table(SouthTable, x) + wander * (sn > 0f ? sn * 130f : sn * 350f);
                l[i].north = Table(NorthTable, x) - wander * (nn > 0f ? nn * 130f : nn * 230f);
            }
            for (int i = 0; i < LineCount; i++)
            {
                int a = Mathf.Max(0, i - 1), b = Mathf.Min(LineCount - 1, i + 1);
                l[i].riverSlope = (l[b].riverZ - l[a].riverZ) / ((b - a) * LineStep);
            }
            return l;
        }

        static Line At(float x)
        {
            float f = Mathf.Clamp((x - LineX0) / LineStep, 0f, LineCount - 1.001f);
            int i = (int)f;
            f -= i;
            ref readonly var a = ref Lines[i];
            ref readonly var b = ref Lines[i + 1];
            return new Line
            {
                floor = a.floor + (b.floor - a.floor) * f, riverZ = a.riverZ + (b.riverZ - a.riverZ) * f, riverSlope = a.riverSlope + (b.riverSlope - a.riverSlope) * f,
                south = a.south + (b.south - a.south) * f, north = a.north + (b.north - a.north) * f,
            };
        }

        public static float Floor(float x) => At(x).floor;
        public static float RiverZ(float x) => At(x).riverZ;
        /// <summary>How much longer a cut straight across z is than the river's true width there.</summary>
        public static float RiverSkew(float x) { float s = At(x).riverSlope; return Mathf.Sqrt(1f + s * s); }
        public static float SouthEdge(float x) => At(x).south;
        public static float NorthEdge(float x) => At(x).north;

        // ------------------------------------------------------------ the route, camps, ponds, landmarks

        /// <summary>
        /// Faint tracks: no roads, just a loose web of firmer lines on both banks, joined at the crossings and
        /// at a few cut-throughs. They're a suggestion; anywhere on the floor is drivable, you make your own way.
        /// </summary>
        public static readonly Vector2[][] Tracks =
        {
            // South bank, low line by the river
            new[] { new Vector2(1000, 520), new Vector2(1500, 700), new Vector2(2100, 850), new Vector2(Ford1X, 1000), new Vector2(3200, 900), new Vector2(4000, 700), new Vector2(4800, 600), new Vector2(5500, 750), new Vector2(6300, 900), new Vector2(Gap2X, 1150) },
            // South bank, high line under the wall
            new[] { new Vector2(1500, 700), new Vector2(2200, 300), new Vector2(3000, 250), new Vector2(3800, 400), new Vector2(4500, 300), new Vector2(5300, 350), new Vector2(6000, 500), new Vector2(6300, 900) },
            new[] { new Vector2(3000, 250), new Vector2(3200, 900) },
            // Sandbar crossing by town, then the north bank low line
            new[] { new Vector2(1000, 760), new Vector2(1300, 1080), new Vector2(1300, 1400), new Vector2(2000, 1650), new Vector2(Ford1X, 1700), new Vector2(3200, 1900), new Vector2(4000, 1800), new Vector2(4800, 1600), new Vector2(5500, 1700), new Vector2(6300, 1550), new Vector2(Gap2X, 1550) },
            // Crossing 1: the wide ford
            new[] { new Vector2(Ford1X, 1000), new Vector2(Ford1X, 1700) },
            // North bank, high line past the quarry
            new[] { new Vector2(Ford1X, 1700), new Vector2(3000, 2200), new Vector2(3800, 2300), new Vector2(4600, 2350), new Vector2(5250, 2050), new Vector2(5500, 1700) },
            new[] { new Vector2(4000, 1800), new Vector2(3800, 2300) },
            // Crossing 2: the broken bridge (a gap to jump or bridge)
            new[] { new Vector2(Gap2X, 1150), new Vector2(Gap2X, 1550) },
            // Through the gorge on either bank, up onto the bench
            new[] { new Vector2(Gap2X, 1150), new Vector2(7500, 1150), new Vector2(8600, 1120), new Vector2(9000, 1150), new Vector2(9900, 1150), new Vector2(Creek3X, 1200) },
            new[] { new Vector2(Gap2X, 1550), new Vector2(7500, 1550), new Vector2(8200, 1600), new Vector2(8700, 1600), new Vector2(9000, 1750), new Vector2(9600, 1800), new Vector2(Creek3X, 1700), new Vector2(11000, 1650), new Vector2(11900, 1550) },
            // Crossing 3: the snowmelt creek, then up to the pass
            new[] { new Vector2(Creek3X, 1200), new Vector2(Creek3X, 1450), new Vector2(11000, 1500), new Vector2(11900, 1550) },
            new[] { new Vector2(Creek3X, 1450), new Vector2(Creek3X, 1700) },
        };
        public const float TrackHalf = 3.2f;

        /// <summary>Distance to the nearest faint track (capped at 'limit').</summary>
        public static float TrackDistance(float x, float z, float limit = 50f)
        {
            float best = limit;
            var s = Segments;
            for (int i = 0; i < s.Length; i++)
            {
                ref readonly var g = ref s[i];
                if (x < g.minX - best || x > g.maxX + best || z < g.minZ - best || z > g.maxZ + best) continue;
                float t = Mathf.Clamp01(((x - g.ax) * g.dx + (z - g.az) * g.dz) * g.invLen2);
                float cx = g.ax + g.dx * t - x, cz = g.az + g.dz * t - z;
                float d2 = cx * cx + cz * cz;
                if (d2 < best * best) best = Mathf.Sqrt(d2);
            }
            return best;
        }

        /// <summary>Where the faint track on this side of the river runs at x (the one nearest the river), or a line 200 m from the river if there is none.</summary>
        public static float TrackZ(float x, bool north)
        {
            float rz = RiverZ(x), side = north ? 1f : -1f, edge = Mathf.Abs((north ? NorthEdge(x) : SouthEdge(x)) - rz);
            RiverShape(x, out float hw, out _, out _, out float run);
            for (float d = hw + run; d < edge; d += 2f)
                if (TrackDistance(x, rz + side * d, 12f) < 3f) return rz + side * d;
            return rz + side * Mathf.Min(200f, edge * 0.6f);
        }

        struct Segment { public float ax, az, dx, dz, invLen2, minX, maxX, minZ, maxZ; }
        static readonly Segment[] Segments = MakeSegments();

        static Segment[] MakeSegments()
        {
            var list = new System.Collections.Generic.List<Segment>();
            foreach (var line in Tracks)
                for (int i = 0; i < line.Length - 1; i++)
                {
                    Vector2 a = line[i], b = line[i + 1];
                    float dx = b.x - a.x, dz = b.y - a.y;
                    list.Add(new Segment
                    {
                        ax = a.x, az = a.y, dx = dx, dz = dz, invLen2 = 1f / (dx * dx + dz * dz),
                        minX = Mathf.Min(a.x, b.x), maxX = Mathf.Max(a.x, b.x), minZ = Mathf.Min(a.y, b.y), maxZ = Mathf.Max(a.y, b.y),
                    });
                }
            return list.ToArray();
        }

        /// <summary>Camps: flat firm pads near where each leg ends, on the tracks.</summary>
        public static readonly Vector2[] Camps =
        {
            new Vector2(1500, 700), new Vector2(3000, 250), new Vector2(4500, 1650), new Vector2(6000, 1610), new Vector2(7500, 1550), new Vector2(9000, 1150), new Vector2(10500, 1480),
        };
        /// <summary>Half a pad, and how far its edge takes to meet the land around it.</summary>
        public const float CampHalf = 40f, CampEase = 85f;
        public static Vector2 Camp(int i) => Camps[i];

        /// <summary>Wetland ponds (centre x, z, radius) and the dam pond up in the meadows.</summary>
        public static readonly Vector3[] Ponds = { new Vector3(1950f, 640f, 70f), new Vector3(2650f, 700f, 45f), new Vector3(9700f, 1900f, 55f),
            // Plunge pools under the waterfalls, tucked against the walls (from FirstPool on).
            new Vector3(2250f, NorthEdge(2250f) - 22f, 20f), new Vector3(5200f, SouthEdge(5200f) + 22f, 20f), new Vector3(10850f, SouthEdge(10850f) + 18f, 16f) };
        public const int FirstPool = 3;
        public const float PondDepth = 1.6f;

        public static readonly Vector2 QuarryPit = new Vector2(5250f, 2050f);
        public const float QuarryRadius = 130f, QuarryDepth = 18f;
        public static readonly Vector2 Goal = new Vector2(11900f, 1550f);

        // ------------------------------------------------------------ the ground

        /// <summary>Height (m) and soil at a spot anywhere on the valley map.</summary>
        public static void Sample(float x, float z, out float height, out S soil)
        {
            Plain(x, z, out height, out soil);
            if (x > ProvingSize) Roads(x, z, ref height, ref soil);
        }

        /// <summary>The land before any road was cut through it.</summary>
        static void Plain(float x, float z, out float height, out S soil)
        {
            float outside = Mathf.Max(Mathf.Max(-x, x - ProvingSize), Mathf.Max(-z, z - ProvingSize));
            if (outside <= 0f) { SandboxLayout.Sample(x, z, out height, out soil); return; }
            Valley(x, z, out height, out soil);
            if (outside < Blend)
            {
                // Ease from the proving ground's edge into the valley, so there's no step at the fence line.
                SandboxLayout.Sample(x, z, out float sh, out S ss);
                float t = SandboxLayout.Smooth(0f, Blend, outside);
                height = Mathf.Lerp(sh, height, t);
                if (t < 0.4f) soil = ss;
            }
        }

        public static float Height(float x, float z) { Sample(x, z, out float h, out _); return h; }

        // ------------------------------------------------------------ hills, ridges, benches and gullies

        // Metres of relief by leg: river flats, wetlands, foothills, quarry, gorge, bench, meadows, pass.
        static readonly float[] HillHeight = { 46f, 38f, 46f, 46f, 26f, 40f, 48f, 42f };
        static readonly float[] RidgeHeight = { 22f, 30f, 40f, 46f, 30f, 42f, 46f, 46f };
        static readonly float[] BenchHeight = { 28f, 26f, 60f, 60f, 12f, 36f, 42f, 36f };
        static readonly float[] GullyDepth = { 4f, 5f, 8f, 8f, 6f, 10f, 7f, 6f };
        static readonly float[] BumpHeight = { 0.5f, 0.7f, 1.8f, 2.6f, 2.8f, 2.4f, 2.6f, 3.0f };
        /// <summary>How much of the land's roughness is left on a faint track: smooth by town, hardly smoothed at the top.</summary>
        static readonly float[] TrackRough = { 0.1f, 0.12f, 0.2f, 0.28f, 0.32f, 0.36f, 0.4f, 0.45f };

        static float ByLeg(float[] t, float x)
        {
            float f = Mathf.Clamp(x / 1500f - 0.5f, 0f, 7f);
            int i = Mathf.Min(6, (int)f);
            return Mathf.Lerp(t[i], t[i + 1], SandboxLayout.Smooth(0f, 1f, f - i));
        }

        /// <summary>Long spurs coming down off the walls toward the river (x, height, half width; north side if 'north').</summary>
        struct Spur { public float x, height, half, skew; public bool north; }
        static readonly Spur[] Spurs =
        {
            new Spur { x = 1800f, height = 30f, half = 200f, skew = 0.25f, north = true },
            new Spur { x = 2250f, height = 24f, half = 190f, skew = -0.2f },
            new Spur { x = 2950f, height = 38f, half = 230f, skew = -0.3f, north = true },
            new Spur { x = 3450f, height = 62f, half = 260f, skew = 0.25f },
            new Spur { x = 4200f, height = 70f, half = 270f, skew = 0.2f, north = true },
            new Spur { x = 4850f, height = 62f, half = 260f, skew = -0.25f },
            new Spur { x = 5750f, height = 58f, half = 250f, skew = 0.2f },
            new Spur { x = 6250f, height = 46f, half = 230f, skew = -0.2f, north = true },
            new Spur { x = 9450f, height = 42f, half = 220f, skew = 0.2f },
            new Spur { x = 10750f, height = 46f, half = 230f, skew = 0.2f, north = true },
            new Spur { x = 11300f, height = 50f, half = 240f, skew = -0.2f },
        };

        /// <summary>
        /// Height above the plain valley floor. 'trackD' is the distance to the nearest faint track: ridges and
        /// gullies ease off there, so a track crosses a ridge through a saddle instead of over the crest.
        /// 'crest' is 0..1 toward the top of a ridge, 'gully' 0..1 toward the bottom of a gully.
        /// </summary>
        static float Relief(float x, float z, in Line l, float riverD, float trackD, out float crest, out float gully)
        {
            float ease = SandboxLayout.Smooth(5f, 125f, trackD);         // 0 on a track
            float rough = Mathf.Lerp(ByLeg(TrackRough, x), 1f, ease);
            float hills = (SandboxLayout.Noise(x / 430f, z / 430f, 101) + SandboxLayout.Noise(x / 190f, z / 190f, 102) * 0.45f * rough) * ByLeg(HillHeight, x);

            // Ridges: the line where bent noise crosses zero becomes a crest.
            float wx = x + SandboxLayout.Noise(x / 260f, z / 260f, 111) * 160f, wz = z + SandboxLayout.Noise(x / 260f, z / 260f, 112) * 160f;
            float rn = 1f - Mathf.Min(1f, Mathf.Abs(SandboxLayout.Noise(wx / 480f, wz / 380f, 113)) * 4f);
            crest = rn * rn * (3f - 2f * rn);
            float ridges = crest * ByLeg(RidgeHeight, x);

            foreach (var s in Spurs)
            {
                if (s.north != z > l.riverZ) continue;
                float d = Mathf.Abs(x + SandboxLayout.Noise(x / 200f, z / 200f, 114) * 90f - s.x - (z - l.riverZ) * s.skew);
                if (d >= s.half) continue;
                float u = SandboxLayout.Smooth(90f, 900f, riverD);
                float p = SandboxLayout.Smooth(0f, 1f, 1f - d / s.half) * u;
                ridges += p * s.height;
                crest = Mathf.Max(crest, p);
            }

            // Benches: the ground steps up from the river toward the walls, three shelves with wandering edges.
            float b = Mathf.Clamp(((riverD - 140f) / 1000f + SandboxLayout.Noise(x / 380f, z / 380f, 115) * 0.4f) * 3f, 0f, 3f);
            float step = Mathf.Floor(b);
            float shelf = step + SandboxLayout.Smooth(0.62f, 1f, b - step);                  // on a track: a steady ramp instead of steps
            float benches = Mathf.Lerp(b, shelf, ease) / 3f * ByLeg(BenchHeight, x);

            // Gullies: washed-out cuts running down from the walls to the river.
            float gn = Mathf.Abs(SandboxLayout.Noise((x + SandboxLayout.Noise(x / 120f, z / 120f, 116) * 70f) / 210f, z / 800f, 117));
            gully = 1f - SandboxLayout.Smooth(0.01f, 0.085f, gn);

            float bumps = SandboxLayout.Noise(x / 28f, z / 28f, 118) * ByLeg(BumpHeight, x);

            // Low ground along the river, wide in places and pinched in others.
            float near = SandboxLayout.Smooth(70f, 190f + SandboxLayout.Noise(x / 300f, z > l.riverZ ? 4.5f : 8.5f, 119) * 180f, riverD);
            // Gentler right beside town and the proving ground.
            float outside = Mathf.Max(Mathf.Max(-x, x - ProvingSize), Mathf.Max(-z, z - ProvingSize));
            float away = 0.35f + 0.65f * SandboxLayout.Smooth(0f, 280f, outside);
            crest *= ease * near;
            gully *= rough;
            float untamed = Untamed(x, z, l.riverZ, trackD);
            float land = Ledges(x, z, (hills + ridges * rough + benches) * near * away, untamed);
            return BarrierHeight(x, z, ease) + land + bumps * Mathf.Lerp(0.15f + ByLeg(TrackRough, x), 1f, ease) * away - gully * ByLeg(GullyDepth, x) * away - Ravine(x, z, gn, untamed);
        }

        static float RiverDistance(float z, in Line l) => Mathf.Abs(z - l.riverZ) / Mathf.Sqrt(1f + l.riverSlope * l.riverSlope);

        /// <summary>Lie of the land at a spot, as if a track ran there: camp pads and ponds sit at this height.</summary>
        static float BaseHeight(float x, float z)
        {
            var l = At(x);
            return l.floor + Relief(x, z, l, RiverDistance(z, l), 0f, out _, out _);
        }

        static readonly float[] CampHeights = System.Array.ConvertAll(Camps, c => BaseHeight(c.x, c.y) + 0.3f);
        static readonly float[] PondSurfaces = System.Array.ConvertAll(Ponds, p => BaseHeight(p.x, p.y) - 1f);

        /// <summary>A camp pad's height.</summary>
        public static float CampHeight(int i) => CampHeights[i];
        /// <summary>Water level of a pond (by its place in Ponds).</summary>
        public static float PondSurface(int i) => PondSurfaces[i];

        static void Valley(float x, float z, out float h, out S soil)
        {
            int leg = LegAt(x);
            Line l = At(x);
            float floor = l.floor, rz = l.riverZ;
            float riverD = RiverDistance(z, l);
            float trackD = TrackDistance(x, z, 125f);

            float relief = Relief(x, z, l, riverD, trackD, out float crest, out float gully);
            float fine = SandboxLayout.Noise(x / 7f, z / 7f, 103) * 0.14f + SandboxLayout.Noise(x / 2.3f, z / 2.3f, 104) * 0.04f;
            fine *= SandboxLayout.Smooth(0f, 20f, x) * SandboxLayout.Smooth(0f, 20f, z) * (1f - SandboxLayout.Smooth(DetailEndX - 30f, DetailEndX, x)); // none at the seams with coarser tiles
            h = floor + relief + fine;

            // Soil: each leg's ground, with patches, and a little jitter at the borders between legs.
            soil = LegSoil(x + SandboxLayout.Noise(x / 150f, z / 150f, 105) * 160f, x, z, relief);
            if (crest > 0.8f && leg >= 2 && SandboxLayout.Noise(x / 30f, z / 30f, 120) > -0.1f) soil = S.Rock;          // bare rock along the crests
            else if (gully > 0.6f) soil = leg == 0 ? S.FirmDirt : leg == 1 ? S.Mud : leg == 5 ? S.Sand : leg == 7 ? S.Ice : S.Gravel;             // washed-out gully floors

            // Ponds in the wetlands and above the dam.
            for (int i = 0; i < Ponds.Length; i++)
            {
                var p = Ponds[i];
                float dx = x - p.x, dz = z - p.y;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > p.z + 70f) continue;
                float surface = PondSurfaces[i];
                if (d < p.z) { h = surface - PondDepth * (1f - (d / p.z) * (d / p.z)) - 0.05f; soil = S.Mud; }
                else { float t = SandboxLayout.Smooth(p.z, p.z + 70f, d); h = Mathf.Lerp(surface + 0.3f, h, t); if (t < 0.2f) soil = S.Mud; }
            }

            // The quarry pit: a wide hole with gravel benches.
            {
                float dx = x - QuarryPit.x, dz = z - QuarryPit.y;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < QuarryRadius + 40f)
                {
                    float t = 1f - SandboxLayout.Smooth(QuarryRadius * 0.55f, QuarryRadius + 40f, d);
                    float benches = Mathf.Floor(t * 4f) / 4f;   // stepped sides
                    h -= QuarryDepth * Mathf.Lerp(t, benches, 0.6f);
                    soil = d < QuarryRadius * 0.6f ? S.Gravel : (SandboxLayout.Noise(x / 20f, z / 20f, 106) > 0.1f ? S.Rock : S.Gravel);
                }
            }

            // The faint tracks: firmer ground.
            if (trackD < TrackHalf && (x > WildX1 || z > 2000f || x < WildX0)) soil = TrackSoil(leg, x, z, soil);
            BarrierSoil(x, z, SandboxLayout.Smooth(5f, 125f, trackD), relief - BarrierHeight(x, z, SandboxLayout.Smooth(5f, 125f, trackD)), ref soil);

            // Camps: flat firm pads.
            for (int i = 0; i < Camps.Length; i++)
            {
                Vector2 c = Camps[i];
                if (Mathf.Abs(x - c.x) > CampHalf + CampEase) continue;
                float d = Mathf.Max(Mathf.Abs(x - c.x), Mathf.Abs(z - c.y));
                if (d > CampHalf + CampEase) continue;
                h = Mathf.Lerp(CampHeights[i], h, SandboxLayout.Smooth(CampHalf, CampHalf + CampEase, d));
                if (d <= CampHalf) soil = S.Hardpack;
            }

            // Ground along the river never dips below its banks.
            if (riverD < 500f) h = Mathf.Max(h, floor - 2f - 6f * SandboxLayout.Smooth(250f, 500f, riverD));

            // The river: a cut channel (sand bars by town, mud in the wetlands, rock in the gorge).
            if (riverD < 170f)
            {
                RiverShape(x, out float rw, out float drop, out float depth, out float bankRun);
                // One bank cut steep, the other sloping, changing along the river; even at the crossings.
                float uneven = 1f + SandboxLayout.Noise(x / 170f, z > rz ? 2.5f : 6.5f, 123) * 1.3f;
                bankRun *= Mathf.Lerp(uneven, 1f, AtCrossing(x));
                bankRun = CutBank(x, z > rz, bankRun, drop, trackD);
                if (riverD < rw + bankRun)
                {
                    float surface = floor - drop;
                    if (riverD < rw)
                    {
                        float k = riverD / rw;
                        k *= k;
                        h = surface - depth * (1f - k * k) - 0.15f;   // a flat bed with sides, not a shallow dish
                        soil = leg == 0 && riverD > rw - 8f ? S.Sand : leg <= 1 ? S.Mud : S.Gravel;
                    }
                    else
                    {
                        float t = SandboxLayout.Smooth(rw, rw + bankRun, riverD);
                        h = Mathf.Min(h, Mathf.Lerp(surface + 0.2f, h, t));
                        h = Mathf.Max(h, surface + 0.2f);             // a gully meeting the river doesn't drop below the water
                        if (t < 0.7f) soil = drop > 10f ? S.Rock : leg == 0 ? S.Sand : leg == 1 ? S.Mud : S.Gravel;
                    }
                }
            }

            // The walls: rock rising 150 to 400 m. Not for driving up; they're the edge of the map.
            float e = Mathf.Max(Mathf.Max(l.south - z, z - l.north), Mathf.Max(WestEnd - x, x - EastEnd));
            if (e > 0f)
            {
                float side = 0f;
                float height = 160f + 240f * (0.5f + Mathf.Lerp(SandboxLayout.Noise(x / 700f, z / 900f, 107), SandboxLayout.Noise(x / 700f + 57f, z / 900f, 107), SandboxLayout.Smooth(-150f, 150f, z - rz)));
                float t = Mathf.Min(1f, e / 260f), in30 = Mathf.Min(1f, e / 30f);
                float rise = 1f - (1f - t) * (1f - t);
                // Cliff bands with ledges between them, wandering up and down along the wall, and buttresses standing out.
                float b5 = rise * 5f + SandboxLayout.Noise(x / 260f + side, z / 260f, 125) * 1.6f, fl = Mathf.Floor(b5);
                float bands = (fl + SandboxLayout.Smooth(0.34f, 0.68f, b5 - fl) - SandboxLayout.Noise(x / 260f + side, z / 260f, 125) * 1.6f) / 5f;
                rise = Mathf.Lerp(rise, bands, 0.75f * in30 * (1f - SandboxLayout.Smooth(0.85f, 1f, t)));
                float rib = 1f - Mathf.Abs(SandboxLayout.Noise(x / 85f, z / 130f, 126)) * 4f;
                h += height * rise + rib * 13f * in30 + SandboxLayout.Noise(x / 45f, z / 45f, 108) * 12f * in30 + SandboxLayout.Noise(x / 17f, z / 17f, 127) * 5f * in30;
                // A notch where each waterfall comes down.
                for (int i = FirstPool; i < Ponds.Length; i++)
                {
                    float dx = Mathf.Abs(x - Ponds[i].x);
                    if (dx < 26f && (z > rz) == (Ponds[i].y > rz)) h -= 11f * (1f - SandboxLayout.Smooth(4f, 26f, dx)) * in30;
                }
                if (e > 4f) soil = h > 1350f ? S.Snow : S.Rock;
            }
        }

        static S LegSoil(float xJitter, float x, float z, float relief)
        {
            int leg = LegAt(xJitter);
            float n = SandboxLayout.Noise(x / 110f, z / 110f, 109), m = SandboxLayout.Noise(x / 40f, z / 40f, 110);
            switch (leg)
            {
                case 0: return n > 0.3f ? S.Clay : n < -0.28f ? S.Hardpack : S.Grass;
                case 1:
                    // Wetlands: bog in the low ground, dry grass on the rises.
                    if (relief + n * 5f > 5f) return m > 0.3f ? S.Clay : S.Grass;
                    return n > 0.22f ? S.BogMud : n > 0f ? S.Mud : n > -0.2f ? S.Clay : S.Grass;
                case 2: return m > 0.25f ? S.LooseDirt : S.FirmDirt;
                case 3: return n > 0.15f ? S.Rock : S.Gravel;
                case 4: return n > 0f ? S.Rock : S.Gravel;
                case 5: return n > 0.15f ? S.Hardpack : S.Sand;
                case 6: return n > 0.25f ? S.Mud : m > 0.3f ? S.Rock : S.Grass;
                default: return n > 0.2f ? S.Ice : m > 0.32f ? S.Rock : S.Snow;
            }
        }

        /// <summary>Firm by town; further up the track is patchier and looser, and in places it is gone.</summary>
        static S TrackSoil(int leg, float x, float z, S land)
        {
            float n = SandboxLayout.Noise(x / 45f, z / 45f, 124);
            if (leg >= 3 && n > 0.34f - 0.07f * leg) return land;      // washed away here
            switch (leg)
            {
                case 0: return S.Hardpack;
                case 1: return n > 0.2f ? S.FirmDirt : S.Hardpack;
                case 2: return n > 0f ? S.LooseDirt : S.Gravel;
                case 3: case 4: return S.Gravel;
                case 5: return S.Hardpack;
                case 6: return S.FirmDirt;
                default: return S.Snow;
            }
        }

        // ------------------------------------------------------------ helpers

        static float Table(Vector2[] t, float x)
        {
            if (x <= t[0].x) return t[0].y;
            for (int i = 1; i < t.Length; i++)
                if (x <= t[i].x) return Mathf.Lerp(t[i - 1].y, t[i].y, (x - t[i - 1].x) / (t[i].x - t[i - 1].x));
            return t[t.Length - 1].y;
        }

    }
}
