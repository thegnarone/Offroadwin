using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// Hard edges. The hills on their own are all round; here they get cliffs and rock ledges along their flanks,
    /// ravines with sheer sides, and river banks cut straight down. Every edge tapers out somewhere, so there is
    /// always a way round, and none comes near the faint tracks, the camps, the crossings or a landmark.
    /// More of everything, and bigger, further up the valley.
    /// </summary>
    public static partial class ValleyLayout
    {
        // By leg: river flats, wetlands, foothills, quarry, gorge, bench, meadows, pass.
        /// <summary>How high one ledge stands over the next (m).</summary>
        static readonly float[] LedgeHeight = { 9f, 9f, 14f, 17f, 18f, 16f, 18f, 20f };
        /// <summary>How much of the land has ledges: 0 none, 1 nearly everywhere.</summary>
        static readonly float[] LedgeShare = { 0.25f, 0.32f, 0.55f, 0.7f, 0.75f, 0.75f, 0.6f, 0.7f };
        static readonly float[] RavineDepth = { 0f, 3f, 8f, 10f, 12f, 14f, 10f, 10f };

        /// <summary>0 where the ground has to stay as it is (tracks, camps, crossings, landmarks, where fine ground meets coarse), 1 out in the wild.</summary>
        static float Untamed(float x, float z, float riverZ, float trackD)
        {
            float q = SandboxLayout.Smooth(22f, 58f, trackD);
            if (q <= 0f) return 0f;
            float outside = Mathf.Max(Mathf.Max(-x, x - ProvingSize), Mathf.Max(-z, z - ProvingSize));
            q *= SandboxLayout.Smooth(50f, 170f, outside);
            // Coarser tiles start at these lines: an edge across one would leave a crack.
            q *= SandboxLayout.Smooth(8f, 45f, Mathf.Abs(x - DetailEndX)) * SandboxLayout.Smooth(8f, 45f, Mathf.Abs(z));
            if (x > DetailEndX - 50f) q *= SandboxLayout.Smooth(8f, 45f, Mathf.Abs(z - 2000f)) * SandboxLayout.Smooth(8f, 45f, Mathf.Abs(x - 12000f));
            if (Mathf.Abs(z - riverZ) < 320f) q *= 1f - AtCrossing(x);
            void Keep(Vector2 p, float room)
            {
                float dx = x - p.x, dz = z - p.y;
                if (Mathf.Abs(dx) < room + 60f && Mathf.Abs(dz) < room + 60f) q *= SandboxLayout.Smooth(room, room + 60f, Mathf.Sqrt(dx * dx + dz * dz));
            }
            foreach (var c in Camps) Keep(c, CampHalf + CampEase);
            foreach (var p in Ponds) Keep(new Vector2(p.x, p.y), p.z + 40f);
            Keep(QuarryPit, QuarryRadius + 40f); Keep(Plane, 70f); Keep(Lookout, 50f); Keep(Goal, 110f);
            return q;
        }

        /// <summary>
        /// Turns a smooth slope into ledges: the climb from one level to the next is squeezed into a few metres, and
        /// the ground between stays easy. The edges follow the shape of the hill, the way rock layers do.
        /// </summary>
        static float Ledges(float x, float z, float land, float untamed)
        {
            if (untamed <= 0f) return land;
            float share = ByLeg(LedgeShare, x), n = SandboxLayout.Noise(x / 230f, z / 230f, 141) + 0.35f * SandboxLayout.Noise(x / 70f, z / 70f, 142);
            float much = SandboxLayout.Smooth(0.3f - share * 0.6f, 0.46f - share * 0.6f, n) * untamed;
            if (much <= 0f) return land;
            float step = ByLeg(LedgeHeight, x);
            // The levels themselves rise and fall a little, so the ledges aren't a flight of stairs.
            float level = land / step + SandboxLayout.Noise(x / 190f, z / 190f, 143) * 1.5f, fl = Mathf.Floor(level), f = level - fl;
            // Each level breaks out in stretches of its own and is a plain slope elsewhere: a bluff here, an outcrop there, not terraces.
            much *= SandboxLayout.Smooth(-0.02f, 0.1f, SandboxLayout.Noise(x / 150f + fl * 17.3f, z / 150f - fl * 9.1f, 146));
            if (much <= 0f) return land;
            const float Half = 0.04f;
            float edge = SandboxLayout.Smooth(0.5f - Half, 0.5f + Half, f);
            return land + (edge * 0.86f + f * 0.14f - f) * step * much;
        }

        /// <summary>How deep a sheer-sided ravine is cut here. 'line' is the gully line's noise: 0 down the middle.</summary>
        static float Ravine(float x, float z, float line, float untamed)
        {
            if (line > 0.06f || untamed <= 0f) return 0f;
            float where = SandboxLayout.Smooth(-0.06f, 0.06f, SandboxLayout.Noise(x / 420f, z / 420f, 144));
            return where * untamed * ByLeg(RavineDepth, x) * (1f - SandboxLayout.Smooth(0.026f, 0.05f, line));
        }

        /// <summary>The run of a river bank: in places the water has cut it nearly straight down.</summary>
        static float CutBank(float x, bool north, float run, float drop, float trackD)
        {
            float cut = SandboxLayout.Smooth(0.02f, 0.1f, SandboxLayout.Noise(x / 120f, north ? 12.5f : 16.5f, 145));
            cut *= (1f - AtCrossing(x)) * SandboxLayout.Smooth(12f, 35f, trackD) * SandboxLayout.Smooth(1350f, 1450f, x);
            return Mathf.Lerp(run, Mathf.Min(run, 2f + drop * 0.22f), cut);
        }
    }
}
