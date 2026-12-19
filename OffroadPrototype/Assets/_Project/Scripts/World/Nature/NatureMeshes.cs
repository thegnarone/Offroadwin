using System.Collections.Generic;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// Shapes for the valley's plants and rocks, made in code: chiselled boulders, pines, broadleaf trees, dead
    /// trees, bushes, grass tufts, logs, stumps and birds. Trees are 10 m tall, rocks about 1 m across, unscaled.
    /// </summary>
    public static class NatureMeshes
    {
        /// <summary>Gathers triangles, then makes a mesh.</summary>
        class Maker
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int> t = new List<int>();

            /// <summary>A flat picture: root at the bottom middle, 'along' up the picture, 'across' half its width.</summary>
            public void Card(Vector3 root, Vector3 along, Vector3 across, Vector3 normal)
            {
                int i = v.Count;
                v.Add(root - across); v.Add(root + across); v.Add(root + along + across); v.Add(root + along - across);
                for (int k = 0; k < 4; k++) n.Add(normal);
                uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(1f, 0f)); uv.Add(new Vector2(1f, 1f)); uv.Add(new Vector2(0f, 1f));
                t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2);
            }

            /// <summary>A round limb through the points, with a radius at each.</summary>
            public void Tube(Vector3[] p, float[] r, int sides)
            {
                int i0 = v.Count, w = sides + 1;
                float run = 0f;
                for (int k = 0; k < p.Length; k++)
                {
                    Vector3 d = (p[Mathf.Min(k + 1, p.Length - 1)] - p[Mathf.Max(k - 1, 0)]).normalized;
                    Vector3 a = Vector3.Cross(d, Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right).normalized, b = Vector3.Cross(d, a);
                    if (k > 0) run += (p[k] - p[k - 1]).magnitude;
                    for (int s = 0; s <= sides; s++)
                    {
                        float ang = s * Mathf.PI * 2f / sides;
                        Vector3 o = a * Mathf.Cos(ang) + b * Mathf.Sin(ang);
                        v.Add(p[k] + o * r[k]); n.Add(o); uv.Add(new Vector2(s / (float)sides * 2f, run * 0.4f));
                    }
                }
                for (int k = 0; k < p.Length - 1; k++)
                    for (int s = 0; s < sides; s++)
                    {
                        int a = i0 + k * w + s;
                        Face(a, a + 1, a + w); Face(a + 1, a + w + 1, a + w);
                    }
                Cap(p[p.Length - 1], (p[p.Length - 1] - p[p.Length - 2]).normalized, i0 + (p.Length - 1) * w, sides);
                Cap(p[0], (p[0] - p[1]).normalized, i0, sides);
            }

            void Cap(Vector3 c, Vector3 normal, int ring, int sides)
            {
                int i = v.Count;
                v.Add(c); n.Add(normal); uv.Add(new Vector2(0.5f, 0.5f));
                for (int s = 0; s <= sides; s++)
                {
                    v.Add(v[ring + s]); n.Add(normal);
                    uv.Add(new Vector2(0.5f + 0.4f * Mathf.Cos(s * 6.283f / sides), 0.5f + 0.4f * Mathf.Sin(s * 6.283f / sides)));
                }
                for (int s = 0; s < sides; s++) Face(i, i + 1 + s, i + 2 + s);
            }

            /// <summary>A triangle wound so its front is the side its corners' normals point to.</summary>
            void Face(int a, int b, int c)
            {
                Vector3 k = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                bool right = Vector3.Dot(k, n[a] + n[b] + n[c]) >= 0f;
                t.Add(a); t.Add(right ? b : c); t.Add(right ? c : b);
            }

            public void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int i = v.Count;
                Vector3 k = Vector3.Cross(b - a, c - a).normalized;
                v.Add(a); v.Add(b); v.Add(c); n.Add(k); n.Add(k); n.Add(k);
                uv.Add(Vector2.zero); uv.Add(Vector2.right); uv.Add(Vector2.up);
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }

            public Mesh Make(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
                m.RecalculateTangents(); m.RecalculateBounds();
                return m;
            }
        }

        static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
        static Vector3 Around(float a) => new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        static Vector3 Dir(System.Random r)
        {
            float y = R(r, -1f, 1f), s = Mathf.Sqrt(1f - y * y);
            return Around(R(r, 0f, 6.283f)) * s + Vector3.up * y;
        }

        // ------------------------------------------------------------ rock

        /// <summary>A boulder: a ball with flat faces chiselled off it, then roughened.</summary>
        public static Mesh Rock(int seed, int detail, float flat = 0.75f)
        {
            var rng = new System.Random(seed * 131 + 7);
            var cut = new Vector3[11];
            var depth = new float[cut.Length];
            for (int i = 0; i < cut.Length; i++) { cut[i] = Dir(rng); depth[i] = R(rng, 0.3f, 0.43f); }
            Vector3 stretch = new Vector3(R(rng, 0.85f, 1.2f), flat * R(rng, 0.85f, 1.15f), R(rng, 0.8f, 1.1f));

            const float g = 1.618034f;
            var v = new List<Vector3>
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0), new Vector3(0, -1, g), new Vector3(0, 1, g),
                new Vector3(0, -1, -g), new Vector3(0, 1, -g), new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
            };
            var t = new List<int> { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
            for (int s = 0; s < detail; s++)
            {
                var mid = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) + b : ((long)b << 32) + a;
                    if (mid.TryGetValue(key, out int i)) return i;
                    v.Add((v[a].normalized + v[b].normalized) * 0.5f);
                    return mid[key] = v.Count - 1;
                }
                var nt = new List<int>(t.Count * 4);
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                t = nt;
            }
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 p = v[i].normalized * 0.5f;
                for (int k = 0; k < cut.Length; k++)
                {
                    float over = Vector3.Dot(p, cut[k]) - depth[k];
                    if (over > 0f) p -= cut[k] * (over * 0.95f);
                }
                float rough = Noise3(p * 5f, seed) * 0.11f + Noise3(p * 13f, seed + 5) * 0.045f;
                v[i] = Vector3.Scale(p * (1f + rough), stretch);
            }
            var uv = new List<Vector2>();
            foreach (var p in v) uv.Add(new Vector2(p.x + p.z * 0.5f, p.y + p.z * 0.5f));
            var m = new Mesh { name = "Rock " + seed };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        static float Noise3(Vector3 p, int seed)
        {
            float z = p.z + 100f;
            int zi = Mathf.FloorToInt(z);
            float f = z - zi;
            f = f * f * (3f - 2f * f);
            return Mathf.Lerp(SandboxLayout.Noise(p.x + 50f, p.y + 50f, seed * 17 + zi), SandboxLayout.Noise(p.x + 50f, p.y + 50f, seed * 17 + zi + 1), f) * 2f;
        }

        // ------------------------------------------------------------ trees

        public static void Pine(int seed, out Mesh wood, out Mesh green)
        {
            var r = new System.Random(seed * 977 + 3);
            var w = new Maker();
            var g = new Maker();
            float lean = R(r, -0.25f, 0.25f);
            w.Tube(new[] { new Vector3(0f, -0.4f, 0f), new Vector3(0f, 0.35f, 0f), new Vector3(lean * 0.4f, 5f, 0f), new Vector3(lean, 9.7f, 0f) }, new[] { 0.3f, 0.2f, 0.12f, 0.02f }, 7);
            const int Tiers = 17;
            float bare = R(r, 1.2f, 2.4f);
            for (int i = 0; i < Tiers; i++)
            {
                float k = i / (float)(Tiers - 1), y = Mathf.Lerp(bare, 9.5f, Mathf.Pow(k, 0.92f)), len = Mathf.Lerp(2.3f, 0.45f, k) * R(r, 0.85f, 1.12f);
                int n = k < 0.7f ? 6 : 4;
                float a0 = R(r, 0f, 6.283f);
                for (int b = 0; b < n; b++)
                {
                    Vector3 o = Around(a0 + b * 6.283f / n + R(r, -0.25f, 0.25f)), side = new Vector3(-o.z, 0f, o.x);
                    float droop = Mathf.Lerp(-0.38f, 0.45f, k * k) + R(r, -0.1f, 0.1f), l = len * R(r, 0.8f, 1.1f);
                    Vector3 root = new Vector3(lean * y / 10f, y + R(r, -0.15f, 0.15f), 0f), along = (o + Vector3.up * droop).normalized * l;
                    Vector3 up = (Vector3.up * 0.8f + o * 0.5f).normalized;
                    // Two pictures crossed at a shallow angle, so a branch has body from the side.
                    g.Card(root, along, (side * 0.9f - Vector3.up * 0.35f) * (l * 0.42f), up);
                    g.Card(root, along, (side * 0.9f + Vector3.up * 0.35f) * (l * 0.42f), up);
                }
            }
            g.Card(new Vector3(lean, 8.9f, 0f), Vector3.up * 1.25f, Vector3.right * 0.28f, Vector3.up);
            g.Card(new Vector3(lean, 8.9f, 0f), Vector3.up * 1.25f, Vector3.forward * 0.28f, Vector3.up);
            wood = w.Make("Pine trunk");
            green = g.Make("Pine branches");
        }

        public static void Broadleaf(int seed, out Mesh wood, out Mesh green)
        {
            var r = new System.Random(seed * 613 + 11);
            var w = new Maker();
            var g = new Maker();
            Vector3 fork = new Vector3(R(r, -0.4f, 0.4f), R(r, 2.6f, 3.6f), R(r, -0.4f, 0.4f));
            w.Tube(new[] { new Vector3(0f, -0.4f, 0f), new Vector3(0f, 0.4f, 0f), fork * 0.6f, fork }, new[] { 0.46f, 0.3f, 0.24f, 0.2f }, 8);
            Vector3 heart = new Vector3(fork.x, 6.2f, fork.z);
            const int Limbs = 7;
            for (int i = 0; i < Limbs; i++)
            {
                Vector3 o = Around(i * 6.283f / (Limbs - 1) + R(r, -0.35f, 0.35f));
                Vector3 tip = i == Limbs - 1 ? new Vector3(fork.x, 8.4f, fork.z) : new Vector3(fork.x, R(r, 5f, 7.2f), fork.z) + o * R(r, 1.7f, 2.7f);
                w.Tube(new[] { fork - Vector3.up * 0.2f, Vector3.Lerp(fork, tip, 0.5f) - Vector3.up * 0.25f, tip }, new[] { 0.15f, 0.09f, 0.025f }, 5);
                for (int k = 0; k < 19; k++)
                {
                    Vector3 d = Dir(r);
                    if (d.y < -0.3f) d.y *= -0.5f;
                    Vector3 p = tip + Vector3.Scale(d, new Vector3(1.35f, 1.05f, 1.35f)) * Mathf.Sqrt(R(r, 0.15f, 1f));
                    Vector3 n = (p - heart + Vector3.up * 1.2f).normalized;
                    Vector3 along = (Vector3.Cross(n, Dir(r)).normalized + n * 0.35f + Vector3.up * 0.3f).normalized * R(r, 1.2f, 1.7f);
                    g.Card(p - along * 0.5f, along, Vector3.Cross(along, n).normalized * R(r, 0.6f, 0.8f), n);
                }
            }
            wood = w.Make("Broadleaf trunk");
            green = g.Make("Broadleaf crown");
        }

        public static Mesh DeadTree(int seed)
        {
            var r = new System.Random(seed * 389 + 5);
            var w = new Maker();
            Vector3 top = new Vector3(R(r, -0.9f, 0.9f), R(r, 6f, 9f), R(r, -0.9f, 0.9f));
            w.Tube(new[] { new Vector3(0f, -0.4f, 0f), new Vector3(0f, 0.4f, 0f), top * 0.5f + Vector3.right * 0.15f, top }, new[] { 0.42f, 0.27f, 0.18f, 0.05f }, 7);
            for (int i = 0; i < 10; i++)
            {
                float k = R(r, 0.3f, 0.95f), l = Mathf.Lerp(2.6f, 0.8f, k) * R(r, 0.6f, 1.1f);
                Vector3 p = top * k, o = (Around(i * 2.4f + R(r, -0.4f, 0.4f)) + Vector3.up * R(r, 0.1f, 0.7f)).normalized * l, q = p + o * 0.55f + Vector3.up * 0.1f;
                w.Tube(new[] { p, q, p + o }, new[] { 0.085f, 0.05f, 0.012f }, 4);
                w.Tube(new[] { q, q + (o + Dir(r) * (l * 0.8f)) * 0.45f }, new[] { 0.04f, 0.008f }, 3);
            }
            return w.Make("Dead tree");
        }

        /// <summary>A far-off tree: two crossed pictures, 10 m tall.</summary>
        public static Mesh FarTree(float halfWidth)
        {
            var g = new Maker();
            for (int i = 0; i < 2; i++) g.Card(Vector3.down * 0.3f, Vector3.up * 10.5f, Around(i * 1.5708f + 0.4f) * halfWidth, Vector3.up);
            return g.Make("Far tree");
        }

        // ------------------------------------------------------------ small things

        /// <summary>A bush about 1 m across.</summary>
        public static Mesh Bush(int seed)
        {
            var r = new System.Random(seed * 271 + 9);
            var g = new Maker();
            for (int i = 0; i < 16; i++)
            {
                Vector3 o = Around(i * 2.4f);
                Vector3 along = (o * R(r, 0.2f, 0.9f) + Vector3.up * R(r, 0.5f, 1f)).normalized * R(r, 0.55f, 0.85f);
                g.Card(o * R(r, 0f, 0.2f) - Vector3.up * 0.05f, along, new Vector3(-o.z, 0f, o.x) * R(r, 0.28f, 0.4f), (along + Vector3.up * 0.5f).normalized);
            }
            return g.Make("Bush");
        }

        /// <summary>A tuft of grass, 1 m tall and about 1 m wide: crossed pictures lit like the ground they stand on.</summary>
        public static Mesh Tuft(int cards, float halfWidth)
        {
            var g = new Maker();
            for (int i = 0; i < cards; i++)
            {
                Vector3 d = Around(i * Mathf.PI / cards), s = new Vector3(-d.z, 0f, d.x) * (i % 2 == 0 ? 1f : -1f);
                g.Card(s * 0.06f + Vector3.down * 0.03f, Vector3.up + s * 0.12f, d * halfWidth, Vector3.up);
            }
            return g.Make("Tuft");
        }

        /// <summary>A fallen trunk along z, 6 m long and half a metre thick, with stubs of branches.</summary>
        public static Mesh Log(int seed)
        {
            var r = new System.Random(seed * 53 + 1);
            var w = new Maker();
            w.Tube(new[] { new Vector3(0f, 0f, -3f), new Vector3(0.08f, 0f, -1f), new Vector3(-0.05f, 0.02f, 1f), new Vector3(0.06f, 0f, 3f) }, new[] { 0.3f, 0.26f, 0.23f, 0.17f }, 9);
            for (int i = 0; i < 5; i++)
            {
                float a = R(r, 0.2f, 2.9f);
                Vector3 p = new Vector3(0f, 0f, R(r, -1.8f, 2.6f));
                w.Tube(new[] { p, p + new Vector3(Mathf.Cos(a), Mathf.Sin(a), R(r, 0.2f, 0.7f)) * R(r, 0.45f, 1f) }, new[] { 0.07f, 0.025f }, 5);
            }
            return w.Make("Log");
        }

        /// <summary>A sawn stump that fills the same space as Unity's cylinder (1 wide, 2 tall), flaring at the roots.</summary>
        public static Mesh Stump()
        {
            var w = new Maker();
            w.Tube(new[] { new Vector3(0f, -1.2f, 0f), new Vector3(0f, -0.6f, 0f), new Vector3(0f, -0.1f, 0f), new Vector3(0f, 1f, 0f) }, new[] { 0.85f, 0.66f, 0.52f, 0.48f }, 11);
            for (int i = 0; i < 5; i++)
            {
                Vector3 o = Around(i * 1.2566f + 0.3f);
                w.Tube(new[] { o * 0.35f - Vector3.up * 0.15f, o * 0.85f - Vector3.up * 0.5f, o * 1.3f - Vector3.up * 0.8f }, new[] { 0.2f, 0.12f, 0.04f }, 5);
            }
            return w.Make("Stump");
        }

        // ------------------------------------------------------------ birds

        /// <summary>A bird's body pointing along +z, 1 unit long, and one wing reaching along +x.</summary>
        public static void Bird(out Mesh body, out Mesh wing)
        {
            var b = new Maker();
            b.Tube(new[] { new Vector3(0f, 0.02f, 0.5f), new Vector3(0f, 0.03f, 0.36f), new Vector3(0f, 0f, 0.1f), new Vector3(0f, 0f, -0.25f), new Vector3(0f, 0.01f, -0.32f) }, new[] { 0.01f, 0.07f, 0.12f, 0.06f, 0.03f }, 6);
            b.Tri(new Vector3(0f, 0.01f, -0.2f), new Vector3(-0.13f, 0.01f, -0.56f), new Vector3(0.13f, 0.01f, -0.56f));
            body = b.Make("Bird");
            var w = new Maker();
            Vector3 f0 = new Vector3(0f, 0f, 0.2f), k0 = new Vector3(0f, 0f, -0.14f), f1 = new Vector3(0.5f, 0f, 0.24f), k1 = new Vector3(0.5f, 0f, -0.13f), tip = new Vector3(1.15f, 0f, -0.06f);
            w.Tri(f0, f1, k0); w.Tri(f1, k1, k0); w.Tri(f1, tip, k1);
            wing = w.Make("Wing");
        }
    }
}
