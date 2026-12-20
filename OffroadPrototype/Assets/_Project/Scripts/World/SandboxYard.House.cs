using UnityEngine;

namespace Offroad.World
{
    /// <summary>The little house: one room, a porch, a stove, a bed, a radio, and shelves with almost nothing on them yet.</summary>
    public static partial class SandboxYard
    {
        const float HX0 = 834f, HX1 = 843f, HZ0 = 546f, HZ1 = 552.5f, HFloor = 0.35f, HWall = 2.95f, HRidge = 4.9f, HMid = (HZ0 + HZ1) * 0.5f, PorchZ = 543.6f;

        /// <summary>A plain wall with holes: drawn if there's a kit, solid if there isn't. `along` is true for walls running along x.</summary>
        static void InnerWall(YardKit k, bool along, float at, float thick, float from, float to, params YardKit.Hole[] holes)
        {
            float a0 = Mathf.Min(at, at + thick), a1 = Mathf.Max(at, at + thick);
            void B(float s0, float s1, float y0, float y1)
            {
                if (s1 - s0 < 0.02f || y1 - y0 < 0.02f) return;
                if (k != null && along) k.Block(s0, s1, a0, a1, y0, y1, YardKit.Plaster);
                else if (k != null) k.Block(a0, a1, s0, s1, y0, y1, YardKit.Plaster);
                else if (along) Solid(s0, s1, a0, a1, y0, y1);
                else Solid(a0, a1, s0, s1, y0, y1);
            }
            float s = from;
            foreach (var h in holes)
            {
                B(s, h.s0, HFloor, HWall); B(h.s0, h.s1, HFloor, h.y0); B(h.s0, h.s1, h.y1, HWall);
                s = h.s1;
            }
            B(s, to, HFloor, HWall);
        }

        static readonly YardKit.Hole Way = new YardKit.Hole(837.9f, 838.9f, HFloor, 2.42f), FrontLeft = new YardKit.Hole(835f, 836.5f, 1.2f, 2.3f), FrontRight = new YardKit.Hole(840.3f, 841.8f, 1.2f, 2.3f),
                                     BackWindow = new YardKit.Hole(837.2f, 838.6f, 1.25f, 2.25f), SideWindow = new YardKit.Hole(548.6f, 549.9f, 1.25f, 2.25f);

        static void InnerWalls(YardKit k)
        {
            InnerWall(k, true, HZ0, 0.12f, HX0, HX1, FrontLeft, Way, FrontRight);
            InnerWall(k, true, HZ1, -0.12f, HX0, HX1, BackWindow);
            InnerWall(k, false, HX0, 0.12f, HZ0, HZ1, SideWindow);
            InnerWall(k, false, HX1, -0.12f, HZ0, HZ1, SideWindow);
        }

        static void House()
        {
            Draw("house", 119u, k => { HouseWalls(k); HouseRoof(k); Porch(k); Furniture(k); }, 0.003f);
            StartSolid("house");
            InnerWalls(null);
            Solid(HX0, HX1, PorchZ, HZ1, 0f, HFloor); Solid(837.4f, 839.4f, PorchZ - 0.36f, PorchZ, 0f, 0.17f);
            Solid(HX0, HX1, HZ0, HZ1, HWall, HWall + 0.1f);
            foreach (float s in new[] { -1f, 1f }) SolidTurned(V(838.5f, 3.95f, HMid + s * 1.82f), V(9.7f, 0.08f, 4.25f), Quaternion.Euler(s * 31f, 0f, 0f));
            foreach (float x in PorchPosts) Solid(x - 0.06f, x + 0.06f, PorchZ + 0.06f, PorchZ + 0.18f, HFloor, 2.4f);
            Solid(HX0, 837f, PorchZ + 0.08f, PorchZ + 0.16f, HFloor, 1.24f); Solid(839.8f, HX1, PorchZ + 0.08f, PorchZ + 0.16f, HFloor, 1.24f);
            Solid(834.25f, 835.45f, 550.1f, 552.3f, HFloor, 0.85f); Solid(836.1f, 837.1f, 551.75f, 552.35f, HFloor, 1.05f); Solid(841.1f, 842.6f, 546.8f, 547.8f, HFloor, 1.1f); Solid(841.4f, 842.1f, 549.8f, 550.5f, HFloor, 1.3f);
            LampWake.On(Lamp(root, V(838.5f, 2.2f, 549.4f), 420000f, 9f, new Color(1f, 0.8f, 0.55f)));
        }

        static void HouseWalls(YardKit k)
        {
            Material old = YardKit.OldWood, trim = YardKit.Trim;
            Vector2 P(float x, float z) => new Vector2(x, z);
            // Brick piers, sills and a board floor.
            foreach (float x in new[] { HX0 + 0.2f, 837f, 840f, HX1 - 0.2f }) foreach (float z in new[] { PorchZ + 0.2f, HZ0 + 0.2f, HMid, HZ1 - 0.2f }) k.Block(x - 0.2f, x + 0.2f, z - 0.2f, z + 0.2f, -0.1f, 0.2f, YardKit.Brick);
            k.Block(HX0, HX1, HZ0, HZ1, 0.18f, HFloor - 0.02f, YardKit.Beam);
            for (float z = HZ0 + 0.1f; z < HZ1 - 0.1f; z += 0.18f) k.Block(HX0 + 0.1f, HX1 - 0.1f, z, z + 0.172f, HFloor - 0.04f, HFloor + k.R(-0.004f, 0.004f), old);
            InnerWalls(k);
            k.Block(HX0 + 0.05f, HX1 - 0.05f, HZ0 + 0.05f, HZ1 - 0.05f, HWall - 0.02f, HWall + 0.03f, YardKit.Plaster);

            // Weatherboards all round, up into the gables.
            YardKit.Hole H(YardKit.Hole h, float from) => new YardKit.Hole(h.s0 - from, h.s1 - from, h.y0, h.y1);
            k.Boards(P(HX0, HZ0), P(HX1, HZ0), Vector2.down, 0.2f, HWall, null, H(FrontLeft, HX0), H(Way, HX0), H(FrontRight, HX0));
            k.Boards(P(HX0, HZ1), P(HX1, HZ1), Vector2.up, 0.2f, HWall, null, H(BackWindow, HX0));
            Vector2 Gable(float y) { float inset = Mathf.Max(0f, (y - HWall) / (HRidge - HWall)) * (HZ1 - HZ0) * 0.5f; return new Vector2(inset, HZ1 - HZ0 - inset); }
            k.Boards(P(HX0, HZ0), P(HX0, HZ1), Vector2.left, 0.2f, HRidge - 0.15f, Gable, H(SideWindow, HZ0));
            k.Boards(P(HX1, HZ0), P(HX1, HZ1), Vector2.right, 0.2f, HRidge - 0.15f, Gable, H(SideWindow, HZ0));
            foreach (float x in new[] { HX0, HX1 }) foreach (float z in new[] { HZ0, HZ1 }) k.Timber(V(x, 0.18f, z), V(x, HWall, z), 0.13f, 0.13f, trim);

            void Win(YardKit.Hole h, bool alongX, float at, Vector2 outward, YardKit.Pane p)
            {
                float s = (h.s0 + h.s1) * 0.5f, y = (h.y0 + h.y1) * 0.5f;
                k.Window(alongX ? V(s, y, at + outward.y * 0.03f) : V(at + outward.x * 0.03f, y, s), outward, h.s1 - h.s0, h.y1 - h.y0, p, trim);
            }
            Win(FrontLeft, true, HZ0, Vector2.down, YardKit.Pane.Whole); Win(FrontRight, true, HZ0, Vector2.down, YardKit.Pane.Broken); Win(BackWindow, true, HZ1, Vector2.up, YardKit.Pane.Whole);
            Win(SideWindow, false, HX0, Vector2.left, YardKit.Pane.Whole); Win(SideWindow, false, HX1, Vector2.right, YardKit.Pane.Boarded);

            // The door, standing open.
            foreach (float x in new[] { Way.s0 - 0.05f, Way.s1 + 0.05f }) k.Timber(V(x, HFloor, HZ0 - 0.03f), V(x, Way.y1 + 0.05f, HZ0 - 0.03f), 0.1f, 0.07f, trim);
            k.Timber(V(Way.s0 - 0.12f, Way.y1 + 0.05f, HZ0 - 0.03f), V(Way.s1 + 0.12f, Way.y1 + 0.05f, HZ0 - 0.03f), 0.07f, 0.12f, trim);
            var door = Surfaces.Worn("Yard house door", new Color(0.2f, 0.31f, 0.3f), 0.2f, 0f, Surfaces.Bump.Bark, 0.22f);
            var swing = Quaternion.Euler(0f, -72f, 0f);
            Vector3 hinge = V(Way.s0 + 0.02f, HFloor + 0.01f, HZ0 + 0.14f);
            void D(Vector3 c, Vector3 size, Material mat) => k.m.Box(hinge + swing * c, size, mat, swing.eulerAngles);
            D(V(0.48f, 1.02f, 0f), V(0.95f, 2.04f, 0.035f), door);
            foreach (float y in new[] { 0.5f, 1.45f }) D(V(0.48f, y, 0f), V(0.68f, 0.72f, 0.05f), door);
            D(V(0.88f, 1f, 0f), V(0.05f, 0.05f, 0.14f), YardKit.Rust(1));
        }

        /// <summary>Shingles, rafter ends showing, barge boards and a brick chimney.</summary>
        static void HouseRoof(YardKit k)
        {
            const float Out = 0.4f;
            float eaveY = HWall - Out * (HRidge - HWall) / (HMid - HZ0) + 0.06f;
            k.Shingles(V(HX0 - 0.35f, eaveY, HZ0 - Out), V(HX1 + 0.35f, eaveY, HZ0 - Out), V(0f, HRidge + 0.06f - eaveY, HMid - HZ0 + Out), 0.03f);
            k.Shingles(V(HX0 - 0.35f, eaveY, HZ1 + Out), V(HX1 + 0.35f, eaveY, HZ1 + Out), V(0f, HRidge + 0.06f - eaveY, HMid - HZ1 - Out), 0.05f);
            foreach (float s in new[] { -1f, 1f })
            {
                float eaveZ = HMid + s * (HMid - HZ0 + Out);
                for (float x = HX0; x <= HX1 + 0.01f; x += 0.75f) k.Timber(V(x, eaveY - 0.1f, eaveZ - s * 0.03f), V(x, HWall + 0.02f, HMid + s * (HMid - HZ0 - 0.2f)), 0.05f, 0.09f, YardKit.Beam);
                foreach (float x in new[] { HX0 - 0.36f, HX1 + 0.36f }) k.Timber(V(x, eaveY - 0.05f, eaveZ), V(x, HRidge + 0.02f, HMid), 0.03f, 0.18f, YardKit.Trim);
                k.m.Box(V((HX0 + HX1) * 0.5f, HRidge + 0.075f, HMid + s * 0.1f), V(HX1 - HX0 + 0.7f, 0.02f, 0.24f), YardKit.Rust(0), V(s * 31f, 0f, 0f));
            }
            k.Block(841.4f, 842.1f, 549.8f, 550.5f, 3.4f, 5.75f, YardKit.Brick); k.Block(841.33f, 842.17f, 549.73f, 550.57f, 5.5f, 5.62f, YardKit.Brick);
            k.m.Cyl(V(841.75f, 5.95f, 550.15f), 0.2f, 0.45f, YardKit.Rust(0));
        }

        static readonly float[] PorchPosts = { HX0 + 0.08f, 836.95f, 839.85f, HX1 - 0.08f };

        /// <summary>Boards, four posts, a rail with gaps in it, and a tin roof that sags in the middle.</summary>
        static void Porch(YardKit k)
        {
            Material old = YardKit.OldWood, trim = YardKit.Trim;
            int n = 0;
            for (float x = HX0; x < HX1 - 0.05f; x += 0.17f) if (++n != 37) k.Block(x, x + 0.16f, PorchZ + k.R(-0.04f, 0.02f), HZ0, HFloor - 0.04f, HFloor + k.R(-0.006f, 0.006f), old);
            k.Timber(V(HX0, 0.24f, PorchZ + 0.08f), V(HX1, 0.24f, PorchZ + 0.08f), 0.08f, 0.14f, YardKit.Beam);
            const float Z = PorchZ + 0.12f;
            foreach (float x in PorchPosts) { k.Timber(V(x, HFloor, Z), V(x, 2.42f, Z), 0.1f, 0.1f, trim); k.Timber(V(x, 2.1f, Z), V(x + (x < 838f ? 0.3f : -0.3f), 2.4f, Z), 0.05f, 0.06f, trim); }
            k.Timber(V(HX0 - 0.1f, 2.48f, Z), V(838.4f, 2.41f, Z), 0.09f, 0.14f, trim); k.Timber(V(838.4f, 2.41f, Z), V(HX1 + 0.1f, 2.48f, Z), 0.09f, 0.14f, trim);
            for (int side = 0; side < 4; side += 2)
            {
                float a = PorchPosts[side], b = PorchPosts[side + 1];
                k.Timber(V(a, 1.2f, Z), V(b, 1.2f, Z), 0.05f, 0.07f, trim); k.Timber(V(a, 0.55f, Z), V(b, 0.55f, Z), 0.04f, 0.06f, trim);
                for (float x = a + 0.18f; x < b - 0.1f; x += 0.2f) if (k.R() > 0.14f) k.Timber(V(x, 0.55f, Z), V(x + k.R(-0.02f, 0.02f), 1.2f, Z), 0.03f, 0.03f, trim);
            }
            Vector3 up = V(0f, 0.42f, HZ0 - PorchZ + 0.18f);
            k.SheetRoof(V(HX0 - 0.25f, 2.56f, PorchZ - 0.2f), V(838.5f, 2.49f, PorchZ - 0.2f), up); k.SheetRoof(V(838.5f, 2.49f, PorchZ - 0.2f), V(HX1 + 0.25f, 2.56f, PorchZ - 0.2f), up);
            k.Gutter(V(HX0 - 0.25f, 2.5f, PorchZ - 0.27f), V(HX1 + 0.25f, 2.48f, PorchZ - 0.27f), 0.04f, 0.5f, YardKit.Galv);
            k.Block(837.4f, 839.4f, PorchZ - 0.36f, PorchZ - 0.02f, 0f, 0.17f, old);
        }

        static void Furniture(YardKit k)
        {
            var m = k.m;
            const float F = HFloor;
            Material old = YardKit.OldWood, black = YardKit.Dark;
            var cloth = Surfaces.Worn("Yard mattress", new Color(0.56f, 0.52f, 0.43f), 0.05f, 0f, Surfaces.Bump.Grime, 0.9f); var blanket = Surfaces.Worn("Yard blanket", new Color(0.36f, 0.12f, 0.1f), 0.04f, 0f, Surfaces.Bump.Grime, 1f);
            var paper = Surfaces.Worn("Yard map", new Color(0.72f, 0.66f, 0.48f), 0.1f, 0f, Surfaces.Bump.Grime, 0.2f); var ink = Surfaces.Worn("Yard map ink", new Color(0.3f, 0.36f, 0.25f), 0.1f, 0f, Surfaces.Bump.Grime, 0.2f);
            // The bed: iron ends, a thin mattress, a blanket nobody folded.
            foreach (float z in new[] { 550.15f, 552.28f })
            {
                float h = z > 551f ? 0.95f : 0.7f;
                foreach (float x in new[] { 834.3f, 835.4f }) m.Bar(V(x, F, z), V(x, F + h, z), 0.04f, black);
                m.Bar(V(834.3f, F + h, z), V(835.4f, F + h, z), 0.04f, black);
                for (float x = 834.5f; x < 835.3f; x += 0.18f) m.Bar(V(x, F + 0.3f, z), V(x, F + h, z), 0.018f, black);
            }
            k.Block(834.32f, 835.38f, 550.17f, 552.26f, F + 0.28f, F + 0.46f, cloth);
            m.Box(V(834.85f, F + 0.52f, 551.98f), V(0.62f, 0.12f, 0.36f), cloth, V(4f, 7f, 2f));
            m.Box(V(834.86f, F + 0.485f, 550.85f), V(1.12f, 0.05f, 1.25f), blanket, V(0f, 3f, 1f)); m.Box(V(835.43f, F + 0.35f, 550.8f), V(0.03f, 0.28f, 1.1f), blanket, V(0f, 3f, 4f)); m.Box(V(834.9f, F + 0.53f, 551.45f), V(1.1f, 0.06f, 0.22f), blanket, V(0f, -4f, 0f));

            void Table(float x0, float x1, float z0, float z1, float top)
            {
                k.Block(x0, x1, z0, z1, top - 0.04f, top, old);
                foreach (float x in new[] { x0 + 0.05f, x1 - 0.05f }) foreach (float z in new[] { z0 + 0.05f, z1 - 0.05f }) k.Timber(V(x, F, z), V(x, top - 0.04f, z), 0.05f, 0.05f, YardKit.Beam);
            }
            // The CB radio on its little table: the aerial goes up the wall.
            Table(836.1f, 837.1f, 551.75f, 552.35f, F + 0.7f);
            float ry = F + 0.7f;
            m.Box(V(836.6f, ry + 0.11f, 552.1f), V(0.42f, 0.2f, 0.28f), black); m.Box(V(836.6f, ry + 0.11f, 551.955f), V(0.38f, 0.16f, 0.01f), YardKit.Galv);
            m.Box(V(836.5f, ry + 0.14f, 551.948f), V(0.14f, 0.06f, 0.008f), Surfaces.Worn("Yard radio dial", new Color(0.95f, 0.6f, 0.2f), 0.6f, 0f, Surfaces.Bump.Grime, 0.1f));
            foreach (float x in new[] { 836.66f, 836.73f, 836.8f }) m.Cyl(V(x, ry + 0.12f, 551.94f), 0.035f, 0.03f, black, V(90f, 0f, 0f));
            m.Box(V(836.28f, ry + 0.04f, 551.95f), V(0.07f, 0.06f, 0.1f), black, V(0f, 30f, 0f));
            m.Bar(V(836.78f, ry + 0.2f, 552.2f), V(836.9f, HWall, 552.36f), 0.012f, black);

            // The map table by the front window: the valley, folded too many times, with rings in pencil and a cold coffee.
            Table(841.1f, 842.6f, 546.8f, 547.8f, F + 0.75f);
            float my = F + 0.752f;
            m.Box(V(841.85f, my, 547.3f), V(1.2f, 0.004f, 0.8f), paper, V(0f, 4f, 0f));
            Vector3 was = V(841.32f, my + 0.004f, 547.28f);
            for (int i = 1; i <= 10; i++)
            {
                Vector3 p = V(841.32f + i * 0.105f, my + 0.004f, 547.28f + 0.09f * Mathf.Sin(i * 1.3f));
                m.Box((was + p) * 0.5f, V((p - was).magnitude + 0.01f, 0.002f, 0.016f), ink, Quaternion.FromToRotation(Vector3.right, p - was).eulerAngles);
                was = p;
            }
            foreach (var (x, z) in new[] { (841.5f, 547.45f), (841.95f, 547.15f), (842.25f, 547.5f) })
                m.Turned(V(x, my + 0.003f, z), blanket, Vector3.zero, new Vector2(0.03f, 0f), new Vector2(0.036f, 0f), new Vector2(0.036f, 0.002f), new Vector2(0.03f, 0.002f), new Vector2(0.03f, 0f));
            m.Turned(V(842.42f, my, 546.98f), YardKit.Trim, Vector3.zero, new Vector2(0f, 0f), new Vector2(0.04f, 0f), new Vector2(0.042f, 0.09f), new Vector2(0.036f, 0.09f), new Vector2(0.034f, 0.012f), new Vector2(0f, 0.012f));

            // A stove in the corner, its pipe up through the ceiling, and the shelves where trophies will go.
            m.Cyl(V(841.75f, F + 0.5f, 550.15f), 0.52f, 0.8f, black); m.Cyl(V(841.75f, F + 0.92f, 550.15f), 0.58f, 0.04f, black); m.Box(V(841.49f, F + 0.45f, 550.15f), V(0.04f, 0.24f, 0.26f), YardKit.Rust(0));
            m.Cyl(V(841.75f, (F + 0.9f + HWall) * 0.5f, 550.15f), 0.16f, HWall - F - 0.9f, black);
            for (int s = 0; s < 2; s++)
            {
                float y = 1.5f + s * 0.45f;
                k.Block(839.1f, 841.1f, 552.12f, 552.38f, y, y + 0.03f, old);
                foreach (float x in new[] { 839.3f, 840.9f }) k.Timber(V(x, y, 552.16f), V(x, y - 0.16f, 552.36f), 0.03f, 0.03f, YardKit.Beam);
            }
            m.Cyl(V(839.6f, 1.71f, 552.3f), 0.34f, 0.04f, YardKit.Galv, V(80f, 0f, 0f));   // one hubcap. It's a start.
            m.Bar(V(838.5f, HWall, 549.4f), V(838.5f, 2.72f, 549.4f), 0.012f, black); m.Cyl(V(838.5f, 2.68f, 549.4f), 0.09f, 0.1f, Offroad.Vehicle.Parts.PartMaterials.Lamp);
        }
    }
}
