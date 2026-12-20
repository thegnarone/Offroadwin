using Offroad.Garage;
using Offroad.World;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// Bundles of raw material that come out of the grinder: strapped steel bars, a stack of rubber slabs, a coil of
    /// copper wire. The grinder's go into your stock by themselves; others (cut with a
    /// torch) are loose parts like any other: carry them, strap them in a bed, and put them on the rack in the garage. Bigger bundles look bigger.
    /// </summary>
    public static class Bundles
    {
        static Material steel, rubber, copper, strap, other, sticks, sack;

        /// <summary>A new bundle in the world. `id` 0 makes a new id (another PC's bundle passes its own).</summary>
        public static LoosePart Spawn(MatKind mat, float kg, Vector3 pos, Quaternion rot, int id = 0)
        {
            var look = Look(mat, kg);
            var lp = LoosePart.Spawn(Scrap.BundleId(mat), 1f, look, pos, rot, id);
            lp.amount = kg;
            if (mat == MatKind.Logs) lp.label = $"Brush bundle, {kg:0} kg"; else if (mat == MatKind.Gravel || mat == MatKind.Sand) lp.label = $"Sack of {mat.ToString().ToLowerInvariant()}, {kg:0} kg";
            lp.Body.mass = Mathf.Max(1f, kg);
            return lp;
        }

        static void MakeMaterials()
        {
            if (steel != null) return;
            steel = Surfaces.Worn("Bundle steel", new Color(0.42f, 0.42f, 0.43f), 0.45f, 0.8f, Surfaces.Bump.Grime, 0.6f);
            rubber = Surfaces.Worn("Bundle rubber", new Color(0.05f, 0.05f, 0.05f), 0.15f, 0f, Surfaces.Bump.Grime, 0.9f);
            copper = Surfaces.Worn("Bundle copper", new Color(0.72f, 0.38f, 0.2f), 0.55f, 0.9f, Surfaces.Bump.Grime, 0.4f);
            strap = Surfaces.Worn("Bundle strap", new Color(0.1f, 0.25f, 0.6f), 0.3f, 0f, Surfaces.Bump.Grime, 0.3f);
            sticks = Surfaces.Worn("Bundle sticks", new Color(0.3f, 0.21f, 0.13f), 0.1f, 0f, Surfaces.Bump.Grime, 0.6f);
            sack = Surfaces.Worn("Bundle sack", new Color(0.56f, 0.46f, 0.31f), 0.08f, 0f, Surfaces.Bump.Grime, 0.7f);
            other = Surfaces.Worn("Bundle other", new Color(0.6f, 0.6f, 0.55f), 0.3f, 0f, Surfaces.Bump.Grime, 0.6f);
        }

        public static GameObject Look(MatKind mat, float kg)
        {
            MakeMaterials();
            var root = new GameObject("Bundle");
            float s = Mathf.Pow(Mathf.Clamp(kg, 2f, 30f) / Scrap.MaxBundleKg, 1f / 3f);   // a 15 kg bundle is size 1
            Vector3 size;
            switch (mat)
            {
                case MatKind.Steel:
                    // Nine square bars, 3 x 3, with two blue straps round them.
                    size = new Vector3(0.24f, 0.24f, 0.7f) * s;
                    for (int x = 0; x < 3; x++)
                        for (int y = 0; y < 3; y++)
                            Piece(root, PrimitiveType.Cube, new Vector3((x - 1) * 0.08f, (y - 1) * 0.08f + 0.12f, 0f) * s, new Vector3(0.07f, 0.07f, 0.7f) * s, steel);
                    for (int i = -1; i <= 1; i += 2)
                        Piece(root, PrimitiveType.Cube, new Vector3(0f, 0.12f * s, i * 0.22f * s), new Vector3(0.26f, 0.26f, 0.04f) * s, strap);
                    break;
                case MatKind.Rubber:
                    // A stack of chopped tyre slabs, tied with a strap.
                    size = new Vector3(0.45f, 0.3f, 0.35f) * s;
                    for (int i = 0; i < 5; i++)
                        Piece(root, PrimitiveType.Cube, new Vector3((i % 2) * 0.02f, 0.03f + i * 0.06f, 0f) * s, new Vector3(0.45f, 0.055f, 0.35f) * s, rubber);
                    Piece(root, PrimitiveType.Cube, new Vector3(0f, 0.15f, 0f) * s, new Vector3(0.04f, 0.31f, 0.36f) * s, strap);
                    break;
                case MatKind.Copper:
                    // A coil of wire on its side.
                    size = new Vector3(0.4f, 0.4f, 0.2f) * s;
                    Piece(root, PrimitiveType.Cylinder, new Vector3(0f, 0.2f, 0f) * s, new Vector3(0.4f, 0.1f, 0.4f) * s, copper, new Vector3(90f, 0f, 0f));
                    Piece(root, PrimitiveType.Cylinder, new Vector3(0f, 0.2f, 0f) * s, new Vector3(0.18f, 0.101f, 0.18f) * s, rubber, new Vector3(90f, 0f, 0f));
                    break;
                case MatKind.Logs:
                    // Sticks and brush, tied in the middle.
                    size = new Vector3(0.42f, 0.36f, 1.15f) * s;
                    for (int i = 0; i < 17; i++)
                    {
                        float a = i * 2.4f, d = 0.15f * Mathf.Sqrt(i / 17f);
                        Piece(root, PrimitiveType.Cylinder, new Vector3(Mathf.Cos(a) * d, 0.18f + Mathf.Sin(a) * d, (i % 3 - 1) * 0.06f) * s, new Vector3(0.035f, 0.5f + 0.03f * (i % 4), 0.035f) * s, sticks, new Vector3(90f + (i % 5 - 2) * 3f, (i % 7 - 3) * 3f, 0f));
                    }
                    Piece(root, PrimitiveType.Cylinder, new Vector3(0f, 0.18f, 0f) * s, new Vector3(0.36f, 0.03f, 0.36f) * s, strap, new Vector3(90f, 0f, 0f));
                    break;
                case MatKind.Gravel: case MatKind.Sand: case MatKind.Dirt: case MatKind.Rock:
                    // A full sack, slumped a little, tied at the neck.
                    size = new Vector3(0.36f, 0.46f, 0.28f) * s;
                    Piece(root, PrimitiveType.Sphere, new Vector3(0f, 0.17f, 0f) * s, new Vector3(0.4f, 0.36f, 0.32f) * s, sack);
                    Piece(root, PrimitiveType.Sphere, new Vector3(0.01f, 0.28f, 0f) * s, new Vector3(0.3f, 0.3f, 0.25f) * s, sack);
                    Piece(root, PrimitiveType.Cylinder, new Vector3(0.01f, 0.42f, 0f) * s, new Vector3(0.1f, 0.02f, 0.1f) * s, strap);
                    Piece(root, PrimitiveType.Sphere, new Vector3(0.01f, 0.46f, 0f) * s, new Vector3(0.16f, 0.07f, 0.13f) * s, sack);
                    break;
                default:
                    size = new Vector3(0.35f, 0.3f, 0.35f) * s;
                    Piece(root, PrimitiveType.Cube, new Vector3(0f, 0.15f, 0f) * s, size, other);
                    break;
            }
            var col = root.AddComponent<BoxCollider>();
            col.size = size;
            col.center = new Vector3(0f, size.y * 0.5f, 0f);
            return root;
        }

        static void Piece(GameObject root, PrimitiveType type, Vector3 pos, Vector3 scale, Material m, Vector3 euler = default)
        {
            var g = GameObject.CreatePrimitive(type);
            Object.Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(root.transform, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(euler);
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = m;
        }
    }
}
