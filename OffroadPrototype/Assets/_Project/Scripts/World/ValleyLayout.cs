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
    public static class ValleyLayout
    {
        public const float Length = 12000f;
        public const float WestEnd = 0f, EastEnd = 12150f;
        /// <summary>Tiles cover x -1000..13000, z -1000..3000 in 1 km squares (the walls run past the floor).</summary>
        public const float TileSize = 1000f, TilesX0 = -1000f, TilesZ0 = -1000f;
        public const int TilesX = 14, TilesZ = 4;
        /// <summary>The first region (legs 1 to 3 and the start of 4) gets 1 m ground; the rest is a rough 4 m placeholder.</summary>
        public const float DetailEndX = 5000f;
        public const int DetailHeightRes = 1025, DetailAlphaRes = 512, RoughHeightRes = 257, RoughAlphaRes = 128;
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

        /// <summary>Valley floor height along the valley (metres above sea; town is at 10).</summary>
        static readonly Vector2[] FloorTable =
        {
            new Vector2(0, 0), new Vector2(1000, 0), new Vector2(1500, 10), new Vector2(3000, 30), new Vector2(4500, 250),
            new Vector2(6000, 420), new Vector2(7500, 600), new Vector2(9000, 780), new Vector2(10500, 1000), new Vector2(12000, 1200),
        };
        public static float Floor(float x) => SandboxLayout.Base + Table(FloorTable, x);

        // The flat floor between the walls: its south and north edges (z) along the valley. Narrow in the gorge.
        static readonly Vector2[] SouthTable = { new Vector2(0, 0), new Vector2(6000, 0), new Vector2(7500, 1000), new Vector2(8700, 1000), new Vector2(9300, 950), new Vector2(12000, 850) };
        static readonly Vector2[] NorthTable = { new Vector2(0, 2500), new Vector2(6000, 2500), new Vector2(7500, 1700), new Vector2(8700, 1700), new Vector2(9300, 2050), new Vector2(12000, 1850) };
        public static float SouthEdge(float x) => Table(SouthTable, x);
        public static float NorthEdge(float x) => Table(NorthTable, x);

        // ------------------------------------------------------------ the river

        /// <summary>River centre line (spec waypoints, flipped across).</summary>
        static readonly Vector2[] RiverTable =
        {
            new Vector2(0, 1150), new Vector2(1800, 1150), new Vector2(3100, 1450), new Vector2(4800, 1050), new Vector2(6300, 1350),
            new Vector2(7500, 1350), new Vector2(9000, 1500), new Vector2(10200, 1300), new Vector2(12000, 1350),
        };
        public static float RiverZ(float x) => Table(RiverTable, x);
        static float RiverSlope(float x) => TableSlope(RiverTable, x);

        public const float Ford1X = 2500f, Gap2X = 6900f, Creek3X = 10200f;
        public const float GorgeX0 = 6000f, GorgeX1 = 8700f;
        /// <summary>The old town bridge (leg 1), and half the gap at the broken bridge (crossing 2).</summary>
        public const float BridgeX = 1300f, GapHalf = 12.5f;
        public static readonly Vector2 Lookout = new Vector2(3800f, 2440f), Plane = new Vector2(8100f, 1620f);

        /// <summary>The river at a point along the valley: half width, how far its surface sits below the floor, depth, bank run.</summary>
        public static void RiverShape(float x, out float halfWidth, out float drop, out float depth, out float bankRun)
        {
            halfWidth = x < 1500f ? 30f : x < 9000f ? Mathf.Lerp(30f, 12f, (x - 1500f) / 7500f) : 4f;
            depth = x < 9000f ? (x < 1500f ? 1.2f : 1.8f) : 0.5f;
            bankRun = x < 1500f ? 12f : 10f;
            // Into the gorge the river cuts down 45 m between rock walls.
            float gorge = SandboxLayout.Smooth(GorgeX0, GorgeX0 + 500f, x) * (1f - SandboxLayout.Smooth(GorgeX1, GorgeX1 + 400f, x));
            drop = Mathf.Lerp(x < 1500f ? 2f : 1.2f, 45f, gorge);
            bankRun = Mathf.Lerp(bankRun, 28f, gorge);
            // The three crossings on the route.
            float f1 = 1f - SandboxLayout.Smooth(40f, 90f, Mathf.Abs(x - Ford1X));
            halfWidth = Mathf.Lerp(halfWidth, 45f, f1); depth = Mathf.Lerp(depth, 0.5f, f1); drop = Mathf.Lerp(drop, 0.6f, f1); bankRun = Mathf.Lerp(bankRun, 30f, f1);
            float g2 = 1f - SandboxLayout.Smooth(20f, 60f, Mathf.Abs(x - Gap2X));
            bankRun = Mathf.Lerp(bankRun, 7f, g2);   // sheer walls at the broken bridge: a ~40 m gap
            float c3 = 1f - SandboxLayout.Smooth(15f, 40f, Mathf.Abs(x - Creek3X));
            halfWidth = Mathf.Lerp(halfWidth, 6f, c3); depth = Mathf.Lerp(depth, 0.45f, c3); drop = Mathf.Lerp(drop, 0.8f, c3);
        }

        public static float RiverSurface(float x) { RiverShape(x, out _, out float drop, out _, out _); return Floor(x) - drop; }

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
            new[] { new Vector2(1000, 760), new Vector2(1300, 1000), new Vector2(1300, 1400), new Vector2(2000, 1650), new Vector2(Ford1X, 1700), new Vector2(3200, 1900), new Vector2(4000, 1800), new Vector2(4800, 1600), new Vector2(5500, 1700), new Vector2(6300, 1550), new Vector2(Gap2X, 1550) },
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
        public const float CampHalf = 40f;
        public static Vector2 Camp(int i) => Camps[i];

        /// <summary>Wetland ponds (centre x, z, radius) and the dam pond up in the meadows.</summary>
        public static readonly Vector3[] Ponds = { new Vector3(1950f, 640f, 70f), new Vector3(2650f, 700f, 45f), new Vector3(9700f, 1900f, 55f) };
        public const float PondDepth = 1.6f;

        public static readonly Vector2 QuarryPit = new Vector2(5250f, 2050f);
        public const float QuarryRadius = 130f, QuarryDepth = 18f;
        public static readonly Vector2 Goal = new Vector2(11900f, 1550f);

        // ------------------------------------------------------------ the ground

        /// <summary>Height (m) and soil at a spot anywhere on the valley map.</summary>
        public static void Sample(float x, float z, out float height, out S soil)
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

        static void Valley(float x, float z, out float h, out S soil)
        {
            int leg = LegAt(x);
            float floor = Floor(x);
            float rz = RiverZ(x), rs = RiverSlope(x);
            float riverD = Mathf.Abs(z - rz) / Mathf.Sqrt(1f + rs * rs);

            // Rolling ground: flat by the river, lumpier up the valley.
            float a1 = LegAmplitude(x);
            float n1 = SandboxLayout.Noise(x / 320f, z / 320f, 101), n2 = SandboxLayout.Noise(x / 85f, z / 85f, 102);
            float fine = SandboxLayout.Noise(x / 7f, z / 7f, 103) * 0.14f + SandboxLayout.Noise(x / 2.3f, z / 2.3f, 104) * 0.04f;
            fine *= SandboxLayout.Smooth(0f, 20f, x) * SandboxLayout.Smooth(0f, 20f, z) * (1f - SandboxLayout.Smooth(DetailEndX - 30f, DetailEndX, x)); // none at the seams with coarser tiles
            float across = Mathf.Max(0f, riverD - 150f) * 0.012f * SandboxLayout.Smooth(1000f, 1800f, x);   // the floor tilts up gently toward the walls
            h = floor + across + n1 * a1 + n2 * a1 * 0.35f + fine;

            // Soil: each leg's ground, with patches, and a little jitter at the borders between legs.
            soil = LegSoil(x + SandboxLayout.Noise(x / 150f, z / 150f, 105) * 160f, x, z);

            // Ponds in the wetlands and above the dam.
            foreach (var p in Ponds)
            {
                float dx = x - p.x, dz = z - p.y;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > p.z + 25f) continue;
                float surface = PondSurface(p);
                if (d < p.z) { h = Mathf.Min(h, surface - PondDepth * (1f - (d / p.z) * (d / p.z)) - 0.05f); soil = S.Mud; }
                else { float t = SandboxLayout.Smooth(p.z, p.z + 25f, d); h = Mathf.Lerp(surface + 0.15f, h, t); if (t < 0.5f) soil = S.Mud; }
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

            // The faint tracks: firmer ground, eased a little flatter.
            {
                float d = TrackDistance(x, z, 12f);
                if (d < TrackHalf) soil = TrackSoil(leg);
                if (d < 12f) h -= (n2 * a1 * 0.35f) * (1f - SandboxLayout.Smooth(TrackHalf, 12f, d)) * 0.6f;
            }

            // Camps: flat firm pads.
            for (int i = 0; i < Camps.Length; i++)
            {
                Vector2 c = Camp(i);
                if (Mathf.Abs(x - c.x) > CampHalf + 25f) continue;
                float d = Mathf.Max(Mathf.Abs(x - c.x), Mathf.Abs(z - c.y));
                if (d > CampHalf + 25f) continue;
                float pad = CampHeight(i);
                float t = SandboxLayout.Smooth(CampHalf, CampHalf + 25f, d);
                h = Mathf.Lerp(pad, h, t);
                if (d <= CampHalf) soil = S.Hardpack;
            }

            // The river: a channel with sloping banks (sand bars by town, mud in the wetlands, rock in the gorge).
            RiverShape(x, out float rw, out float drop, out float depth, out float bankRun);
            if (riverD < rw + bankRun)
            {
                float surface = floor - drop;
                if (riverD < rw)
                {
                    float k = riverD / rw;
                    h = surface - depth * (1f - k * k) - 0.15f;
                    soil = Mathf.Abs(x - Ford1X) < 90f ? S.Mud : x > GorgeX0 && x < GorgeX1 + 300f ? S.Gravel : leg == 0 ? S.Sand : leg == 1 ? S.Mud : S.Gravel;
                }
                else
                {
                    float t = SandboxLayout.Smooth(rw, rw + bankRun, riverD);
                    float bank = Mathf.Lerp(surface + 0.2f, h, t);
                    h = Mathf.Min(h, bank);
                    if (t < 0.7f) soil = drop > 10f ? S.Rock : leg == 0 ? S.Sand : leg == 1 ? S.Mud : S.Gravel;
                }
            }

            // The walls: rock rising 150 to 400 m. Not for driving up; they're the edge of the map.
            float e = Mathf.Max(Mathf.Max(SouthEdge(x) - z, z - NorthEdge(x)), Mathf.Max(WestEnd - x, x - EastEnd));
            if (e > 0f)
            {
                float side = z > rz ? 57f : 0f;
                float height = 160f + 240f * (0.5f + SandboxLayout.Noise(x / 700f + side, z / 900f, 107));
                float t = Mathf.Min(1f, e / 260f);
                h += height * (1f - (1f - t) * (1f - t)) + SandboxLayout.Noise(x / 45f, z / 45f, 108) * 8f * Mathf.Min(1f, e / 30f);
                if (e > 4f) soil = h > 1350f ? S.Snow : S.Rock;
            }
        }

        static readonly float[] Amplitudes = { 1.6f, 0.9f, 8f, 10f, 6f, 4f, 6f, 8f };

        static float LegAmplitude(float x)
        {
            // Rolling-ground height by leg: river flats, wetlands, foothills, quarry, gorge, bench, meadows, pass.
            var amp = Amplitudes;
            float f = Mathf.Clamp(x / 1500f - 0.5f, 0f, 7f);
            int i = Mathf.Min(6, (int)f);
            return Mathf.Lerp(amp[i], amp[i + 1], SandboxLayout.Smooth(0f, 1f, f - i));
        }

        static S LegSoil(float xJitter, float x, float z)
        {
            int leg = LegAt(xJitter);
            float n = SandboxLayout.Noise(x / 110f, z / 110f, 109), m = SandboxLayout.Noise(x / 40f, z / 40f, 110);
            switch (leg)
            {
                case 0: return n > 0.3f ? S.Clay : n < -0.28f ? S.Hardpack : S.Grass;
                case 1: return n > 0.22f ? S.BogMud : n > 0f ? S.Mud : n > -0.2f ? S.Clay : S.Grass;
                case 2: return m > 0.25f ? S.LooseDirt : S.FirmDirt;
                case 3: return n > 0.15f ? S.Rock : S.Gravel;
                case 4: return n > 0f ? S.Rock : S.Gravel;
                case 5: return n > 0.15f ? S.Hardpack : S.Sand;
                case 6: return n > 0.25f ? S.Mud : m > 0.3f ? S.Rock : S.Grass;
                default: return n > 0.2f ? S.Ice : m > 0.32f ? S.Rock : S.Snow;
            }
        }

        static S TrackSoil(int leg) => leg switch
        {
            0 => S.Hardpack, 1 => S.Hardpack, 2 => S.Gravel, 3 => S.Gravel, 4 => S.Gravel, 5 => S.Hardpack, 6 => S.FirmDirt, _ => S.Snow,
        };

        /// <summary>A camp pad's height: the valley floor there before the pad is cut.</summary>
        public static float CampHeight(int i)
        {
            Vector2 c = Camp(i);
            float rz = RiverZ(c.x), rs = RiverSlope(c.x);
            float riverD = Mathf.Abs(c.y - rz) / Mathf.Sqrt(1f + rs * rs);
            return Floor(c.x) + Mathf.Max(0f, riverD - 150f) * 0.012f * SandboxLayout.Smooth(1000f, 1800f, c.x) + 0.3f;
        }

        public static float PondSurface(Vector3 p)
        {
            float rz = RiverZ(p.x), rs = RiverSlope(p.x);
            float riverD = Mathf.Abs(p.y - rz) / Mathf.Sqrt(1f + rs * rs);
            return Floor(p.x) + Mathf.Max(0f, riverD - 150f) * 0.012f * SandboxLayout.Smooth(1000f, 1800f, p.x) - 0.4f;
        }

        // ------------------------------------------------------------ helpers

        static float Table(Vector2[] t, float x)
        {
            if (x <= t[0].x) return t[0].y;
            for (int i = 1; i < t.Length; i++)
                if (x <= t[i].x) return Mathf.Lerp(t[i - 1].y, t[i].y, (x - t[i - 1].x) / (t[i].x - t[i - 1].x));
            return t[t.Length - 1].y;
        }

        static float TableSlope(Vector2[] t, float x)
        {
            for (int i = 1; i < t.Length; i++)
                if (x <= t[i].x) return (t[i].y - t[i - 1].y) / (t[i].x - t[i - 1].x);
            return 0f;
        }
    }
}
