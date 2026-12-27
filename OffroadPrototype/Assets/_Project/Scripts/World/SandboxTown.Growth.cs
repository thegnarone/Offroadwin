using System;
using Offroad.Salvage;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// The town's second row: a gravel back lane behind each side of the main street, and along them a town hall with
    /// the job board, a hardware and feed store, two houses, and four empty lots with FOR SALE signs, kept clear for
    /// what the town grows into. Built from the same kit as the junkyard house, but kept up: fresh paint, whole windows.
    /// To add a building, give it a rect here and draw it with <see cref="Gabled"/>; to use up a lot, take it out of <see cref="Lots"/>.
    /// </summary>
    public static partial class SandboxTown
    {
        // The two back lanes, the length of town.
        const float LaneX0 = 641f, LaneX1 = 759f;
        public const float NorthLaneZ0 = 537f, NorthLaneZ1 = 543f, SouthLaneZ0 = 451f, SouthLaneZ1 = 457f;

        // North row (fronts face south onto the north lane), south row (fronts face north onto the south lane).
        public static readonly Rect TownHall = Rect.MinMaxRect(674f, 545f, 692f, 557f);
        public static readonly Rect Hardware = Rect.MinMaxRect(708f, 546f, 730f, 558f);
        static readonly Rect HouseWest = Rect.MinMaxRect(648f, 440f, 657f, 448.5f), HouseEast = Rect.MinMaxRect(676f, 440f, 686f, 448.5f);

        public struct Lot { public string name; public Rect area; public bool facesSouth; }
        /// <summary>Kept clear for the town to grow into. Each has a FOR SALE sign on its lane.</summary>
        public static readonly Lot[] Lots =
        {
            new Lot { name = "Lot 1, north lane west", area = Rect.MinMaxRect(643f, 545f, 669f, 560f), facesSouth = true },
            new Lot { name = "Lot 2, north lane east", area = Rect.MinMaxRect(735f, 545f, 759f, 560f), facesSouth = true },
            new Lot { name = "Lot 3, south lane east", area = Rect.MinMaxRect(708f, 439.5f, 731f, 449f), facesSouth = false },
            new Lot { name = "Lot 4, south lane west", area = Rect.MinMaxRect(660f, 439.5f, 672f, 449f), facesSouth = false },
        };

        /// <summary>Where the job board stands, on the north lane in front of the town hall.</summary>
        public static Vector3 JobBoard => new Vector3(689.6f, G + 1.45f, 543.75f);
        /// <summary>The hardware store's counter by the door (jerry cans).</summary>
        public static Vector3 HardwareCounter => new Vector3(714.2f, G + 1.3f, 545.05f);
        /// <summary>Where a jerry can bought there is put down.</summary>
        public static Vector3 HardwareShelf => new Vector3(716.6f, G + 0.3f, 545.1f);

        static Material Coat(string name, Color c) => Surfaces.Worn("Town " + name, c, 0.22f, 0f, Surfaces.Bump.Grime, 0.18f);
        static Material gravelLane;

        static void Growth()
        {
            var g = Group("Back lanes and second row");
            if (gravelLane == null) gravelLane = Surfaces.Worn("Town lane gravel", new Color(0.46f, 0.42f, 0.36f), 0.08f, 0f, Surfaces.Bump.Grime, 1f, 2f);
            // Gravel lanes: paint on the flat ground (driving on them is the same grass underneath).
            foreach (var (z0, z1) in new[] { (NorthLaneZ0, NorthLaneZ1), (SouthLaneZ0, SouthLaneZ1) })
            {
                Line(g, new Vector3((LaneX0 + 693f) * 0.5f, G + 0.003f, (z0 + z1) * 0.5f), 693f - LaneX0, z1 - z0, gravelLane);
                Line(g, new Vector3((707f + LaneX1) * 0.5f, G + 0.003f, (z0 + z1) * 0.5f), LaneX1 - 707f, z1 - z0, gravelLane);
            }
            TownHallBuilding(g);
            HardwareStore(g);
            HouseAt(g, "house west", 31u, HouseWest, Coat("house yellow", new Color(0.82f, 0.72f, 0.42f)), new Color(0.28f, 0.36f, 0.5f));
            HouseAt(g, "house east", 37u, HouseEast, Coat("house blue", new Color(0.5f, 0.62f, 0.7f)), new Color(0.62f, 0.2f, 0.16f));
            foreach (var lot in Lots) LotFor(g, lot);
        }

        // ------------------------------------------------------------ the kit

        enum Side { South, North, West, East }

        struct Gap
        {
            public Side side; public float s0, s1, y0, y1; public bool door;
            public Gap(Side side, float s0, float s1, float y0, float y1, bool door = false) { this.side = side; this.s0 = s0; this.s1 = s1; this.y0 = y0; this.y1 = y1; this.door = door; }
        }

        /// <summary>
        /// A weatherboarded building with a pitched roof on a concrete footing: windows and doors in the gaps, corner boards,
        /// barge boards, and shingles or tin. Gaps are measured along their wall from its west or south end.
        /// </summary>
        static void Gabled(Transform parent, string name, uint seed, Rect r, float wall, float ridge, bool ridgeAlongX, Material coat, Material door, Material tin, Gap[] gaps, Action<YardKit> more)
        {
            float x0 = r.xMin, x1 = r.xMax, z0 = r.yMin, z1 = r.yMax;
            const float Out = 0.4f, Foot = 0.22f;
            var g = ItemMesh.Make("Town: " + name, m =>
            {
                var k = new YardKit(m, seed) { coat = coat, peel = 0.03f };
                k.Block(x0 - 0.08f, x1 + 0.08f, z0 - 0.08f, z1 + 0.08f, -0.1f, Foot, YardKit.Concrete);
                k.Block(x0 + 0.04f, x1 - 0.04f, z0 + 0.04f, z1 - 0.04f, Foot, wall, YardKit.Dark);   // behind the boards and the glass
                YardKit.Hole[] Holes(Side s)
                {
                    var list = new System.Collections.Generic.List<YardKit.Hole>();
                    foreach (var gp in gaps) if (gp.side == s) list.Add(new YardKit.Hole(gp.s0, gp.s1, gp.y0, gp.y1));
                    list.Sort((a, b) => a.s0.CompareTo(b.s0));
                    return list.ToArray();
                }
                Func<float, Vector2> Gable(float len) => y => { float inset = Mathf.Max(0f, (y - wall) / (ridge - wall)) * len * 0.5f; return new Vector2(inset, len - inset); };
                float topX = ridgeAlongX ? wall : ridge - 0.15f, topZ = ridgeAlongX ? ridge - 0.15f : wall;
                k.Boards(new Vector2(x0, z0), new Vector2(x1, z0), Vector2.down, Foot, topX, ridgeAlongX ? null : Gable(x1 - x0), Holes(Side.South));
                k.Boards(new Vector2(x0, z1), new Vector2(x1, z1), Vector2.up, Foot, topX, ridgeAlongX ? null : Gable(x1 - x0), Holes(Side.North));
                k.Boards(new Vector2(x0, z0), new Vector2(x0, z1), Vector2.left, Foot, topZ, ridgeAlongX ? Gable(z1 - z0) : null, Holes(Side.West));
                k.Boards(new Vector2(x1, z0), new Vector2(x1, z1), Vector2.right, Foot, topZ, ridgeAlongX ? Gable(z1 - z0) : null, Holes(Side.East));
                foreach (float x in new[] { x0, x1 }) foreach (float z in new[] { z0, z1 }) k.Timber(new Vector3(x, Foot, z), new Vector3(x, wall, z), 0.14f, 0.14f, YardKit.Trim);

                // Windows and doors.
                foreach (var gp in gaps)
                {
                    float s = (gp.s0 + gp.s1) * 0.5f, y = (gp.y0 + gp.y1) * 0.5f, w = gp.s1 - gp.s0, h = gp.y1 - gp.y0;
                    Vector2 outward = gp.side == Side.South ? Vector2.down : gp.side == Side.North ? Vector2.up : gp.side == Side.West ? Vector2.left : Vector2.right;
                    Vector3 face = gp.side == Side.South ? new Vector3(x0 + s, y, z0) : gp.side == Side.North ? new Vector3(x0 + s, y, z1) : gp.side == Side.West ? new Vector3(x0, y, z0 + s) : new Vector3(x1, y, z0 + s);
                    Vector3 o = new Vector3(outward.x, 0f, outward.y);
                    if (!gp.door) { k.Window(face + o * 0.03f, outward, w, h, YardKit.Pane.Whole, YardKit.Trim); continue; }
                    // A panelled door with a frame round it and a step to it.
                    Vector3 across = new Vector3(Mathf.Abs(outward.y), 0f, Mathf.Abs(outward.x));
                    var turn = Quaternion.LookRotation(o).eulerAngles;
                    m.Box(face + o * 0.01f, new Vector3(w, h, 0.05f), door, turn);
                    foreach (float py in new[] { -0.22f, 0.22f }) m.Box(face + o * 0.04f + Vector3.up * py * h, new Vector3(w * 0.7f, h * 0.3f, 0.03f), door, turn);
                    m.Box(face + o * 0.07f + across * (w * 0.36f), new Vector3(0.06f, 0.06f, 0.08f), YardKit.Galv, turn);
                    foreach (float sd in new[] { -1f, 1f }) m.Box(face + o * 0.04f + across * sd * (w * 0.5f + 0.06f), new Vector3(0.12f, h + 0.1f, 0.08f), YardKit.Trim, turn);
                    m.Box(face + o * 0.04f + Vector3.up * (h * 0.5f + 0.08f), new Vector3(w + 0.36f, 0.14f, 0.1f), YardKit.Trim, turn);
                    m.Box(new Vector3(face.x, Foot * 0.5f, face.z) + o * 0.45f, new Vector3(w + 0.6f, Foot, 0.8f), YardKit.Concrete, turn);
                }

                // The roof: shingles (or tin), barge boards up the gables and a ridge cap.
                if (ridgeAlongX)
                {
                    float mid = (z0 + z1) * 0.5f, eaveY = wall - Out * (ridge - wall) / (mid - z0) + 0.06f;
                    Vector3 upS = new Vector3(0f, ridge + 0.06f - eaveY, mid - z0 + Out), upN = new Vector3(0f, ridge + 0.06f - eaveY, mid - z1 - Out);
                    Roof(k, new Vector3(x0 - 0.35f, eaveY, z0 - Out), new Vector3(x1 + 0.35f, eaveY, z0 - Out), upS, tin);
                    Roof(k, new Vector3(x0 - 0.35f, eaveY, z1 + Out), new Vector3(x1 + 0.35f, eaveY, z1 + Out), upN, tin);
                    foreach (float sd in new[] { -1f, 1f })
                    {
                        float eaveZ = mid + sd * (mid - z0 + Out);
                        foreach (float x in new[] { x0 - 0.36f, x1 + 0.36f }) k.Timber(new Vector3(x, eaveY - 0.05f, eaveZ), new Vector3(x, ridge + 0.02f, mid), 0.04f, 0.2f, YardKit.Trim);
                    }
                    m.Box(new Vector3((x0 + x1) * 0.5f, ridge + 0.1f, mid), new Vector3(x1 - x0 + 0.75f, 0.1f, 0.3f), YardKit.Trim);
                    k.Gutter(new Vector3(x0 - 0.35f, eaveY - 0.06f, z0 - Out - 0.07f), new Vector3(x1 + 0.35f, eaveY - 0.06f, z0 - Out - 0.07f), 0.01f, 0.3f, YardKit.Galv);
                }
                else
                {
                    float mid = (x0 + x1) * 0.5f, eaveY = wall - Out * (ridge - wall) / (mid - x0) + 0.06f;
                    Vector3 upW = new Vector3(mid - x0 + Out, ridge + 0.06f - eaveY, 0f), upE = new Vector3(mid - x1 - Out, ridge + 0.06f - eaveY, 0f);
                    Roof(k, new Vector3(x0 - Out, eaveY, z0 - 0.35f), new Vector3(x0 - Out, eaveY, z1 + 0.35f), upW, tin);
                    Roof(k, new Vector3(x1 + Out, eaveY, z0 - 0.35f), new Vector3(x1 + Out, eaveY, z1 + 0.35f), upE, tin);
                    foreach (float sd in new[] { -1f, 1f })
                    {
                        float eaveX = mid + sd * (mid - x0 + Out);
                        foreach (float z in new[] { z0 - 0.36f, z1 + 0.36f }) k.Timber(new Vector3(eaveX, eaveY - 0.05f, z), new Vector3(mid, ridge + 0.02f, z), 0.2f, 0.04f, YardKit.Trim);
                    }
                    m.Box(new Vector3(mid, ridge + 0.1f, (z0 + z1) * 0.5f), new Vector3(0.3f, 0.1f, z1 - z0 + 0.75f), YardKit.Trim);
                }
                more?.Invoke(k);
            });
            g.transform.SetParent(parent, false);
            g.transform.position = Vector3.up * G;
            ItemMesh.HideFarAway(g, 0.004f);
            // Solid: the walls (you can't go in yet) and a rough roof.
            var solid = new GameObject("Solid: " + name);
            solid.transform.SetParent(parent, false);
            var c = solid.AddComponent<BoxCollider>();
            c.center = new Vector3((x0 + x1) * 0.5f, G + wall * 0.5f, (z0 + z1) * 0.5f);
            c.size = new Vector3(x1 - x0, wall, z1 - z0);
        }

        static void Roof(YardKit k, Vector3 a, Vector3 b, Vector3 up, Material tin)
        {
            if (tin == null) k.Shingles(a, b, up, 0f);
            else k.SheetRoof(a, b, up, null, tin, 0.05f);
        }

        static Light PorchLamp(Transform parent, Vector3 at)
        {
            var l = new GameObject("Porch lamp").AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.transform.position = at;
            l.type = LightType.Point; l.color = new Color(1f, 0.8f, 0.55f); l.range = 8f; l.shadows = LightShadows.None;
            l.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
            l.intensity = 300000f;
            LampWake.On(l);
            return l;
        }

        // ------------------------------------------------------------ the buildings

        static void TownHallBuilding(Transform g)
        {
            var r = TownHall;
            var white = Coat("hall white", new Color(0.86f, 0.85f, 0.8f));
            var door = Coat("hall door", new Color(0.2f, 0.27f, 0.22f));
            float w = r.width;
            var gaps = new[]
            {
                new Gap(Side.South, w * 0.5f - 0.95f, w * 0.5f + 0.95f, 0.22f, 2.75f, true),
                new Gap(Side.South, 2.2f, 3.6f, 1.1f, 3.0f), new Gap(Side.South, w - 3.6f, w - 2.2f, 1.1f, 3.0f),
                new Gap(Side.West, 2.5f, 3.9f, 1.1f, 3.0f), new Gap(Side.West, 7.5f, 8.9f, 1.1f, 3.0f),
                new Gap(Side.East, 2.5f, 3.9f, 1.1f, 3.0f), new Gap(Side.East, 7.5f, 8.9f, 1.1f, 3.0f),
            };
            Gabled(g, "town hall", 51u, r, 4.2f, 7.6f, false, white, door, null, gaps, k =>
            {
                var m = k.m;
                float cx = r.center.x;
                // A little bell turret on the ridge, roofed in tin.
                m.Box(new Vector3(cx, 8.1f, r.yMin + 1.6f), new Vector3(1.4f, 1.2f, 1.4f), white);
                foreach (float sx in new[] { -0.55f, 0.55f }) foreach (float sz in new[] { -0.55f, 0.55f }) m.Box(new Vector3(cx + sx, 9.05f, r.yMin + 1.6f + sz), new Vector3(0.14f, 0.7f, 0.14f), YardKit.Trim);
                m.Box(new Vector3(cx, 9.5f, r.yMin + 1.6f), new Vector3(1.7f, 0.14f, 1.7f), YardKit.Trim);
                m.Box(new Vector3(cx, 9.75f, r.yMin + 1.6f), new Vector3(1.15f, 0.36f, 1.15f), YardKit.Galv, new Vector3(0f, 45f, 0f));
                m.Bar(new Vector3(cx, 9.9f, r.yMin + 1.6f), new Vector3(cx, 10.6f, r.yMin + 1.6f), 0.04f, YardKit.Dark);
                m.Cyl(new Vector3(cx, 9.05f, r.yMin + 1.6f), 0.5f, 0.45f, YardKit.Rust(2));
                // Steps up to the door.
                k.Block(cx - 1.6f, cx + 1.6f, r.yMin - 1.4f, r.yMin - 0.06f, 0f, 0.12f, YardKit.Concrete);
                // Flagpole on the lane corner.
                m.Bar(new Vector3(r.xMax - 0.6f, 0f, r.yMin - 1.4f), new Vector3(r.xMax - 0.6f, 8.5f, r.yMin - 1.4f), 0.08f, YardKit.Galv);
                m.Box(new Vector3(r.xMax - 0.6f + 0.75f, 7.95f, r.yMin - 1.4f), new Vector3(1.4f, 0.9f, 0.02f), Coat("flag", new Color(0.18f, 0.42f, 0.3f)), new Vector3(0f, 0f, -4f));
                // The job board: two posts, a little roof, and notes pinned up.
                Vector3 b = JobBoard - Vector3.up * G;
                foreach (float s in new[] { -0.95f, 0.95f }) k.Timber(new Vector3(b.x + s, 0f, b.z + 0.05f), new Vector3(b.x + s, 2.35f, b.z + 0.05f), 0.11f, 0.11f, YardKit.Beam);
                m.Box(new Vector3(b.x, 1.45f, b.z + 0.05f), new Vector3(1.9f, 1.15f, 0.05f), YardKit.NewWood);
                m.Box(new Vector3(b.x, 2.42f, b.z + 0.05f), new Vector3(2.3f, 0.05f, 0.6f), YardKit.Galv, new Vector3(14f, 0f, 0f));
                var paper = Coat("paper", new Color(0.93f, 0.91f, 0.84f));
                var note = Coat("paper yellow", new Color(0.95f, 0.86f, 0.5f));
                for (int i = 0; i < 6; i++)
                    m.Box(new Vector3(b.x - 0.6f + (i % 3) * 0.6f + k.R(-0.06f, 0.06f), 1.2f + (i / 3) * 0.48f + k.R(-0.04f, 0.04f), b.z + 0.015f), new Vector3(k.R(0.3f, 0.42f), k.R(0.32f, 0.42f), 0.01f), i == 1 ? note : paper, new Vector3(0f, 0f, k.R(-6f, 6f)));
            });
            Sign(g, "TOWN HALL", new Vector3(r.center.x, G + 4.9f, r.yMin - 0.06f), 4.2f, S180: false, ink: new Color(0.15f, 0.22f, 0.18f), board: new Color(0.9f, 0.88f, 0.8f));
            Sign(g, "JOBS", new Vector3(JobBoard.x, JobBoard.y + 0.75f, JobBoard.z - 0.05f), 0.9f, S180: false, ink: new Color(0.95f, 0.93f, 0.85f), board: new Color(0.55f, 0.16f, 0.12f));
            PorchLamp(g, new Vector3(r.center.x, G + 3.2f, r.yMin - 0.3f));
        }

        static void HardwareStore(Transform g)
        {
            var r = Hardware;
            var barn = Coat("hardware red", new Color(0.55f, 0.18f, 0.13f));
            var door = Coat("hardware door", new Color(0.86f, 0.84f, 0.76f));
            var gaps = new[]
            {
                new Gap(Side.South, 5.6f, 7.2f, 0.22f, 2.6f, true),
                new Gap(Side.South, 1.4f, 4.6f, 1.0f, 2.6f), new Gap(Side.South, 9.0f, 12.2f, 1.0f, 2.6f), new Gap(Side.South, 14.6f, 17.8f, 1.0f, 2.6f),
                new Gap(Side.East, 4.5f, 5.9f, 1.1f, 2.5f),
            };
            Gabled(g, "hardware store", 61u, r, 4.4f, 6.8f, true, barn, door, YardKit.Fresh, gaps, k =>
            {
                var m = k.m;
                float z0 = r.yMin, porch = z0 - 2.2f;
                // A plank porch along the front under a tin awning on posts.
                for (float x = r.xMin; x < r.xMax - 0.05f; x += 0.19f) k.Block(x, x + 0.18f, porch, z0, 0.18f, 0.27f, YardKit.NewWood);
                k.Block(r.xMin, r.xMax, porch, z0, 0f, 0.18f, YardKit.Beam);
                for (float x = r.xMin + 0.1f; x <= r.xMax; x += 3.65f) k.Timber(new Vector3(x, 0.27f, porch + 0.12f), new Vector3(x, 3.05f, porch + 0.12f), 0.13f, 0.13f, YardKit.Trim);
                k.SheetRoof(new Vector3(r.xMin - 0.2f, 3.0f, porch - 0.25f), new Vector3(r.xMax + 0.2f, 3.0f, porch - 0.25f), new Vector3(0f, 0.55f, 2.45f), null, YardKit.Fresh, 0.05f);
                // What's for sale out front: feed sacks, a row of jerry cans, a wheelbarrow, coils of rope.
                var sack = Coat("feed sack", new Color(0.78f, 0.7f, 0.52f));
                for (int i = 0; i < 7; i++) m.Box(new Vector3(r.xMax - 1.2f - (i % 4) * 0.66f, 0.42f + (i / 4) * 0.27f, z0 - 0.55f), new Vector3(0.6f, 0.28f, 0.42f), sack, new Vector3(0f, k.R(-8f, 8f), k.R(-3f, 3f)));
                var can = Coat("new can red", new Color(0.66f, 0.12f, 0.08f));
                for (int i = 0; i < 4; i++)
                {
                    Vector3 c = HardwareShelf - Vector3.up * G + new Vector3(0.55f + i * 0.4f, 0.24f, 0.05f);
                    m.Box(c, new Vector3(0.18f, 0.46f, 0.34f), can);
                    m.Box(c + new Vector3(0f, 0.27f, 0.05f), new Vector3(0.06f, 0.06f, 0.2f), YardKit.Dark);
                }
                // The counter: a trestle table by the door with a cash tin and a bell.
                k.Block(HardwareCounter.x - 0.8f, HardwareCounter.x + 0.8f, z0 - 0.85f, z0 - 0.3f, 1.02f, 1.08f, YardKit.NewWood);
                foreach (float s in new[] { -0.65f, 0.65f }) k.Block(HardwareCounter.x + s - 0.04f, HardwareCounter.x + s + 0.04f, z0 - 0.82f, z0 - 0.33f, 0.27f, 1.02f, YardKit.Beam);
                m.Box(new Vector3(HardwareCounter.x - 0.35f, 1.14f, z0 - 0.58f), new Vector3(0.3f, 0.12f, 0.2f), YardKit.Rust(3));
                m.Cyl(new Vector3(HardwareCounter.x + 0.3f, 1.12f, z0 - 0.55f), 0.12f, 0.07f, YardKit.Galv);
                // Wheelbarrow by the steps.
                Vector3 wb = new Vector3(r.xMin + 1.1f, 0f, porch - 0.9f);
                m.Box(wb + new Vector3(0f, 0.55f, 0f), new Vector3(0.7f, 0.32f, 0.95f), Coat("barrow green", new Color(0.2f, 0.4f, 0.24f)), new Vector3(-6f, 20f, 0f));
                m.Tyre(wb + new Vector3(-0.15f, 0.2f, 0.62f), 0.2f, 0.08f, 0.05f, 10, 0.01f, YardKit.Dark);
                for (int i = 0; i < 3; i++) m.Cyl(new Vector3(r.xMin + 2.4f + i * 0.5f, 0.32f, z0 - 0.45f), 0.42f, 0.12f, Coat("rope", new Color(0.7f, 0.6f, 0.4f)));
            });
            Sign(g, "HARDWARE AND FEED", new Vector3(r.center.x, G + 3.75f, r.yMin - 2.45f), 6.6f, S180: false, ink: new Color(0.96f, 0.92f, 0.8f), board: new Color(0.16f, 0.22f, 0.3f));
            PorchLamp(g, new Vector3(r.center.x, G + 2.85f, r.yMin - 1.2f));
        }

        static void HouseAt(Transform g, string name, uint seed, Rect r, Material coat, Color doorColour)
        {
            var door = Coat(name + " door", doorColour);
            float w = r.width;
            var gaps = new[]
            {
                new Gap(Side.North, w * 0.5f - 0.48f, w * 0.5f + 0.48f, 0.22f, 2.3f, true),
                new Gap(Side.North, 1.1f, 2.5f, 1.0f, 2.2f), new Gap(Side.North, w - 2.5f, w - 1.1f, 1.0f, 2.2f),
                new Gap(Side.West, 3.3f, 4.6f, 1.0f, 2.2f), new Gap(Side.East, 3.3f, 4.6f, 1.0f, 2.2f),
            };
            Gabled(g, name, seed, r, 2.95f, 4.95f, true, coat, door, null, gaps, k =>
            {
                var m = k.m;
                float z1 = r.yMax, cx = r.center.x;
                // Front step, a path to the lane, a mailbox, and a bit of garden.
                k.Block(cx - 0.6f, cx + 0.6f, z1 + 0.4f, SouthLaneZ0, 0f, 0.03f, YardKit.Concrete);
                m.Bar(new Vector3(cx + 1.4f, 0f, SouthLaneZ0 - 0.5f), new Vector3(cx + 1.4f, 1.05f, SouthLaneZ0 - 0.5f), 0.08f, YardKit.Beam);
                m.Box(new Vector3(cx + 1.4f, 1.15f, SouthLaneZ0 - 0.5f), new Vector3(0.22f, 0.22f, 0.45f), door);
                var leaf = Coat("garden green", new Color(0.24f, 0.42f, 0.2f));
                var bloom = Coat("garden bloom", new Color(0.85f, 0.42f, 0.5f));
                for (float x = r.xMin + 0.4f; x < r.xMax - 0.3f; x += 0.55f)
                {
                    if (Mathf.Abs(x - cx) < 1f) continue;
                    m.Box(new Vector3(x, 0.2f, z1 + 0.45f), new Vector3(0.5f, 0.4f, 0.5f), leaf, new Vector3(0f, k.R(0f, 90f), 0f));
                    if (k.R() < 0.5f) m.Box(new Vector3(x, 0.42f, z1 + 0.45f), new Vector3(0.22f, 0.08f, 0.22f), bloom);
                }
                // A chimney.
                k.Block(r.xMax - 1.8f, r.xMax - 1.2f, r.center.y + 0.6f, r.center.y + 1.2f, 3.6f, 5.6f, YardKit.Brick);
            });
        }

        static void LotFor(Transform g, Lot lot)
        {
            var a = lot.area;
            var t = new GameObject(lot.name).transform;
            t.SetParent(g, false);
            var flag = Surfaces.Worn("Lot flagging", new Color(0.95f, 0.45f, 0.1f), 0.2f, 0f, Surfaces.Bump.Grime, 0.2f);
            var lotMat = Surfaces.Worn("Lot stake", new Color(0.6f, 0.5f, 0.34f), 0.12f, 0f, Surfaces.Bump.Bark, 0.3f);
            // Stakes at the corners with orange flagging, and a string line round the front.
            Vector3[] corners = { new Vector3(a.xMin, G, a.yMin), new Vector3(a.xMax, G, a.yMin), new Vector3(a.xMax, G, a.yMax), new Vector3(a.xMin, G, a.yMax) };
            foreach (var c in corners)
            {
                Part(t, "Stake", Vector3.zero, new Vector3(0.06f, 0.9f, 0.06f), lotMat, false);
                t.GetChild(t.childCount - 1).position = c + Vector3.up * 0.45f;
                Part(t, "Flagging", Vector3.zero, new Vector3(0.02f, 0.12f, 0.22f), flag, false);
                t.GetChild(t.childCount - 1).position = c + new Vector3(0f, 0.84f, 0.1f);
            }
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = corners[i], q = corners[(i + 1) % 4];
                var s = Box(t, "String", (p + q) * 0.5f + Vector3.up * 0.7f, new Vector3(Mathf.Max(0.015f, Mathf.Abs(q.x - p.x)), 0.015f, Mathf.Max(0.015f, Mathf.Abs(q.z - p.z))), flag, collide: false);
                s.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // The sign on the lane side, on two posts.
            float z = lot.facesSouth ? a.yMin - 0.6f : a.yMax + 0.6f, x = a.center.x;
            foreach (float sx in new[] { -0.9f, 0.9f }) Box(t, "Sign post", new Vector3(x + sx, G + 0.8f, z), new Vector3(0.09f, 1.6f, 0.09f), lotMat);
            Sign(t, "LOT FOR SALE", new Vector3(x, G + 1.25f, z + (lot.facesSouth ? -0.05f : 0.05f)), 2.2f, S180: !lot.facesSouth, ink: new Color(0.95f, 0.93f, 0.85f), board: new Color(0.2f, 0.36f, 0.25f));
            Sign(t, "LOT FOR SALE", new Vector3(x, G + 1.25f, z + (lot.facesSouth ? 0.05f : -0.05f)), 2.2f, S180: lot.facesSouth, ink: new Color(0.95f, 0.93f, 0.85f), board: new Color(0.2f, 0.36f, 0.25f));
        }

        static void RegisterGrowth()
        {
            const float N = 0f, S = 180f;
            const string town = "Town (crossroads on the east road)";
            MapPoints.AddTeleport(town, "Town hall (job board)", JobBoard.x - 1.5f, JobBoard.z - 4f, N);
            MapPoints.AddTeleport(town, "Hardware and feed", HardwareCounter.x, HardwareCounter.z - 4f, N);
            MapPoints.AddTeleport(town, "Back lane, south (houses)", 668f, 454f, S);
            MapPoints.AddArea("Town hall", "The job board out front lists who in town needs a hand.", TownHall.xMin, TownHall.yMin - 3f, TownHall.xMax, TownHall.yMax, 2);
            MapPoints.AddArea("Hardware and feed", "Hollis sells empty jerry cans at the counter on the porch.", Hardware.xMin, Hardware.yMin - 3f, Hardware.xMax, Hardware.yMax, 2);
            foreach (var lot in Lots) MapPoints.AddArea("Lot for sale", "Empty, staked out and waiting for whatever the town needs next.", lot.area.xMin, lot.area.yMin, lot.area.xMax, lot.area.yMax, 2);
        }
    }
}
