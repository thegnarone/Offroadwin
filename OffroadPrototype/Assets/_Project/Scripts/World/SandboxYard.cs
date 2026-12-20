using System;
using System.Collections.Generic;
using Offroad.Salvage;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// The junkyard on the east road that you bought without looking at it: a one-bay tin garage with a hole in the roof, a
    /// clapboard house, a fence that has given up in places, and junk over everything. In the game you start from nothing
    /// it's home; on the other maps it's just the dump down the road. Built the same way on every PC.
    ///
    /// The garage is laid out like the one in town (SandboxTown), ShiftX and ShiftZ metres away, so the lift, bench, stand
    /// and pad code works in either.
    /// </summary>
    public static partial class SandboxYard
    {
        const float G = SandboxLayout.Base;
        const float X0 = SandboxLayout.YardX0, X1 = SandboxLayout.YardX1, Z0 = SandboxLayout.YardZ0, Z1 = SandboxLayout.YardZ1;

        public const float ShiftX = 150f, ShiftZ = 16f;
        /// <summary>The garage's walls.</summary>
        public const float GX0 = 802f, GX1 = 818f, GZ0 = 532f, GZ1 = 548f;
        const float Mid = 810f, Eave = 3.9f, Ridge = 6.2f, DoorX0 = 805.5f, DoorX1 = 810.5f, DoorH = 3.6f;

        public static readonly Rect Floor = Rect.MinMaxRect(GX0 + 0.3f, GZ0 + 0.3f, GX1 - 0.3f, GZ1 - 0.3f);
        /// <summary>Where the build stand waits, beside the lift, and where a second one goes once there's a second bay.</summary>
        public static readonly Vector3 Stand = new Vector3(814.6f, 0f, 541f), SecondStand = new Vector3(822.6f, 0f, 541f);
        /// <summary>The ground the second bay goes on: it has to be clear of junk first.</summary>
        public static readonly Rect SecondBay = Rect.MinMaxRect(818.2f, 533.5f, 827f, 547.5f);
        /// <summary>Where a new game starts: on the road, looking in through the gate.</summary>
        public static readonly Vector3 Arrive = new Vector3(808f, 0f, 503.5f);
        /// <summary>Things that don't fit where they were wait in a row across the yard.</summary>
        public static Vector3 Row(int k) => new Vector3(822f + 4.5f * k, 0f, 526f);

        // Where the things you can use are (Offroad.Yard).
        public static readonly Vector3 GrinderAt = new Vector3(824.3f, G, 527.5f), Bed = new Vector3(834.95f, G + 0.8f, 551.2f), Radio = new Vector3(836.7f, G + 1.2f, 552.05f), MapTable = new Vector3(841.7f, G + 1.15f, 547.3f);
        public static readonly Vector3 WoodPile = new Vector3(827.3f, G, 552f), Block = new Vector3(828.6f, G, 549.4f);

        static Transform root;
        static Transform solid;

        public static void Build(Transform parent)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            root = new GameObject("Junkyard").transform;
            root.SetParent(parent, false);
            Garage();
            House();
            Fences();
            YardThings();
            if (SandboxTown.AtYard) Grinder.Build(root, GrinderAt, onPosts: true);
            Debug.Log($"[Yard] built in {clock.ElapsedMilliseconds} ms");
        }

        public static void RegisterPlaces()
        {
            const string yard = "Junkyard (east of town)";
            MapPoints.AddTeleport(yard, "Front gate", 808f, 503.5f, 0f);
            MapPoints.AddTeleport(yard, "Garage door", 808f, 526f, 0f);
            MapPoints.AddTeleport(yard, "House", 838.4f, 540f, 0f);
            MapPoints.AddTeleport(yard, "Back gate", 880f, 554f, 270f);
            MapPoints.AddArea("Junkyard", "Run down, forgotten, and full of junk.", X0, Z0, X1, Z1, 1);
        }

        // ------------------------------------------------------------ helpers

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>One building's worth of shapes, drawn on the map with the ground at height 0.</summary>
        static Transform Draw(string name, uint seed, Action<YardKit> draw, float hideAt = 0.004f)
        {
            var g = ItemMesh.Make("Yard: " + name, m => draw(new YardKit(m, seed)));
            g.transform.SetParent(root, false);
            g.transform.position = Vector3.up * G;
            if (hideAt > 0f) ItemMesh.HideFarAway(g, hideAt);
            return g.transform;
        }

        static void StartSolid(string name) { solid = new GameObject("Solid: " + name).transform; solid.SetParent(root, false); }

        static BoxCollider Solid(float x0, float x1, float z0, float z1, float y0, float y1)
        {
            var c = solid.gameObject.AddComponent<BoxCollider>();
            c.center = new Vector3((x0 + x1) * 0.5f, G + (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
            c.size = new Vector3(Mathf.Abs(x1 - x0), y1 - y0, Mathf.Abs(z1 - z0));
            return c;
        }

        /// <summary>A solid box at an angle.</summary>
        static void SolidTurned(Vector3 c, Vector3 size, Quaternion rot)
        {
            var g = new GameObject("Solid");
            g.transform.SetParent(solid, false);
            g.transform.SetPositionAndRotation(c + Vector3.up * G, rot);
            g.AddComponent<BoxCollider>().size = size;
        }

        static Light Lamp(Transform parent, Vector3 at, float lumens, float range, Color c)
        {
            var l = new GameObject("Lamp").AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.transform.position = at + Vector3.up * G;
            l.type = LightType.Point; l.color = c; l.range = range; l.shadows = LightShadows.None;
            l.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
            l.intensity = lumens;   // the camera is set for daylight, so lamps have to be very bright to show
            return l;
        }

        // ------------------------------------------------------------ the garage

        static float RoofAt(float x) => Eave + (Ridge - Eave) * (1f - Mathf.Abs(x - Mid) / (GX1 - Mid));

        /// <summary>Sheets missing from the west side of the roof (over the lift) and the east.</summary>
        static bool WestGap(int i, int row) => row == 1 && i >= 7 && i <= 9 || row == 0 && i == 8;
        static bool EastGap(int i, int row) => row == 0 && (i == 15 || i == 16) || row == 1 && i == 4;

        static readonly Vector3 WestEave0 = V(GX0 - 0.35f, 3.87f, GZ0 - 0.5f), WestEave1 = V(GX0 - 0.35f, 3.87f, GZ1 + 0.5f), EastEave0 = V(GX1 + 0.35f, 3.87f, GZ0 - 0.5f), EastEave1 = V(GX1 + 0.35f, 3.87f, GZ1 + 0.5f);
        static readonly Vector3 WestUp = V(Mid - GX0 + 0.35f, Ridge - 3.87f + 0.06f, 0f), EastUp = V(Mid - GX1 - 0.35f, Ridge - 3.87f + 0.06f, 0f);

        /// <summary>A tin wall with windows in it: each is from, to (along the wall), bottom, top.</summary>
        static void TinWall(YardKit k, Vector2 a, Vector2 b, Vector2 outward, Func<float, float> top, params Vector4[] windows)
        {
            Vector2 d = (b - a).normalized;
            float s = 0f, len = (b - a).magnitude;
            void Piece(float s0, float s1, float y0, Func<float, float> t) { if (s1 - s0 > 0.05f) k.SheetWall(a + d * s0, a + d * s1, outward, y0, u => t(s0 + u)); }
            foreach (var w in windows)
            {
                Piece(s, w.x, 0.02f, top);
                Piece(w.x, w.y, 0.02f, _ => w.z);
                Piece(w.x, w.y, w.w, top);
                s = w.y;
            }
            Piece(s, len, 0.02f, top);
        }

        static void Garage()
        {
            Draw("garage", 811u, k => { GarageFrame(k); GarageSkin(k); GarageInside(k); }, 0.003f);
            Door();
            StartSolid("garage");
            Solid(GX0, GX0 + 0.2f, GZ0, GZ1, 0f, Eave); Solid(GX1 - 0.2f, GX1, GZ0, GZ1, 0f, Eave);
            Solid(GX0, GX1, GZ1 - 0.2f, GZ1, 0f, Ridge);
            Solid(GX0, DoorX0, GZ0, GZ0 + 0.2f, 0f, Eave); Solid(DoorX1, GX1, GZ0, GZ0 + 0.2f, 0f, Eave); Solid(DoorX0, DoorX1, GZ0, GZ0 + 0.2f, DoorH, Ridge);
            Solid(803f, 807f, 545.5f, 547.5f, 0f, 1f); Solid(817f, 817.8f, 543.3f, 547.3f, 0f, 2.2f);
            foreach (float s in new[] { -1f, 1f }) Solid(808f + s * 2.25f - 0.14f, 808f + s * 2.25f + 0.14f, 539.84f, 540.16f, 0f, 3.1f);
            foreach (float s in new[] { -1f, 1f }) SolidTurned(V(Mid + s * 4.1f, (Eave + Ridge) * 0.5f + 0.02f, 540f), V(8.7f, 0.05f, 17f), Quaternion.Euler(0f, 0f, -s * 16f));
            Solid(800.3f, 805.2f, GZ0 - 0.24f, GZ0 - 0.1f, 0f, 3.7f);

            var sign = new GameObject("Parts in").transform; sign.SetParent(root, false);
            SandboxTown.Sign(sign, "PARTS IN", V(815.6f, G + 2.4f, GZ0 - 0.07f), 2.6f, false, new Color(0.16f, 0.12f, 0.06f), new Color(0.72f, 0.55f, 0.16f)).transform.Rotate(0f, 0f, 2.5f);
        }

        /// <summary>The slab, and the posts, trusses and purlins, all of it bare inside.</summary>
        static void GarageFrame(YardKit k)
        {
            var m = k.m;
            Material beam = YardKit.Beam, old = YardKit.OldWood;
            k.Block(GX0 - 0.2f, GX1 + 0.2f, GZ0 - 0.7f, GZ1 + 0.2f, -0.12f, 0.02f, YardKit.Concrete);
            foreach (var (x, z, r) in new[] { (807.6f, 538.4f, 0.9f), (808.5f, 541.2f, 0.6f), (813.5f, 537.5f, 0.7f), (815f, 543.4f, 0.45f), (805f, 535.5f, 0.5f) })
                for (int i = 0; i < 3; i++) m.Cyl(V(x + k.R(-0.4f, 0.4f) * r, 0.0215f + i * 0.0007f, z + k.R(-0.4f, 0.4f) * r), r * k.R(0.7f, 1.5f), 0.002f, YardKit.Dark);
            for (int i = 0; i < 6; i++)   // cracks
            {
                Vector3 p = V(k.R(803f, 816f), 0.0216f, k.R(534f, 545f));
                for (int j = 0; j < 7; j++) { Vector3 q = p + V(k.R(-0.5f, 0.5f), 0f, k.R(0.15f, 0.5f)); k.Timber(p, q, 0.012f, 0.003f, YardKit.Dark); p = q; }
            }
            foreach (float z in new[] { GZ0 + 0.16f, 536f, 540f, 544f, GZ1 - 0.16f })
            {
                bool end = z < GZ0 + 1f || z > GZ1 - 1f;
                foreach (float x in new[] { GX0 + 0.17f, GX1 - 0.17f }) k.Timber(V(x, 0f, z), V(x + k.R(-0.02f, 0.02f), Eave - 0.12f, z), 0.18f, 0.18f, beam);
                foreach (float x in new[] { GX0, GX1 })
                {
                    k.Timber(V(x, Eave - 0.12f, z), V(Mid, Eave - 0.16f, z), 0.1f, 0.2f, beam);
                    k.Timber(V(x, Eave - 0.13f, z), V(Mid, Ridge - 0.17f, z), 0.09f, 0.18f, beam);
                }
                k.Timber(V(Mid, Eave - 0.1f, z), V(Mid, Ridge - 0.2f, z), 0.1f, 0.1f, beam);
                if (end) continue;
                float up = RoofAt(Mid + 4f) - 0.2f;
                foreach (float s in new[] { -1f, 1f }) { k.Timber(V(Mid, Eave, z), V(Mid + s * 4f, up, z), 0.07f, 0.1f, beam); k.Timber(V(Mid + s * 4f, Eave - 0.1f, z), V(Mid + s * 4f, up, z), 0.06f, 0.08f, beam); }
            }
            foreach (float f in new[] { 0.04f, 0.36f, 0.68f, 0.97f })
                foreach (float s in new[] { -1f, 1f })
                {
                    float x = Mathf.Lerp(Mid + s * (GX1 - Mid), Mid, f);
                    k.Timber(V(x, RoofAt(x) - 0.045f, GZ0 - 0.45f), V(x, RoofAt(x) - 0.045f, GZ1 + 0.45f), 0.07f, 0.07f, old);
                }
            // Rails round the walls that the sheets are nailed to.
            foreach (float y in new[] { 0.5f, 2.6f, 3.4f })
            {
                foreach (float x in new[] { GX0 + 0.07f, GX1 - 0.07f }) k.Timber(V(x, y, GZ0), V(x, y, GZ1), 0.06f, 0.09f, old);
                k.Timber(V(GX0, y, GZ1 - 0.07f), V(GX1, y, GZ1 - 0.07f), 0.06f, 0.09f, old);
                k.Timber(V(GX0, y, GZ0 + 0.07f), V(DoorX0, y, GZ0 + 0.07f), 0.06f, 0.09f, old); k.Timber(V(DoorX1, y, GZ0 + 0.07f), V(GX1, y, GZ0 + 0.07f), 0.06f, 0.09f, old);
            }
            foreach (float x in new[] { DoorX0 - 0.1f, DoorX1 + 0.1f }) k.Timber(V(x, 0f, GZ0 + 0.1f), V(x, RoofAt(x) - 0.2f, GZ0 + 0.1f), 0.2f, 0.16f, beam);
            k.Timber(V(DoorX0 - 0.3f, DoorH + 0.14f, GZ0 + 0.08f), V(DoorX1 + 0.3f, DoorH + 0.12f, GZ0 + 0.08f), 0.16f, 0.22f, beam);
        }

        /// <summary>Walls, windows, the roof with its hole, barge boards, and gutters that are past it.</summary>
        static void GarageSkin(YardKit k)
        {
            var m = k.m;
            Vector2 P(float x, float z) => new Vector2(x, z);
            TinWall(k, P(GX0, GZ0), P(GX0, GZ1), Vector2.left, _ => Eave + 0.02f, new Vector4(3.2f, 5f, 1.25f, 2.35f), new Vector4(8.2f, 10f, 1.25f, 2.35f));
            TinWall(k, P(GX1, GZ0), P(GX1, GZ1), Vector2.right, _ => Eave + 0.02f, new Vector4(2.4f, 4.2f, 1.25f, 2.35f));
            TinWall(k, P(GX0, GZ1), P(Mid, GZ1), Vector2.up, s => RoofAt(GX0 + s) - 0.02f); TinWall(k, P(Mid, GZ1), P(GX1, GZ1), Vector2.up, s => RoofAt(Mid + s) - 0.02f);
            TinWall(k, P(GX0, GZ0), P(DoorX0, GZ0), Vector2.down, s => RoofAt(GX0 + s) - 0.02f); TinWall(k, P(DoorX1, GZ0), P(GX1, GZ0), Vector2.down, s => RoofAt(DoorX1 + s) - 0.02f);
            k.SheetWall(P(DoorX0, GZ0), P(Mid, GZ0), Vector2.down, DoorH, s => RoofAt(DoorX0 + s) - 0.02f); k.SheetWall(P(Mid, GZ0), P(DoorX1, GZ0), Vector2.down, DoorH, s => RoofAt(Mid + s) - 0.02f);
            k.Window(V(GX0 - 0.02f, 1.8f, GZ0 + 4.1f), Vector2.left, 1.7f, 1f, YardKit.Pane.Whole, YardKit.Trim);
            k.Window(V(GX0 - 0.02f, 1.8f, GZ0 + 9.1f), Vector2.left, 1.7f, 1f, YardKit.Pane.Broken, YardKit.Trim);
            k.Window(V(GX1 + 0.02f, 1.8f, GZ0 + 3.3f), Vector2.right, 1.7f, 1f, YardKit.Pane.Boarded, YardKit.Trim);

            k.SheetRoof(WestEave0, WestEave1, WestUp, WestGap); k.SheetRoof(EastEave0, EastEave1, EastUp, EastGap);
            for (int i = 0; i < 6; i++)
            {
                if (i == 3) continue;   // this bit of the ridge blew off
                float z = GZ0 - 0.5f + (i + 0.5f) * 17f / 6f;
                foreach (float s in new[] { -1f, 1f }) m.Box(V(Mid + s * 0.2f, Ridge + 0.055f, z), V(0.44f, 0.012f, 2.9f), YardKit.Rust(i), V(0f, 0f, -s * 16f));
            }
            foreach (float z in new[] { GZ0 - 0.53f, GZ1 + 0.53f })
            {
                bool loose = z < 540f;
                k.Timber(V(GX0 - 0.35f, 3.8f, z), V(Mid, Ridge - 0.02f, z), 0.035f, 0.2f, YardKit.OldWood);
                k.Timber(V(GX1 + 0.35f, loose ? 3.45f : 3.8f, z), V(Mid + (loose ? 0.25f : 0f), Ridge - 0.02f, z), 0.035f, 0.2f, YardKit.OldWood);
            }
            k.Gutter(V(GX0 - 0.43f, 3.84f, GZ0 - 0.5f), V(GX0 - 0.43f, 3.8f, GZ1 + 0.5f), 0.05f, 0f, YardKit.Galv);
            k.Gutter(V(GX1 + 0.43f, 3.84f, GZ1 + 0.5f), V(GX1 + 0.43f, 3.8f, GZ0 + 1f), 0.07f, 1.1f, YardKit.Galv);
            m.Cyl(V(GX0 - 0.43f, 1.95f, GZ1 + 0.3f), 0.08f, 3.7f, YardKit.Galv);
            // The door's rail.
            k.Timber(V(800f, 3.86f, GZ0 - 0.16f), V(DoorX1 + 0.4f, 3.82f, GZ0 - 0.16f), 0.05f, 0.08f, YardKit.Galv);
            for (int i = 0; i < 5; i++) m.Box(V(800.2f + i * 2.6f, 3.9f, GZ0 - 0.08f), V(0.06f, 0.1f, 0.16f), YardKit.Galv);
        }

        static void GarageInside(YardKit k)
        {
            var m = k.m;
            Material beam = YardKit.Beam, old = YardKit.OldWood;
            // The bench.
            k.Block(803f, 807f, 545.5f, 547.5f, 0.92f, 1f, old);
            foreach (float x in new[] { 803.1f, 805f, 806.9f }) foreach (float z in new[] { 545.6f, 547.4f }) k.Timber(V(x, 0f, z), V(x, 0.92f, z), 0.1f, 0.1f, beam);
            k.Block(803.1f, 806.9f, 545.7f, 547.4f, 0.3f, 0.34f, old);
            for (int i = 0; i < 5; i++) m.Cyl(V(803.5f + i * 0.5f, 0.46f, 546.4f + k.R(-0.2f, 0.2f)), k.R(0.14f, 0.24f), 0.24f, i % 2 == 0 ? YardKit.Rust(i) : YardKit.Galv);

            // Shelves down the east wall: tins of things that set hard years ago.
            foreach (float z in new[] { 543.4f, 545.3f, 547.2f }) foreach (float x in new[] { 817.05f, 817.65f }) k.Timber(V(x, 0f, z), V(x, 2.2f, z), 0.05f, 0.05f, beam);
            for (int s = 0; s < 4; s++)
            {
                float y = 0.3f + s * 0.58f;
                k.Block(817f, 817.7f, 543.35f, 547.25f, y, y + 0.03f, old);
                for (float z = 543.6f; z < 547.1f; z += k.R(0.2f, 0.55f))
                    if (k.R() < 0.6f) m.Cyl(V(817.35f + k.R(-0.12f, 0.12f), y + 0.12f, z), k.R(0.1f, 0.2f), 0.18f, k.R() < 0.4f ? YardKit.Galv : YardKit.Rust((int)(k.R() * 4f)));
                    else m.Box(V(817.35f, y + 0.13f, z), V(k.R(0.2f, 0.4f), 0.2f, k.R(0.15f, 0.3f)), k.R() < 0.5f ? old : YardKit.Dark, V(0f, k.R(-20f, 20f), 0f));
            }

            // The lift: older than you, but it still goes up and down.
            var yellow = Surfaces.Worn("Yard lift", new Color(0.62f, 0.44f, 0.1f), 0.25f, 0.2f, Surfaces.Bump.Grime, 0.9f);
            foreach (float s in new[] { -1f, 1f })
            {
                float x = 808f + s * 2.25f;
                k.Timber(V(x, 0.02f, 540f), V(x, 3.1f, 540f), 0.24f, 0.3f, yellow);
                m.Box(V(x, 0.05f, 540f), V(0.5f, 0.06f, 0.6f), YardKit.Rust(0));
                m.Box(V(x - s * 0.16f, 1.3f, 540f), V(0.05f, 2.3f, 0.1f), YardKit.Dark);
                foreach (float z in new[] { 539.1f, 540.9f }) k.Timber(V(x - s * 0.1f, 0.1f, 540f), V(x - s * 1.05f, 0.08f, z), 0.1f, 0.08f, YardKit.Rust(0));
            }
            m.Box(V(810.4f, 1.5f, 539.9f), V(0.12f, 0.3f, 0.2f), YardKit.Galv); m.Cyl(V(810.48f, 1.56f, 539.9f), 0.05f, 0.03f, YardKit.Rust(1), V(0f, 0f, 90f));

            // PARTS IN: a concrete pad with what's left of its yellow edge.
            k.Block(814.5f, 821.5f, 524.5f, 531.2f, -0.1f, 0.03f, YardKit.Concrete);
            for (int i = 0; i < 14; i++)
            {
                float f = (i + 0.5f) / 14f, l = k.R(0.15f, 0.46f);
                m.Box(V(Mathf.Lerp(814.6f, 821.4f, f), 0.031f, 524.65f), V(l, 0.004f, 0.11f), yellow);
                foreach (float x in new[] { 814.65f, 821.35f }) m.Box(V(x, 0.031f, Mathf.Lerp(524.6f, 531.1f, f)), V(0.11f, 0.004f, l), yellow);
            }
        }

        /// <summary>The big sliding door, pushed open, hanging a little crooked off one roller.</summary>
        static void Door()
        {
            var t = Draw("garage door", 37u, k =>
            {
                for (int i = 0; i < 6; i++) k.OneSheet(V(0.42f + i * 0.82f, 0f, 0.03f), Quaternion.LookRotation(Vector3.back), 0.9f, 3.62f, YardKit.Rust(i % 3 == 0 ? 3 : i));
                foreach (float y in new[] { 0.15f, 1.8f, 3.45f }) k.Timber(V(0f, y, 0.06f), V(4.9f, y, 0.06f), 0.04f, 0.14f, YardKit.OldWood);
                k.Timber(V(0.1f, 0.2f, 0.07f), V(4.8f, 1.75f, 0.07f), 0.035f, 0.12f, YardKit.OldWood); k.Timber(V(0.1f, 3.4f, 0.07f), V(4.8f, 1.85f, 0.07f), 0.035f, 0.12f, YardKit.OldWood);
                foreach (float x in new[] { 0.5f, 4.4f }) k.m.Box(V(x, 3.72f, 0.02f), V(0.06f, 0.3f, 0.03f), YardKit.Galv);
            });
            t.SetPositionAndRotation(V(800.3f, G + 0.12f, GZ0 - 0.2f), Quaternion.Euler(0f, 0f, -1.3f));
        }
    }
}
