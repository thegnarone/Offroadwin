using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// The big things you steer by in the valley, put together from simple shapes: dredge, fire lookout, mining
    /// shovel, locomotive, cargo plane, dam and the rails on the bridges. Everything you can see, you can bump into.
    /// Stand-ins until there are real models, but you can tell what each one is from a long way off.
    /// </summary>
    public partial class SandboxWorld
    {
        static Material lmConcrete, lmYellow, lmWhite, lmRed, lmWood, lmGreen, lmHull, lmRoof;

        static Material LmConcrete => lmConcrete != null ? lmConcrete : lmConcrete = Old("Landmark concrete", 0.46f, 0.45f, 0.42f, 0.15f);
        static Material LmYellow => lmYellow != null ? lmYellow : lmYellow = Old("Landmark yellow", 0.62f, 0.42f, 0.08f, 0.3f);
        static Material LmWhite => lmWhite != null ? lmWhite : lmWhite = Old("Landmark white", 0.62f, 0.62f, 0.58f, 0.4f);
        static Material LmRed => lmRed != null ? lmRed : lmRed = Old("Landmark red", 0.45f, 0.09f, 0.06f, 0.3f);
        static Material LmWood => lmWood != null ? lmWood : lmWood = Old("Landmark wood", 0.27f, 0.18f, 0.11f, 0.1f);
        static Material LmGreen => lmGreen != null ? lmGreen : lmGreen = Old("Landmark green", 0.13f, 0.24f, 0.17f, 0.3f);
        static Material LmHull => lmHull != null ? lmHull : lmHull = Old("Landmark hull", 0.33f, 0.17f, 0.1f, 0.15f);
        static Material LmRoof => lmRoof != null ? lmRoof : lmRoof = Old("Landmark roof", 0.2f, 0.21f, 0.2f, 0.25f);

        static Material Old(string name, float r, float g, float b, float smooth) =>
            Surfaces.Worn(name, new Color(r, g, b), smooth, 0.05f, Surfaces.Bump.Grime, 0.22f);

        static Transform Thing(Transform parent, string name, Vector3 at, Vector3 euler)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(at, Quaternion.Euler(euler));
            return t;
        }

        static GameObject Bit(Transform on, PrimitiveType shape, Vector3 at, Vector3 size, Material mat, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = "Bit";
            go.transform.SetParent(on, false);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = shape == PrimitiveType.Cylinder ? new Vector3(size.x, size.y * 0.5f, size.z) : size;
            if (shape == PrimitiveType.Cylinder)
            {
                // Unity gives cylinders a round-ended collider, which is badly wrong on a flat disc.
                DestroyImmediate(go.GetComponent<Collider>());
                var c = go.AddComponent<MeshCollider>();
                c.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
                c.convex = true;
            }
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        static GameObject Box(Transform on, float x, float y, float z, float sx, float sy, float sz, Material mat, float rx = 0f, float ry = 0f, float rz = 0f) =>
            Bit(on, PrimitiveType.Cube, new Vector3(x, y, z), new Vector3(sx, sy, sz), mat, new Vector3(rx, ry, rz));

        /// <summary>A round bar, pipe or disc from a to b.</summary>
        static GameObject Bar(Transform on, Vector3 a, Vector3 b, float thick, Material mat)
        {
            var go = Bit(on, PrimitiveType.Cylinder, (a + b) * 0.5f, new Vector3(thick, (b - a).magnitude, thick), mat);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            return go;
        }

        /// <summary>A square girder of four long bars with zigzag bracing, from a to b.</summary>
        static void Girder(Transform on, Vector3 a, Vector3 b, float wide, float bar, Material mat)
        {
            Vector3 dir = (b - a).normalized, side = Vector3.Cross(Vector3.up, dir).normalized, up = Vector3.Cross(dir, side);
            Vector3 Corner(int k) => side * ((k & 1) == 0 ? -wide : wide) * 0.5f + up * ((k & 2) == 0 ? -wide : wide) * 0.5f;
            for (int k = 0; k < 4; k++) Bar(on, a + Corner(k), b + Corner(k), bar, mat);
            int n = Mathf.Max(2, Mathf.RoundToInt((b - a).magnitude / (wide * 1.6f)));
            for (int i = 0; i < n; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, (float)i / n), q = Vector3.Lerp(a, b, (i + 1f) / n);
                int s = i % 2;
                Bar(on, p + Corner(s), q + Corner(1 - s), bar * 0.6f, mat);
                Bar(on, p + Corner(2 + s), q + Corner(3 - s), bar * 0.6f, mat);
                Bar(on, p + Corner(s * 2), q + Corner(2 - s * 2), bar * 0.6f, mat);
                Bar(on, p + Corner(1 + s * 2), q + Corner(3 - s * 2), bar * 0.6f, mat);
            }
        }

        /// <summary>Posts and two rails along a line.</summary>
        static void Rail(Transform on, Vector3 a, Vector3 b, float tall, Material mat)
        {
            Vector3 up = Vector3.up * tall;
            int n = Mathf.Max(1, Mathf.RoundToInt((b - a).magnitude / 4f));
            for (int i = 0; i <= n; i++) { Vector3 p = Vector3.Lerp(a, b, (float)i / n); Bar(on, p, p + up, 0.14f, mat); }
            Bar(on, a + up, b + up, 0.14f, mat);
            Bar(on, a + up * 0.5f, b + up * 0.5f, 0.1f, mat);
        }

        static void Dredge(Transform parent, Vector3 at, Vector3 euler)
        {
            var d = Thing(parent, "Landmark: half-sunk dredge", at, euler);
            Box(d, 0f, 1.6f, 0f, 24f, 3.2f, 11f, LmHull);
            Box(d, 0f, 3.3f, 0f, 24.4f, 0.3f, 11.4f, PartMaterials.Rust);
            Box(d, -4f, 5.4f, 0f, 11f, 4f, 7.5f, LmWhite);            // deckhouse
            Box(d, -5f, 8.6f, 0f, 6f, 2.6f, 5f, LmWhite);             // wheelhouse
            Box(d, -5f, 10.1f, 0f, 7f, 0.3f, 6f, LmRoof);
            Box(d, -5f, 8.9f, 0f, 6.1f, 1f, 4.2f, PartMaterials.Glass);
            Box(d, -5f, 8.9f, 0f, 5.2f, 1f, 5.1f, PartMaterials.Glass);
            for (int i = 0; i < 4; i++) Box(d, -8f + i * 2.6f, 5.8f, 0f, 1.2f, 1.2f, 7.6f, PartMaterials.Glass);
            Bar(d, new Vector3(-9f, 7f, 1.5f), new Vector3(-9f, 12.5f, 1.5f), 1.3f, PartMaterials.Black);
            Bar(d, new Vector3(-9f, 11f, 1.5f), new Vector3(-9f, 11.8f, 1.5f), 1.4f, LmRed);
            for (int s = -1; s <= 1; s += 2) Rail(d, new Vector3(-11.8f, 3.4f, s * 5.4f), new Vector3(11.8f, 3.4f, s * 5.4f), 1.1f, PartMaterials.Steel);
            // The digging ladder over the bow, held up by a frame, with its buckets.
            for (int s = -1; s <= 1; s += 2) Bar(d, new Vector3(5f, 3f, s * 2.6f), new Vector3(8f, 13f, 0f), 0.5f, LmYellow);
            Vector3 foot = new Vector3(4f, 4.5f, 0f), tip = new Vector3(24f, 8f, 0f);
            Girder(d, foot, tip, 1.7f, 0.22f, LmYellow);
            Bar(d, new Vector3(8f, 13f, 0f), tip, 0.12f, PartMaterials.Black);
            for (int i = 1; i < 9; i++) Box(d, 4f + i * 2.4f, 5.8f + i * 0.42f, 0f, 1.1f, 0.9f, 1.4f, PartMaterials.Rust, 0f, 0f, 10f);
            Bar(d, tip + Vector3.back, tip + Vector3.forward, 2.2f, PartMaterials.Rust);
        }

        static void Lookout(Transform parent, Vector3 at)
        {
            var t = Thing(parent, "Landmark: fire lookout", at, Vector3.zero);
            for (int lvl = 0; lvl < 3; lvl++)
            {
                float y0 = lvl * 7f + 0.4f, y1 = y0 + 7f;
                for (int k = 0; k < 4; k++)
                {
                    var rot = Quaternion.Euler(0f, k * 90f, 0f);
                    Bar(t, rot * new Vector3(-2.5f, y0, -2.5f), rot * new Vector3(2.5f, y1, -2.5f), 0.18f, LmWood);
                    Bar(t, rot * new Vector3(2.5f, y0, -2.5f), rot * new Vector3(-2.5f, y1, -2.5f), 0.18f, LmWood);
                    Bar(t, rot * new Vector3(-2.5f, y1, -2.5f), rot * new Vector3(2.5f, y1, -2.5f), 0.22f, LmWood);
                }
            }
            Box(t, 0f, 22f, 0f, 9f, 0.35f, 9f, LmWood);                // deck
            for (int k = 0; k < 4; k++)
            {
                var rot = Quaternion.Euler(0f, k * 90f, 0f);
                Rail(t, rot * new Vector3(-4.4f, 22.1f, -4.4f), rot * new Vector3(4.4f, 22.1f, -4.4f), 1.1f, LmWood);
            }
            Box(t, 0f, 22.8f, 0f, 5.6f, 1.4f, 5.6f, LmRed);             // cabin: boards, glass all round, roof
            Box(t, 0f, 24.2f, 0f, 5.3f, 1.5f, 5.3f, PartMaterials.Glass);
            for (int k = 0; k < 4; k++) Box(t, (k & 1) == 0 ? -2.7f : 2.7f, 24.2f, (k & 2) == 0 ? -2.7f : 2.7f, 0.3f, 1.6f, 0.3f, LmWhite);
            Box(t, 0f, 25.2f, 0f, 7.4f, 0.4f, 7.4f, LmRoof);
            Box(t, 0f, 25.65f, 0f, 5f, 0.6f, 5f, LmRoof);
            Box(t, 0f, 26.1f, 0f, 2.4f, 0.5f, 2.4f, LmRoof);
            Bar(t, new Vector3(1.5f, 25.4f, 1.5f), new Vector3(1.5f, 30f, 1.5f), 0.1f, PartMaterials.Steel);
            for (int s = -1; s <= 1; s += 2) Bar(t, new Vector3(s * 0.35f, 0f, -3.1f), new Vector3(s * 0.35f, 22f, -3.1f), 0.1f, LmWood);
            for (int i = 1; i < 36; i++) Box(t, 0f, i * 0.6f, -3.1f, 0.8f, 0.08f, 0.1f, LmWood);
        }

        static void Shovel(Transform parent, Vector3 at, float yaw)
        {
            var s = Thing(parent, "Landmark: mining shovel", at, new Vector3(0f, yaw, 0f));
            for (int k = -1; k <= 1; k += 2)
            {
                Box(s, k * 4.6f, 1.5f, 0f, 2.6f, 2f, 13f, PartMaterials.Black);      // tracks, round at the ends
                for (int e = -1; e <= 1; e += 2) Bar(s, new Vector3(k * 4.6f - 1.3f, 1.5f, e * 6.5f), new Vector3(k * 4.6f + 1.3f, 1.5f, e * 6.5f), 2f, PartMaterials.Black);
                for (int i = -2; i <= 2; i++) Bar(s, new Vector3(k * 4.6f - 1.4f, 1.2f, i * 2.4f), new Vector3(k * 4.6f + 1.4f, 1.2f, i * 2.4f), 1.3f, PartMaterials.Rust);
            }
            Box(s, 0f, 2f, 0f, 7f, 1.6f, 8f, PartMaterials.Rust);
            Bar(s, new Vector3(0f, 2.6f, 0f), new Vector3(0f, 3.4f, 0f), 6f, PartMaterials.Metal);
            var top = Thing(s, "Upper works", s.TransformPoint(0f, 3.4f, 0f), new Vector3(0f, yaw + 12f, 0f));
            Box(top, 0f, 2.6f, -2.5f, 9f, 5f, 12f, LmYellow);
            Box(top, 0f, 2.2f, -9f, 9.4f, 4f, 2f, PartMaterials.Metal);                // counterweight
            Box(top, 0f, 5.3f, -2.5f, 9.3f, 0.4f, 12.3f, LmRoof);
            for (int i = 0; i < 4; i++) Box(top, 0f, 3f, -7f + i * 2.6f, 9.1f, 2.2f, 1.5f, PartMaterials.Rust);
            Box(top, 3.2f, 5.8f, 4.6f, 3f, 3.4f, 3.2f, LmYellow);                       // cab
            Box(top, 3.2f, 6.3f, 4.7f, 3.1f, 1.6f, 3.2f, PartMaterials.Glass);
            Bar(top, new Vector3(-3f, 5f, -6f), new Vector3(-3f, 8f, -6f), 0.7f, PartMaterials.Black);
            Vector3 foot = new Vector3(-0.8f, 1.5f, 4f), tip = new Vector3(-0.8f, 16f, 21f);
            Girder(top, foot, tip, 1.8f, 0.4f, LmYellow);
            Bar(top, tip + Vector3.left * 1.1f, tip + Vector3.right * 1.1f, 2.4f, PartMaterials.Metal);
            for (int k = -1; k <= 1; k += 2) Bar(top, new Vector3(k * 1.5f - 0.8f, 5.4f, -3f), new Vector3(-0.8f, 11f, -2f), 0.35f, LmYellow);
            Bar(top, new Vector3(-0.8f, 11f, -2f), tip, 0.14f, PartMaterials.Black);
            // The stick, and the bucket resting on the pit floor.
            Vector3 wrist = new Vector3(-0.8f, 0.4f, 17.5f);
            Bar(top, new Vector3(-0.8f, 10.2f, 12f), wrist, 1f, LmYellow);
            Bar(top, tip, wrist + Vector3.up * 1.5f, 0.14f, PartMaterials.Black);
            Box(top, -0.8f, -1.2f, 18.6f, 3.8f, 3f, 0.3f, PartMaterials.Rust);
            Box(top, -0.8f, -1.2f, 21.2f, 3.8f, 3f, 0.3f, PartMaterials.Rust);
            for (int k = -1; k <= 1; k += 2) Box(top, -0.8f + k * 1.8f, -1.2f, 19.9f, 0.3f, 3f, 2.6f, PartMaterials.Rust);
            for (int i = 0; i < 4; i++) Box(top, -2.3f + i, -2.9f, 21.3f, 0.4f, 1f, 0.3f, PartMaterials.Metal, -10f);
        }

        static void Locomotive(Transform parent, Vector3 at, Vector3 euler)
        {
            var l = Thing(parent, "Landmark: derailed locomotive", at, euler);
            Box(l, 0f, 1.5f, 0f, 3.1f, 0.5f, 18f, PartMaterials.Black);
            Box(l, 0f, 0.9f, 0f, 2.2f, 0.9f, 5f, PartMaterials.Black);          // fuel tank
            Box(l, 0f, 2.9f, -2.6f, 2.1f, 2.3f, 11.4f, LmGreen);                // long hood
            Box(l, 0f, 2.5f, 7.1f, 2.1f, 1.5f, 2.6f, LmGreen);                  // short hood
            Box(l, 0f, 3.1f, 4.4f, 3f, 2.8f, 2.8f, LmGreen);                    // cab
            Box(l, 0f, 4.6f, 4.4f, 3.2f, 0.2f, 3.2f, LmRoof);
            Box(l, 0f, 3.8f, 4.4f, 3.06f, 0.8f, 2f, PartMaterials.Glass);
            Box(l, 0f, 3.8f, 4.4f, 2.2f, 0.8f, 2.86f, PartMaterials.Glass);
            Box(l, 0f, 2.1f, 0f, 3.14f, 0.22f, 18.1f, LmYellow);                // stripe along the walkway
            for (int i = 0; i < 6; i++) Box(l, 0f, 3.1f, -7.4f + i * 1.8f, 2.16f, 1.3f, 1f, PartMaterials.Metal);
            for (int i = 0; i < 2; i++) Bar(l, new Vector3(0f, 4f, -6.6f + i * 2.2f), new Vector3(0f, 4.25f, -6.6f + i * 2.2f), 1.7f, PartMaterials.Black);
            Bar(l, new Vector3(0f, 4f, 0f), new Vector3(0f, 4.6f, 0f), 0.6f, PartMaterials.Rust);
            for (int e = -1; e <= 1; e += 2)
            {
                Box(l, 0f, 1.9f, e * 9.05f, 2.9f, 1.1f, 0.2f, LmYellow);
                Box(l, 0f, 1.4f, e * 9.4f, 0.4f, 0.4f, 0.9f, PartMaterials.Rust);
                Bar(l, new Vector3(0f, 3f, e > 0 ? 8.3f : -8.4f), new Vector3(0f, 3f, e > 0 ? 8.5f : -8.2f), 0.4f, PartMaterials.Lamp);
                for (int s = -1; s <= 1; s += 2)
                {
                    Box(l, s * 1.05f, 0.75f, e * 5.9f, 0.3f, 0.6f, 4.6f, PartMaterials.Rust);
                    for (int w = -1; w <= 1; w++) Bar(l, new Vector3(s * 0.72f, 0.5f, e * 5.9f + w * 1.5f), new Vector3(s * 0.9f, 0.5f, e * 5.9f + w * 1.5f), 1f, PartMaterials.Metal);
                }
            }
            for (int s = -1; s <= 1; s += 2) Rail(l, new Vector3(s * 1.5f, 1.8f, -8.8f), new Vector3(s * 1.5f, 1.8f, 2.8f), 1f, PartMaterials.Steel);
        }

        static void CargoPlane(Transform parent, Vector3 at, Vector3 euler)
        {
            var p = Thing(parent, "Landmark: crashed cargo plane", at, euler);
            const float D = 6.4f, Mid = 3.4f;
            // Broken in two behind the wing: the nose half, and the tail lying skewed behind it.
            Bar(p, new Vector3(0f, Mid, -4f), new Vector3(0f, Mid, 17f), D, LmWhite);
            Bit(p, PrimitiveType.Sphere, new Vector3(0f, Mid - 0.2f, 17f), new Vector3(D, D * 0.96f, 9f), LmWhite);
            Box(p, 0f, Mid + 1.5f, 18.6f, 3.6f, 1f, 3.2f, PartMaterials.Glass, 24f);
            Bar(p, new Vector3(0f, Mid, 13.6f), new Vector3(0f, Mid, 14.4f), D + 0.06f, LmRed);
            Bar(p, new Vector3(0f, Mid, -4.5f), new Vector3(0f, Mid, -3.9f), D - 0.5f, PartMaterials.Black);
            for (int i = 0; i < 7; i++) Bar(p, new Vector3(-D * 0.5f - 0.02f, Mid + 1f, i * 2f - 1.5f), new Vector3(D * 0.5f + 0.02f, Mid + 1f, i * 2f - 1.5f), 0.6f, PartMaterials.Glass);
            for (int i = 0; i < 9; i++)                                           // torn skin at the break
            {
                float a = i * 40f * Mathf.Deg2Rad;
                Box(p, Mathf.Cos(a) * D * 0.48f, Mid + Mathf.Sin(a) * D * 0.48f, -4.6f, 1.1f, 0.1f, 1.8f + (i % 3) * 0.8f, PartMaterials.Steel, (i % 2) * 14f - 7f, 0f, i * 40f + 90f);
            }
            var tail = Thing(p, "Plane tail", p.TransformPoint(1.8f, -0.4f, -8.5f), Vector3.zero);
            tail.localRotation = Quaternion.Euler(-4f, 14f, 10f);
            Bar(tail, new Vector3(0f, Mid, -8f), new Vector3(0f, Mid, 1.5f), D, LmWhite);
            Bar(tail, new Vector3(0f, Mid, 1.4f), new Vector3(0f, Mid, 1.7f), D - 0.5f, PartMaterials.Black);
            Bar(tail, new Vector3(0f, Mid + 0.7f, -12.5f), new Vector3(0f, Mid + 0.35f, -7.6f), D * 0.74f, LmWhite);
            Bar(tail, new Vector3(0f, Mid + 1.2f, -15f), new Vector3(0f, Mid + 0.9f, -12f), D * 0.42f, LmWhite);
            Box(tail, 0f, Mid + 6.6f, -11.8f, 0.5f, 8f, 4.6f, LmRed, -22f);
            Box(tail, 0f, Mid + 1.9f, -13f, 14f, 0.35f, 3.2f, LmWhite);

            // High wing: one half still on with its engines, the other snapped off and lying in the sand.
            Box(p, 0f, Mid + 3.1f, 4.5f, 6f, 0.9f, 6.6f, LmWhite);
            var on = Thing(p, "Plane wing", p.TransformPoint(2f, Mid + 3.2f, 4.5f), Vector3.zero);
            on.localRotation = Quaternion.Euler(0f, 4f, -7f);
            Wing(on, 1f);
            var off = Thing(p, "Plane wing (snapped off)", p.TransformPoint(-5.5f, 1.3f, 1f), Vector3.zero);
            off.localRotation = Quaternion.Euler(6f, -24f, 4f);
            Wing(off, -1f);
        }

        static void Wing(Transform on, float side)
        {
            Box(on, side * 6f, 0f, 0f, 12f, 0.65f, 5.6f, LmWhite);
            Box(on, side * 16f, 0.02f, 0.3f, 9f, 0.45f, 4f, LmWhite);
            Box(on, side * 20.8f, 0.03f, 0.3f, 1f, 0.5f, 4.1f, LmRed);
            for (int i = 0; i < 2; i++)
            {
                float x = side * (5.5f + i * 6.5f);
                Bar(on, new Vector3(x, -0.6f, -1f), new Vector3(x, -0.6f, 4.6f), 1.6f, PartMaterials.Steel);
                Bit(on, PrimitiveType.Sphere, new Vector3(x, -0.6f, 4.7f), new Vector3(0.9f, 0.9f, 1.4f), PartMaterials.Black);
                for (int b = 0; b < 3; b++)
                {
                    var rot = Quaternion.Euler(0f, 0f, b * 120f + i * 35f);
                    Vector3 c = new Vector3(x, -0.6f, 4.9f) + rot * Vector3.up * 1.1f;
                    Bit(on, PrimitiveType.Cube, c, new Vector3(0.35f, 2.1f, 0.12f), PartMaterials.Black, rot.eulerAngles + new Vector3(b == 1 ? 25f : 0f, 0f, 0f));
                }
            }
        }

        static void Dam(Transform parent, Vector3 at, float wide)
        {
            var d = Thing(parent, "Landmark: old dam", at, Vector3.zero);
            Box(d, 0f, 3.5f, 0f, wide, 7f, 5f, LmConcrete);
            Box(d, 0f, 7.2f, 0f, wide, 0.4f, 5.6f, LmConcrete);
            for (int s = -1; s <= 1; s += 2) Rail(d, new Vector3(-wide * 0.5f, 7.4f, s * 2.6f), new Vector3(wide * 0.5f, 7.4f, s * 2.6f), 1f, PartMaterials.Rust);
            int n = Mathf.Max(3, Mathf.RoundToInt(wide / 9f));
            for (int i = 0; i <= n; i++) Box(d, Mathf.Lerp(-wide * 0.5f + 0.8f, wide * 0.5f - 0.8f, (float)i / n), 2.6f, -3.2f, 1.4f, 6.4f, 2.6f, LmConcrete, 12f);
            for (int i = -1; i <= 1; i++)                                          // rusty gates, with their winding gear on top
            {
                Box(d, i * 4.2f, 4.6f, -2.6f, 2.8f, 3.6f, 0.3f, PartMaterials.Rust);
                Box(d, i * 4.2f, 8.2f, -0.6f, 1.6f, 1.6f, 1.6f, LmGreen);
                Bar(d, new Vector3(i * 4.2f, 4.6f, -2.8f), new Vector3(i * 4.2f, 9f, -2.8f), 0.16f, PartMaterials.Metal);
            }
            Box(d, wide * 0.5f - 4f, 9f, 0f, 4f, 3.2f, 4f, LmConcrete);              // gatehouse
            Box(d, wide * 0.5f - 4f, 10.8f, 0f, 4.8f, 0.35f, 4.8f, LmRoof);
            Box(d, wide * 0.5f - 4f, 9.4f, 0f, 1.4f, 1f, 4.06f, PartMaterials.Glass);
        }

        static void Goal(Transform parent, Vector3 at)
        {
            var g = Thing(parent, "Landmark: GOAL", at, Vector3.zero);
            for (int i = 0; i < 5; i++) Bit(g, PrimitiveType.Sphere, new Vector3(Mathf.Cos(i * 1.257f) * 1.5f, 0.7f, Mathf.Sin(i * 1.257f) * 1.5f), new Vector3(2.1f, 1.7f, 2.1f), LmConcrete, new Vector3(i * 20f, i * 50f, 0f));
            Bar(g, Vector3.zero, new Vector3(0f, 16f, 0f), 0.35f, PartMaterials.Steel);
            Bit(g, PrimitiveType.Sphere, new Vector3(0f, 16.1f, 0f), Vector3.one * 0.7f, PartMaterials.Spring);
            for (int i = 0; i < 4; i++) Box(g, 0.7f + i * 1.3f, 14f - i * 0.12f, (i % 2) * 0.24f - 0.12f, 1.36f, 3f, 0.1f, LmRed, 0f, (i % 2) * 24f - 12f);
        }
    }
}
