using System.Collections.Generic;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// The little crossroads town on the east road: a garage you can drive into, a parts shop, a fuel
    /// station and a diner, with street lights and painted lines. Simple placeholder buildings with no
    /// working shops yet. Built the same way on every PC, so co-op players see the same town.
    /// </summary>
    public static partial class SandboxTown
    {
        const float G = SandboxLayout.Base; // ground height everywhere in town

        // The garage lift in the open left bay: drive on, press B, build (GarageBuilder).
        public const float Ground = SandboxLayout.Base;
        const float TownLiftX = 658f, TownLiftZ = 524f;

        // Which garage is yours: the junkyard's in the game you start from nothing, the one in town everywhere else. The
        // yard's is laid out the same inside, so everything in it is the town's spot moved over by Shift.
        public static bool AtYard => Offroad.Player.VehicleSwitcher.ScratchStart;
        public static Vector3 Shift => AtYard ? new Vector3(SandboxYard.ShiftX, 0f, SandboxYard.ShiftZ) : Vector3.zero;
        /// <summary>A spot given where it is in the town garage, in the garage that is yours.</summary>
        public static Vector3 Home(float x, float y, float z) => new Vector3(x, y, z) + Shift;
        static Rect Moved(Rect r) { Vector3 s = Shift; return new Rect(r.x + s.x, r.y + s.z, r.width, r.height); }

        public static float LiftX => TownLiftX + Shift.x;
        public static float LiftZ => TownLiftZ + Shift.z;
        /// <summary>The bay a vehicle has to be in to go up on the lift.</summary>
        public static Rect LiftBay => Moved(new Rect(655.5f, 517f, 5f, 12.5f));
        /// <summary>Salvage left at rest here goes into the parts bin: in front of the closed right bay.</summary>
        /// <summary>Inside the garage shed (salvage dropped in here counts too).</summary>
        public static Rect GarageFloor => AtYard ? SandboxYard.Floor : Rect.MinMaxRect(652.3f, 516.3f, 675.7f, 531.7f);

        static Transform root;
        static Material siding, roofMetal, concrete, brick, cream, teal, glass, dark, red, white, yellow, lineWhite, pole, wood, rubber, rollDoor, green;

        public static void Build(Transform parent)
        {
            root = new GameObject("Town").transform;
            root.SetParent(parent, false);
            MakeMaterials();
            Garage();
            PartsShop();
            FuelStation();
            Diner();
            Street();
            Clutter();
            Growth();
            Offroad.Town.CreekPull.BuildScene(root);
            Debug.Log($"[Town] built {root.childCount} pieces at the crossroads ({SandboxLayout.TownX:0}, {SandboxLayout.TownZ:0})");
        }

        public static void RegisterPlaces()
        {
            const float N = 0f, E = 90f, S = 180f, W = 270f;
            const string town = "Town (crossroads on the east road)";
            MapPoints.AddTeleport(town, "Crossroads", 650f, SandboxLayout.TownZ - 2.5f, E);
            MapPoints.AddTeleport(town, "Garage (drive in)", 658f, 508f, N);
            MapPoints.AddTeleport(town, "Parts shop", 722f, 508f, N);
            MapPoints.AddTeleport(town, "Fuel station", 671f, 495f, S);
            MapPoints.AddTeleport(town, "Scrap dealer (sell)", 735f, 500f, N);
            MapPoints.AddTeleport(town, "Diner", 738f, 492f, S);
            MapPoints.AddTeleport(town, "Wreck by the east road (salvage)", 786f, 505f, E);
            MapPoints.AddArea("Town", "Small crossroads town. Flat pavement all round: easy going for a small truck.",
                              SandboxLayout.TownX - SandboxLayout.TownHalf, SandboxLayout.TownZ - SandboxLayout.TownHalf,
                              SandboxLayout.TownX + SandboxLayout.TownHalf, SandboxLayout.TownZ + SandboxLayout.TownHalf, 0);
            MapPoints.AddArea("Garage", "Press E at the yellow build stand's sign to build. Or drive onto the lift and press B.", 648f, 505f, 692f, 534f, 2);
            MapPoints.AddArea("Parts shop", "The counter out front sells welding rods. The scrap dealer next door buys anything you leave on his scale.", 708f, 505f, 748f, 528f, 2);
            MapPoints.AddArea("Fuel station", "Bring a jerry can and hold the button at a pump.", 650f, 458f, 692f, 495f, 2);
            MapPoints.AddArea("Diner", "Doreen runs it. She has a job going, ask her.", 708f, 468f, 752f, 495f, 2);
            RegisterGrowth();
        }

        // ------------------------------------------------------------ buildings

        static void Garage()
        {
            // 24 x 16 m metal shed, front (south) wall at z 516, two bays: the left one open.
            const float x0 = 652f, x1 = 676f, z0 = 516f, z1 = 532f, h = 6.5f, t = 0.3f, bayH = 4.4f;
            var g = Group("Garage");
            Wall(g, x0, x1, z1 - t, z1, 0f, h, siding);                            // back
            Wall(g, x0, x0 + t, z0, z1, 0f, h, siding);                            // left
            Wall(g, x1 - t, x1, z0, z1, 0f, h, siding);                            // right
            Wall(g, x0, 655.5f, z0, z0 + t, 0f, h, siding);                       // front piers
            Wall(g, 660.5f, 665.5f, z0, z0 + t, 0f, h, siding);
            Wall(g, 670.5f, x1, z0, z0 + t, 0f, h, siding);
            Wall(g, 655.5f, 670.5f, z0, z0 + t, bayH, h, siding);                 // header over the bays
            Wall(g, 665.5f, 670.5f, z0 + 0.35f, z0 + 0.45f, 0f, bayH, rollDoor);  // closed roll door, right bay
            Wall(g, x0 - 0.4f, x1 + 0.4f, z0 - 0.6f, z1 + 0.4f, h, h + 0.25f, roofMetal); // roof
            Wall(g, x0 - 0.45f, x1 + 0.45f, z0 - 0.65f, z0 - 0.45f, h - 0.4f, h + 0.3f, white); // fascia
            Wall(g, x0, x1, z0 - 0.15f, z0 + t + 0.15f, 0f, 0.03f, concrete, collide: false); // concrete sill under the doors
            Sign(g, "GARAGE", new Vector3(663f, G + 5.45f, z0 - 0.05f), 7f, S180: false, ink: new Color(0.95f, 0.93f, 0.85f), board: new Color(0.16f, 0.28f, 0.45f));

            // Inside: bench, shelves, drums and tyres along the walls.
            Wall(g, 653f, 657f, 529.5f, 531.5f, 0f, 0.95f, wood);
            Wall(g, 653f, 657f, 529.5f, 531.5f, 0.95f, 1.0f, dark, collide: false);
            Wall(g, 671f, 675.5f, 530.6f, 531.6f, 0f, 2.4f, dark);
            for (int i = 0; i < 3; i++) Drum(g, new Vector3(673.8f - i * 0.9f, G, 527.5f), i == 1 ? red : teal);
            Tyres(g, new Vector3(654f, G, 524f), 5);
            Tyres(g, new Vector3(654f, G, 522.8f), 3);
            // The lift: two yellow posts, floor pads and a hose reel. Nothing on it collides with a truck driving in.
            foreach (float px in new[] { TownLiftX - 2.25f, TownLiftX + 2.25f })
            {
                Box(g, "Lift post", new Vector3(px, G + 1.6f, TownLiftZ), new Vector3(0.28f, 3.2f, 0.32f), yellow);
                Box(g, "Lift arm", new Vector3(px + (px < TownLiftX ? 0.45f : -0.45f), G + 0.06f, TownLiftZ), new Vector3(0.9f, 0.08f, 0.16f), dark, collide: false);
            }
            Wall(g, TownLiftX - 1.1f, TownLiftX + 1.1f, TownLiftZ - 2.6f, TownLiftZ + 2.6f, 0f, 0.025f, yellow, collide: false);
            Wall(g, TownLiftX - 1.0f, TownLiftX + 1.0f, TownLiftZ - 2.5f, TownLiftZ + 2.5f, 0f, 0.03f, dark, collide: false);
            // The scrap grinder out front: parts dropped in its hopper become material in your stock.
            if (!AtYard) Offroad.Salvage.Grinder.Build(g, new Vector3(674.3f, G, 511.5f));
            // Floor inside is a little darker concrete.
            Wall(g, x0 + t, x1 - t, z0 + t, z1 - t, -0.05f, 0.02f, concrete, collide: false);
        }

        static void PartsShop()
        {
            // 16 x 12 m brick shop, front (south) at z 514.
            const float x0 = 712f, x1 = 728f, z0 = 514f, z1 = 526f, h = 4.8f;
            var g = Group("Parts shop");
            Wall(g, x0, x1, z0, z1, 0f, h, brick);
            Wall(g, x0 - 0.15f, x1 + 0.15f, z0 - 0.15f, z1 + 0.15f, h, h + 0.35f, concrete); // coping
            Wall(g, 715.4f, 716.8f, z0 - 0.06f, z0, 0f, 2.3f, dark, collide: false);           // door
            Wall(g, 715.3f, 716.9f, z0 - 0.1f, z0, 2.3f, 2.45f, white, collide: false);
            Wall(g, 718.5f, 727f, z0 - 0.06f, z0, 0.9f, 2.7f, glass, collide: false);         // shop window
            Wall(g, 718.3f, 727.2f, z0 - 0.25f, z0, 0.75f, 0.9f, concrete, collide: false);   // sill
            for (float x = 721.3f; x < 727f; x += 2.8f) Wall(g, x - 0.05f, x + 0.05f, z0 - 0.09f, z0 - 0.04f, 0.9f, 2.7f, white, collide: false);
            // Awning over the window and door, tipped down to the street.
            var aw = Box(g, "Awning", new Vector3(721f, G + 3.05f, z0 - 0.75f), new Vector3(12.5f, 0.12f, 1.6f), green, collide: false);
            aw.transform.rotation = Quaternion.Euler(-14f, 0f, 0f);
            Sign(g, "PARTS", new Vector3(720f, G + 4.1f, z0 - 0.05f), 4.6f, S180: false, ink: new Color(0.97f, 0.85f, 0.3f), board: new Color(0.1f, 0.1f, 0.1f));
            // Old tyres and a pallet out front.
            Tyres(g, new Vector3(710.5f, G, 515.5f), 4);
            Offroad.Salvage.ScrapDealer.Build(g, concrete, yellow, siding, roofMetal);
            Sign(g, "SCRAP BOUGHT", new Vector3(Offroad.Salvage.ScrapDealer.Scale.center.x, G + 3.1f, Offroad.Salvage.ScrapDealer.Scale.yMax + 0.9f), 5.5f, S180: false, ink: new Color(0.1f, 0.1f, 0.1f), board: new Color(0.97f, 0.8f, 0.2f));
            Wall(g, 729.5f, 730.7f, 514.5f, 515.7f, 0f, 0.14f, wood);
            // The parts counter under the awning: a hatch in the window, with packs of welding rods stacked on it.
            Wall(g, 721.4f, 724.0f, z0 - 0.85f, z0 - 0.1f, 0f, 1.02f, wood);
            Wall(g, 721.3f, 724.1f, z0 - 0.95f, z0 - 0.05f, 1.02f, 1.08f, concrete);
            for (int i = 0; i < 5; i++)
                Box(g, "Rod pack", new Vector3(722.0f + (i % 3) * 0.32f, G + 1.13f + (i / 3) * 0.1f, z0 - 0.55f), new Vector3(0.28f, 0.1f, 0.5f), i % 2 == 0 ? yellow : red, collide: false);
            Sign(g, "WELDING RODS", new Vector3(722.7f, G + 1.75f, z0 - 0.07f), 1.6f, S180: false, ink: new Color(0.1f, 0.1f, 0.1f), board: new Color(0.97f, 0.85f, 0.3f));
        }

        /// <summary>Where you buy at the parts counter (welding rods, for now).</summary>
        public static Vector3 Counter => new Vector3(722.7f, G + 1.1f, 513.4f);

        /// <summary>Where the petrol pumps stand.</summary>
        public static readonly Vector3[] Pumps = { new Vector3(668f, G + 1f, 485f), new Vector3(668f, G + 1f, 487f), new Vector3(674f, G + 1f, 485f), new Vector3(674f, G + 1f, 487f) };

        static void FuelStation()
        {
            var g = Group("Fuel station");
            // Canopy over two pump islands, near the main street.
            const float cx0 = 663f, cx1 = 679f, cz0 = 481.5f, cz1 = 490.5f, ch = 4.6f;
            foreach (float px in new[] { 665f, 677f })
            foreach (float pz in new[] { 483.5f, 488.5f })
                Box(g, "Post", new Vector3(px, G + ch * 0.5f, pz), new Vector3(0.35f, ch, 0.35f), white);
            Wall(g, cx0, cx1, cz0, cz1, ch, ch + 0.25f, white);                     // roof
            Wall(g, cx0 - 0.05f, cx1 + 0.05f, cz0 - 0.05f, cz1 + 0.05f, ch + 0.25f, ch + 0.9f, red, collide: false); // red band
            Sign(g, "FUEL", new Vector3(671f, G + ch + 0.57f, cz1 + 0.07f), 1.5f, S180: true, ink: Color.white, board: new Color(0.72f, 0.1f, 0.08f));
            Sign(g, "FUEL", new Vector3(671f, G + ch + 0.57f, cz0 - 0.07f), 1.5f, S180: false, ink: Color.white, board: new Color(0.72f, 0.1f, 0.08f));
            foreach (float ix in new[] { 668f, 674f })
            {
                Wall(g, ix - 0.6f, ix + 0.6f, 484f, 488f, 0f, 0.18f, concrete);      // island
                for (int k = 0; k < 2; k++)
                {
                    float pz = 485f + k * 2f;
                    Box(g, "Pump", new Vector3(ix, G + 0.18f + 0.85f, pz), new Vector3(0.7f, 1.7f, 0.45f), white);
                    Box(g, "Pump top", new Vector3(ix, G + 0.18f + 1.62f, pz), new Vector3(0.72f, 0.18f, 0.47f), red, collide: false);
                    Box(g, "Pump face", new Vector3(ix, G + 0.18f + 1.2f, pz), new Vector3(0.74f, 0.35f, 0.3f), dark, collide: false);
                    Box(g, "Hose", new Vector3(ix + 0.38f, G + 0.18f + 0.8f, pz), new Vector3(0.05f, 0.9f, 0.05f), rubber, collide: false);
                }
            }
            // Kiosk behind the pumps, door facing the street.
            const float kx0 = 662f, kx1 = 674f, kz0 = 462f, kz1 = 470f, kh = 3.6f;
            Wall(g, kx0, kx1, kz0, kz1, 0f, kh, cream);
            Wall(g, kx0 - 0.4f, kx1 + 0.4f, kz0 - 0.4f, kz1 + 0.9f, kh, kh + 0.25f, roofMetal);
            Wall(g, kx0 - 0.42f, kx1 + 0.42f, kz1 + 0.85f, kz1 + 0.95f, kh - 0.35f, kh + 0.25f, red, collide: false);
            Wall(g, 664f, 665.4f, kz1, kz1 + 0.06f, 0f, 2.3f, dark, collide: false);
            Wall(g, 666.5f, 672.5f, kz1, kz1 + 0.06f, 0.9f, 2.4f, glass, collide: false);
            // Price sign on a tall pole by the road.
            Box(g, "Sign pole", new Vector3(689f, G + 3.2f, 493f), new Vector3(0.25f, 6.4f, 0.25f), pole);
            Sign(g, "FUEL", new Vector3(689f, G + 6.2f, 493.15f), 2.6f, S180: true, ink: Color.white, board: new Color(0.72f, 0.1f, 0.08f));
            Sign(g, "FUEL", new Vector3(689f, G + 6.2f, 492.85f), 2.6f, S180: false, ink: Color.white, board: new Color(0.72f, 0.1f, 0.08f));
        }

        static void Diner()
        {
            // 24 x 10 m diner, front (north) at z 482.
            const float x0 = 716f, x1 = 740f, z0 = 472f, z1 = 482f, h = 4.2f;
            var g = Group("Diner");
            Wall(g, x0, x1, z0, z1, 0f, h, cream);
            Wall(g, x0 - 0.05f, x1 + 0.05f, z0 - 0.05f, z1 + 0.05f, 0f, 0.55f, teal, collide: false);   // base band
            Wall(g, x0 - 0.05f, x1 + 0.05f, z0 - 0.05f, z1 + 0.05f, 2.75f, 3.05f, teal, collide: false); // stripe
            Wall(g, x0 - 0.6f, x1 + 0.6f, z0 - 0.6f, z1 + 0.6f, h, h + 0.3f, white);                    // roof
            Wall(g, 718f, 727f, z1, z1 + 0.06f, 1.0f, 2.5f, glass, collide: false);
            Wall(g, 729.4f, 738f, z1, z1 + 0.06f, 1.0f, 2.5f, glass, collide: false);
            Wall(g, 727.6f, 729.0f, z1, z1 + 0.06f, 0f, 2.4f, dark, collide: false);                     // door
            for (float x = 721f; x < 738f; x += 3f)
                if (x < 727f || x > 729.4f) Wall(g, x - 0.05f, x + 0.05f, z1 + 0.04f, z1 + 0.09f, 1.0f, 2.5f, white, collide: false);
            // Rooftop sign on two legs.
            Box(g, "Sign leg", new Vector3(725f, G + h + 0.7f, 481f), new Vector3(0.15f, 1.4f, 0.15f), pole, collide: false);
            Box(g, "Sign leg", new Vector3(731f, G + h + 0.7f, 481f), new Vector3(0.15f, 1.4f, 0.15f), pole, collide: false);
            Sign(g, "DINER", new Vector3(728f, G + h + 1.6f, 481.1f), 7.5f, S180: true, ink: new Color(0.98f, 0.35f, 0.3f), board: new Color(0.96f, 0.94f, 0.86f));
            Sign(g, "DINER", new Vector3(728f, G + h + 1.6f, 480.9f), 7.5f, S180: false, ink: new Color(0.98f, 0.35f, 0.3f), board: new Color(0.96f, 0.94f, 0.86f));
            // Parking lines in the lot.
            for (int i = 0; i < 6; i++) Line(g, new Vector3(712f + i * 3f, G, 488.5f), 0.12f, 5f, lineWhite);
            // Picnic table on the side.
            Wall(g, 742f, 744f, 476f, 477f, 0.7f, 0.78f, wood);
            Wall(g, 742f, 744f, 475.2f, 475.6f, 0.42f, 0.48f, wood);
            Wall(g, 742f, 744f, 477.4f, 477.8f, 0.42f, 0.48f, wood);
            Wall(g, 742.2f, 742.4f, 475.2f, 477.8f, 0f, 0.7f, wood, collide: false);
            Wall(g, 743.6f, 743.8f, 475.2f, 477.8f, 0f, 0.7f, wood, collide: false);
        }

        static void Street()
        {
            var g = Group("Street");
            float cx = SandboxLayout.TownX, cz = SandboxLayout.TownZ, half = SandboxLayout.TownHalf, sh = SandboxLayout.StreetHalf;
            // Dashed centre lines, broken at the crossing.
            for (float x = cx - half + 4f; x < cx + half - 2f; x += 6f)
                if (Mathf.Abs(x - cx) > sh + 3f) Line(g, new Vector3(x, G, cz), 3f, 0.14f, yellow);
            for (float z = cz - half + 4f; z < cz + half - 4f; z += 6f)
                if (Mathf.Abs(z - cz) > sh + 3f) Line(g, new Vector3(cx, G, z), 0.14f, 3f, yellow);
            // Stop lines on the side street.
            Line(g, new Vector3(cx + sh * 0.5f, G, cz + sh + 1.2f), sh, 0.4f, lineWhite);
            Line(g, new Vector3(cx - sh * 0.5f, G, cz - sh - 1.2f), sh, 0.4f, lineWhite);
            // Street lights on the four corners, arms over the crossing.
            foreach (var (x, z, yaw) in new[] { (cx - sh - 1.2f, cz + sh + 1.2f, 135f), (cx + sh + 1.2f, cz + sh + 1.2f, 225f),
                                                (cx - sh - 1.2f, cz - sh - 1.2f, 45f), (cx + sh + 1.2f, cz - sh - 1.2f, 315f) })
            {
                var lamp = new GameObject("Street light").transform;
                lamp.SetParent(g, false);
                lamp.position = new Vector3(x, G, z);
                lamp.rotation = Quaternion.Euler(0f, yaw, 0f);
                Part(lamp, "Pole", new Vector3(0f, 3.5f, 0f), new Vector3(0.18f, 7f, 0.18f), pole, true);
                Part(lamp, "Arm", new Vector3(0f, 6.9f, 1.1f), new Vector3(0.1f, 0.1f, 2.2f), pole, false);
                Part(lamp, "Lamp", new Vector3(0f, 6.8f, 2.1f), new Vector3(0.35f, 0.15f, 0.6f), dark, false);
                Part(lamp, "Base", new Vector3(0f, 0.2f, 0f), new Vector3(0.4f, 0.4f, 0.4f), concrete, false);
            }
        }

        /// <summary>
        /// The lived-in bits that make it a town and not a set of boxes: lamps along the main street, drums and pallets
        /// round the backs of the shops, oil stains where trucks stand, tables and a dumpster at the diner, a bench by the
        /// parts shop door. All kept off the roads and out of the garage's way in.
        /// </summary>
        static void Clutter()
        {
            var g = Group("Town clutter");
            float cx = SandboxLayout.TownX, cz = SandboxLayout.TownZ, sh = SandboxLayout.StreetHalf;
            // Lamps down the main street, alternating sides, not at the crossing or in front of the garage doors.
            int k = 0;
            for (float x = cx - 56f; x <= cx + 56f; x += 16f, k++)
            {
                if (Mathf.Abs(x - cx) < 12f) continue;
                bool north = k % 2 == 0;
                if (north && x > 646f && x < 682f) north = false;
                float z = north ? cz + sh + 1.4f : cz - sh - 1.4f;
                var lamp = new GameObject("Street lamp").transform;
                lamp.SetParent(g, false);
                lamp.position = new Vector3(x, G, z);
                lamp.rotation = Quaternion.Euler(0f, north ? 180f : 0f, 0f);
                Part(lamp, "Pole", new Vector3(0f, 2.6f, 0f), new Vector3(0.12f, 5.2f, 0.12f), pole, true);
                Part(lamp, "Arm", new Vector3(0f, 5.1f, 0.5f), new Vector3(0.07f, 0.07f, 1f), pole, false);
                Part(lamp, "Lamp", new Vector3(0f, 5.0f, 0.95f), new Vector3(0.28f, 0.12f, 0.45f), dark, false);
                Part(lamp, "Glass", new Vector3(0f, 4.93f, 0.95f), new Vector3(0.22f, 0.02f, 0.38f), cream, false);
                Part(lamp, "Base", new Vector3(0f, 0.15f, 0f), new Vector3(0.3f, 0.3f, 0.3f), concrete, false);
            }
            // Behind the garage: drums, a pile of old tyres and a stack of pallets.
            Material[] drums = { YardKit.Rust(0), red, YardKit.Rust(2), teal, YardKit.Rust(1), yellow };
            var at = new[] { new Vector3(677.4f, G, 527.6f), new Vector3(678.1f, G, 528.4f), new Vector3(677.5f, G, 529.3f), new Vector3(678.3f, G, 530.2f), new Vector3(677.6f, G, 531.0f) };
            for (int i = 0; i < at.Length; i++) Drum(g, at[i], drums[i % drums.Length]);
            Tyres(g, new Vector3(678.2f, G, 524.6f), 3);
            Tyres(g, new Vector3(679.0f, G, 525.4f), 2);
            Pallets(g, new Vector3(651.0f, G, 529.5f), 5, 90f);
            // Behind the parts shop: pallets, crates and a couple of drums.
            Pallets(g, new Vector3(714.5f, G, 527.6f), 4, 0f);
            Pallets(g, new Vector3(716.2f, G, 527.7f), 2, 8f);
            for (int i = 0; i < 4; i++)
            {
                var c = Box(g, "Crate", new Vector3(719.2f + (i % 2) * 0.72f, G + 0.33f + (i / 2) * 0.66f, 527.4f), new Vector3(0.66f, 0.66f, 0.66f), wood);
                c.transform.rotation = Quaternion.Euler(0f, i * 7f, 0f);
            }
            Drum(g, new Vector3(726.4f, G, 527.5f), YardKit.Rust(3));
            Drum(g, new Vector3(727.2f, G, 527.2f), teal);
            // A bench by the shop door and a bin beside it.
            Box(g, "Bench seat", new Vector3(713.6f, G + 0.45f, 512.9f), new Vector3(1.6f, 0.06f, 0.4f), wood);
            Box(g, "Bench back", new Vector3(713.6f, G + 0.75f, 513.1f), new Vector3(1.6f, 0.3f, 0.05f), wood, collide: false);
            foreach (float bx in new[] { 712.95f, 714.25f }) Box(g, "Bench leg", new Vector3(bx, G + 0.21f, 512.9f), new Vector3(0.06f, 0.42f, 0.36f), dark, collide: false);
            Bin(g, new Vector3(711.9f, G, 513.0f));
            // The diner: picnic tables out the side, a dumpster round the back, planters along the front.
            foreach (var (px, pz) in new[] { (743.5f, 484.5f), (747.0f, 484.5f), (745.2f, 487.6f) }) Picnic(g, new Vector3(px, G, pz));
            Box(g, "Dumpster", new Vector3(742.6f, G + 0.65f, 474.8f), new Vector3(1.9f, 1.3f, 1.2f), green);
            Box(g, "Dumpster lid", new Vector3(742.6f, G + 1.33f, 474.9f), new Vector3(1.95f, 0.06f, 1.25f), dark, collide: false);
            for (float px = 718f; px <= 738f; px += 5f)
            {
                Box(g, "Planter", new Vector3(px, G + 0.25f, 483.2f), new Vector3(1.2f, 0.5f, 0.5f), concrete);
                Box(g, "Flowers", new Vector3(px, G + 0.56f, 483.2f), new Vector3(1.05f, 0.14f, 0.36f), FlowerMat((int)px), collide: false);
            }
            // Oil stains where trucks stand: in front of the garage bays and by the pumps.
            var stain = Stain();
            foreach (var (sx, sz, s) in new[] { (659f, 512f, 1.6f), (662.5f, 509f, 1.1f), (668f, 513f, 1.3f), (671f, 486f, 0.9f), (667.5f, 483.5f, 1.2f), (674.6f, 488.2f, 0.8f), (724f, 509f, 1.0f) })
                Line(g, new Vector3(sx, G + 0.002f, sz), s, s * 0.7f, stain);
            // Old asphalt: darker patches where it's been mended, and thin tar-sealed cracks, so the pavement isn't one flat sheet.
            var patch = PatchMat();
            var rnd = new System.Random(4242);
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            for (int i = 0; i < 26; i++)
            {
                bool alongMain = i % 2 == 0;
                float x = alongMain ? R(cx - 58f, cx + 58f) : cx + R(-sh + 0.8f, sh - 0.8f);
                float z = alongMain ? cz + R(-sh + 0.8f, sh - 0.8f) : R(cz - 58f, cz + 58f);
                if (Mathf.Abs(x - cx) < sh + 2f && Mathf.Abs(z - cz) < sh + 2f) continue;
                var q = new GameObject("Mend").transform; q.SetParent(g, false);
                Line(q, new Vector3(x, G + 0.004f, z), R(0.8f, 2.6f), R(0.6f, 1.8f), patch);
                q.GetChild(0).rotation = Quaternion.Euler(90f, R(-20f, 20f) + (alongMain ? 0f : 90f), 0f);
            }
            for (int i = 0; i < 40; i++)
            {
                float x = R(cx - 60f, cx + 60f), z = R(cz - 60f, cz + 60f);
                if (Mathf.Abs(z - cz) > sh && Mathf.Abs(x - cx) > sh && !(x > 646f && x < 694f && z > 503f && z < 516f) && !(x > 660f && x < 690f && z > 478f && z < 496f)) continue;   // roads and forecourts only
                float a = R(0f, 180f), len = R(1.2f, 3.5f);
                for (int s = 0; s < 3; s++)
                {
                    var c = new GameObject("Crack").transform; c.SetParent(g, false);
                    Line(c, new Vector3(x, G + 0.005f, z), 0.05f, len / 3f, stain);
                    c.GetChild(0).rotation = Quaternion.Euler(90f, a, 0f);
                    Vector3 step = Quaternion.Euler(0f, a, 0f) * Vector3.up * 0f + Quaternion.Euler(0f, a, 0f) * Vector3.forward * (len / 3f);
                    x += step.x; z += step.z; a += R(-35f, 35f);
                }
            }
            Bin(g, new Vector3(cx + sh + 2.2f, G, cz - sh - 2.4f));
            Bin(g, new Vector3(cx - sh - 2.2f, G, cz + sh + 2.4f));
        }

        static void Pallets(Transform parent, Vector3 at, int count, float yaw)
        {
            for (int i = 0; i < count; i++)
            {
                var p = new GameObject("Pallet").transform;
                p.SetParent(parent, false);
                p.position = at + Vector3.up * (i * 0.145f);
                p.rotation = Quaternion.Euler(0f, yaw + (i % 2) * 4f - 2f, 0f);
                for (int s = -2; s <= 2; s++) Part(p, "Slat", new Vector3(s * 0.25f, 0.13f, 0f), new Vector3(0.14f, 0.025f, 1.2f), wood, false);
                for (int s = -1; s <= 1; s++) Part(p, "Runner", new Vector3(0f, 0.06f, s * 0.55f), new Vector3(1.1f, 0.1f, 0.1f), wood, s == 0);
            }
        }

        static void Bin(Transform parent, Vector3 at)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Bin";
            go.transform.SetParent(parent, false);
            go.transform.position = at + Vector3.up * 0.45f;
            go.transform.localScale = new Vector3(0.5f, 0.45f, 0.5f);
            go.GetComponent<MeshRenderer>().sharedMaterial = green;
        }

        static void Picnic(Transform parent, Vector3 at)
        {
            var t = new GameObject("Picnic table").transform;
            t.SetParent(parent, false);
            t.position = at;
            Part(t, "Top", new Vector3(0f, 0.74f, 0f), new Vector3(1.8f, 0.05f, 0.75f), wood, true);
            foreach (float s in new[] { -0.62f, 0.62f }) Part(t, "Seat", new Vector3(0f, 0.44f, s), new Vector3(1.8f, 0.05f, 0.28f), wood, false);
            foreach (float s in new[] { -0.7f, 0.7f }) Part(t, "Frame", new Vector3(s, 0.37f, 0f), new Vector3(0.06f, 0.74f, 1.5f), wood, false);
        }

        static Material patchMat;
        static Material PatchMat() => patchMat != null ? patchMat : patchMat = Surfaces.Worn("Asphalt patch", new Color(0.17f, 0.17f, 0.175f, 1f), 0.15f, 0f, Surfaces.Bump.Grime, 0.35f);

        static Material stainMat;
        static Material Stain() => stainMat != null ? stainMat : stainMat = Surfaces.Worn("Oil stain", new Color(0.12f, 0.115f, 0.11f, 1f), 0.6f, 0f, Surfaces.Bump.Grime, 0.2f);

        static readonly Material[] flowerMats = new Material[3];
        static Material FlowerMat(int i)
        {
            i = Mathf.Abs(i) % 3;
            if (flowerMats[i] != null) return flowerMats[i];
            Color c = i == 0 ? new Color(0.85f, 0.25f, 0.3f) : i == 1 ? new Color(0.95f, 0.8f, 0.25f) : new Color(0.55f, 0.35f, 0.8f);
            return flowerMats[i] = Surfaces.Worn("Planter flowers", c, 0.2f, 0f, Surfaces.Bump.Grime, 0.6f);
        }

        // ------------------------------------------------------------ pieces

        static Transform Group(string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root, false);
            return t;
        }

        /// <summary>A box between two corners on the ground plan, from height y0 to y1 above the ground.</summary>
        static GameObject Wall(Transform parent, float x0, float x1, float z0, float z1, float y0, float y1, Material m, bool collide = true)
        {
            var size = new Vector3(x1 - x0, y1 - y0, z1 - z0);
            return Box(parent, "Wall", new Vector3((x0 + x1) * 0.5f, G + (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), size, m, collide);
        }

        static GameObject Box(Transform parent, string name, Vector3 centre, Vector3 size, Material m, bool collide = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = centre;
            go.AddComponent<MeshFilter>().sharedMesh = Surfaces.MetricBox(size);
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            if (collide) go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        static void Part(Transform parent, string name, Vector3 local, Vector3 size, Material m, bool collide)
        {
            var go = Box(parent, name, Vector3.zero, size, m, collide);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.identity;
        }

        static void Line(Transform parent, Vector3 centre, float sizeX, float sizeZ, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(go.GetComponent<Collider>());
            go.name = "Paint";
            go.transform.SetParent(parent, false);
            go.transform.position = centre + Vector3.up * 0.025f;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(sizeX, sizeZ, 1f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void Drum(Transform parent, Vector3 at, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Oil drum";
            go.transform.SetParent(parent, false);
            go.transform.position = at + Vector3.up * 0.45f;
            go.transform.localScale = new Vector3(0.6f, 0.45f, 0.6f);
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        static void Tyres(Transform parent, Vector3 at, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "Old tyre";
                go.transform.SetParent(parent, false);
                go.transform.position = at + new Vector3(0.03f * (i % 2), 0.13f + i * 0.26f, 0f);
                go.transform.localScale = new Vector3(0.75f, 0.13f, 0.75f);
                go.GetComponent<MeshRenderer>().sharedMaterial = rubber;
            }
        }

        /// <summary>A painted board with block letters. Faces south (seen from the south) unless S180, then north.</summary>
        internal static GameObject Sign(Transform parent, string text, Vector3 centre, float width, bool S180, Color ink, Color board)
        {
            var tex = PixelFont.Render(text, ink, board);
            float height = width * tex.height / tex.width;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(go.GetComponent<Collider>());
            go.name = "Sign: " + text;
            go.transform.SetParent(parent, false);
            go.transform.position = centre;
            go.transform.rotation = Quaternion.Euler(0f, S180 ? 180f : 0f, 0f);
            go.transform.localScale = new Vector3(width, height, 1f);
            go.GetComponent<MeshRenderer>().sharedMaterial = Surfaces.Picture("Sign " + text, tex);
            return go;
        }

        static void MakeMaterials()
        {
            if (siding != null) return;
            siding = Surfaces.Worn("Town siding", new Color(0.42f, 0.47f, 0.5f), 0.35f, 0.5f, Surfaces.Bump.Corrugated, 1f, 1.5f);
            roofMetal = Surfaces.Worn("Town roof", new Color(0.28f, 0.28f, 0.29f), 0.3f, 0.5f, Surfaces.Bump.Corrugated, 1f, 1.5f);
            rollDoor = Surfaces.Worn("Town roll door", new Color(0.6f, 0.58f, 0.52f), 0.3f, 0.3f, Surfaces.Bump.Siding, 1.2f, 1.2f);
            concrete = Surfaces.Worn("Town concrete", new Color(0.6f, 0.58f, 0.54f), 0.15f, 0f, Surfaces.Bump.Grime, 0.8f, 3f);
            brick = Surfaces.Worn("Town brick", new Color(0.62f, 0.3f, 0.22f), 0.12f, 0f, Surfaces.Bump.Brick, 1.3f, 1.6f, brickColours: true);
            cream = Surfaces.Worn("Town cream siding", new Color(0.88f, 0.82f, 0.68f), 0.2f, 0f, Surfaces.Bump.Siding, 1f, 1.8f);
            teal = Surfaces.Worn("Town teal", new Color(0.12f, 0.45f, 0.45f), 0.3f, 0f, Surfaces.Bump.Grime, 0.5f, 2f);
            glass = Surfaces.Worn("Town glass", new Color(0.05f, 0.07f, 0.09f), 0.85f, 0f, Surfaces.Bump.Grime, 0.1f, 2f);
            dark = Surfaces.Worn("Town dark", new Color(0.07f, 0.07f, 0.07f), 0.25f, 0f, Surfaces.Bump.Grime, 0.5f, 1.5f);
            red = Surfaces.Worn("Town red", new Color(0.7f, 0.12f, 0.09f), 0.35f, 0f, Surfaces.Bump.Grime, 0.4f, 2f);
            white = Surfaces.Worn("Town white", new Color(0.82f, 0.82f, 0.79f), 0.3f, 0f, Surfaces.Bump.Grime, 0.4f, 2f);
            yellow = Surfaces.Worn("Town line yellow", new Color(0.85f, 0.62f, 0.1f), 0.2f, 0f, Surfaces.Bump.Grime, 0.3f);
            lineWhite = Surfaces.Worn("Town line white", new Color(0.85f, 0.85f, 0.82f), 0.2f, 0f, Surfaces.Bump.Grime, 0.3f);
            pole = Surfaces.Worn("Town pole", new Color(0.35f, 0.36f, 0.36f), 0.35f, 0.6f, Surfaces.Bump.Grime, 0.5f, 1.5f);
            wood = Surfaces.Worn("Town wood", new Color(0.45f, 0.32f, 0.2f), 0.15f, 0f, Surfaces.Bump.Bark, 0.8f, 1f);
            rubber = Surfaces.Worn("Town rubber", new Color(0.04f, 0.04f, 0.04f), 0.15f, 0f, Surfaces.Bump.Grime, 0.9f);
            green = Surfaces.Worn("Town awning", new Color(0.14f, 0.32f, 0.18f), 0.15f, 0f, Surfaces.Bump.Siding, 0.6f, 0.6f);
        }
    }

    /// <summary>Blocky 5 x 7 letters for signs, drawn into a small texture.</summary>
    public static class PixelFont
    {
        static readonly Dictionary<char, string[]> glyphs = new Dictionary<char, string[]>
        {
            ['A'] = new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
            ['B'] = new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." },
            ['C'] = new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." },
            ['D'] = new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." },
            ['E'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" },
            ['F'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." },
            ['G'] = new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".###." },
            ['H'] = new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
            ['I'] = new[] { ".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###." },
            ['J'] = new[] { "..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##.." },
            ['K'] = new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" },
            ['L'] = new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" },
            ['M'] = new[] { "#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#" },
            ['N'] = new[] { "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#", "#...#" },
            ['O'] = new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
            ['P'] = new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." },
            ['R'] = new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" },
            ['S'] = new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." },
            ['T'] = new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." },
            ['U'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
            ['V'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.." },
            ['W'] = new[] { "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "##.##", "#...#" },
            ['Y'] = new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." },
        };

        /// <summary>Text in block capitals on a board with a thin border. Each letter pixel is 4 x 4 texels.</summary>
        public static Texture2D Render(string text, Color ink, Color board)
        {
            const int px = 4, pad = 2;
            text = text.ToUpperInvariant();
            int cols = text.Length * 6 - 1 + pad * 2, rows = 7 + pad * 2;
            var tex = new Texture2D(cols * px, rows * px, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Sign " + text };
            var pixels = new Color[tex.width * tex.height];
            Color edge = Color.Lerp(board, Color.black, 0.35f);
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                Color col = (r == 0 || c == 0 || r == rows - 1 || c == cols - 1) ? edge : board;
                int gr = rows - 1 - r - pad, gc = c - pad;                    // glyph row from the top, glyph column
                if (gr >= 0 && gr < 7 && gc >= 0)
                {
                    int ch = gc / 6, cx = gc % 6;
                    if (ch < text.Length && cx < 5 && glyphs.TryGetValue(text[ch], out var g) && g[gr][cx] == '#') col = ink;
                }
                for (int y = 0; y < px; y++)
                for (int x = 0; x < px; x++)
                    pixels[(r * px + y) * tex.width + c * px + x] = col;
            }
            tex.SetPixels(pixels);
            tex.Apply(false);
            return tex;
        }
    }
}
