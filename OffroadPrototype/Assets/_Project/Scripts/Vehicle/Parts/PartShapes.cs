using UnityEngine;

namespace Offroad.Vehicle.Parts
{
    /// <summary>Plain colours for parts, made once and shared (the paint is made per vehicle).</summary>
    public static class PartMaterials
    {
        static Material black, metal, rubber, steelWheel, glass, lamp, tail, seat, rust, rope, shock, steel, tube;

        public static Material Black => black ??= Worn("Part black", new Color(0.05f, 0.05f, 0.05f), 0.3f, 0f);
        public static Material Metal => metal ??= Worn("Part metal", new Color(0.22f, 0.22f, 0.23f), 0.4f, 0.7f);
        public static Material Rubber => rubber ??= Worn("Part rubber", new Color(0.03f, 0.03f, 0.03f), 0.15f, 0f, 0.9f);
        public static Material SteelWheel => steelWheel ??= Worn("Part steel wheel", new Color(0.62f, 0.62f, 0.6f), 0.4f, 0.5f);
        public static Material Glass => glass ??= Make("Part glass", new Color(0.04f, 0.06f, 0.08f), 0.92f, 0f);
        public static Material Lamp => lamp ??= Make("Part lamp", new Color(0.95f, 0.93f, 0.85f), 0.9f, 0f);
        public static Material Tail => tail ??= Make("Part tail lamp", new Color(0.6f, 0.03f, 0.02f), 0.85f, 0f);
        public static Material Seat => seat ??= Worn("Part seat", new Color(0.18f, 0.16f, 0.14f), 0.2f, 0f, 0.9f);
        public static Material Rust => rust ??= Worn("Part rust", new Color(0.36f, 0.19f, 0.1f), 0.12f, 0.1f, 1f);
        public static Material Spring => rope ??= Worn("Part spring", new Color(0.85f, 0.64f, 0.08f), 0.4f, 0.2f);
        public static Material Shock => shock ??= Worn("Part shock", new Color(0.78f, 0.24f, 0.08f), 0.4f, 0.1f);
        public static Material Tube => tube ??= Worn("Part tube", new Color(0.3f, 0.32f, 0.3f), 0.35f, 0.5f);
        public static Material Steel => steel ??= Worn("Part steel", new Color(0.5f, 0.5f, 0.52f), 0.4f, 0.6f);

        /// <summary>
        /// The body colour of one vehicle: old paint, dull and a bit grimy. Named TruckPaint so recolouring code finds it.
        /// </summary>
        public static Material Paint(Color c) => Worn("TruckPaint (part)", c, 0.4f, 0.05f, 0.35f);

        static Material Worn(string name, Color c, float smooth, float metallic, float bump = 0.6f) =>
            Offroad.World.Surfaces.Worn(name, c, smooth, metallic, Offroad.World.Surfaces.Bump.Grime, bump);

        static Material Make(string name, Color c, float smooth, float metallic)
        {
            var shader = Shader.Find("HDRP/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            return m;
        }
    }

    /// <summary>The shapes and colliders each part makes. Placeholder primitives for now; real models swap in later.</summary>
    public static class PartShapes
    {
        static Material concrete, wood;

        public static void Nothing(PartBuild b) { }

        /// <summary>A square tube from a to b (vehicle space of the part).</summary>
        /// <summary>
        /// A tube drawn in the garage, from the placement's position to its end. Round, with a solid collider
        /// along it, and a small steel collar at each end where it bolts to whatever it meets.
        /// </summary>
        public static void DrawnTube(PartBuild b)
        {
            var pl = b.placement;
            Vector3 d = pl.end - pl.position;
            float len = d.magnitude;
            if (len < 0.01f) return;
            float dia = pl.Diameter;
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, d / len);
            if (pl.IsWood) { Timber(b, d, len, dia); return; }
            var t = b.Cylinder("Tube", d * 0.5f, new Vector3(dia, len, dia), b.Paint != null ? b.Paint : PartMaterials.Tube);
            t.localRotation = rot;
            foreach (Vector3 e in new[] { Vector3.zero, d })
            {
                var c = b.Cylinder("Collar", e, new Vector3(dia * 1.35f, Mathf.Min(0.06f, len * 0.3f), dia * 1.35f), PartMaterials.Steel);
                c.localRotation = rot;
            }
            var col = b.Solid("Tube", Vector3.zero, new Vector3(Mathf.Max(dia, 0.05f), Mathf.Max(dia, 0.05f), len));
            col.transform.localPosition = d * 0.5f;
            col.transform.localRotation = Quaternion.LookRotation(d / len, Mathf.Abs(d.y / len) > 0.95f ? Vector3.forward : Vector3.up);
        }

        static Material sawn;
        public static Material Sawn => sawn != null ? sawn : sawn = Offroad.World.Surfaces.Worn("Sawn timber", new Color(0.62f, 0.46f, 0.28f), 0.1f, 0f, Offroad.World.Surfaces.Bump.Grime, 0.9f);

        /// <summary>A square timber with a bolted steel plate at each end.</summary>
        static void Timber(PartBuild b, Vector3 d, float len, float side)
        {
            Quaternion along = Quaternion.LookRotation(d / len, Mathf.Abs(d.y / len) > 0.95f ? Vector3.forward : Vector3.up);
            b.Box("Timber", d * 0.5f, new Vector3(side, side, len), Sawn).localRotation = along;
            foreach (float e in new[] { 0f, 1f })
            {
                Vector3 at = d * e + d / len * (e < 0.5f ? 0.05f : -0.05f);
                b.Box("Plate", at, new Vector3(side + 0.012f, side * 0.6f, Mathf.Min(0.12f, len * 0.3f)), PartMaterials.Black).localRotation = along;
                b.Box("Bolt", at, new Vector3(side + 0.035f, 0.022f, 0.022f), PartMaterials.Steel).localRotation = along;
            }
            var col = b.Solid("Timber", Vector3.zero, new Vector3(side, side, len));
            col.transform.localPosition = d * 0.5f;
            col.transform.localRotation = along;
        }

        static Material tankRed, drumBlue;

        /// <summary>A fuel tank sitting on its bolt point: a strapped box, or an oil drum lying on two cradles.</summary>
        public static void FuelTank(PartBuild b)
        {
            var t = b.spec.tank;
            Vector3 s = t.size, m = t.middle;
            if (tankRed == null) tankRed = Offroad.World.Surfaces.Worn("Tank red", new Color(0.5f, 0.09f, 0.06f), 0.35f, 0.1f, Offroad.World.Surfaces.Bump.Grime, 0.6f);
            if (drumBlue == null) drumBlue = Offroad.World.Surfaces.Worn("Drum blue", new Color(0.1f, 0.2f, 0.36f), 0.35f, 0.1f, Offroad.World.Surfaces.Bump.Grime, 0.7f);
            if (t.round)
            {
                b.Cylinder("Drum", m, new Vector3(s.x, s.z, s.y), drumBlue, new Vector3(90f, 0f, 0f));
                foreach (float z in new[] { -0.48f, -0.17f, 0.17f, 0.48f }) b.Cylinder("Rib", m + Vector3.forward * (z * s.z), new Vector3(s.x + 0.02f, 0.02f, s.y + 0.02f), drumBlue, new Vector3(90f, 0f, 0f));
                foreach (float z in new[] { -0.3f, 0.3f }) b.Box("Cradle", new Vector3(0f, 0.04f, z * s.z), new Vector3(s.x * 0.8f, 0.08f, 0.06f), PartMaterials.Black);
                b.Cylinder("Cap", m + new Vector3(0f, s.y * 0.5f, s.z * 0.3f), new Vector3(0.08f, 0.04f, 0.08f), PartMaterials.Steel);
            }
            else
            {
                b.Box("Tank", m, new Vector3(s.x, s.y * 0.94f, s.z), s.x > 0.45f ? PartMaterials.Rust : tankRed);
                b.Box("Seam", m, new Vector3(s.x + 0.02f, 0.012f, s.z + 0.02f), PartMaterials.Black);
                foreach (float x in new[] { -0.3f, 0.3f }) b.Box("Strap", m + Vector3.right * (x * s.x), new Vector3(0.03f, s.y + 0.006f, s.z + 0.008f), PartMaterials.Metal);
                b.Cylinder("Cap", m + new Vector3(s.x * 0.1f, s.y * 0.5f + 0.01f, 0f), new Vector3(0.06f, 0.04f, 0.06f), PartMaterials.Black);
            }
            b.Solid("Tank", m, s);
        }

        /// <summary>Sawn planks on two bearers with a low board all round: lighter than the log bed, and weaker.</summary>
        public static void PlankBed(PartBuild b)
        {
            for (int s = -1; s <= 1; s += 2) b.Box("Bearer", new Vector3(0f, 0.035f, s * 0.42f), new Vector3(1.1f, 0.07f, 0.07f), Sawn);
            for (int i = 0; i < 7; i++) b.Box("Plank", new Vector3(-0.48f + i * 0.16f, 0.085f, (i * 29 % 5 - 2) * 0.006f), new Vector3(0.15f, 0.03f, 1.24f), Sawn);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box("Side", new Vector3(s * 0.555f, 0.17f, 0f), new Vector3(0.03f, 0.14f, 1.26f), Sawn);
                b.Box("End", new Vector3(0f, 0.17f, s * 0.625f), new Vector3(1.1f, 0.14f, 0.03f), Sawn);
                for (int e = -1; e <= 1; e += 2) b.Box("Corner", new Vector3(s * 0.555f, 0.17f, e * 0.6f), new Vector3(0.04f, 0.1f, 0.08f), PartMaterials.Black);
                b.Solid("Side", new Vector3(s * 0.555f, 0.17f, 0f), new Vector3(0.03f, 0.14f, 1.26f));
            }
            b.Solid("Bed", new Vector3(0f, 0.05f, 0f), new Vector3(1.12f, 0.1f, 1.25f));
        }

        static void Tube(PartBuild b, Vector3 a, Vector3 c, float t, Material m)
        {
            Vector3 d = c - a;
            var tr = b.Box("Tube", (a + c) * 0.5f, new Vector3(t, t, d.magnitude), m);
            tr.localRotation = Quaternion.LookRotation(d.normalized, Mathf.Abs(d.normalized.y) > 0.95f ? Vector3.forward : Vector3.up);
        }

        /// <summary>
        /// A home-made tube buggy frame: two low rails, a floor pan for the seat, a roll hoop behind the driver,
        /// a dash hoop in front, and a cradle at the back for the engine. Same wheelbase as the micro truck, so
        /// its axles bolt straight on.
        /// </summary>
        public static void BuggyFrame(PartBuild b)
        {
            var m = PartMaterials.Tube;
            const float y = 0.44f, front = 1.3f, back = -1.45f, x = 0.42f;
            foreach (float s in new[] { -1f, 1f })
            {
                Tube(b, new Vector3(s * x, y, back), new Vector3(s * x, y, front), 0.06f, m);                          // rail
                Tube(b, new Vector3(s * x, y, front), new Vector3(s * 0.3f, y + 0.3f, front + 0.12f), 0.05f, m);        // nose up
                Tube(b, new Vector3(s * 0.5f, y + 0.05f, -0.35f), new Vector3(s * 0.48f, 1.62f, -0.42f), 0.055f, m);   // roll hoop leg
                Tube(b, new Vector3(s * 0.48f, 1.62f, -0.42f), new Vector3(s * 0.45f, 1.05f, 0.75f), 0.045f, m);       // top bar to the dash
                Tube(b, new Vector3(s * x, y, 0.75f), new Vector3(s * 0.45f, 1.05f, 0.75f), 0.045f, m);                // dash hoop leg
                Tube(b, new Vector3(s * 0.48f, 1.3f, -0.42f), new Vector3(s * x, y + 0.1f, back + 0.15f), 0.045f, m);  // brace back
                Tube(b, new Vector3(s * x, y + 0.35f, back + 0.05f), new Vector3(s * x, y + 0.35f, -0.4f), 0.04f, m);  // engine cradle top
                Tube(b, new Vector3(s * x, y, back + 0.05f), new Vector3(s * x, y + 0.35f, back + 0.05f), 0.04f, m);
            }
            Tube(b, new Vector3(-0.48f, 1.62f, -0.42f), new Vector3(0.48f, 1.62f, -0.42f), 0.055f, m);
            Tube(b, new Vector3(-0.45f, 1.05f, 0.75f), new Vector3(0.45f, 1.05f, 0.75f), 0.045f, m);
            Tube(b, new Vector3(-0.3f, y + 0.3f, front + 0.12f), new Vector3(0.3f, y + 0.3f, front + 0.12f), 0.05f, m);
            foreach (float z in new[] { front, 0.75f, -0.4f, back })
                Tube(b, new Vector3(-x, y, z), new Vector3(x, y, z), 0.05f, m);
            b.Box("Floor pan", new Vector3(0f, y - 0.02f, 0.2f), new Vector3(0.82f, 0.02f, 1.1f), PartMaterials.Metal);
            b.Solid("Rails", new Vector3(0f, y, (front + back) * 0.5f), new Vector3(0.9f, 0.1f, front - back));
            b.Solid("Hoop", new Vector3(0f, 1.6f, -0.42f), new Vector3(1.0f, 0.08f, 0.08f));
        }

        /// <summary>A plastic bucket seat on a steel base.</summary>
        public static void BucketSeat(PartBuild b)
        {
            b.Box("Base", new Vector3(0f, 0.04f, 0f), new Vector3(0.36f, 0.08f, 0.4f), PartMaterials.Black);
            b.Box("Cushion", new Vector3(0f, 0.13f, 0.02f), new Vector3(0.46f, 0.1f, 0.44f), PartMaterials.Seat);
            b.Box("Back", new Vector3(0f, 0.45f, -0.22f), new Vector3(0.46f, 0.6f, 0.08f), PartMaterials.Seat, new Vector3(-10f, 0f, 0f));
            b.Box("SideL", new Vector3(-0.24f, 0.3f, -0.05f), new Vector3(0.05f, 0.3f, 0.4f), PartMaterials.Seat);
            b.Box("SideR", new Vector3(0.24f, 0.3f, -0.05f), new Vector3(0.05f, 0.3f, 0.4f), PartMaterials.Seat);
        }

        /// <summary>The garage dolly stand: two yellow beams on castors, holding a build up while you work.</summary>
        public static void DollyStand(PartBuild b)
        {
            var y = PartMaterials.Spring;
            foreach (float s in new[] { -1f, 1f })
                b.Box("Beam", new Vector3(s * 0.4f, 0.3f, 0f), new Vector3(0.1f, 0.08f, 2.4f), y);
            foreach (float z in new[] { 0.95f, 0f, -0.95f })
                b.Box("Cross", new Vector3(0f, 0.3f, z), new Vector3(0.8f, 0.05f, 0.08f), y);
            b.Solid("Stand", new Vector3(0f, 0.3f, 0f), new Vector3(0.9f, 0.08f, 2.4f));
        }

        public static void MicroFrame(PartBuild b)
        {
            float y = MicroDims.FrameY;
            // Two rails and the crossmembers between them.
            b.Box("RailL", new Vector3(-0.4f, y, -0.25f), new Vector3(0.07f, 0.12f, 3.0f), PartMaterials.Black);
            b.Box("RailR", new Vector3(0.4f, y, -0.25f), new Vector3(0.07f, 0.12f, 3.0f), PartMaterials.Black);
            foreach (float z in new[] { 1.2f, 0.32f, -0.6f, -1.72f })
                b.Box("Cross", new Vector3(0f, y, z), new Vector3(0.8f, 0.08f, 0.07f), PartMaterials.Black);
            b.Solid("Frame", new Vector3(0f, y, -0.25f), new Vector3(0.9f, 0.12f, 3.0f));
            // Fuel tank between the rails under the bed.
            b.Box("FuelTank", new Vector3(-0.15f, y - 0.06f, -0.95f), new Vector3(0.5f, 0.2f, 0.4f), PartMaterials.Metal);
        }

        /// <summary>The same engine you carried home, sitting in the vehicle.</summary>
        static void EngineLook(PartBuild b, Vector3 at)
        {
            var g = Offroad.Salvage.PartLooks.Make(b.spec.id);
            foreach (var c in g.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            g.transform.SetParent(b.part, false);
            g.transform.localPosition = at;
        }

        public static void MicroEngine(PartBuild b)
        {
            // Engine and gearbox sit low under the seat, behind the front wheels.
            EngineLook(b, new Vector3(0f, -0.2f, 0.12f));
            // Exhaust runs back along the right rail to a muffler under the bed.
            b.Box("Exhaust", new Vector3(0.3f, -0.08f, -0.7f), new Vector3(0.05f, 0.05f, 1.0f), PartMaterials.Rust);
            b.Cylinder("Muffler", new Vector3(0.3f, -0.04f, -1.35f), new Vector3(0.18f, 0.2f, 0.18f), PartMaterials.Rust, new Vector3(90f, 0f, 0f));
        }

        public static void MicroCab(PartBuild b)
        {
            var paint = b.Paint;
            const float W = MicroDims.Width, front = MicroDims.FrontZ, back = 0.32f, floor = MicroDims.FloorY;
            float midZ = (front + back) * 0.5f, len = front - back;
            float x = W * 0.5f;
            // Flat nose with the lamps and a grille slot.
            b.Box("Nose", new Vector3(0f, 0.86f, front - 0.04f), new Vector3(W, 0.62f, 0.08f), paint);
            b.Box("Grille", new Vector3(0f, 1.0f, front + 0.001f), new Vector3(0.9f, 0.08f, 0.02f), PartMaterials.Black);
            b.Box("HeadlampL", new Vector3(-0.5f, 0.78f, front + 0.002f), new Vector3(0.2f, 0.14f, 0.02f), PartMaterials.Lamp);
            b.Box("HeadlampR", new Vector3(0.5f, 0.78f, front + 0.002f), new Vector3(0.2f, 0.14f, 0.02f), PartMaterials.Lamp);
            b.Box("Bumper", new Vector3(0f, 0.5f, front + 0.02f), new Vector3(W + 0.02f, 0.13f, 0.1f), PartMaterials.Black);
            // Windscreen leaning back, roof, rear wall.
            b.Box("Windscreen", new Vector3(0f, 1.42f, front - 0.1f), new Vector3(W - 0.1f, 0.58f, 0.03f), PartMaterials.Glass, new Vector3(-12f, 0f, 0f));
            b.Box("Roof", new Vector3(0f, 1.74f, midZ - 0.04f), new Vector3(W - 0.02f, 0.06f, len - 0.1f), paint);
            b.Box("BackWall", new Vector3(0f, 1.15f, back + 0.03f), new Vector3(W - 0.02f, 1.18f, 0.05f), paint);
            b.Box("BackWindow", new Vector3(0f, 1.42f, back + 0.001f), new Vector3(0.9f, 0.3f, 0.02f), PartMaterials.Glass);
            b.Box("Floor", new Vector3(0f, floor, midZ), new Vector3(W - 0.06f, 0.04f, len), PartMaterials.Black);
            for (int s = -1; s <= 1; s += 2)
            {
                // Doors above the wheel, side windows, and the panel ahead of and behind the open wheel arch.
                b.Box("Door", new Vector3(s * x, 0.9f, midZ - 0.03f), new Vector3(0.04f, 0.56f, len - 0.25f), paint);
                b.Box("SideWindow", new Vector3(s * x, 1.42f, midZ - 0.05f), new Vector3(0.03f, 0.5f, len - 0.35f), PartMaterials.Glass);
                b.Box("PillarA", new Vector3(s * (x - 0.02f), 1.42f, front - 0.12f), new Vector3(0.06f, 0.6f, 0.06f), paint, new Vector3(-12f, 0f, 0f));
                b.Box("PillarB", new Vector3(s * (x - 0.02f), 1.42f, back + 0.06f), new Vector3(0.06f, 0.6f, 0.08f), paint);
                b.Box("CornerFront", new Vector3(s * x, 0.52f, front - 0.12f), new Vector3(0.04f, 0.24f, 0.22f), paint);
                b.Box("CornerBack", new Vector3(s * x, 0.52f, back + 0.16f), new Vector3(0.04f, 0.24f, 0.24f), paint);
                b.Box("Step", new Vector3(s * (x - 0.05f), 0.5f, back + 0.16f), new Vector3(0.12f, 0.03f, 0.24f), PartMaterials.Black);
                b.Box("Mirror", new Vector3(s * (x + 0.16f), 1.25f, front - 0.05f), new Vector3(0.05f, 0.18f, 0.12f), PartMaterials.Black);
                b.Box("MirrorArm", new Vector3(s * (x + 0.08f), 1.2f, front - 0.05f), new Vector3(0.16f, 0.02f, 0.02f), PartMaterials.Black);
            }
            // Steering wheel on the right (these trucks are right-hand drive).
            b.Cylinder("SteeringWheel", new Vector3(0.32f, 1.12f, front - 0.42f), new Vector3(0.36f, 0.015f, 0.36f), PartMaterials.Black, new Vector3(-55f, 0f, 0f));
            b.Box("Dash", new Vector3(0f, 1.02f, front - 0.25f), new Vector3(W - 0.1f, 0.12f, 0.3f), PartMaterials.Black);

            b.Solid("Cab", new Vector3(0f, 1.15f, midZ), new Vector3(W, 1.18f, len));
            b.Solid("Nose", new Vector3(0f, 0.6f, front - 0.08f), new Vector3(W, 0.2f, 0.16f));
        }

        public static void BenchSeat(PartBuild b)
        {
            b.Box("Cushion", new Vector3(0f, 0f, 0f), new Vector3(1.1f, 0.1f, 0.45f), PartMaterials.Seat);
            b.Box("Back", new Vector3(0f, 0.3f, -0.25f), new Vector3(1.1f, 0.5f, 0.08f), PartMaterials.Seat, new Vector3(-8f, 0f, 0f));
        }

        public static void MicroBed(PartBuild b)
        {
            var paint = b.Paint;
            const float W = MicroDims.Width, L = 2.0f, y = MicroDims.BedY;
            float x = W * 0.5f;
            b.Box("Deck", new Vector3(0f, y, 0f), new Vector3(W, 0.04f, L), PartMaterials.Metal);
            b.Box("Bearers", new Vector3(0f, y - 0.06f, 0f), new Vector3(0.9f, 0.08f, L - 0.1f), PartMaterials.Black);
            b.Box("SideL", new Vector3(-x, y + 0.16f, 0f), new Vector3(0.04f, 0.28f, L), paint);
            b.Box("SideR", new Vector3(x, y + 0.16f, 0f), new Vector3(0.04f, 0.28f, L), paint);
            b.Box("Tailgate", new Vector3(0f, y + 0.16f, -L * 0.5f + 0.02f), new Vector3(W, 0.28f, 0.04f), paint);
            b.Box("TailL", new Vector3(-x + 0.14f, y - 0.1f, -L * 0.5f - 0.01f), new Vector3(0.18f, 0.1f, 0.03f), PartMaterials.Tail);
            b.Box("TailR", new Vector3(x - 0.14f, y - 0.1f, -L * 0.5f - 0.01f), new Vector3(0.18f, 0.1f, 0.03f), PartMaterials.Tail);
            // Guard frame behind the cab: a ladder of bars.
            float gz = L * 0.5f + 0.06f;
            b.Box("GuardTop", new Vector3(0f, 1.62f, gz), new Vector3(W - 0.04f, 0.04f, 0.04f), PartMaterials.Black);
            b.Box("GuardPostL", new Vector3(-x + 0.03f, 1.15f, gz), new Vector3(0.04f, 0.95f, 0.04f), PartMaterials.Black);
            b.Box("GuardPostR", new Vector3(x - 0.03f, 1.15f, gz), new Vector3(0.04f, 0.95f, 0.04f), PartMaterials.Black);
            for (int i = 0; i < 5; i++)
                b.Box("GuardBar", new Vector3(-0.44f + i * 0.22f, 1.25f, gz), new Vector3(0.025f, 0.75f, 0.025f), PartMaterials.Black);

            b.Solid("Deck", new Vector3(0f, y - 0.03f, 0f), new Vector3(W, 0.1f, L));
            b.Solid("SideL", new Vector3(-x, y + 0.16f, 0f), new Vector3(0.05f, 0.28f, L));
            b.Solid("SideR", new Vector3(x, y + 0.16f, 0f), new Vector3(0.05f, 0.28f, L));
            b.Solid("Tailgate", new Vector3(0f, y + 0.16f, -L * 0.5f + 0.02f), new Vector3(W, 0.28f, 0.05f));
        }

        public static void SmallWinch(PartBuild b)
        {
            b.Cylinder("Drum", Vector3.zero, new Vector3(0.14f, 0.16f, 0.14f), PartMaterials.Black, new Vector3(0f, 0f, 90f));
            b.Cylinder("Rope", Vector3.zero, new Vector3(0.15f, 0.12f, 0.15f), PartMaterials.Rust, new Vector3(0f, 0f, 90f));
            b.Box("Motor", new Vector3(0.22f, 0f, 0f), new Vector3(0.12f, 0.12f, 0.12f), PartMaterials.Metal);
            b.Box("Fairlead", new Vector3(0f, 0f, 0.08f), new Vector3(0.16f, 0.06f, 0.03f), PartMaterials.Metal);
            b.WinchHook = b.ToVehicle(new Vector3(0f, 0f, 0.1f));
        }

        public static void RattlerEngine(PartBuild b)
        {
            EngineLook(b, new Vector3(0f, -0.22f, 0.08f));
            b.Box("Exhaust", new Vector3(0.3f, -0.08f, -0.7f), new Vector3(0.05f, 0.05f, 1.0f), PartMaterials.Rust);
            b.Cylinder("Muffler", new Vector3(0.3f, -0.04f, -1.35f), new Vector3(0.18f, 0.2f, 0.18f), PartMaterials.Rust, new Vector3(90f, 0f, 0f));
        }

        public static void Counterweight(PartBuild b)
        {
            concrete ??= Offroad.World.Surfaces.Worn("Part concrete", new Color(0.55f, 0.54f, 0.5f), 0.08f, 0f, Offroad.World.Surfaces.Bump.Grime, 1f);
            b.Box("Block", new Vector3(0f, 0.2f, 0f), new Vector3(0.6f, 0.4f, 0.5f), concrete);
            b.Box("Lug", new Vector3(0f, 0.43f, 0f), new Vector3(0.2f, 0.06f, 0.04f), PartMaterials.Rust);
            b.Solid("Counterweight", new Vector3(0f, 0.2f, 0f), new Vector3(0.6f, 0.4f, 0.5f));
        }

        /// <summary>A steel post with a spike beside it that is driven into the ground to hold the rig still (EarthAnchor).</summary>
        public static void AnchorPost(PartBuild b)
        {
            var yellow = PartMaterials.Spring;
            b.Box("Base", new Vector3(0f, 0.03f, 0f), new Vector3(0.4f, 0.06f, 0.4f), PartMaterials.Black);
            b.Box("Post", new Vector3(0f, 0.55f, 0f), new Vector3(0.12f, 1.0f, 0.12f), yellow);
            b.Box("Brace", new Vector3(0f, 0.3f, 0.2f), new Vector3(0.06f, 0.5f, 0.06f), yellow, new Vector3(-35f, 0f, 0f));
            b.Cylinder("TieRing", new Vector3(0f, 1.1f, 0f), new Vector3(0.16f, 0.03f, 0.16f), PartMaterials.Metal, new Vector3(90f, 0f, 0f));
            // The spike sits in a guide through the deck, ready to drop: EarthAnchor moves it down when the rig is planted.
            var spike = b.Cylinder("Spike", new Vector3(0.25f, -0.2f, -0.4f), new Vector3(0.07f, 0.9f, 0.07f), PartMaterials.Steel);
            b.Box("SpikeGuide", new Vector3(0.25f, 0.06f, -0.4f), new Vector3(0.16f, 0.12f, 0.16f), PartMaterials.Black);
            b.Solid("Post", new Vector3(0f, 0.55f, 0f), new Vector3(0.14f, 1.0f, 0.14f));
            b.TowPoint = b.ToVehicle(new Vector3(0f, 1.1f, 0f));
            b.Anchor = spike;
        }

        /// <summary>Two rails, crossmembers and an A-frame tongue ending in a coupler at hook height.</summary>
        public static void TrailerFrame(PartBuild b)
        {
            float y = MicroDims.FrameY;
            b.Box("RailL", new Vector3(-0.45f, y, -0.05f), new Vector3(0.07f, 0.12f, 2.5f), PartMaterials.Black);
            b.Box("RailR", new Vector3(0.45f, y, -0.05f), new Vector3(0.07f, 0.12f, 2.5f), PartMaterials.Black);
            foreach (float z in new[] { 1.15f, 0.55f, -0.65f, -1.25f })
                b.Box("Cross", new Vector3(0f, y, z), new Vector3(0.9f, 0.08f, 0.07f), PartMaterials.Black);
            // Tongue: two arms meeting at the coupler.
            Vector3 coupler = new Vector3(0f, 0.42f, 2.15f);
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 from = new Vector3(s * 0.45f, y, 1.2f);
                Vector3 mid = (from + coupler) * 0.5f;
                Vector3 d = coupler - from;
                var arm = b.Box("TongueArm", mid, new Vector3(0.07f, 0.09f, d.magnitude), PartMaterials.Black);
                arm.localRotation = Quaternion.LookRotation(d);
            }
            b.Box("Coupler", coupler + new Vector3(0f, 0.04f, -0.05f), new Vector3(0.12f, 0.1f, 0.22f), PartMaterials.Metal);
            b.Box("Jack", new Vector3(0.18f, 0.35f, 1.75f), new Vector3(0.06f, 0.5f, 0.06f), PartMaterials.Steel);
            foreach (float s in new[] { -1f, 1f })
            {
                // Mudguards over each pair of wheels, on short stays from the frame.
                b.Box("Fender", new Vector3(s * 0.66f, 0.74f, 0f), new Vector3(0.26f, 0.03f, 1.55f), PartMaterials.Rust);
                b.Box("FenderStay", new Vector3(s * 0.54f, 0.64f, 0f), new Vector3(0.03f, 0.2f, 0.5f), PartMaterials.Black);
            }
            b.Solid("Frame", new Vector3(0f, y, -0.05f), new Vector3(1.0f, 0.12f, 2.5f));
            b.Coupler = b.ToVehicle(coupler);
        }

        static Material bark;
        /// <summary>Split logs side by side on two bearers, a stake at each corner and a log along each side to keep the load on.</summary>
        public static void LogBed(PartBuild b)
        {
            wood ??= Offroad.World.Surfaces.Worn("Part planks", new Color(0.42f, 0.3f, 0.19f), 0.1f, 0f, Offroad.World.Surfaces.Bump.Grime, 1f);
            bark ??= Offroad.World.Surfaces.Worn("Part bark", new Color(0.23f, 0.16f, 0.1f), 0.06f, 0f, Offroad.World.Surfaces.Bump.Grime, 1f);
            for (int s = -1; s <= 1; s += 2) b.Cylinder("Bearer", new Vector3(0f, 0.035f, s * 0.4f), new Vector3(0.07f, 0.54f, 0.07f), bark, new Vector3(0f, 0f, 90f));
            for (int i = 0; i < 8; i++)
            {
                float x = -0.455f + i * 0.13f;
                b.Cylinder("Log", new Vector3(x, 0.1f, 0f), new Vector3(0.125f, 0.6f + (i * 37 % 5) * 0.008f, 0.07f), i % 3 == 1 ? bark : wood, new Vector3(90f, 0f, 0f));
            }
            for (int s = -1; s <= 1; s += 2)
            {
                b.Cylinder("Side log", new Vector3(s * 0.52f, 0.2f, 0f), new Vector3(0.1f, 0.6f, 0.1f), bark, new Vector3(90f, 0f, 0f));
                for (int e = -1; e <= 1; e += 2) b.Cylinder("Stake", new Vector3(s * 0.46f, 0.24f, e * 0.52f), new Vector3(0.055f, 0.2f, 0.055f), wood);
                b.Solid("Side", new Vector3(s * 0.52f, 0.2f, 0f), new Vector3(0.1f, 0.12f, 1.2f));
            }
            b.Solid("Bed", new Vector3(0f, 0.085f, 0f), new Vector3(1.06f, 0.11f, 1.2f));
        }

        public static void TrailerDeck(PartBuild b)
        {
            wood ??= Offroad.World.Surfaces.Worn("Part planks", new Color(0.42f, 0.3f, 0.19f), 0.1f, 0f, Offroad.World.Surfaces.Bump.Grime, 1f);
            for (int i = 0; i < 5; i++)
                b.Box("Plank", new Vector3(-0.44f + i * 0.22f, 0.6f, -0.05f), new Vector3(0.2f, 0.05f, 2.5f), wood);
            b.Solid("Deck", new Vector3(0f, 0.6f, -0.05f), new Vector3(1.1f, 0.05f, 2.5f));
        }

        public static void TowHook(PartBuild b)

        {
            b.Box("Receiver", Vector3.zero, new Vector3(0.08f, 0.08f, 0.2f), PartMaterials.Black);
            b.Cylinder("Ring", new Vector3(0f, 0f, -0.1f), new Vector3(0.09f, 0.015f, 0.09f), PartMaterials.Metal);
            b.TowPoint = b.ToVehicle(new Vector3(0f, 0f, -0.1f));
        }
    }
}
