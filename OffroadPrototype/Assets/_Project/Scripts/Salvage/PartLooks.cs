using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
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
            if (Junk.Is(partId)) return Junk.Look(partId, variant);
            if (partId.StartsWith("hand.")) return Offroad.Crafting.Crafted.HandLook(partId);
            if (Offroad.Crafting.Crafted.Is(partId)) return Offroad.Crafting.Crafted.Look(partId);
            if (partId.StartsWith("tool.") && int.TryParse(partId.Substring(5), out int tool)) return Offroad.Tools.ToolLooks.Make((Offroad.Tools.Tool)tool);
            var spec = PartCatalog.Get(partId);
            if (spec == null) return Finish(ItemMesh.Make("Box", m => m.Box(V(0f, 0.2f, 0f), Vector3.one * 0.4f, PartMaterials.Rust)));
            switch (spec.kind)
            {
                case PartKind.Wheel:
                {
                    var size = TyreCatalog.Sizes[Mathf.Clamp(spec.wheel.tyreSize, 0, TyreCatalog.Sizes.Length - 1)];
                    var g = ItemMesh.Make(partId, m => { if (partId == PartIds.WheelWood) WoodWheel(m, size.Radius, size.Width); else Wheel(m, size.Radius, size.Width, spec.wheel.tyreTread); });
                    ItemMesh.RoundCollider(g, V(0f, size.Radius, 0f), size.Radius, size.Width, V(0f, 0f, 90f));
                    return g;
                }
                case PartKind.Axle: return Finish(ItemMesh.Make(partId, m => Axle(m, spec)));
                case PartKind.Engine: return Finish(ItemMesh.Make(partId, m => Engine(m, partId)));
                case PartKind.Driveshaft: return Finish(ItemMesh.Make(partId, Driveshaft));
                case PartKind.Springs: return Finish(ItemMesh.Make(partId, m => Springs(m, partId)));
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
            return Finish(ItemMesh.Make(partId, m => m.Box(V(0f, spec.massSize.y * 0.5f, 0f), spec.massSize, PartMaterials.Rust)));
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        static Vector2 P(float r, float y) => new Vector2(r, y);
        static readonly Vector3 AlongX = new Vector3(0f, 0f, 90f), AlongZ = new Vector3(90f, 0f, 0f);

        /// <summary>Three thick boards cut to a rough round, two battens across them and a steel strap round the hub.</summary>
        static void WoodWheel(ItemMesh m, float r, float w)
        {
            Vector3 c = V(0f, r, 0f);
            var sawn = PartShapes.Sawn; float h = w * 0.5f;
            m.Turned(c, sawn, AlongX, P(0f, -h), P(r * 0.93f, -h), P(r, -h * 0.7f), P(r, h * 0.7f), P(r * 0.93f, h), P(0f, h));
            for (int s = -1; s <= 1; s += 2)
            {
                for (int k = -1; k <= 1; k += 2)
                {
                    m.Box(c + V(s * (h + 0.012f), 0f, k * r * 0.42f), V(0.026f, r * 1.5f, 0.07f), sawn);
                    m.Box(c + V(s * (h + 0.002f), k * r * 0.33f, 0f), V(0.006f, 0.008f, r * 1.8f), PartMaterials.Black);   // gaps between the boards
                    for (int e = -1; e <= 1; e += 2) m.Cyl(c + V(s * (h + 0.026f), e * r * 0.55f, k * r * 0.42f), 0.022f, 0.014f, PartMaterials.Steel, AlongX);
                }
                m.Cyl(c + V(s * (h + 0.015f), 0f, 0f), r * 0.42f, 0.035f, PartMaterials.Metal, AlongX);
            }
            m.Cyl(c, r * 0.2f, w + 0.09f, PartMaterials.Steel, AlongX);
        }

        /// <summary>A tyre on a dished steel wheel, standing up, axle along x. Chunkier treads get bigger lugs.</summary>
        static void Wheel(ItemMesh m, float r, float w, int tread)
        {
            float hole = r * 0.62f, lug = tread >= 4 ? r * 0.06f : tread >= 2 ? r * 0.035f : r * 0.015f;
            Vector3 c = V(0f, r, 0f);
            m.Tyre(c, r, w, hole, tread >= 4 ? 22 : 30, lug, PartMaterials.Rubber);
            float h = w * 0.5f;
            // The rim: a lip each side and a dished centre.
            m.Turned(c, PartMaterials.SteelWheel, AlongX, P(hole * 0.93f, -h * 0.8f), P(hole * 1.04f, -h * 0.84f), P(hole * 1.04f, -h * 0.66f), P(hole * 0.95f, -h * 0.6f), P(hole * 0.95f, h * 0.6f), P(hole * 1.04f, h * 0.66f),
                     P(hole * 1.04f, h * 0.84f), P(hole * 0.93f, h * 0.8f), P(hole * 0.9f, h * 0.2f), P(hole * 0.9f, -h * 0.2f), P(hole * 0.93f, -h * 0.8f));
            m.Turned(c, PartMaterials.SteelWheel, AlongX, P(0f, -h * 0.1f), P(hole * 0.92f, -h * 0.1f), P(hole * 0.92f, h * 0.05f), P(hole * 0.7f, h * 0.3f), P(hole * 0.35f, h * 0.2f), P(0f, h * 0.2f));
            m.Cyl(c, r * 0.22f, w * 0.55f, PartMaterials.Metal, AlongX);
            for (int i = 0; i < 8; i++)
                m.Cyl(c + Quaternion.Euler(i * 45f, 0f, 0f) * V(-h * 0.22f, hole * 0.72f, 0f), r * 0.14f, h * 0.3f, PartMaterials.Black, AlongX);
            for (int i = 0; i < 5; i++)
                m.Cyl(c + Quaternion.Euler(i * 72f, 0f, 0f) * V(-h * 0.24f, hole * 0.4f, 0f), r * 0.055f, h * 0.3f, PartMaterials.Steel, AlongX);
        }

        static void Axle(ItemMesh m, PartSpec spec)
        {
            float half = (spec.axle != null ? spec.axle.track : 1.3f) * 0.5f;
            bool struts = spec.axle != null && spec.axle.type == SuspensionType.Struts;
            var black = PartMaterials.Black; var metal = PartMaterials.Metal;
            foreach (float s in new[] { -1f, 1f })
            {
                // Brake drum and five studs.
                m.Turned(V(s * half, 0.15f, 0f), PartMaterials.Rust, V(0f, 0f, -90f * s), P(0f, -0.06f), P(0.13f, -0.06f), P(0.14f, -0.04f), P(0.135f, 0.03f), P(0.06f, 0.035f), P(0.055f, 0.06f), P(0f, 0.065f));
                for (int i = 0; i < 5; i++) m.Cyl(V(s * (half + 0.05f), 0.15f, 0f) + Quaternion.Euler(i * 72f, 0f, 0f) * V(0f, 0.09f, 0f), 0.016f, 0.05f, PartMaterials.Steel, AlongX);
            }
            if (struts)
            {
                m.Box(V(0f, 0.12f, 0f), V(half * 1.3f, 0.07f, 0.12f), black);
                // The small diff and its two halfshafts, with rubber boots.
                m.Turned(V(0.05f, 0.18f, 0f), metal, AlongZ, P(0f, -0.1f), P(0.07f, -0.1f), P(0.1f, -0.04f), P(0.1f, 0.05f), P(0.05f, 0.12f), P(0f, 0.12f));
                m.Bar(V(-half * 0.7f, 0.06f, -0.17f), V(half * 0.7f, 0.06f, -0.17f), 0.025f, metal);   // steering rack
                foreach (float s in new[] { -1f, 1f })
                {
                    m.Bar(V(s * 0.1f, 0.18f, 0f), V(s * half * 0.95f, 0.16f, 0f), 0.028f, metal);
                    m.Turned(V(s * half * 0.8f, 0.16f, 0f), PartMaterials.Rubber, V(0f, 0f, -90f * s), P(0.02f, -0.07f), P(0.035f, -0.05f), P(0.03f, -0.035f), P(0.045f, -0.02f), P(0.04f, 0f), P(0.055f, 0.02f), P(0.05f, 0.05f));
                    m.Bar(V(s * half * 0.45f, 0.1f, 0.05f), V(s * half * 0.92f, 0.07f, 0f), 0.05f, black);      // lower arm
                    Vector3 foot = V(s * half * 0.9f, 0.2f, 0f), top = V(s * half * 0.8f, 0.62f, -0.02f);
                    m.Bar(foot, Vector3.Lerp(foot, top, 0.55f), 0.055f, PartMaterials.Shock); m.Bar(foot, top, 0.022f, PartMaterials.Steel);
                    m.Coil(Vector3.Lerp(foot, top, 0.38f), 0.06f, 0.014f, 5f, 0.25f, PartMaterials.Spring, V(0f, 0f, s * 7f));
                    m.Cyl(top, 0.14f, 0.02f, black, V(0f, 0f, s * 7f));
                }
                return;
            }
            // A solid axle: tapered tubes into a round diff housing, with spring pads and a nose for the driveshaft.
            m.Bar(V(-half, 0.15f, 0f), V(half, 0.15f, 0f), 0.065f, black);
            if (spec.axle == null || spec.axle.driven)
            {
                m.Turned(V(0.08f, 0.15f, 0f), metal, AlongZ, P(0f, -0.11f), P(0.09f, -0.1f), P(0.14f, -0.05f), P(0.15f, 0f), P(0.13f, 0.05f), P(0.06f, 0.13f), P(0.045f, 0.2f), P(0.06f, 0.205f), P(0.06f, 0.225f), P(0f, 0.225f));
                for (int i = 0; i < 8; i++) m.Cyl(V(0.08f, 0.15f, -0.09f) + Quaternion.Euler(0f, 0f, i * 45f) * V(0f, 0.115f, 0f), 0.02f, 0.03f, PartMaterials.Steel, AlongZ);
            }
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * half * 0.68f;
                m.Box(V(x, 0.19f, 0f), V(0.07f, 0.03f, 0.14f), black);
                // Leaf springs, shorter leaves underneath.
                if (spec.axle == null || spec.axle.driven) continue;
                for (int i = 0; i < 3; i++) m.Box(V(x, 0.215f + i * 0.012f, 0f), V(0.05f, 0.01f, 0.34f + i * 0.13f), PartMaterials.Rust);
            }
        }

        static void Driveshaft(ItemMesh m)
        {
            var metal = PartMaterials.Metal;
            m.Bar(V(0f, 0.06f, -0.58f), V(0f, 0.06f, 0.5f), 0.06f, PartMaterials.Rust);
            m.Bar(V(0f, 0.06f, 0.5f), V(0f, 0.06f, 0.62f), 0.04f, PartMaterials.Steel);
            foreach (float s in new[] { -1f, 1f })
            {
                // A yoke, the cross in it, and a flange with four bolts.
                m.Box(V(0.032f, 0.06f, s * 0.64f), V(0.014f, 0.05f, 0.09f), metal); m.Box(V(-0.032f, 0.06f, s * 0.64f), V(0.014f, 0.05f, 0.09f), metal);
                m.Cyl(V(0f, 0.06f, s * 0.66f), 0.024f, 0.09f, PartMaterials.Steel, AlongX); m.Cyl(V(0f, 0.06f, s * 0.66f), 0.024f, 0.09f, PartMaterials.Steel);
                m.Cyl(V(0f, 0.06f, s * 0.715f), 0.115f, 0.018f, metal, AlongZ);
                for (int i = 0; i < 4; i++) m.Cyl(V(0f, 0.06f, s * 0.73f) + Quaternion.Euler(0f, 0f, 45f + i * 90f) * V(0f, 0.042f, 0f), 0.014f, 0.02f, PartMaterials.Steel, AlongZ);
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
                m.Cyl(V(x, h * 0.27f, 0.13f), 0.052f, h * 0.54f, PartMaterials.Shock); m.Cyl(V(x, h * 0.7f, 0.13f), 0.02f, h * 0.6f, PartMaterials.Steel);
                m.Cyl(V(x, h * 0.6f, 0.13f), 0.06f, h * 0.1f, PartMaterials.Black);
                foreach (float y in new[] { 0.02f, h }) m.Cyl(V(x, y, 0.13f), 0.04f, 0.035f, PartMaterials.Rubber, AlongX);
            }
        }

        /// <summary>
        /// An engine with its gearbox, crank along z, front (pulleys) at +z. The micro 660 is a small three, the Rattler a
        /// four with an air cleaner on top, the pickup engine a long iron four.
        /// </summary>
        static void Engine(ItemMesh m, string id)
        {
            bool micro = id == PartIds.MicroEngine, pickup = id == PartIds.EnginePickup;
            int cyl = micro ? 3 : 4;
            float L = micro ? 0.36f : pickup ? 0.58f : 0.46f, W = micro ? 0.24f : pickup ? 0.32f : 0.28f, sump = micro ? 0.1f : 0.13f, H = micro ? 0.24f : pickup ? 0.34f : 0.28f;
            var iron = pickup ? PartMaterials.Rust : PartMaterials.Metal; var alloy = PartMaterials.SteelWheel; var black = PartMaterials.Black; var steel = PartMaterials.Steel;
            float deck = sump + H, head = deck + (micro ? 0.09f : 0.11f);
            m.Box(V(0f, sump * 0.5f, 0.03f), V(W * 0.8f, sump, L * 0.8f), black);                           // sump
            m.Cyl(V(W * 0.2f, 0.02f, -L * 0.2f), 0.03f, 0.03f, steel);
            m.Box(V(0f, sump, 0f), V(W * 1.08f, 0.02f, L * 1.02f), steel);
            m.Box(V(0f, sump + H * 0.5f, 0f), V(W, H, L), iron);                                            // block, ribbed
            for (int i = 0; i <= cyl; i++) m.Box(V(0f, sump + H * 0.45f, (i / (float)cyl - 0.5f) * L * 0.94f), V(W * 1.1f, H * 0.75f, 0.018f), iron);
            m.Box(V(0f, (deck + head) * 0.5f, 0f), V(W * 0.92f, head - deck, L * 0.98f), alloy);             // head
            m.Box(V(0f, head + 0.03f, 0f), V(W * 0.6f, 0.06f, L * 0.92f), pickup ? PartMaterials.Shock : black);   // rocker cover
            m.Cyl(V(0f, head + 0.07f, L * 0.25f), 0.05f, 0.03f, steel);
            for (int i = 0; i < cyl; i++)
            {
                float z = ((i + 0.5f) / cyl - 0.5f) * L * 0.86f;
                m.Bar(V(W * 0.44f, deck + 0.05f, z), V(W * 0.5f + 0.1f, deck + 0.01f, z * 0.8f), 0.04f, PartMaterials.Rust);      // exhaust runners
                m.Bar(V(-W * 0.44f, deck + 0.05f, z), V(-W * 0.5f - 0.09f, deck + 0.09f, z * 0.9f), 0.035f, alloy);               // intake runners
                m.Cyl(V(W * 0.36f, head - 0.005f, z), 0.022f, 0.06f, PartMaterials.Lamp);                                       // plugs and leads
                m.Bar(V(W * 0.36f, head + 0.02f, z), V(W * 0.1f, head + 0.08f, -L * 0.42f), 0.009f, black);
            }
            m.Bar(V(W * 0.5f + 0.1f, deck + 0.01f, -L * 0.36f), V(W * 0.5f + 0.1f, deck + 0.01f, L * 0.36f), 0.055f, PartMaterials.Rust);
            m.Bar(V(W * 0.5f + 0.1f, deck, -L * 0.3f), V(W * 0.5f + 0.08f, sump, -L * 0.45f), 0.045f, PartMaterials.Rust);
            m.Bar(V(-W * 0.5f - 0.09f, deck + 0.09f, -L * 0.36f), V(-W * 0.5f - 0.09f, deck + 0.09f, L * 0.36f), 0.06f, alloy);
            // Pulleys and the belt round them.
            float f = L * 0.5f;
            Vector3 crank = V(0f, sump + 0.05f, f + 0.035f), pump = V(0f, deck - 0.03f, f + 0.035f), alt = V(-W * 0.5f - 0.05f, deck - 0.06f, f + 0.035f);
            m.Cyl(crank, 0.13f, 0.035f, black, AlongZ); m.Cyl(pump, 0.1f, 0.035f, steel, AlongZ); m.Cyl(alt, 0.065f, 0.035f, steel, AlongZ); m.Cyl(alt - V(0f, 0f, 0.09f), 0.12f, 0.13f, alloy, AlongZ);
            m.Bar(crank + V(0.063f, 0f, 0f), pump + V(0.05f, 0f, 0f), 0.014f, PartMaterials.Rubber); m.Bar(pump + V(-0.01f, 0.05f, 0f), alt + V(0f, 0.033f, 0f), 0.014f, PartMaterials.Rubber); m.Bar(alt + V(-0.02f, -0.027f, 0f), crank + V(-0.05f, -0.035f, 0f), 0.014f, PartMaterials.Rubber);
            m.Cyl(V(W * 0.5f + 0.04f, sump + 0.06f, L * 0.2f), 0.09f, 0.11f, PartMaterials.Lamp, AlongX);      // oil filter
            // Bell housing and gearbox behind.
            float by = sump + H * 0.35f, gl = micro ? 0.3f : 0.42f;
            m.Turned(V(0f, by, -f), alloy, V(-90f, 0f, 0f), P(0f, 0f), P(W * 0.62f, 0f), P(W * 0.62f, 0.025f), P(W * 0.34f, 0.16f), P(0f, 0.16f));
            m.Box(V(0f, by - 0.01f, -f - 0.16f - gl * 0.4f), V(W * 0.55f, W * 0.62f, gl * 0.85f), alloy);
            for (int i = 0; i < 3; i++) m.Box(V(0f, by - 0.01f, -f - 0.2f - i * gl * 0.27f), V(W * 0.62f, W * 0.69f, 0.014f), alloy);
            m.Cyl(V(0f, by, -f - 0.16f - gl * 0.9f), 0.08f, 0.12f, PartMaterials.Metal, AlongZ);
            m.Cyl(V(-W * 0.45f, by - 0.06f, -f - 0.02f), 0.08f, 0.2f, black, AlongZ);                         // starter
            if (!micro && !pickup) { m.Cyl(V(0f, head + 0.13f, 0.02f), 0.3f, 0.09f, steel); m.Cyl(V(0f, head + 0.18f, 0.02f), 0.03f, 0.03f, black); }
            if (pickup) m.Cyl(V(-W * 0.5f - 0.1f, deck + 0.19f, 0f), 0.22f, 0.11f, black);
            if (micro) m.Box(V(-W * 0.5f - 0.1f, deck + 0.18f, 0f), V(0.14f, 0.12f, 0.2f), black);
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
