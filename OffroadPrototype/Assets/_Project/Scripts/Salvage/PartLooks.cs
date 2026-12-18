using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// What a part looks like on its own, lying on the ground or in a scrap pile: the same shapes the
    /// vehicle builder uses where a part has them, and a simple stand-in where it doesn't (wheels, axles,
    /// driveshafts, springs). Always has a collider, so it can become a loose part you carry.
    /// </summary>
    public static class PartLooks
    {
        /// <summary>A new look for this part, with its middle near the origin and its bottom at y 0.</summary>
        public static GameObject Make(string partId, float condition = 0.6f)
        {
            var spec = PartCatalog.Get(partId);
            var root = new GameObject("Part look");
            if (spec == null) { Box(root.transform, "Box", new Vector3(0f, 0.2f, 0f), Vector3.one * 0.4f, PartMaterials.Rust); return Finish(root); }
            switch (spec.kind)
            {
                case PartKind.Wheel: Wheel(root.transform, spec); return Finish(root, mesh: true);
                case PartKind.Axle: Axle(root.transform, spec); return Finish(root);
                case PartKind.Driveshaft:
                    Cyl(root.transform, "Shaft", new Vector3(0f, 0.05f, 0f), new Vector3(0.06f, 1.4f, 0.06f), PartMaterials.Metal, new Vector3(90f, 0f, 0f));
                    Box(root.transform, "Joint", new Vector3(0f, 0.05f, 0.7f), new Vector3(0.1f, 0.1f, 0.08f), PartMaterials.Black);
                    Box(root.transform, "Joint", new Vector3(0f, 0.05f, -0.7f), new Vector3(0.1f, 0.1f, 0.08f), PartMaterials.Black);
                    return Finish(root);
                case PartKind.Springs:
                    foreach (float x in new[] { -0.2f, 0.2f })
                    {
                        Cyl(root.transform, "Coil", new Vector3(x, 0.13f, 0f), new Vector3(0.16f, 0.26f, 0.16f), PartMaterials.Spring);
                        Cyl(root.transform, "Shock", new Vector3(x, 0.15f, 0.12f), new Vector3(0.05f, 0.3f, 0.05f), PartMaterials.Shock);
                    }
                    return Finish(root);
            }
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
            Box(root.transform, "Block", new Vector3(0f, spec.massSize.y * 0.5f, 0f), spec.massSize, PartMaterials.Rust);
            return Finish(root);
        }

        static void Wheel(Transform root, PartSpec spec)
        {
            var size = TyreCatalog.Sizes[Mathf.Clamp(spec.wheel.tyreSize, 0, TyreCatalog.Sizes.Length - 1)];
            float r = size.Radius, w = size.Width;
            Cyl(root, "Tyre", new Vector3(0f, r, 0f), new Vector3(r * 2f, w, r * 2f), PartMaterials.Rubber, new Vector3(0f, 0f, 90f));
            Cyl(root, "Rim", new Vector3(0.01f, r, 0f), new Vector3(r * 1.25f, w + 0.008f, r * 1.25f), PartMaterials.SteelWheel, new Vector3(0f, 0f, 90f));
        }

        static void Axle(Transform root, PartSpec spec)
        {
            float half = (spec.axle != null ? spec.axle.track : 1.3f) * 0.5f;
            bool struts = spec.axle != null && spec.axle.type == SuspensionType.Struts;
            if (struts)
            {
                // A crossmember with two struts and hubs.
                Box(root, "Crossmember", new Vector3(0f, 0.1f, 0f), new Vector3(half * 1.4f, 0.08f, 0.12f), PartMaterials.Black);
                foreach (float s in new[] { -1f, 1f })
                {
                    Box(root, "Arm", new Vector3(s * half * 0.8f, 0.08f, 0f), new Vector3(half * 0.4f, 0.05f, 0.08f), PartMaterials.Black);
                    Cyl(root, "Strut", new Vector3(s * half * 0.95f, 0.3f, 0f), new Vector3(0.07f, 0.45f, 0.07f), PartMaterials.Shock);
                    Cyl(root, "Hub", new Vector3(s * half, 0.1f, 0f), new Vector3(0.18f, 0.08f, 0.18f), PartMaterials.Metal, new Vector3(0f, 0f, 90f));
                }
            }
            else
            {
                // A solid axle tube with the diff in the middle and a hub at each end.
                Cyl(root, "Tube", new Vector3(0f, 0.1f, 0f), new Vector3(0.09f, half * 2f, 0.09f), PartMaterials.Black, new Vector3(0f, 0f, 90f));
                Cyl(root, "Diff", new Vector3(0.1f, 0.12f, 0.05f), new Vector3(0.26f, 0.16f, 0.26f), PartMaterials.Metal, new Vector3(90f, 0f, 0f));
                foreach (float s in new[] { -1f, 1f })
                    Cyl(root, "Hub", new Vector3(s * half, 0.1f, 0f), new Vector3(0.18f, 0.08f, 0.18f), PartMaterials.Metal, new Vector3(0f, 0f, 90f));
            }
        }

        static GameObject Finish(GameObject root, bool mesh = false)
        {
            if (root.GetComponentInChildren<Collider>() != null) return root;
            if (mesh)
            {
                var tyre = root.transform.Find("Tyre");
                if (tyre != null)
                {
                    var mc = tyre.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = tyre.GetComponent<MeshFilter>().sharedMesh;
                    mc.convex = true;
                    return root;
                }
            }
            var b = Bounds(root);
            var col = root.AddComponent<BoxCollider>();
            col.center = b.center;
            col.size = Vector3.Max(b.size, Vector3.one * 0.05f);
            return root;
        }

        /// <summary>The look's size in its own space.</summary>
        public static Bounds Bounds(GameObject root)
        {
            var rs = root.GetComponentsInChildren<Renderer>();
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

        static void Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m) => Prim(parent, name, PrimitiveType.Cube, pos, size, m, default);
        /// <summary>size.x and .z are the diameter, size.y the length.</summary>
        static void Cyl(Transform parent, string name, Vector3 pos, Vector3 size, Material m, Vector3 euler = default)
            => Prim(parent, name, PrimitiveType.Cylinder, pos, new Vector3(size.x, size.y * 0.5f, size.z), m, euler);

        static void Prim(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material m, Vector3 euler)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = name;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(euler);
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = m;
        }
    }
}
