using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.Vehicle.Parts.Looks;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// What a part looks like on its own, lying on the ground or in a scrap pile: an engine with its pulleys
    /// and manifold, an axle with its diff, springs that are coils, tyres with lugs. Parts with no look of their
    /// own here use the vehicle builder's shapes. Every copy of a part shares one mesh. Always has a collider,
    /// so it can become a loose part you carry.
    /// </summary>
    public static class PartLooks
    {
        /// <summary>A new look for this part, with its middle near the origin and its bottom at y 0. `variant` picks a scrap item's paint.</summary>
        public static GameObject Make(string partId, float condition = 0.6f, int variant = 0)
        {
            var g = Shape(partId, condition, variant);
            // Parts (not junk, tools or hand-made things) wear with their condition: faded paint, primer, rust.
            if (PartCatalog.Get(partId) != null && !Junk.Is(partId)) Offroad.Vehicle.Parts.Looks.Weathering.Apply(g, condition);
            return g;
        }

        static GameObject Shape(string partId, float condition, int variant)
        {
            if (Junk.Is(partId)) return Junk.Look(partId, variant);
            if (partId.StartsWith("hand.")) return Offroad.Crafting.Crafted.HandLook(partId);
            if (Offroad.Crafting.Crafted.Is(partId)) return Offroad.Crafting.Crafted.Look(partId);
            if (partId.StartsWith("tool.") && int.TryParse(partId.Substring(5), out int tool)) return Offroad.Tools.ToolLooks.Make((Offroad.Tools.Tool)tool);
            var spec = PartCatalog.Get(partId);
            if (spec == null) return Finish(ItemMesh.Make("Box", m => m.MBox(V(0f, 0.2f, 0f), Vector3.one * 0.4f, PartMaterials.Rust)));
            switch (spec.kind)
            {
                case PartKind.Wheel:
                {
                    var size = TyreCatalog.Sizes[Mathf.Clamp(spec.wheel.tyreSize, 0, TyreCatalog.Sizes.Length - 1)];
                    var g = LookKit.Make(partId, m => { if (partId == PartIds.WheelWood) WoodWheel(m, size.Radius, size.Width); else Wheel(m, size.Radius, size.Width, spec.wheel.tyreTread, RimFor(partId)); });
                    ItemMesh.RoundCollider(g, V(0f, size.Radius, 0f), size.Radius, size.Width, V(0f, 0f, 90f));
                    return g;
                }
                case PartKind.Axle: return Finish(LookKit.Make(partId, m => Axle(m, spec)));
                case PartKind.Engine: return Finish(LookKit.Make(partId, m => Engine(m, partId)));
                case PartKind.Driveshaft: return Finish(LookKit.Make(partId, Driveshaft));
                case PartKind.Springs: return Finish(LookKit.Make(partId, m => Springs(m, partId)));
            }
            var root = new GameObject("Part look");
            if (spec.build != null && spec.build != PartShapes.Nothing)
            {
                var part = new GameObject("Shapes").transform;
                part.SetParent(root.transform, false);
                var b = new PartBuild { root = root.transform, part = part, spec = spec, placement = new PartPlacement(partId, Vector3.zero, condition), condition = condition, Paint = PartMaterials.Rust };
                spec.build(b);
                // Sit it on the ground: shift the shapes so their bottom is at 0 and their middle over the origin.
                var bounds = Bounds(root);
                part.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                // Its own colliders from the vehicle builder are part-sized boxes: keep them.
                return Finish(root);
            }
            Object.DestroyImmediate(root);
            return Finish(LookKit.Make(partId, m => m.MBox(V(0f, spec.massSize.y * 0.5f, 0f), spec.massSize, PartMaterials.Rust)));
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        static Vector2 P(float r, float y) => new Vector2(r, y);
        static readonly Vector3 AlongX = new Vector3(0f, 0f, 90f), AlongZ = new Vector3(90f, 0f, 0f);

        /// <summary>Three thick boards cut to a rough round, two battens across them and a steel strap round the hub.</summary>
        static void WoodWheel(ItemMesh m, float r, float w)
        {
            Vector3 c = V(0f, r, 0f);
            var sawn = PartShapes.Sawn; float h = w * 0.5f;
            m.Lathe(c, sawn, AlongX, 20, false, P(0f, -h), P(r * 0.93f, -h), P(r, -h * 0.7f), P(r, h * 0.7f), P(r * 0.93f, h), P(0f, h));
            for (int s = -1; s <= 1; s += 2)
            {
                for (int k = -1; k <= 1; k += 2)
                {
                    m.MBox(c + V(s * (h + 0.012f), 0f, k * r * 0.42f), V(0.026f, r * 1.5f, 0.07f), sawn);
                    m.MBox(c + V(s * (h + 0.002f), k * r * 0.33f, 0f), V(0.006f, 0.008f, r * 1.8f), PartMaterials.Black);   // gaps between the boards
                    for (int e = -1; e <= 1; e += 2) m.MCyl(c + V(s * (h + 0.026f), e * r * 0.55f, k * r * 0.42f), 0.022f, 0.014f, PartMaterials.Steel, AlongX);
                }
                m.MCyl(c + V(s * (h + 0.015f), 0f, 0f), r * 0.42f, 0.035f, PartMaterials.Metal, AlongX);
            }
            m.MCyl(c, r * 0.2f, w + 0.09f, PartMaterials.Steel, AlongX);
        }

        static Material rimCream, rimBlack;
        /// <summary>Each wheel's rim paint: the micro truck's cream steelies, black on the off-road tyres, bare grey on the pickup's.</summary>
        static Material RimFor(string id)
        {
            rimCream ??= PartMaterials.Grimy("Rim cream", new Color(0.66f, 0.62f, 0.52f), 0.35f, 0.2f, 0.3f);
            rimBlack ??= PartMaterials.Grimy("Rim black", new Color(0.08f, 0.08f, 0.08f), 0.35f, 0.3f, 0.3f);
            return id == PartIds.WheelMud || id == PartIds.WheelAllTerrain ? rimBlack : id == PartIds.WheelPickup ? PartMaterials.SteelWheel : rimCream;
        }

        /// <summary>
        /// A tyre on a pressed steel wheel, standing up, axle along x, outer face toward -x. The tyre has bulging
        /// sidewalls with a raised lettering band, and tread to suit: staggered chevron lugs that run onto the
        /// shoulder on chunky tyres, small blocks round a centre rib on road ones. The wheel has its rim lips, a
        /// dished centre with vent holes, wheel nuts, a centre cap and a valve.
        /// </summary>
        static void Wheel(ItemMesh m, float r, float w, int tread, Material rim)
        {
            Vector3 c = V(0f, r, 0f);
            float h = w * 0.5f;
            bool chunky = tread >= 2;
            float lugH = tread >= 4 ? r * 0.075f : chunky ? r * 0.05f : r * 0.025f;
            float body = r - lugH, hole = r * 0.6f, mid = hole + (body - hole) * 0.5f;
            var side = PartMaterials.Sidewall; var tr = PartMaterials.Tread;
            // Carcass: bead, bulging sidewall, shoulder, then the tread band over the crown.
            m.Lathe(c, side, AlongX, 32, true, P(hole * 0.99f, -h * 0.74f), P(hole * 1.07f, -h * 0.9f), P(mid, -h * 1.02f), P(body * 0.92f, -h * 0.98f), P(body * 0.98f, -h * 0.86f), P(body, -h * 0.74f),
                     P(body, h * 0.74f), P(body * 0.98f, h * 0.86f), P(body * 0.92f, h * 0.98f), P(mid, h * 1.02f), P(hole * 1.07f, h * 0.9f), P(hole * 0.99f, h * 0.74f));
            m.Lathe(c, tr, AlongX, 32, true, P(body * 0.985f, -h * 0.84f), P(body + 0.001f, -h * 0.74f), P(body + 0.001f, h * 0.74f), P(body * 0.985f, h * 0.84f));
            // Lettering band and rim protector on the outer wall, and a few raised blocks standing in for the maker's name.
            m.Ring(c + V(-h * 1.0f, 0f, 0f), Vector3.right, mid * 1.02f, 0.01f, side, 0f, 0, 0.5f);
            m.Ring(c + V(-h * 0.92f, 0f, 0f), Vector3.right, hole * 1.1f, 0.012f, side, 0f, 0, 0.6f);
            for (int i = 0; i < 9; i++)
            {
                float a = (i - 4) * 4.2f + 90f;
                m.MBox(c + Quaternion.Euler(a, 0f, 0f) * V(-h * 1.0f, mid * 0.93f, 0f), V(0.004f, 0.022f, 0.012f + (i * 7 % 3) * 0.004f), side, V(a, 0f, 0f));
            }
            // Tread.
            int n = tread >= 4 ? 14 : chunky ? 18 : 30;
            float pitch = 360f / n, circ = 2f * Mathf.PI * body / n;
            for (int i = 0; i < n; i++)
                for (int s = -1; s <= 1; s += 2)
                {
                    float a = i * pitch + (s > 0 ? pitch * 0.5f : 0f);
                    Quaternion spin = Quaternion.Euler(a, 0f, 0f);
                    Vector3 radial = spin * Vector3.up;
                    if (chunky)
                    {
                        m.MBox(c + V(s * h * 0.36f, 0f, 0f) + radial * (body + lugH * 0.5f), V(h * 0.66f, lugH, circ * 0.38f), tr, (spin * Quaternion.Euler(0f, s * 24f, 0f)).eulerAngles);
                        // Shoulder lug running over onto the sidewall.
                        m.MBox(c + V(s * h * 0.84f, 0f, 0f) + radial * (body - lugH * 0.15f), V(h * 0.2f, lugH * 0.7f, circ * 0.3f), tr, (spin * Quaternion.Euler(0f, 0f, -s * 35f)).eulerAngles);
                    }
                    else
                        m.MBox(c + V(s * h * 0.42f, 0f, 0f) + radial * (body + lugH * 0.5f), V(h * 0.48f, lugH, circ * 0.62f), tr, (spin * Quaternion.Euler(0f, s * 8f, 0f)).eulerAngles);
                }
            if (!chunky) m.Ring(c, Vector3.right, body + lugH * 0.5f, lugH * 1.6f, tr, 0f, 0, 0.8f);
            // Rim: lips each side and the drop centre, closed so you never see through it.
            m.Lathe(c, rim, AlongX, 28, false, P(hole * 0.93f, -h * 0.78f), P(hole * 1.05f, -h * 0.82f), P(hole * 1.05f, -h * 0.68f), P(hole * 0.96f, -h * 0.62f), P(hole * 0.88f, -h * 0.3f),
                     P(hole * 0.88f, h * 0.3f), P(hole * 0.96f, h * 0.62f), P(hole * 1.05f, h * 0.68f), P(hole * 1.05f, h * 0.82f), P(hole * 0.93f, h * 0.78f), P(hole * 0.84f, h * 0.3f), P(hole * 0.84f, -h * 0.3f), P(hole * 0.93f, -h * 0.78f));
            // Dished centre with a raised ring, vent holes, nuts and a domed cap.
            float face = h * 0.32f;
            m.Lathe(c, rim, AlongX, 28, false, P(0f, h * 0.05f), P(hole * 0.86f, h * 0.05f), P(hole * 0.86f, h * 0.12f), P(hole * 0.7f, face * 0.9f), P(hole * 0.55f, face * 1.1f), P(hole * 0.42f, face), P(hole * 0.3f, face), P(0f, face));
            for (int i = 0; i < 6; i++)
                m.Disk(c + Quaternion.Euler(i * 60f + 30f, 0f, 0f) * V(-face * 0.92f, hole * 0.68f, 0f), Vector3.left, hole * 0.17f, 0.004f, PartMaterials.Black);
            int nuts = r > 0.36f ? 6 : 4;
            for (int i = 0; i < nuts; i++)
                m.HexHead(c + Quaternion.Euler(i * 360f / nuts, 0f, 0f) * V(-face, hole * 0.33f, 0f), Vector3.left, Mathf.Max(0.017f, r * 0.055f), PartMaterials.Zinc, i * 13f);
            m.DomeHead(c + V(-face, 0f, 0f), Vector3.left, hole * 0.42f, h * 0.12f, PartMaterials.Steel);
            m.MBar(c + Quaternion.Euler(200f, 0f, 0f) * V(-h * 0.3f, hole * 0.84f, 0f), c + Quaternion.Euler(200f, 0f, 0f) * V(-h * 0.45f, hole * 0.78f, 0f), 0.012f, PartMaterials.Rubber, 6);
        }

        static void Axle(ItemMesh m, PartSpec spec)
        {
            float half = (spec.axle != null ? spec.axle.track : 1.3f) * 0.5f;
            bool struts = spec.axle != null && spec.axle.type == SuspensionType.Struts;
            var black = PartMaterials.Black; var metal = PartMaterials.Metal;
            foreach (float s in new[] { -1f, 1f })
            {
                // Brake drum and five studs.
                m.Lathe(V(s * half, 0.15f, 0f), PartMaterials.Rust, V(0f, 0f, -90f * s), 20, false, P(0f, -0.06f), P(0.13f, -0.06f), P(0.14f, -0.04f), P(0.135f, 0.03f), P(0.06f, 0.035f), P(0.055f, 0.06f), P(0f, 0.065f));
                for (int i = 0; i < 5; i++) { m.MCyl(V(s * (half + 0.05f), 0.15f, 0f) + Quaternion.Euler(i * 72f, 0f, 0f) * V(0f, 0.09f, 0f), 0.016f, 0.05f, PartMaterials.Steel, AlongX); m.HexHead(V(s * (half + 0.07f), 0.15f, 0f) + Quaternion.Euler(i * 72f, 0f, 0f) * V(0f, 0.09f, 0f), V(s, 0f, 0f), 0.024f, PartMaterials.Zinc, i * 11f); }
                for (int k = 0; k < 2; k++) m.Ring(V(s * (half - 0.03f - k * 0.03f), 0.15f, 0f), Vector3.right, 0.136f, 0.008f, PartMaterials.Iron, 0f, 0, 1f);   // drum cooling fins
                m.Disk(V(s * (half - 0.11f), 0.15f, 0f), Vector3.right, 0.27f, 0.006f, PartMaterials.Black);   // backing plate
            }
            if (struts)
            {
                m.MBox(V(0f, 0.12f, 0f), V(half * 1.3f, 0.07f, 0.12f), black);
                // The small diff and its two halfshafts, with rubber boots.
                m.Lathe(V(0.05f, 0.18f, 0f), metal, AlongZ, 20, false, P(0f, -0.1f), P(0.07f, -0.1f), P(0.1f, -0.04f), P(0.1f, 0.05f), P(0.05f, 0.12f), P(0f, 0.12f));
                m.MBar(V(-half * 0.7f, 0.06f, -0.17f), V(half * 0.7f, 0.06f, -0.17f), 0.025f, metal);   // steering rack
                foreach (float s in new[] { -1f, 1f })
                {
                    m.MBar(V(s * 0.1f, 0.18f, 0f), V(s * half * 0.95f, 0.16f, 0f), 0.028f, metal);
                    m.Lathe(V(s * half * 0.8f, 0.16f, 0f), PartMaterials.Rubber, V(0f, 0f, -90f * s), 20, false, P(0.02f, -0.07f), P(0.035f, -0.05f), P(0.03f, -0.035f), P(0.045f, -0.02f), P(0.04f, 0f), P(0.055f, 0.02f), P(0.05f, 0.05f));
                    m.MBar(V(s * half * 0.45f, 0.1f, 0.05f), V(s * half * 0.92f, 0.07f, 0f), 0.05f, black);      // lower arm
                    Vector3 foot = V(s * half * 0.9f, 0.2f, 0f), top = V(s * half * 0.8f, 0.62f, -0.02f);
                    m.MBar(foot, Vector3.Lerp(foot, top, 0.55f), 0.055f, PartMaterials.Shock); m.MBar(foot, top, 0.022f, PartMaterials.Steel);
                    m.Coil(Vector3.Lerp(foot, top, 0.38f), 0.06f, 0.014f, 5f, 0.25f, PartMaterials.Spring, V(0f, 0f, s * 7f));
                    m.MCyl(top, 0.14f, 0.02f, black, V(0f, 0f, s * 7f));
                }
                return;
            }
            // A solid axle: tapered tubes into a round diff housing, with spring pads and a nose for the driveshaft.
            m.MBar(V(-half, 0.15f, 0f), V(half, 0.15f, 0f), 0.065f, black);
            if (spec.axle == null || spec.axle.driven)
            {
                m.Lathe(V(0.08f, 0.15f, 0f), metal, AlongZ, 20, false, P(0f, -0.11f), P(0.09f, -0.1f), P(0.14f, -0.05f), P(0.15f, 0f), P(0.13f, 0.05f), P(0.06f, 0.13f), P(0.045f, 0.2f), P(0.06f, 0.205f), P(0.06f, 0.225f), P(0f, 0.225f));
                for (int i = 0; i < 8; i++) m.HexHead(V(0.08f, 0.15f, -0.09f) + Quaternion.Euler(0f, 0f, i * 45f) * V(0f, 0.115f, 0f), Vector3.back, 0.02f, PartMaterials.Zinc, i * 9f);
            }
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * half * 0.68f;
                m.MBox(V(x, 0.19f, 0f), V(0.07f, 0.03f, 0.14f), black);
                for (int k = -1; k <= 1; k += 2) { m.Ring(V(x + k * 0.03f, 0.15f, 0f), Vector3.right, 0.072f, 0.012f, PartMaterials.Zinc, 0f, 0, 1f); m.HexHead(V(x + k * 0.03f, 0.205f, k * 0.05f), Vector3.up, 0.02f, PartMaterials.Zinc); }   // U-bolts
                // Leaf springs, shorter leaves underneath.
                if (spec.axle == null || spec.axle.driven) continue;
                for (int i = 0; i < 3; i++) m.MBox(V(x, 0.215f + i * 0.012f, 0f), V(0.05f, 0.01f, 0.34f + i * 0.13f), PartMaterials.Rust);
            }
        }

        static void Driveshaft(ItemMesh m)
        {
            var metal = PartMaterials.Metal;
            m.MBar(V(0f, 0.06f, -0.58f), V(0f, 0.06f, 0.5f), 0.06f, PartMaterials.Rust);
            m.MBar(V(0f, 0.06f, 0.5f), V(0f, 0.06f, 0.62f), 0.04f, PartMaterials.Steel);
            foreach (float s in new[] { -1f, 1f })
            {
                // A yoke, the cross in it, and a flange with four bolts.
                m.MBox(V(0.032f, 0.06f, s * 0.64f), V(0.014f, 0.05f, 0.09f), metal); m.MBox(V(-0.032f, 0.06f, s * 0.64f), V(0.014f, 0.05f, 0.09f), metal);
                m.MCyl(V(0f, 0.06f, s * 0.66f), 0.024f, 0.09f, PartMaterials.Steel, AlongX); m.MCyl(V(0f, 0.06f, s * 0.66f), 0.024f, 0.09f, PartMaterials.Steel);
                m.MCyl(V(0f, 0.06f, s * 0.715f), 0.115f, 0.018f, metal, AlongZ);
                for (int i = 0; i < 4; i++) m.MCyl(V(0f, 0.06f, s * 0.73f) + Quaternion.Euler(0f, 0f, 45f + i * 90f) * V(0f, 0.042f, 0f), 0.014f, 0.02f, PartMaterials.Steel, AlongZ);
            }
        }

        /// <summary>A pair of coils with their shocks. The lift kit is longer and thinner, heavy duty is short and fat.</summary>
        static void Springs(ItemMesh m, string id)
        {
            float h = id == PartIds.SpringsLift ? 0.4f : id == PartIds.SpringsHeavy ? 0.3f : 0.32f;
            float wire = id == PartIds.SpringsHeavy ? 0.026f : id == PartIds.SpringsLift ? 0.014f : 0.018f;
            foreach (float x in new[] { -0.14f, 0.14f })
            {
                m.Coil(V(x, 0f, 0f), 0.065f, wire, id == PartIds.SpringsHeavy ? 5f : 6.5f, h, PartMaterials.Spring);
                m.MCyl(V(x, h * 0.27f, 0.13f), 0.052f, h * 0.54f, PartMaterials.Shock); m.MCyl(V(x, h * 0.7f, 0.13f), 0.02f, h * 0.6f, PartMaterials.Steel);
                m.MCyl(V(x, h * 0.6f, 0.13f), 0.06f, h * 0.1f, PartMaterials.Black);
                foreach (float y in new[] { 0.02f, h }) m.MCyl(V(x, y, 0.13f), 0.04f, 0.035f, PartMaterials.Rubber, AlongX);
            }
        }

        /// <summary>
        /// An engine with its gearbox, crank along z, front (pulleys) at +z. The micro 660 is a small three, the Rattler a
        /// four with an air cleaner on top, the pickup engine a long iron four.
        /// </summary>
        /// <summary>A V-belt pulley facing +z with a groove round it.</summary>
        static void Pulley(ItemMesh m, Vector3 at, float r, Material mat)
            => m.Lathe(at, mat, AlongZ, 20, false, P(0f, -0.018f), P(r, -0.018f), P(r * 0.78f, 0f), P(r, 0.018f), P(r * 0.5f, 0.02f), P(r * 0.3f, 0.03f), P(0f, 0.03f));

        static Material alloyMat;

        /// <summary>The makeshift pump engine: one finned cylinder leaning over, a pull start, a little tank on top, on a tube frame.</summary>
        static Material pumpRed;
        static void PumpEngine(ItemMesh m)
        {
            pumpRed ??= PartMaterials.Grimy("Pump red", new Color(0.62f, 0.12f, 0.07f), 0.35f, 0.1f, 0.4f); var red = pumpRed; var black = PartMaterials.Black; var alloy = PartMaterials.Metal;
            foreach (float s in new[] { -1f, 1f }) m.MBar(V(s * 0.17f, 0.02f, -0.18f), V(s * 0.17f, 0.02f, 0.18f), 0.03f, PartMaterials.Steel);   // skid frame
            m.MBox(V(0f, 0.12f, 0f), V(0.26f, 0.16f, 0.28f), red);                                                    // crankcase
            m.MCyl(V(0.06f, 0.26f, 0f), 0.13f, 0.16f, alloy, V(0f, 0f, -25f));                                      // cylinder, leaning
            for (int i = 0; i < 5; i++) m.MCyl(V(0.06f + 0.015f * i, 0.21f + i * 0.025f, 0f), 0.16f, 0.006f, alloy, V(0f, 0f, -25f));   // fins
            m.MBox(V(-0.06f, 0.3f, 0.02f), V(0.2f, 0.09f, 0.16f), red);                                              // fuel tank
            m.MCyl(V(-0.06f, 0.355f, 0.05f), 0.035f, 0.02f, black);                                                  // its cap
            m.MCyl(V(0f, 0.15f, 0.16f), 0.2f, 0.05f, black, V(90f, 0f, 0f));                                         // pull-start cover
            m.MBar(V(0f, 0.15f, 0.19f), V(0.04f, 0.2f, 0.24f), 0.012f, black);
            m.MBox(V(0.05f, 0.205f, 0.245f), V(0.06f, 0.02f, 0.02f), black);                                         // the handle
            m.MCyl(V(0.2f, 0.16f, -0.05f), 0.09f, 0.12f, PartMaterials.Rust, V(0f, 0f, 90f));                        // muffler
            m.MCyl(V(0f, 0.1f, -0.17f), 0.03f, 0.08f, PartMaterials.Steel, V(90f, 0f, 0f));                          // shaft
            m.MCyl(V(0f, 0.1f, -0.21f), 0.11f, 0.012f, PartMaterials.Iron, V(90f, 0f, 0f));                          // chain sprocket
        }

        static void Engine(ItemMesh m, string id)
        {
            if (id == PartIds.PumpEngine) { PumpEngine(m); return; }
            bool micro = id == PartIds.MicroEngine, pickup = id == PartIds.EnginePickup;
            int cyl = micro ? 3 : 4;
            float L = micro ? 0.36f : pickup ? 0.58f : 0.46f, W = micro ? 0.24f : pickup ? 0.32f : 0.28f, sump = micro ? 0.1f : 0.13f, H = micro ? 0.24f : pickup ? 0.34f : 0.28f;
            alloyMat ??= PartMaterials.Grimy("Part alloy", new Color(0.46f, 0.45f, 0.42f), 0.3f, 0.5f, 0.5f);
            var iron = pickup ? PartMaterials.Rust : micro ? PartMaterials.Metal : PartMaterials.EngineBlue; var alloy = alloyMat; var black = PartMaterials.Black; var steel = PartMaterials.Steel;
            float deck = sump + H, head = deck + (micro ? 0.09f : 0.11f);
            m.MBox(V(0f, sump * 0.5f, 0.03f), V(W * 0.8f, sump, L * 0.8f), black);                           // sump
            m.MCyl(V(W * 0.2f, 0.02f, -L * 0.2f), 0.03f, 0.03f, steel);
            m.MBox(V(0f, sump, 0f), V(W * 1.08f, 0.02f, L * 1.02f), steel);
            m.MBox(V(0f, sump + H * 0.5f, 0f), V(W, H, L), iron);                                            // block, ribbed
            for (int i = 0; i <= cyl; i++) m.MBox(V(0f, sump + H * 0.45f, (i / (float)cyl - 0.5f) * L * 0.94f), V(W * 1.1f, H * 0.75f, 0.018f), iron);
            m.MBox(V(0f, (deck + head) * 0.5f, 0f), V(W * 0.92f, head - deck, L * 0.98f), alloy);             // head
            var cover = pickup ? PartMaterials.Shock : micro ? black : PartMaterials.EngineGreen;
            m.Slab(V(0f, head + 0.03f, 0f), Vector3.zero, W * 0.6f, 0.06f, L * 0.92f, 0.02f, 0f, 1, cover, cover);   // rocker cover
            m.MBox(V(0f, deck, 0f), V(W * 0.95f, 0.006f, L * 1.0f), black);                                  // head gasket
            for (int i = 0; i < cyl + 1; i++)
                for (int s = -1; s <= 1; s += 2) m.HexHead(V(s * W * 0.27f, head + 0.004f, (i / (float)cyl - 0.5f) * L * 0.84f), Vector3.up, 0.014f, PartMaterials.Zinc, i * 17f);
            m.MCyl(V(0f, head + 0.07f, L * 0.25f), 0.05f, 0.025f, black);                                    // oil filler cap
            m.MBox(V(0f, head + 0.085f, L * 0.25f), V(0.05f, 0.012f, 0.012f), black);
            m.MBar(V(W * 0.12f, head + 0.06f, -L * 0.3f), V(W * 0.12f, head + 0.12f, -L * 0.1f), 0.02f, PartMaterials.Rubber, 8);   // breather hose
            for (int i = 0; i < cyl; i++)
            {
                float z = ((i + 0.5f) / cyl - 0.5f) * L * 0.86f;
                m.MBar(V(W * 0.44f, deck + 0.05f, z), V(W * 0.5f + 0.1f, deck + 0.01f, z * 0.8f), 0.04f, PartMaterials.Rust);      // exhaust runners
                m.MBar(V(-W * 0.44f, deck + 0.05f, z), V(-W * 0.5f - 0.09f, deck + 0.09f, z * 0.9f), 0.035f, alloy);               // intake runners
                m.MCyl(V(W * 0.36f, head - 0.005f, z), 0.022f, 0.06f, PartMaterials.Lamp);                                       // plugs and leads
                m.MBar(V(W * 0.36f, head + 0.02f, z), V(W * 0.1f, head + 0.08f, -L * 0.42f), 0.009f, black);
            }
            m.MBar(V(W * 0.5f + 0.1f, deck + 0.01f, -L * 0.36f), V(W * 0.5f + 0.1f, deck + 0.01f, L * 0.36f), 0.055f, PartMaterials.Rust);
            m.MBar(V(W * 0.5f + 0.1f, deck, -L * 0.3f), V(W * 0.5f + 0.08f, sump, -L * 0.45f), 0.045f, PartMaterials.Rust);
            m.MBar(V(-W * 0.5f - 0.09f, deck + 0.09f, -L * 0.36f), V(-W * 0.5f - 0.09f, deck + 0.09f, L * 0.36f), 0.06f, alloy);
            // Pulleys and the belt round them.
            float f = L * 0.5f;
            Vector3 crank = V(0f, sump + 0.05f, f + 0.035f), pump = V(0f, deck - 0.03f, f + 0.035f), alt = V(-W * 0.5f - 0.05f, deck - 0.06f, f + 0.035f);
            Pulley(m, crank, 0.065f, black); Pulley(m, pump, 0.05f, steel); Pulley(m, alt, 0.033f, steel); m.MCyl(alt - V(0f, 0f, 0.09f), 0.12f, 0.13f, alloy, AlongZ);
            m.MBar(crank + V(0.063f, 0f, 0f), pump + V(0.05f, 0f, 0f), 0.014f, PartMaterials.Rubber); m.MBar(pump + V(-0.01f, 0.05f, 0f), alt + V(0f, 0.033f, 0f), 0.014f, PartMaterials.Rubber); m.MBar(alt + V(-0.02f, -0.027f, 0f), crank + V(-0.05f, -0.035f, 0f), 0.014f, PartMaterials.Rubber);
            m.MCyl(V(W * 0.5f + 0.04f, sump + 0.06f, L * 0.2f), 0.09f, 0.11f, PartMaterials.Shock, AlongX);      // oil filter
            // Bell housing and gearbox behind.
            float by = sump + H * 0.35f, gl = micro ? 0.3f : 0.42f;
            m.Lathe(V(0f, by, -f), alloy, V(-90f, 0f, 0f), 20, false, P(0f, 0f), P(W * 0.62f, 0f), P(W * 0.62f, 0.025f), P(W * 0.34f, 0.16f), P(0f, 0.16f));
            m.MBox(V(0f, by - 0.01f, -f - 0.16f - gl * 0.4f), V(W * 0.55f, W * 0.62f, gl * 0.85f), alloy);
            for (int i = 0; i < 3; i++) m.MBox(V(0f, by - 0.01f, -f - 0.2f - i * gl * 0.27f), V(W * 0.62f, W * 0.69f, 0.014f), alloy);
            m.MCyl(V(0f, by, -f - 0.16f - gl * 0.9f), 0.08f, 0.12f, PartMaterials.Metal, AlongZ);
            m.MCyl(V(-W * 0.45f, by - 0.06f, -f - 0.02f), 0.08f, 0.2f, black, AlongZ);                         // starter
            if (!micro && !pickup) { m.MCyl(V(0f, head + 0.13f, 0.02f), 0.3f, 0.09f, steel); m.MCyl(V(0f, head + 0.18f, 0.02f), 0.03f, 0.03f, black); }
            if (pickup) m.MCyl(V(-W * 0.5f - 0.1f, deck + 0.19f, 0f), 0.22f, 0.11f, black);
            if (micro) m.MBox(V(-W * 0.5f - 0.1f, deck + 0.18f, 0f), V(0.14f, 0.12f, 0.2f), black);
            // Fan on the water pump, top hose forward, dipstick with its loop, rubber engine mounts, distributor.
            for (int i = 0; i < 4; i++)
                m.MBox(pump + V(0f, 0f, 0.05f) + Quaternion.Euler(0f, 0f, i * 90f + 20f) * V(0f, W * 0.17f, 0f), V(0.035f, W * 0.24f, 0.004f), black, V(0f, 25f, i * 90f + 20f));
            m.Disk(pump + V(0f, 0f, 0.04f), Vector3.forward, 0.07f, 0.02f, steel);
            m.MBar(V(0f, head - 0.01f, f - 0.02f), V(0f, head + 0.02f, f + 0.12f), 0.035f, PartMaterials.Rubber, 10);
            m.Ring(V(0f, head + 0.008f, f + 0.03f), Vector3.forward, 0.02f, 0.006f, PartMaterials.Zinc, 0f, 0, 1f);
            m.MBar(V(W * 0.5f + 0.01f, sump + 0.03f, -L * 0.1f), V(W * 0.5f + 0.03f, head + 0.02f, -L * 0.12f), 0.008f, steel, 6);
            m.Ring(V(W * 0.5f + 0.03f, head + 0.04f, -L * 0.12f), Vector3.forward, 0.018f, 0.007f, PartMaterials.Spring, 0f, 0, 1f);
            for (int s = -1; s <= 1; s += 2)
            {
                m.MBox(V(s * (W * 0.5f + 0.03f), sump + H * 0.3f, L * 0.15f), V(0.06f, 0.05f, 0.08f), PartMaterials.Rubber);
                m.MBox(V(s * (W * 0.5f + 0.01f), sump + H * 0.3f, L * 0.15f), V(0.012f, 0.1f, 0.12f), black);
            }
            if (!micro)
            {
                Vector3 dist = V(W * 0.2f, deck + 0.02f, -L * 0.4f);
                m.MCyl(dist, 0.045f, 0.12f, alloy);
                m.DomeHead(dist + V(0f, 0.06f, 0f), Vector3.up, 0.08f, 0.05f, black);
            }
            if (!micro && !pickup)
            {
                // Carburettor under the air cleaner, and the cleaner's wing nut.
                m.MBox(V(0f, head + 0.08f, 0.02f), V(0.08f, 0.06f, 0.07f), alloy);
                m.MBox(V(0f, head + 0.19f, 0.02f), V(0.06f, 0.01f, 0.012f), steel);
            }
        }

        static GameObject Finish(GameObject root)
        {
            if (root.GetComponentInChildren<Collider>() != null) return root;
            var b = Bounds(root);
            var col = root.AddComponent<BoxCollider>();
            col.center = b.center;
            col.size = Vector3.Max(b.size, Vector3.one * 0.05f);
            return root;
        }

        /// <summary>The look's size in its own space.</summary>
        public static Bounds Bounds(GameObject root)
        {
            var rs = root.GetComponentsInChildren<Renderer>(true);
            var b = new Bounds(Vector3.zero, Vector3.zero);
            bool any = false;
            foreach (var r in rs)
            {
                var lb = r.localBounds;
                var t = r.transform;
                for (int i = 0; i < 8; i++)
                {
                    var corner = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = root.transform.InverseTransformPoint(t.TransformPoint(corner));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }
    }
}
