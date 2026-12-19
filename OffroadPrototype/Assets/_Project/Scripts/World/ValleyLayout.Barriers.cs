using UnityEngine;
using S = Offroad.World.SandboxLayout.S;

namespace Offroad.World
{
    /// <summary>
    /// What stops you. Besides getting steeper, rougher and softer up the valley, the land has barriers that
    /// run from wall to wall, so every route meets them: mud belts, steep climbs, washes and rock gardens.
    /// They start easy past town and get harder leg by leg. None is a locked door: each has easier and harder
    /// lines along it (the faint tracks take an easier one), and a winch, better tyres, more power, digging or
    /// filling gets you through the rest.
    /// </summary>
    public static partial class ValleyLayout
    {
        public enum BarrierKind { Mud, Climb, Wash, Rocks }

        public struct Barrier
        {
            public BarrierKind kind;
            /// <summary>Where it crosses the valley (its edge wanders about 45 m either way).</summary>
            public float x;
            /// <summary>Mud and rocks: half its width. Climb: metres up. Wash: metres deep.</summary>
            public float size;
            /// <summary>Climb: degrees on an easy line. Rocks: height of the rocks, metres. Wash: steepest side, degrees.</summary>
            public float hard;
            public S soil;
        }

        public static Barrier[] Barriers => BarrierList.All;

        /// <summary>In a class of its own so it is ready whichever file's static fields run first.</summary>
        static class BarrierList
        {
        public static readonly Barrier[] All =
        {
            // Leg 2, wetlands: mud, a little wider and deeper each time.
            new Barrier { kind = BarrierKind.Mud, x = 1760f, size = 16f, soil = S.Mud },
            new Barrier { kind = BarrierKind.Mud, x = 2270f, size = 28f, soil = S.Mud },
            new Barrier { kind = BarrierKind.Mud, x = 2810f, size = 36f, soil = S.BogMud },
            // Leg 3, foothills: the first real climbs, on loose dirt.
            new Barrier { kind = BarrierKind.Climb, x = 3230f, size = 12f, hard = 15f, soil = S.LooseDirt },
            new Barrier { kind = BarrierKind.Wash, x = 3560f, size = 2.2f, hard = 22f, soil = S.Gravel },
            new Barrier { kind = BarrierKind.Climb, x = 3900f, size = 18f, hard = 18f, soil = S.LooseDirt },
            new Barrier { kind = BarrierKind.Mud, x = 4240f, size = 30f, soil = S.Clay },
            // Leg 4, quarry: loose gravel climbs and broken rock.
            new Barrier { kind = BarrierKind.Climb, x = 4740f, size = 20f, hard = 20f, soil = S.Gravel },
            new Barrier { kind = BarrierKind.Rocks, x = 4950f, size = 35f, hard = 1.5f, soil = S.Rock },
            new Barrier { kind = BarrierKind.Rocks, x = 5470f, size = 45f, hard = 1.8f, soil = S.Rock },
            new Barrier { kind = BarrierKind.Climb, x = 5690f, size = 24f, hard = 22f, soil = S.Gravel },
            // Leg 5, gorge: a bog, a scree climb, a long boulder field.
            new Barrier { kind = BarrierKind.Mud, x = 6270f, size = 42f, soil = S.BogMud },
            new Barrier { kind = BarrierKind.Climb, x = 6520f, size = 22f, hard = 23f, soil = S.Gravel },
            new Barrier { kind = BarrierKind.Rocks, x = 7210f, size = 70f, hard = 3f, soil = S.Rock },
            // Leg 6, dry bench: sand climbs and deep washes.
            new Barrier { kind = BarrierKind.Climb, x = 7740f, size = 24f, hard = 22f, soil = S.Sand },
            new Barrier { kind = BarrierKind.Wash, x = 8310f, size = 4f, hard = 30f, soil = S.Sand },
            new Barrier { kind = BarrierKind.Climb, x = 8530f, size = 26f, hard = 23f, soil = S.Sand },
            new Barrier { kind = BarrierKind.Wash, x = 8790f, size = 4.5f, hard = 32f, soil = S.Sand },
            // Leg 7, alpine meadows: steep wet ground, a deep bog, rock.
            new Barrier { kind = BarrierKind.Climb, x = 9220f, size = 26f, hard = 24f, soil = S.LooseDirt },
            new Barrier { kind = BarrierKind.Mud, x = 9500f, size = 55f, soil = S.BogMud },
            new Barrier { kind = BarrierKind.Rocks, x = 9890f, size = 45f, hard = 3.2f, soil = S.Rock },
            // Leg 8, the pass: everything, steeper, in snow and ice.
            new Barrier { kind = BarrierKind.Climb, x = 10720f, size = 28f, hard = 24f, soil = S.Snow },
            new Barrier { kind = BarrierKind.Rocks, x = 11010f, size = 55f, hard = 2.4f, soil = S.Rock },
            new Barrier { kind = BarrierKind.Climb, x = 11230f, size = 30f, hard = 26f, soil = S.Snow },
            new Barrier { kind = BarrierKind.Mud, x = 11470f, size = 30f, soil = S.Ice },
            new Barrier { kind = BarrierKind.Climb, x = 11620f, size = 32f, hard = 27f, soil = S.Snow },
        };
        }

        /// <summary>The barrier's own x here: its line wanders as it crosses the valley.</summary>
        public static float BarrierX(in Barrier b, float z) => b.x - SandboxLayout.Noise(z / 190f, b.x * 0.01f, 131) * 90f;

        /// <summary>How long a climb's face is (m) at z: short and steep on the hard lines, longer on the easy ones.</summary>
        public static float FaceLength(in Barrier b, float z, float ease)
        {
            float steep = 1.12f + SandboxLayout.Noise(z / 85f, b.x * 0.013f, 132) * 0.8f;      // 0.75 to 1.5 times as steep
            steep = Mathf.Lerp(Mathf.Min(1f, steep), steep, ease);
            return 1.45f * b.size / (Mathf.Tan(b.hard * Mathf.Deg2Rad) * steep);
        }

        /// <summary>Extra height the barriers add at a spot; 'ease' is 0 on a faint track, 1 away from it.</summary>
        static float BarrierHeight(float x, float z, float ease)
        {
            float h = 0f;
            var all = BarrierList.All;
            for (int i = 0; i < all.Length; i++)
            {
                ref readonly var b = ref all[i];
                if (b.kind == BarrierKind.Mud || x < b.x - 120f) continue;
                if (b.kind == BarrierKind.Climb)
                {
                    float back = b.size * 13f;                       // then the ground eases back down to the valley's own slope
                    if (x > b.x + 260f + back) continue;
                    float u = x - BarrierX(b, z), face = FaceLength(b, z, ease);
                    h += b.size * SandboxLayout.Smooth(0f, face, u) * (1f - SandboxLayout.Smooth(face + 50f, face + 50f + back, u));
                }
                else if (b.kind == BarrierKind.Wash)
                {
                    if (x > b.x + 120f) continue;
                    float d = Mathf.Abs(x - BarrierX(b, z)), run = 1.5f * b.size / Mathf.Tan(b.hard * Mathf.Deg2Rad * Mathf.Lerp(0.7f, 1f, ease));
                    h -= b.size * (1f - SandboxLayout.Smooth(4f, 4f + run, d));
                }
                else
                {
                    if (x > b.x + 60f + b.size * 2f) continue;
                    float d = Mathf.Abs(x - BarrierX(b, z));
                    float amount = 1f - SandboxLayout.Smooth(b.size * 0.8f, b.size * 1.2f, d);
                    if (amount <= 0f) continue;
                    float n = SandboxLayout.Noise(x / 7f, z / 7f, 133) + 0.5f * SandboxLayout.Noise(x / 3.5f, z / 3.5f, 134);
                    h += Mathf.Max(0f, n + 0.12f) * b.hard * amount * Mathf.Lerp(0.6f, 1f, ease);
                }
            }
            return h;
        }

        /// <summary>The barrier's ground where you are on it: mud in the belts, loose stuff on the climbs, rock in the gardens.</summary>
        static bool BarrierSoil(float x, float z, float ease, float relief, ref S soil)
        {
            var all = BarrierList.All;
            for (int i = 0; i < all.Length; i++)
            {
                ref readonly var b = ref all[i];
                if (x < b.x - 120f || x > b.x + 260f) continue;
                float u = x - BarrierX(b, z);
                bool on;
                switch (b.kind)
                {
                    case BarrierKind.Mud:
                        // Narrower in places, and the high ground stays dry: going over the top is the way round.
                        float half = b.size * Mathf.Lerp(0.8f, 1f + SandboxLayout.Noise(z / 70f, b.x * 0.017f, 135) * 1.1f, ease);
                        on = Mathf.Abs(u) < half && (relief < 16f + 6f * LegAt(b.x) || ease < 0.2f);
                        break;
                    case BarrierKind.Climb: on = u > -6f && u < FaceLength(b, z, ease) + 6f; break;
                    case BarrierKind.Wash: on = Mathf.Abs(u) < 9f; break;
                    default: on = Mathf.Abs(u) < b.size * 1.1f; break;
                }
                if (on) { soil = b.soil; return true; }
            }
            return false;
        }
    }
}
