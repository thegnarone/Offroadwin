using Offroad.Salvage;
using Offroad.Vehicle.Parts.Looks;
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
        public static Material Glass => glass ??= Make("Part glass", new Color(0.13f, 0.17f, 0.2f), 0.95f, 0f);
        public static Material Lamp => lamp ??= Make("Part lamp", new Color(0.95f, 0.93f, 0.85f), 0.9f, 0f);
        public static Material Tail => tail ??= Make("Part tail lamp", new Color(0.6f, 0.03f, 0.02f), 0.85f, 0f);
        public static Material Seat => seat ??= Worn("Part seat", new Color(0.18f, 0.16f, 0.14f), 0.2f, 0f, 0.4f);
        public static Material Rust => rust ??= Worn("Part rust", new Color(0.36f, 0.19f, 0.1f), 0.12f, 0.1f, 1f);
        public static Material Spring => rope ??= Worn("Part spring", new Color(0.85f, 0.64f, 0.08f), 0.4f, 0.2f);
        public static Material Shock => shock ??= Worn("Part shock", new Color(0.78f, 0.24f, 0.08f), 0.4f, 0.1f);
        public static Material Tube => tube ??= Worn("Part tube", new Color(0.3f, 0.32f, 0.3f), 0.35f, 0.5f);
        public static Material Steel => steel ??= Worn("Part steel", new Color(0.5f, 0.5f, 0.52f), 0.4f, 0.6f);

        static Material timber, endGrain, weld, scorch, zinc, strap, tread, sidewall, seam, tape, cable, hemp, iron, bark, engineBlue, engineGreen, vinylRed;
        /// <summary>Weathered sawn timber with its grain running along texture v (see LookKit.Timber / Board).</summary>
        public static Material Timber => timber ??= Looks.LookTextures.Wearing("Timber grain", Looks.LookTextures.Grain, Looks.LookTextures.GrainBump, new Vector2(6.67f, 1.67f), 0.14f, 0.6f);
        /// <summary>The sawn end of a timber or log: growth rings, saw marks, a drying crack.</summary>
        public static Material EndGrain => endGrain ??= Looks.LookTextures.Wearing("End grain", Looks.LookTextures.EndGrain, null, Vector2.one, 0.08f, 0.5f);
        /// <summary>Weld bead: dark, a little blue from the heat.</summary>
        public static Material Weld => weld ??= Worn("Part weld", new Color(0.2f, 0.2f, 0.22f), 0.45f, 0.75f, 1f);
        /// <summary>Paint burnt off next to a weld.</summary>
        public static Material Scorch => scorch ??= Worn("Part scorch", new Color(0.16f, 0.12f, 0.1f), 0.3f, 0.5f, 0.8f);
        /// <summary>Plated bolts and nuts, gone dull and a bit yellow.</summary>
        public static Material Zinc => zinc ??= Worn("Part zinc", new Color(0.56f, 0.54f, 0.46f), 0.5f, 0.8f, 0.4f);
        /// <summary>Black mild steel plate and strap, rubbed brown at the edges.</summary>
        public static Material Strap => strap ??= Worn("Part strap", new Color(0.19f, 0.16f, 0.14f), 0.3f, 0.5f, 0.3f);
        /// <summary>Tyre tread: dusty black rubber.</summary>
        public static Material Tread => tread ??= Worn("Part tread", new Color(0.075f, 0.068f, 0.06f), 0.12f, 0f, 1f);
        /// <summary>Tyre sidewall: smoother, a touch darker than the tread.</summary>
        public static Material Sidewall => sidewall ??= Worn("Part sidewall", new Color(0.05f, 0.05f, 0.05f), 0.22f, 0f, 0.5f);
        /// <summary>Seat seams and piping.</summary>
        public static Material Seam => seam ??= Worn("Part seam", new Color(0.07f, 0.06f, 0.05f), 0.25f, 0f, 0.5f);
        /// <summary>Grey cloth tape over a split in a seat.</summary>
        public static Material Tape => tape ??= Worn("Part tape", new Color(0.5f, 0.5f, 0.48f), 0.35f, 0.1f, 0.8f);
        /// <summary>Steel winch rope, greasy.</summary>
        public static Material Cable => cable ??= Worn("Part cable", new Color(0.26f, 0.25f, 0.23f), 0.45f, 0.7f, 1f);
        /// <summary>Hemp rope for lashing.</summary>
        public static Material Hemp => hemp ??= Worn("Part hemp", new Color(0.55f, 0.45f, 0.3f), 0.08f, 0f, 1f);
        /// <summary>Cast iron, dark and dry.</summary>
        public static Material Iron => iron ??= Worn("Part iron", new Color(0.17f, 0.16f, 0.15f), 0.25f, 0.55f, 1f);
        /// <summary>Bark on logs.</summary>
        public static Material Bark => bark ??= Offroad.World.Surfaces.Worn("Part bark", new Color(0.23f, 0.16f, 0.1f), 0.06f, 0f, Offroad.World.Surfaces.Bump.Bark, 1f);
        /// <summary>Old engine enamel: faded blue, and a faded green.</summary>
        public static Material EngineBlue => engineBlue ??= Worn("Part engine blue", new Color(0.17f, 0.25f, 0.36f), 0.35f, 0.2f, 0.8f);
        public static Material EngineGreen => engineGreen ??= Worn("Part engine green", new Color(0.24f, 0.3f, 0.24f), 0.35f, 0.2f, 0.8f);
        /// <summary>Oxblood vinyl for the bucket seat.</summary>
        public static Material VinylRed => vinylRed ??= Worn("Part vinyl red", new Color(0.3f, 0.09f, 0.07f), 0.35f, 0f, 0.3f);

        /// <summary>
        /// The body colour of one vehicle: old paint, dull and a bit grimy. Named TruckPaint so recolouring code finds it.
        /// </summary>
        public static Material Paint(Color c) => Worn("TruckPaint (part)", c, 0.4f, 0.05f, 0.35f);

        static Material Worn(string name, Color c, float smooth, float metallic, float bump = 0.6f) => Grimy(name, c, smooth, metallic, bump);

        /// <summary>
        /// A worn part material: the WornLit template with its bump turned well down (it reads as hammered metal up close)
        /// and a soft, even grime picture in place of the template's blotchy one, so parts look used, not camouflaged.
        /// </summary>
        public static Material Grimy(string name, Color c, float smooth, float metallic, float bump = 0.6f)
        {
            var m = Offroad.World.Surfaces.Worn(name, c, smooth, metallic, Offroad.World.Surfaces.Bump.Grime, bump * 0.22f);
            if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", Looks.LookTextures.Grime);
            return m;
        }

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

        /// <summary>
        /// A tube drawn in the garage, from the placement's position to its end. Round, with a solid collider
        /// along it. Bolted on, each end has a split clamp collar with its two bolts; welded, a rippled bead and
        /// the paint burnt off beside it.
        /// </summary>
        public static void DrawnTube(PartBuild b)
        {
            var pl = b.placement;
            Vector3 d = pl.end - pl.position;
            float len = d.magnitude;
            if (len < 0.01f) return;
            float dia = pl.Diameter;
            Quaternion along = Quaternion.LookRotation(d / len, Mathf.Abs(d.y / len) > 0.95f ? Vector3.forward : Vector3.up);
            if (pl.IsWood) { Timber(b, d, len, dia, along); return; }
            bool welded = pl.welded;
            LookKit.Attach(b, $"tube:{LookKit.Mm(len)}:{LookKit.Mm(dia)}:{(welded ? 1 : 0)}", m => SteelTube(m, len, dia, welded), d * 0.5f, along);
            var col = b.Solid("Tube", Vector3.zero, new Vector3(Mathf.Max(dia, 0.05f), Mathf.Max(dia, 0.05f), len));
            col.transform.localPosition = d * 0.5f;
            col.transform.localRotation = along;
        }

        /// <summary>A painted steel tube along z with its end fittings.</summary>
        static void SteelTube(ItemMesh m, float len, float dia, bool welded)
        {
            float r = dia * 0.5f, h = len * 0.5f;
            var toZ = new Vector3(90f, 0f, 0f);
            m.Lathe(Vector3.zero, LookKit.PaintSlot, toZ, 16, false, new Vector2(0f, -h), new Vector2(r, -h), new Vector2(r, h), new Vector2(0f, h));
            int seed = LookKit.Mm(len) * 7 + LookKit.Mm(dia);
            for (int e = -1; e <= 1; e += 2)
            {
                if (welded)
                {
                    float band = Mathf.Min(dia * 0.7f, h * 0.4f);
                    m.Lathe(new Vector3(0f, 0f, e * (h - band * 0.5f)), PartMaterials.Scorch, toZ, 16, false,
                            new Vector2(r * 1.012f, -band * 0.5f), new Vector2(r * 1.012f, band * 0.5f));
                    m.WeldBead(new Vector3(0f, 0f, e * (h - dia * 0.12f)), Vector3.forward, dia, PartMaterials.Weld, seed + e);
                    continue;
                }
                // Split clamp collar: a thick ring with chamfered edges, two ears on top and a bolt through them.
                float cl = Mathf.Min(Mathf.Clamp(dia * 1.5f, 0.045f, 0.1f), len * 0.3f), R = r * 1.34f + 0.003f, ch = cl * 0.15f;
                float zc = e * (h - cl * 0.5f - 0.002f);
                m.Lathe(new Vector3(0f, 0f, zc), PartMaterials.Metal, toZ, 16, false,
                        new Vector2(r * 1.02f, -cl * 0.5f), new Vector2(R - ch, -cl * 0.5f), new Vector2(R, -cl * 0.5f + ch),
                        new Vector2(R, cl * 0.5f - ch), new Vector2(R - ch, cl * 0.5f), new Vector2(r * 1.02f, cl * 0.5f));
                float t = Mathf.Max(0.004f, dia * 0.12f), gap = Mathf.Max(0.003f, dia * 0.08f), earH = Mathf.Max(0.02f, dia * 0.55f);
                float bolt = Mathf.Clamp(dia * 0.32f, 0.01f, 0.022f);
                for (int s = -1; s <= 1; s += 2)
                    m.MBox(new Vector3(s * (gap + t * 0.5f), R - 0.002f + earH * 0.5f, zc), new Vector3(t, earH, cl * 0.75f), PartMaterials.Metal);
                Vector3 hole = new Vector3(0f, R + earH * 0.55f, zc);
                m.Bolt(hole + Vector3.right * (gap + t), Vector3.right, bolt, PartMaterials.Zinc, 10f * e);
                m.Nut(hole - Vector3.right * (gap + t), Vector3.left, bolt, PartMaterials.Zinc, 25f * e);
            }
        }

        static Material sawn;
        public static Material Sawn => sawn != null ? sawn : sawn = Offroad.World.Surfaces.Worn("Sawn timber", new Color(0.62f, 0.46f, 0.28f), 0.1f, 0f, Offroad.World.Surfaces.Bump.Grime, 0.9f);

        /// <summary>
        /// A sawn timber with its ends made fast: heavy beams get a steel fish plate each side and two through
        /// bolts, light ones are lashed with rope and pinned with a coach bolt.
        /// </summary>
        static void Timber(PartBuild b, Vector3 d, float len, float side, Quaternion along)
        {
            LookKit.Attach(b, $"timber:{LookKit.Mm(len)}:{LookKit.Mm(side)}", m => TimberLook(m, len, side), d * 0.5f, along);
            var col = b.Solid("Timber", Vector3.zero, new Vector3(side, side, len));
            col.transform.localPosition = d * 0.5f;
            col.transform.localRotation = along;
        }

        static void TimberLook(ItemMesh m, float len, float side)
        {
            int seed = LookKit.Mm(len) * 31 + LookKit.Mm(side);
            float h = len * 0.5f;
            m.Timber(Vector3.zero, Vector3.zero, side, side, len, seed, PartMaterials.Timber, PartMaterials.EndGrain);
            bool heavy = side > 0.1f;
            float bolt = Mathf.Clamp(side * 0.2f, 0.016f, 0.026f);
            for (int e = -1; e <= 1; e += 2)
            {
                if (heavy)
                {
                    float pl = Mathf.Min(side * 2.2f, len * 0.3f), zc = e * (h - pl * 0.5f - 0.006f);
                    for (int s = -1; s <= 1; s += 2)
                        m.MBox(new Vector3(s * (side * 0.5f + 0.004f), 0f, zc), new Vector3(0.006f, side * 0.8f, pl), PartMaterials.Strap);
                    for (int k = -1; k <= 1; k += 2)
                    {
                        Vector3 at = new Vector3(0f, k * side * 0.2f * e, zc + k * pl * 0.26f);
                        m.Bolt(at + Vector3.right * (side * 0.5f + 0.007f), Vector3.right, bolt, PartMaterials.Zinc, 17f * k);
                        m.Nut(at - Vector3.right * (side * 0.5f + 0.007f), Vector3.left, bolt, PartMaterials.Zinc, 31f * k);
                    }
                    continue;
                }
                // Rope lashing: tight turns round the end, and a coach bolt through the middle of them.
                float z0 = e * (h - side * 0.45f);
                for (int i = 0; i < 3; i++)
                    m.Ring(new Vector3(0f, 0f, z0 - e * i * 0.017f), Vector3.forward, side * 0.66f, 0.014f, PartMaterials.Hemp, 0.15f, seed + i, 1f);
                m.Ring(new Vector3(0f, 0f, z0 + e * 0.012f), Vector3.forward, side * 0.62f, 0.009f, PartMaterials.Hemp, 0.1f, seed + 9, 1f);
                m.DomeHead(new Vector3(0f, side * 0.5f + 0.001f, e * (h - side * 1.25f)), Vector3.up, bolt * 1.5f, bolt * 0.5f, PartMaterials.Strap);
            }
        }

        static Material tankRed, drumBlue;

        /// <summary>A fuel tank sitting on its bolt point: a strapped box, or an oil drum lying on two cradles.</summary>
        public static void FuelTank(PartBuild b)
        {
            var t = b.spec.tank;
            Vector3 s = t.size, m = t.middle;
            if (tankRed == null) tankRed = PartMaterials.Grimy("Tank red", new Color(0.5f, 0.09f, 0.06f), 0.35f, 0.1f, 0.4f);
            if (drumBlue == null) drumBlue = PartMaterials.Grimy("Drum blue", new Color(0.1f, 0.2f, 0.36f), 0.35f, 0.1f, 0.5f);
            if (t.round) LookKit.Attach(b, "tank:" + b.spec.id, g => PartDrawings.DrumTank(g, s, m, drumBlue));
            else { var body = s.x > 0.45f ? PartMaterials.Rust : tankRed; LookKit.Attach(b, "tank:" + b.spec.id, g => PartDrawings.BoxTank(g, s, m, body)); }
            b.Solid("Tank", m, s);
        }

        /// <summary>Sawn planks on two bearers with a low board all round: lighter than the log bed, and weaker.</summary>
        public static void PlankBed(PartBuild b)
        {
            LookKit.Attach(b, "bed:planks", PartDrawings.PlankBed);
            for (int s = -1; s <= 1; s += 2) b.Solid("Side", new Vector3(s * 0.555f, 0.17f, 0f), new Vector3(0.03f, 0.14f, 1.26f));
            for (int s = -1; s <= 1; s += 2) b.Solid("End", new Vector3(0f, 0.17f, s * 0.625f), new Vector3(1.1f, 0.14f, 0.03f));   // the boards at the front and back hold a load too
            b.Solid("Bed", new Vector3(0f, 0.05f, 0f), new Vector3(1.12f, 0.1f, 1.25f));
        }

        static void Tube(ItemMesh g, Vector3 a, Vector3 c, float t, Material m) => PartDrawings.WeldedTube(g, a, c, t, m, LookKit.Mm(a.x + a.y * 3f + c.z * 7f));

        /// <summary>
        /// A home-made tube buggy frame: two low rails, a floor pan for the seat, a roll hoop behind the driver,
        /// a dash hoop in front, and a cradle at the back for the engine. Same wheelbase as the micro truck, so
        /// its axles bolt straight on.
        /// </summary>
        public static void BuggyFrame(PartBuild b)
        {
            const float y = 0.44f, front = 1.3f, back = -1.45f, x = 0.42f;
            LookKit.Attach(b, "frame:buggy", g =>
            {
                var m = PartMaterials.Tube;
                foreach (float s in new[] { -1f, 1f })
                {
                    Tube(g, new Vector3(s * x, y, back), new Vector3(s * x, y, front), 0.06f, m);                          // rail
                    Tube(g, new Vector3(s * x, y, front), new Vector3(s * 0.3f, y + 0.3f, front + 0.12f), 0.05f, m);        // nose up
                    Tube(g, new Vector3(s * 0.5f, y + 0.05f, -0.35f), new Vector3(s * 0.48f, 1.62f, -0.42f), 0.055f, m);   // roll hoop leg
                    Tube(g, new Vector3(s * 0.48f, 1.62f, -0.42f), new Vector3(s * 0.45f, 1.05f, 0.75f), 0.045f, m);       // top bar to the dash
                    Tube(g, new Vector3(s * x, y, 0.75f), new Vector3(s * 0.45f, 1.05f, 0.75f), 0.045f, m);                // dash hoop leg
                    Tube(g, new Vector3(s * 0.48f, 1.3f, -0.42f), new Vector3(s * x, y + 0.1f, back + 0.15f), 0.045f, m);  // brace back
                    Tube(g, new Vector3(s * x, y + 0.35f, back + 0.05f), new Vector3(s * x, y + 0.35f, -0.4f), 0.04f, m);  // engine cradle top
                    Tube(g, new Vector3(s * x, y, back + 0.05f), new Vector3(s * x, y + 0.35f, back + 0.05f), 0.04f, m);
                }
                Tube(g, new Vector3(-0.48f, 1.62f, -0.42f), new Vector3(0.48f, 1.62f, -0.42f), 0.055f, m);
                Tube(g, new Vector3(-0.45f, 1.05f, 0.75f), new Vector3(0.45f, 1.05f, 0.75f), 0.045f, m);
                Tube(g, new Vector3(-0.3f, y + 0.3f, front + 0.12f), new Vector3(0.3f, y + 0.3f, front + 0.12f), 0.05f, m);
                foreach (float z in new[] { front, 0.75f, -0.4f, back })
                    Tube(g, new Vector3(-x, y, z), new Vector3(x, y, z), 0.05f, m);
                // Floor pan: a plate with pressed ribs, riveted down at its edges.
                g.MBox(new Vector3(0f, y - 0.02f, 0.2f), new Vector3(0.82f, 0.02f, 1.1f), PartMaterials.Metal);
                for (int i = 0; i < 5; i++) g.MBox(new Vector3(0f, y - 0.006f, -0.25f + i * 0.22f), new Vector3(0.7f, 0.012f, 0.03f), PartMaterials.Metal);
                for (int i = 0; i < 6; i++)
                    for (int s = -1; s <= 1; s += 2) g.DomeHead(new Vector3(s * 0.39f, y - 0.01f, -0.3f + i * 0.2f), Vector3.up, 0.014f, 0.006f, PartMaterials.Metal);
            });
            b.Solid("Rails", new Vector3(0f, y, (front + back) * 0.5f), new Vector3(0.9f, 0.1f, front - back));
            b.Solid("Hoop", new Vector3(0f, 1.6f, -0.42f), new Vector3(1.0f, 0.08f, 0.08f));
        }

        /// <summary>A plastic bucket seat on a steel base.</summary>
        /// <summary>
        /// A tow tongue: two bars from the bar it bolts to, meeting in front at a coupler head. The coupler is what a
        /// truck's hook drops into, so whatever it's bolted to becomes a trailer.
        /// </summary>
        public static void TowTongue(PartBuild b)
        {
            const float reach = 0.8f, half = 0.3f;
            LookKit.Attach(b, "hook:tongue", g =>
            {
                var m = PartMaterials.Tube;
                for (int s = -1; s <= 1; s += 2) Tube(g, new Vector3(s * half, 0.02f, 0f), new Vector3(0f, 0.02f, reach - 0.08f), 0.05f, m);
                g.MBox(new Vector3(0f, 0.02f, reach - 0.04f), new Vector3(0.08f, 0.07f, 0.14f), PartMaterials.Black);       // coupler head
                g.MCyl(new Vector3(0f, -0.02f, reach + 0.01f), 0.07f, 0.06f, PartMaterials.Black);                          // the cup over the ball
                g.MBar(new Vector3(0f, 0.06f, reach - 0.08f), new Vector3(0f, 0.1f, reach - 0.2f), 0.018f, PartMaterials.Steel);   // latch lever
            });
            b.Solid("Tongue", new Vector3(0f, 0.02f, reach * 0.5f), new Vector3(0.2f, 0.08f, reach));
            b.Coupler = b.ToVehicle(new Vector3(0f, 0.02f, reach));
        }

        /// <summary>Makeshift seat: a board on two blocks with a short back board, screwed together.</summary>
        public static void PlankSeat(PartBuild b)
        {
            LookKit.Attach(b, "seat:plank", g =>
            {
                var wood = PartMaterials.Timber;
                for (int s = -1; s <= 1; s += 2) g.MBox(new Vector3(s * 0.17f, 0.06f, 0f), new Vector3(0.08f, 0.12f, 0.36f), wood);
                g.MBox(new Vector3(0f, 0.135f, 0f), new Vector3(0.5f, 0.035f, 0.4f), wood);                                    // the seat board
                for (int s = -1; s <= 1; s += 2) g.MBox(new Vector3(s * 0.17f, 0.3f, -0.2f), new Vector3(0.05f, 0.34f, 0.04f), wood, new Vector3(-8f, 0f, 0f));
                g.MBox(new Vector3(0f, 0.36f, -0.215f), new Vector3(0.46f, 0.16f, 0.03f), wood, new Vector3(-8f, 0f, 0f));    // back board
                for (int i = 0; i < 4; i++) g.MCyl(new Vector3((i % 2 * 2 - 1) * 0.17f, 0.154f, (i / 2 * 2 - 1) * 0.12f), 0.014f, 0.004f, PartMaterials.Zinc);
            });
            b.Solid("Seat", new Vector3(0f, 0.12f, 0f), new Vector3(0.5f, 0.24f, 0.4f));
        }

        /// <summary>Makeshift engine: a one-cylinder pump motor on a little frame, with a chain sprocket on its shaft.</summary>
        public static void PumpEngine(PartBuild b)
        {
            EngineLook(b, Vector3.zero);
            b.Solid("Engine", new Vector3(0f, 0.2f, 0f), new Vector3(0.4f, 0.4f, 0.4f));
        }

        public static void BucketSeat(PartBuild b) => LookKit.Attach(b, "seat:bucket", PartDrawings.BucketSeat);

        /// <summary>The garage dolly stand: two yellow beams on castors, holding a build up while you work.</summary>
        public static void DollyStand(PartBuild b)
        {
            if (VehicleFactory.HiddenDolly) { b.Solid("Stand", new Vector3(0f, 0.3f, 0f), new Vector3(0.3f, 0.04f, 0.3f)); return; }   // out of sight: a small hidden pad keeps the body solid
            // Two separate wheeled trestles, front and back, so it reads as a workshop jig, not a frame: a yellow box
            // beam across, rubber-padded cradles on top for the rails to sit in, white alignment ticks, and a bracket
            // at each end down to where the castor wheel's hub is. Nothing runs front to back.
            LookKit.Attach(b, "dolly:stand", g =>
            {
                var yellow = PartMaterials.Spring; var black = PartMaterials.Strap;
                float hubX = MicroDims.Track * 0.5f, hubZ = MicroDims.Wheelbase * 0.5f;
                foreach (float z in new[] { 0.95f, -0.95f })
                {
                    float wz = Mathf.Sign(z) * hubZ;
                    g.MBox(new Vector3(0f, 0.3f, z), new Vector3(1.0f, 0.08f, 0.1f), yellow);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        // Cradle: a rubber pad between two upstands, where a rail drops in.
                        g.MBox(new Vector3(s * 0.4f, 0.35f, z), new Vector3(0.16f, 0.02f, 0.12f), PartMaterials.Rubber);
                        for (int k = -1; k <= 1; k += 2) g.MBox(new Vector3(s * 0.4f + k * 0.085f, 0.38f, z), new Vector3(0.012f, 0.07f, 0.1f), yellow);
                        g.MBox(new Vector3(s * 0.25f, 0.3405f, z), new Vector3(0.012f, 0.001f, 0.1f), PartMaterials.Lamp);
                        // End bracket down to the castor: a plate, a gusset and the stub axle.
                        Vector3 end = new Vector3(s * 0.5f, 0.3f, z), hub = new Vector3(s * (hubX - 0.12f), 0.36f, wz);
                        g.MBox(end + new Vector3(s * 0.006f, 0f, 0f), new Vector3(0.012f, 0.12f, 0.14f), black);
                        g.MBar(end + new Vector3(s * 0.01f, 0f, 0f), hub, 0.05f, yellow, 10);
                        g.MBar(hub, hub + new Vector3(s * 0.08f, 0f, 0f), 0.04f, PartMaterials.Steel, 10);
                        g.HexHead(hub + new Vector3(s * 0.04f, 0.02f, 0f), Vector3.up, 0.02f, PartMaterials.Zinc);
                        g.WeldBead(end + new Vector3(s * 0.012f, 0f, 0f), new Vector3(s, 0f, 0f) + (hub - end).normalized, 0.05f, PartMaterials.Weld, s);
                    }
                    // A push handle on the back trestle.
                    if (z < 0f)
                    {
                        for (int s = -1; s <= 1; s += 2) g.MBar(new Vector3(s * 0.25f, 0.34f, z - 0.05f), new Vector3(s * 0.25f, 0.62f, z - 0.25f), 0.03f, yellow, 8);
                        g.MBar(new Vector3(-0.27f, 0.62f, z - 0.25f), new Vector3(0.27f, 0.62f, z - 0.25f), 0.034f, PartMaterials.Rubber, 10);
                    }
                }
            });
            b.Solid("Stand", new Vector3(0f, 0.3f, 0f), new Vector3(0.9f, 0.08f, 2.4f));
        }

        public static void MicroFrame(PartBuild b)
        {
            float y = MicroDims.FrameY;
            // Two pressed C-channel rails, round crossmembers riveted on with gussets, and the fuel tank under the bed.
            LookKit.Attach(b, "frame:micro", g =>
            {
                var black = PartMaterials.Black;
                for (int s = -1; s <= 1; s += 2) PartDrawings.Channel(g, new Vector3(s * 0.4f, y, -0.25f), s, 0.07f, 0.12f, 3.0f, black);
                foreach (float z in new[] { 1.2f, 0.32f, -0.6f, -1.72f })
                {
                    g.MBar(new Vector3(-0.4f, y, z), new Vector3(0.4f, y, z), 0.065f, black, 12);
                    for (int s = -1; s <= 1; s += 2) PartDrawings.Gusset(g, new Vector3(s * 0.36f, y, z), -s, black);
                }
                PartDrawings.BoxTank(g, new Vector3(0.5f, 0.2f, 0.4f), new Vector3(-0.15f, y - 0.06f, -0.95f), PartMaterials.Metal);
            });
            b.Solid("Frame", new Vector3(0f, y, -0.25f), new Vector3(0.9f, 0.12f, 3.0f));
        }

        /// <summary>The same engine you carried home, sitting in the vehicle.</summary>
        static void EngineLook(PartBuild b, Vector3 at)
        {
            var g = Offroad.Salvage.PartLooks.Make(b.spec.id);
            foreach (var c in g.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            g.transform.SetParent(b.part, false);
            g.transform.localPosition = at;
        }

        /// <summary>The exhaust pipe back along the right rail to a muffler with its seams and a rubber hanger.</summary>
        static void Exhaust(PartBuild b) => LookKit.Attach(b, "exhaust:micro", g =>
        {
            var rust = PartMaterials.Rust;
            g.MBar(new Vector3(0.3f, -0.08f, -0.2f), new Vector3(0.3f, -0.08f, -1.2f), 0.045f, rust, 10);
            g.Lathe(new Vector3(0.3f, -0.04f, -1.35f), rust, new Vector3(90f, 0f, 0f), 16, false,
                    new Vector2(0f, -0.11f), new Vector2(0.075f, -0.11f), new Vector2(0.09f, -0.1f), new Vector2(0.09f, 0.1f), new Vector2(0.075f, 0.11f), new Vector2(0f, 0.11f));
            for (int k = -1; k <= 1; k += 2) g.Ring(new Vector3(0.3f, -0.04f, -1.35f + k * 0.1f), Vector3.forward, 0.088f, 0.008f, rust, 0f, 0, 1f);
            g.MBar(new Vector3(0.3f, -0.04f, -1.46f), new Vector3(0.3f, -0.06f, -1.55f), 0.035f, rust, 8);
            g.MBox(new Vector3(0.3f, 0.03f, -1.35f), new Vector3(0.03f, 0.06f, 0.04f), PartMaterials.Rubber);
        });

        public static void MicroEngine(PartBuild b)
        {
            // Engine and gearbox sit low under the seat, behind the front wheels.
            EngineLook(b, new Vector3(0f, -0.2f, 0.12f));
            // Exhaust runs back along the right rail to a muffler under the bed.
            Exhaust(b);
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

        public static void BenchSeat(PartBuild b) => LookKit.Attach(b, "seat:bench", PartDrawings.BenchSeat);

        public static void MicroBed(PartBuild b)
        {
            const float W = MicroDims.Width, L = 2.0f, y = MicroDims.BedY;
            float x = W * 0.5f;
            LookKit.Attach(b, "bed:micro", g => PartDrawings.MicroBed(g, W, L, y));
            b.Solid("Deck", new Vector3(0f, y - 0.03f, 0f), new Vector3(W, 0.1f, L));
            b.Solid("SideL", new Vector3(-x, y + 0.16f, 0f), new Vector3(0.05f, 0.28f, L));
            b.Solid("SideR", new Vector3(x, y + 0.16f, 0f), new Vector3(0.05f, 0.28f, L));
            b.Solid("Tailgate", new Vector3(0f, y + 0.16f, -L * 0.5f + 0.02f), new Vector3(W, 0.28f, 0.05f));
        }

        public static void SmallWinch(PartBuild b)
        {
            LookKit.Attach(b, "winch:small", PartDrawings.Winch);
            b.WinchHook = b.ToVehicle(new Vector3(0f, 0f, 0.1f));
        }

        public static void RattlerEngine(PartBuild b)
        {
            EngineLook(b, new Vector3(0f, -0.22f, 0.08f));
            Exhaust(b);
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
            Vector3 coupler = new Vector3(0f, 0.42f, 2.15f);
            LookKit.Attach(b, "frame:trailer", g =>
            {
                var black = PartMaterials.Black;
                for (int s = -1; s <= 1; s += 2) PartDrawings.Channel(g, new Vector3(s * 0.45f, y, -0.05f), s, 0.07f, 0.12f, 2.5f, black);
                foreach (float z in new[] { 1.15f, 0.55f, -0.65f, -1.25f })
                {
                    g.MBox(new Vector3(0f, y, z), new Vector3(0.84f, 0.07f, 0.06f), black);
                    for (int s = -1; s <= 1; s += 2) g.WeldBead(new Vector3(s * 0.415f, y, z), Vector3.right, 0.07f, PartMaterials.Weld, (int)(z * 10f) + s);
                }
                // Tongue: two box arms meeting at the coupler, welded, with a plate over the join.
                foreach (float s in new[] { -1f, 1f })
                {
                    Vector3 from = new Vector3(s * 0.45f, y, 1.2f), d = coupler - from;
                    g.MBox((from + coupler) * 0.5f, new Vector3(0.07f, 0.09f, d.magnitude), black, Quaternion.LookRotation(d).eulerAngles);
                }
                g.MBox(coupler + new Vector3(0f, 0.05f, -0.2f), new Vector3(0.16f, 0.008f, 0.2f), black);
                // Coupler: a cast head over the ball, its latch lever and a pin on a chain; safety chains crossed under.
                g.MBox(coupler + new Vector3(0f, 0.04f, -0.07f), new Vector3(0.11f, 0.08f, 0.2f), PartMaterials.Iron);
                g.DomeHead(coupler + new Vector3(0f, 0.035f, 0.02f), Vector3.up, 0.1f, 0.06f, PartMaterials.Iron);
                g.MBar(coupler + new Vector3(0f, 0.09f, -0.12f), coupler + new Vector3(0f, 0.12f, 0.0f), 0.018f, PartMaterials.Shock, 6);
                for (int s = -1; s <= 1; s += 2)
                    for (int i = 0; i < 4; i++)
                        g.Ring(coupler + new Vector3(s * (0.05f + i * 0.01f), -0.03f - i * 0.02f, -0.1f - i * 0.025f), new Vector3(i % 2 == 0 ? 1f : 0f, 0f, i % 2 == 0 ? 0f : 1f), 0.016f, 0.008f, PartMaterials.Zinc, 0f, 0, 1f);
                // Jack: a tube, its crank on top and a small wheel at the foot.
                Vector3 jack = new Vector3(0.18f, 0.35f, 1.75f);
                g.MCyl(jack, 0.06f, 0.5f, PartMaterials.Steel);
                g.MCyl(jack + new Vector3(0f, -0.2f, 0f), 0.045f, 0.2f, PartMaterials.Zinc);
                g.MBar(jack + new Vector3(0f, 0.25f, 0f), jack + new Vector3(0f, 0.29f, 0f), 0.02f, PartMaterials.Zinc, 6);
                g.MBar(jack + new Vector3(0f, 0.29f, 0f), jack + new Vector3(0.12f, 0.29f, 0f), 0.014f, PartMaterials.Zinc, 6);
                g.MBar(jack + new Vector3(0.12f, 0.29f, 0f), jack + new Vector3(0.12f, 0.35f, 0f), 0.022f, PartMaterials.Black, 6);
                g.MCyl(jack + new Vector3(0f, -0.3f, 0f), 0.1f, 0.035f, PartMaterials.Rubber, new Vector3(0f, 0f, 90f), 12);
                foreach (float s in new[] { -1f, 1f })
                {
                    // Mudguards: curved over the wheels in five pieces, a rolled edge, on two stays each.
                    for (int i = 0; i < 5; i++)
                    {
                        float a = (i - 2) * 22f, z = Mathf.Sin(a * Mathf.Deg2Rad) * 0.72f, hgt = 0.74f - (1f - Mathf.Cos(a * Mathf.Deg2Rad)) * 0.72f;
                        g.MBox(new Vector3(s * 0.66f, hgt, z), new Vector3(0.26f, 0.03f, 0.29f), PartMaterials.Rust, new Vector3(-a, 0f, 0f));
                        g.MBar(new Vector3(s * 0.79f, hgt - 0.005f, z - 0.14f * Mathf.Cos(a * Mathf.Deg2Rad)), new Vector3(s * 0.79f, hgt - 0.005f + 0.0f, z + 0.14f * Mathf.Cos(a * Mathf.Deg2Rad)), 0.02f, PartMaterials.Rust, 6);
                    }
                    foreach (float z in new[] { -0.3f, 0.3f })
                        g.MBar(new Vector3(s * 0.48f, y, z), new Vector3(s * 0.6f, 0.73f - (z * z) * 0.6f, z), 0.025f, black, 6);
                }
            });
            b.Solid("Frame", new Vector3(0f, y, -0.05f), new Vector3(1.0f, 0.12f, 2.5f));
            b.Coupler = b.ToVehicle(coupler);
        }

        static Material bark;
        /// <summary>Split logs side by side on two bearers, a stake at each corner and a log along each side to keep the load on.</summary>
        public static void LogBed(PartBuild b)
        {
            wood ??= Offroad.World.Surfaces.Worn("Part planks", new Color(0.42f, 0.3f, 0.19f), 0.1f, 0f, Offroad.World.Surfaces.Bump.Grime, 1f);
            LookKit.Attach(b, "bed:logs", g => PartDrawings.LogBed(g, wood, PartMaterials.Bark));
            for (int s = -1; s <= 1; s += 2) b.Solid("Side", new Vector3(s * 0.52f, 0.2f, 0f), new Vector3(0.1f, 0.12f, 1.2f));
            b.Solid("Bed", new Vector3(0f, 0.085f, 0f), new Vector3(1.06f, 0.11f, 1.2f));
        }

        public static void TrailerDeck(PartBuild b)
        {
            LookKit.Attach(b, "bed:trailer_deck", PartDrawings.TrailerDeck);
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
