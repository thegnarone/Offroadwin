using Offroad.Salvage;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>Everything outdoors in the junkyard: fences, gates, signs, the woodpile, and the junk itself.</summary>
    public static partial class SandboxYard
    {
        const float FrontGate0 = 805f, FrontGate1 = 811f, BackGate0 = 551f, BackGate1 = 557f;

        static void TinFence(YardKit k, Vector2 a, Vector2 b, Vector2 outward)
        {
            Vector2 d = (b - a).normalized; float len = (b - a).magnitude;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 2.6f));
            for (int i = 0; i <= n; i++)
            {
                Vector2 p = a + d * (len * i / n) - outward * 0.1f;
                k.Timber(V(p.x, -0.2f, p.y), V(p.x + k.R(-0.12f, 0.12f), k.R(1.9f, 2.25f), p.y + k.R(-0.12f, 0.12f)), 0.11f, 0.11f, YardKit.Beam);
            }
            foreach (float y in new[] { 0.45f, 1.65f }) { Vector2 p = a - outward * 0.04f, q = b - outward * 0.04f; k.Timber(V(p.x, y, p.y), V(q.x, y + k.R(-0.06f, 0.06f), q.y), 0.05f, 0.09f, YardKit.OldWood); }
            float wave = k.R(0f, 9f);
            k.SheetWall(a, b, outward, 0.03f, s => 2.05f + 0.12f * Mathf.Sin(s * 0.9f + wave) + 0.1f * Mathf.Sin(s * 2.3f), null, 2.2f, 0.07f);
        }

        /// <summary>Posts and slack wire, with the odd sheet wired on where something got through.</summary>
        static void WireFence(YardKit k, Vector2 a, Vector2 b, Vector2 outward)
        {
            Vector2 d = (b - a).normalized; float len = (b - a).magnitude;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 3.2f));
            var tops = new Vector3[n + 1]; var feet = new Vector3[n + 1];
            for (int i = 0; i <= n; i++)
            {
                Vector2 p = a + d * (len * i / n);
                float tip = k.R() < 0.15f ? 0.45f : 0.1f;
                feet[i] = V(p.x, -0.2f, p.y); tops[i] = V(p.x + k.R(-tip, tip), k.R(1.35f, 1.6f), p.y + k.R(-tip, tip));
                k.m.Bar(feet[i], tops[i], k.R(0.1f, 0.14f), YardKit.OldWood);
            }
            for (int i = 0; i < n; i++)
            {
                for (int w = 0; w < 4; w++)
                {
                    if (k.R() < 0.12f) continue;   // snapped
                    float f = 0.32f + w * 0.2f, sag = k.R(0.03f, 0.14f);
                    Vector3 p = Vector3.Lerp(feet[i], tops[i], f), q = Vector3.Lerp(feet[i + 1], tops[i + 1], f), mid = (p + q) * 0.5f + Vector3.down * sag;
                    k.m.Bar(p, mid, 0.011f, YardKit.Wire); k.m.Bar(mid, q, 0.011f, YardKit.Wire);
                }
                if (k.R() > 0.2f) continue;
                Vector3 c = (feet[i] + feet[i + 1]) * 0.5f;
                var face = Quaternion.LookRotation(V(outward.x, 0f, outward.y));
                k.OneSheet(V(c.x + outward.x * 0.1f, 0.05f, c.z + outward.y * 0.1f), face * Quaternion.Euler(k.R(-14f, -4f), 0f, k.R(-6f, 6f)), 0.95f, k.R(1.3f, 1.9f), YardKit.Rust((int)(k.R() * 4f)));
            }
        }

        static void Fences()
        {
            Vector2 P(float x, float z) => new Vector2(x, z);
            Draw("front fence", 5u, k => { TinFence(k, P(X0, Z0), P(FrontGate0 - 0.3f, Z0), Vector2.down); TinFence(k, P(FrontGate1 + 0.3f, Z0), P(X1, Z0), Vector2.down); }, 0.006f);
            Draw("side fences", 6u, k =>
            {
                TinFence(k, P(X0, Z0), P(X0, 546f), Vector2.left); WireFence(k, P(X0, 546f), P(X0, Z1), Vector2.left);
                TinFence(k, P(X1, Z0), P(X1, 530f), Vector2.right); WireFence(k, P(X1, 530f), P(X1, BackGate0), Vector2.right); WireFence(k, P(X1, BackGate1), P(X1, Z1), Vector2.right);
                WireFence(k, P(X0, Z1), P(X1, Z1), Vector2.up);
            }, 0.006f);
            StartSolid("fences");
            Solid(X0, FrontGate0 - 0.2f, Z0 - 0.08f, Z0 + 0.12f, 0f, 2.1f); Solid(FrontGate1 + 0.2f, X1, Z0 - 0.08f, Z0 + 0.12f, 0f, 2.1f);
            Solid(X0 - 0.08f, X0 + 0.12f, Z0, 546f, 0f, 2.1f); Solid(X0 - 0.08f, X0 + 0.08f, 546f, Z1, 0f, 1.3f);
            Solid(X1 - 0.12f, X1 + 0.08f, Z0, 530f, 0f, 2.1f); Solid(X1 - 0.08f, X1 + 0.08f, 530f, BackGate0, 0f, 1.3f); Solid(X1 - 0.08f, X1 + 0.08f, BackGate1, Z1, 0f, 1.3f);
            Solid(X0, X1, Z1 - 0.08f, Z1 + 0.08f, 0f, 1.3f);
            foreach (float x in new[] { FrontGate0 - 0.15f, FrontGate1 + 0.15f }) Solid(x - 0.14f, x + 0.14f, Z0 - 0.14f, Z0 + 0.14f, 0f, 5f);

            // The front gate: two tall posts with a board across. One leaf hangs off its top hinge, the other lies in the weeds.
            Draw("front gate", 7u, k =>
            {
                foreach (float x in new[] { FrontGate0 - 0.15f, FrontGate1 + 0.15f }) k.Timber(V(x, -0.2f, Z0), V(x + k.R(-0.08f, 0.08f), 5.2f, Z0), 0.24f, 0.24f, YardKit.Beam);
                k.Timber(V(FrontGate0 - 0.5f, 4.72f, Z0), V(FrontGate1 + 0.5f, 4.98f, Z0), 0.16f, 0.2f, YardKit.Beam);
                k.Timber(V(FrontGate0 - 0.1f, 4.1f, Z0), V(FrontGate0 + 0.7f, 4.75f, Z0), 0.1f, 0.1f, YardKit.Beam); k.Timber(V(FrontGate1 + 0.1f, 4.1f, Z0), V(FrontGate1 - 0.7f, 4.9f, Z0), 0.1f, 0.1f, YardKit.Beam);
                foreach (float x in new[] { 806.2f, 809.8f }) k.m.Bar(V(x, 4.85f, Z0), V(x + 0.03f, 4.4f, Z0), 0.02f, YardKit.Wire);
            });
            Leaf("gate leaf hanging", V(FrontGate0 + 0.05f, 0.02f, Z0 + 0.1f), Quaternion.Euler(0f, -78f, 0f) * Quaternion.Euler(3f, 0f, -5f));
            Leaf("gate leaf fallen", V(812.2f, 0.1f, Z0 + 4.6f), Quaternion.Euler(0f, 24f, 0f) * Quaternion.Euler(-87f, 0f, 0f));
            Leaf("back gate leaf", V(X1, 0.02f, BackGate0 + 0.1f), Quaternion.Euler(0f, 160f, 0f) * Quaternion.Euler(0f, 0f, -3f));
            Leaf("back gate leaf 2", V(X1 + 0.1f, 0.02f, BackGate1 - 0.1f), Quaternion.Euler(0f, 5f, 0f) * Quaternion.Euler(0f, 0f, -4f));

            var signs = new GameObject("Signs").transform; signs.SetParent(root, false);
            Color rust = new Color(0.3f, 0.12f, 0.06f), cream = new Color(0.66f, 0.6f, 0.46f);
            SandboxTown.Sign(signs, "SCRAP YARD", V(808f, G + 4.02f, Z0 - 0.02f), 4.1f, false, cream, rust).transform.Rotate(0f, 0f, -3f);
            SandboxTown.Sign(signs, "SCRAP YARD", V(808f, G + 4.02f, Z0 + 0.02f), 4.1f, true, cream, rust).transform.Rotate(0f, 0f, 3f);
            SandboxTown.Sign(signs, "SOLD AS SEEN", V(814.6f, G + 1.45f, Z0 - 0.1f), 2.3f, false, new Color(0.62f, 0.06f, 0.04f), new Color(0.82f, 0.8f, 0.72f)).transform.Rotate(0f, 0f, 8f);
            SandboxTown.Sign(signs, "KEEP OUT", V(802.2f, G + 1.5f, Z0 - 0.1f), 1.5f, false, new Color(0.12f, 0.1f, 0.08f), new Color(0.66f, 0.5f, 0.14f)).transform.Rotate(0f, 0f, -5f);
        }

        /// <summary>A pipe-framed gate leaf with wire mesh, 2.9 m wide, its hinge at `at`.</summary>
        static void Leaf(string name, Vector3 at, Quaternion rot)
        {
            var t = Draw("gate leaf", 9u, k =>
            {
                var r = YardKit.Rust(0);
                Vector3 a = V(0f, 0.12f, 0f), b = V(2.85f, 0.12f, 0f), c = V(2.85f, 1.75f, 0f), d = V(0f, 1.75f, 0f);
                foreach (var (p, q) in new[] { (a, b), (b, c), (c, d), (d, a), (a, c), (V(0f, 0.95f, 0f), V(2.85f, 0.95f, 0f)) }) k.m.Bar(p, q, 0.05f, r);
                for (float x = 0.12f; x < 2.8f; x += 0.14f) k.m.Bar(V(x, 0.14f, 0.01f), V(x, 1.73f, 0.01f), 0.007f, YardKit.Wire);
                for (float y = 0.26f; y < 1.7f; y += 0.14f) k.m.Bar(V(0.02f, y, 0.014f), V(2.83f, y, 0.014f), 0.007f, YardKit.Wire);
            });
            t.name = name;
            t.SetPositionAndRotation(at + Vector3.up * G, rot);
            var box = t.gameObject.AddComponent<BoxCollider>();
            box.center = V(1.42f, 0.93f, 0f); box.size = V(2.9f, 1.7f, 0.06f);
        }

        static void YardThings()
        {
            Draw("woodpile", 21u, k =>
            {
                var bark = NatureView.Mat("Trunk"); var cut = NatureView.Mat("DeadWood");
                foreach (float x in new[] { WoodPile.x - 1.9f, WoodPile.x + 1.9f }) k.Timber(V(x, -0.2f, WoodPile.z), V(x + k.R(-0.08f, 0.08f), 1.45f, WoodPile.z), 0.1f, 0.1f, YardKit.Beam);
                for (int r = 0; r < 7; r++)
                    for (int i = 0; i < 19; i++)
                    {
                        float x = WoodPile.x - 1.75f + i * 0.19f + (r % 2) * 0.095f;
                        if (r > 4 && Mathf.Abs(x - WoodPile.x - 0.5f) > 1.25f - (r - 5) * 0.4f) continue;
                        float w = k.R(0.15f, 0.2f), z = WoodPile.z + k.R(-0.05f, 0.05f);
                        k.m.Cyl(V(x, 0.1f + r * 0.165f, z), w, 0.5f, bark, V(90f, 0f, 0f)); k.m.Cyl(V(x, 0.1f + r * 0.165f, z), w * 0.9f, 0.506f, cut, V(90f, 0f, 0f));
                    }
                k.m.Cyl(V(Block.x, 0.2f, Block.z), 0.52f, 0.4f, bark); k.m.Cyl(V(Block.x, 0.2f, Block.z), 0.47f, 0.412f, cut);
                for (int i = 0; i < 14; i++) k.m.Box(V(Block.x + k.R(-1.1f, 1.1f), 0.02f, Block.z + k.R(-1f, 0.9f)), V(0.06f, 0.015f, k.R(0.08f, 0.2f)), cut, V(k.R(-8f, 8f), k.R(0f, 180f), 0f));
            }, 0.006f);
            // The power comes in on a leaning pole.
            Draw("power pole", 22u, k =>
            {
                Vector3 foot = V(798.6f, -0.3f, 529.2f), top = V(798.1f, 7.6f, 529.5f), arm = top + Vector3.down * 0.5f;
                k.m.Bar(foot, top, 0.24f, YardKit.Beam);
                k.Timber(arm + V(-0.2f, 0f, -0.9f), arm + V(0.1f, 0.12f, 0.9f), 0.1f, 0.12f, YardKit.Beam);
                foreach (float s in new[] { -0.75f, 0.75f }) k.m.Cyl(arm + V(0f, 0.16f, s), 0.07f, 0.14f, YardKit.Trim);
                void Cable(Vector3 a, Vector3 b, float sag)
                {
                    Vector3 was = a;
                    for (int i = 1; i <= 12; i++) { float f = i / 12f; Vector3 p = Vector3.Lerp(a, b, f) + Vector3.down * (sag * 4f * f * (1f - f)); k.m.Bar(was, p, 0.018f, YardKit.Dark); was = p; }
                }
                Cable(arm + V(0f, 0.2f, 0.75f), V(Mid, 5.5f, GZ0 - 0.05f), 0.6f);
                Cable(V(GX1 + 0.4f, 4.2f, GZ0 + 2f), V(834.2f, 3.9f, 546.2f), 0.8f);
            }, 0.006f);
            StartSolid("yard things");
            Solid(WoodPile.x - 1.95f, WoodPile.x + 1.95f, WoodPile.z - 0.28f, WoodPile.z + 0.28f, 0f, 1.15f);
            Solid(Block.x - 0.22f, Block.x + 0.22f, Block.z - 0.22f, Block.z + 0.22f, 0f, 0.4f);
            SolidTurned(V(798.4f, 3.6f, 529.35f), V(0.24f, 7.6f, 0.24f), Quaternion.identity);
        }

        // ------------------------------------------------------------ the junk

        /// <summary>Heap numbers (their parts' ids hang on these): the yard's come after every other heap's.</summary>
        const int FirstHeap = 160, FirstPart = ScrapPiles.PileIdBase + 500;

        /// <summary>x, z, what sort (Junk.Themes) and how many things.</summary>
        static readonly Vector4[] Junkheaps =
        {
            new Vector4(800.4f, 515.5f, 0, 9), new Vector4(821f, 513.5f, 3, 10), new Vector4(831.5f, 518.5f, 0, 11), new Vector4(843f, 513.5f, 2, 10), new Vector4(856f, 517f, 1, 11),
            new Vector4(869f, 514.5f, 0, 10), new Vector4(868.5f, 530f, 3, 11), new Vector4(845f, 534f, 2, 9), new Vector4(857f, 537.5f, 0, 11), new Vector4(823f, 540.5f, 3, 10),
            new Vector4(855f, 552f, 1, 10), new Vector4(863f, 565.5f, 2, 10), new Vector4(849f, 566f, 3, 10), new Vector4(812f, 561f, 0, 11), new Vector4(802.5f, 565f, 1, 9),
            new Vector4(826f, 566f, 2, 9), new Vector4(838f, 561f, 3, 10), new Vector4(872f, 566f, 0, 9), new Vector4(850f, 526.5f, 1, 10), new Vector4(862f, 526f, 2, 9), new Vector4(870f, 542f, 1, 9),
        };

        /// <summary>And things just lying where they were dropped: along the fences, behind the garage, across the middle.</summary>
        static readonly (float x0, float z0, float x1, float z1, float wide)[] Dropped =
        {
            (798.6f, 520f, 798.6f, 546f, 1f), (815f, 511f, 842f, 510.5f, 1.6f), (847f, 511f, 873f, 511f, 1.6f), (873f, 518f, 873f, 547f, 1.6f), (799f, 551f, 799f, 571f, 1.5f), (806f, 570.5f, 831f, 571f, 1.6f),
            (834f, 570.5f, 870f, 570.5f, 1.6f), (847f, 521f, 868f, 523f, 2f), (847f, 545f, 870f, 547f, 2f), (804f, 551.5f, 823f, 555f, 1.6f), (834f, 532f, 852f, 530f, 2f), (846f, 558f, 866f, 561f, 2f),
        };

        /// <summary>Not much good, but enough between them for something with four wheels. Each lies by a heap (which, and where round it).</summary>
        static readonly (string part, int heap, float round, float condition)[] Useful =
        {
            (PartIds.MicroFrontAxle, 2, 200f, 0.38f), (PartIds.MicroRearAxle, 7, 130f, 0.4f), (PartIds.MicroEngine, 8, 235f, 0.3f), (PartIds.BucketSeat, 3, 20f, 0.35f), (PartIds.TankSmall, 0, 40f, 0.5f),
            (PartIds.MicroWheel, 1, 60f, 0.4f), (PartIds.MicroWheel, 4, 330f, 0.35f), (PartIds.MicroWheel, 13, 180f, 0.45f), (PartIds.MicroWheel, 10, 250f, 0.3f), (PartIds.MicroWheel, 12, 200f, 0.25f), (PartIds.SpringsStock, 5, 310f, 0.35f),
        };

        /// <summary>Light enough to shift by hand: it's all that's between you and the garage door.</summary>
        static readonly string[] InTheWay = { Junk.Tyre, Junk.Planks, Junk.Door, Junk.Hood, Junk.Tyre, Junk.Exhaust, Junk.Sheet };

        /// <summary>All the loose things in the yard, the same on every PC.</summary>
        public static void EnsureJunk()
        {
            if (GameObject.Find("Yard junk") != null || float.IsNaN(ScrapPiles.Ground(new Vector2(Mid, 520f)).y)) return;
            new GameObject("Yard junk");
            for (int i = 0; i < Junkheaps.Length; i++)
                Heaps.Make("Yard heap", ScrapPiles.Ground(new Vector2(Junkheaps[i].x, Junkheaps[i].y)), i * 67f, FirstHeap + i, Junk.Themes[(int)Junkheaps[i].z], (int)Junkheaps[i].w);
            for (int i = 0; i < Useful.Length; i++)
            {
                var u = Useful[i]; var h = Junkheaps[u.heap];
                float a = u.round * Mathf.Deg2Rad;
                ScrapPiles.LayDown(u.part, ScrapPiles.Ground(new Vector2(h.x + Mathf.Sin(a) * 2.7f, h.y + Mathf.Cos(a) * 2.7f)), u.round + 70f, u.condition, FirstPart + i);
            }
            for (int i = 0; i < Dropped.Length; i++)
            {
                var d = Dropped[i]; var from = Junk.Themes[i % Junk.Themes.Length];
                var items = new string[10];
                for (int k = 0; k < items.Length; k++) items[k] = from[(k * 5 + i) % from.Length];
                Heaps.Strew(V(d.x0, 0f, d.z0), V(d.x1, 0f, d.z1), d.wide, FirstHeap + Junkheaps.Length + 1 + i, items);
            }
            Heaps.Strew(V(805.4f, 0f, 529.6f), V(810.8f, 0f, 529.6f), 0.8f, FirstHeap + Junkheaps.Length, InTheWay);
        }
    }
}
