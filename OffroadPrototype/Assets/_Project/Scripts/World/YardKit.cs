using System;
using System.Collections.Generic;
using Offroad.Salvage;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// The carpentry for run-down buildings: corrugated sheets with real corrugations, overlapping weatherboards,
    /// shingles, half-round gutters that sag, framed windows (whole, broken or boarded up). Everything is drawn into
    /// an ItemMesh, so a whole building is a handful of meshes. The same every time: the crookedness is worked out,
    /// not random.
    /// </summary>
    public class YardKit
    {
        public readonly ItemMesh m;
        uint seed;
        public YardKit(ItemMesh mesh, uint seed) { m = mesh; this.seed = seed; }
        /// <summary>Weatherboards in this paint instead of the yard's old grey-green (and how many show bare wood: 0 to 1).</summary>
        public Material coat; public float peel = 0.3f;

        /// <summary>0 to 1, the next one in the row.</summary>
        public float R() { seed = ScrapPiles.Hash(seed + 1u); return (seed % 10000) / 10000f; }
        public float R(float a, float b) => Mathf.Lerp(a, b, R());

        // ------------------------------------------------------------ what things are made of

        static Material[] rusty, shingle;
        static Material galv, fresh, beam, oldWood, newWood, paint, peeled, trim, glass, pane, dark, oil, concrete, plaster, brick, mesh;
        static Material W(string n, float r, float g, float b, float smooth, float metal, float bump, Surfaces.Bump kind = Surfaces.Bump.Grime) => Surfaces.Worn("Yard " + n, new Color(r, g, b), smooth, metal, kind, bump);

        static void Make()
        {
            if (galv != null) return;
            rusty = new[]
            {
                W("rust dark", 0.27f, 0.14f, 0.085f, 0.14f, 0.15f, 0.45f), W("rust orange", 0.46f, 0.23f, 0.11f, 0.12f, 0.1f, 0.45f),
                W("rust pale", 0.45f, 0.35f, 0.28f, 0.2f, 0.25f, 0.4f), W("rust green", 0.25f, 0.33f, 0.27f, 0.22f, 0.1f, 0.4f),
            };
            galv = W("galvanised", 0.46f, 0.47f, 0.46f, 0.35f, 0.5f, 0.3f);
            fresh = W("new tin", 0.62f, 0.64f, 0.65f, 0.5f, 0.6f, 0.3f);
            beam = W("beam", 0.3f, 0.22f, 0.15f, 0.1f, 0f, 0.28f, Surfaces.Bump.Bark);
            oldWood = W("old wood", 0.42f, 0.37f, 0.31f, 0.1f, 0f, 0.25f, Surfaces.Bump.Bark);
            newWood = W("new wood", 0.62f, 0.46f, 0.28f, 0.18f, 0f, 0.18f, Surfaces.Bump.Bark);
            paint = W("house paint", 0.6f, 0.64f, 0.58f, 0.22f, 0f, 0.2f);
            peeled = W("peeled paint", 0.47f, 0.43f, 0.36f, 0.1f, 0f, 0.3f, Surfaces.Bump.Bark);
            trim = W("trim", 0.74f, 0.71f, 0.62f, 0.25f, 0f, 0.16f);
            glass = W("glass", 0.09f, 0.12f, 0.13f, 0.88f, 0f, 0.12f);
            pane = W("window from inside", 0.62f, 0.7f, 0.74f, 0.5f, 0f, 0.1f);
            dark = W("dark", 0.06f, 0.055f, 0.05f, 0.1f, 0f, 0.6f);
            oil = W("oil stain", 0.21f, 0.2f, 0.18f, 0.6f, 0f, 0.2f);
            concrete = W("concrete", 0.43f, 0.41f, 0.37f, 0.14f, 0f, 1f);
            plaster = W("plaster", 0.66f, 0.6f, 0.48f, 0.12f, 0f, 0.5f);
            brick = Surfaces.Worn("Yard brick", new Color(0.6f, 0.36f, 0.28f), 0.1f, 0f, Surfaces.Bump.Brick, 1.3f, 1.6f, brickColours: true);
            mesh = W("fence wire", 0.33f, 0.28f, 0.24f, 0.2f, 0.4f, 0.6f);
            shingle = new[] { W("shingle 1", 0.24f, 0.21f, 0.19f, 0.1f, 0f, 0.8f), W("shingle 2", 0.31f, 0.27f, 0.23f, 0.1f, 0f, 0.8f), W("shingle moss", 0.24f, 0.28f, 0.16f, 0.08f, 0f, 0.9f) };
        }

        public static Material Galv { get { Make(); return galv; } }
        public static Material Fresh { get { Make(); return fresh; } }
        public static Material Beam { get { Make(); return beam; } }
        public static Material OldWood { get { Make(); return oldWood; } }
        public static Material NewWood { get { Make(); return newWood; } }
        public static Material Trim { get { Make(); return trim; } }
        public static Material Glass { get { Make(); return glass; } }
        public static Material Dark { get { Make(); return dark; } }
        /// <summary>An old oil stain on concrete: darker than the slab and a little shiny, not a black hole.</summary>
        public static Material Oil { get { Make(); return oil; } }
        public static Material Concrete { get { Make(); return concrete; } }
        public static Material Plaster { get { Make(); return plaster; } }
        public static Material Brick { get { Make(); return brick; } }
        public static Material Wire { get { Make(); return mesh; } }
        public static Material Rust(int i) { Make(); return rusty[i & 3]; }

        /// <summary>One old sheet or another: mostly rust, some still grey.</summary>
        Material AnySheet() { Make(); float q = R(); return q < 0.28f ? rusty[0] : q < 0.5f ? rusty[1] : q < 0.72f ? rusty[2] : q < 0.8f ? rusty[3] : galv; }

        // ------------------------------------------------------------ boxes

        static float Q(float v) => Mathf.Max(0.01f, Mathf.Round(v * 50f) / 50f);

        /// <summary>A solid box between two corners (metres on the map, heights above the ground g), its grain not stretched.</summary>
        public void Block(float x0, float x1, float z0, float z1, float y0, float y1, Material mat)
            => m.Add(Surfaces.MetricBox(new Vector3(Q(x1 - x0), Q(y1 - y0), Q(z1 - z0))), new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), Vector3.zero, Vector3.one, mat);

        /// <summary>A squared timber from a to b, `w` wide and `h` deep.</summary>
        public void Timber(Vector3 a, Vector3 b, float w, float h, Material mat)
        {
            Vector3 d = b - a;
            if (d.sqrMagnitude < 1e-5f) return;
            var rot = Quaternion.LookRotation(d, Mathf.Abs(d.normalized.y) > 0.95f ? Vector3.forward : Vector3.up);
            m.Add(Surfaces.MetricBox(new Vector3(w, h, Q(d.magnitude))), (a + b) * 0.5f, rot.eulerAngles, Vector3.one, mat);
        }

        // ------------------------------------------------------------ corrugated sheet

        const float Pitch = 0.152f, Wave = 0.019f;
        static readonly Dictionary<(int, int, int, int), Mesh> sheets = new Dictionary<(int, int, int, int), Mesh>();

        /// <summary>A corrugated sheet standing on y 0, `w` wide, its left side h0 tall and its right side h1 (so it can meet a sloping roof). Faces +z, seen from both sides.</summary>
        static Mesh Sheet(float w, float h0, float h1, int kind)
        {
            var key = (Mathf.RoundToInt(w * 50f), Mathf.RoundToInt(h0 * 50f), Mathf.RoundToInt(h1 * 50f), kind);
            if (sheets.TryGetValue(key, out var got) && got != null) return got;
            w = key.Item1 / 50f; h0 = key.Item2 / 50f; h1 = key.Item3 / 50f;
            int cols = Mathf.Max(4, Mathf.RoundToInt(w / Pitch * 6f));
            const int Rows = 4;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            float k = Mathf.PI * 2f / Pitch, bend = (kind - 1) * 0.012f;
            for (int side = 0; side < 2; side++)
            {
                int start = v.Count;
                float s = side == 0 ? 1f : -1f;
                for (int c = 0; c <= cols; c++)
                {
                    float f = c / (float)cols, x = (f - 0.5f) * w, top = Mathf.Lerp(h0, h1, f);
                    for (int r = 0; r <= Rows; r++)
                    {
                        float q = r / (float)Rows, y = q * top;
                        // The bottom edge is knocked about a little.
                        float ding = r == 0 ? 0.012f * Mathf.Sin(x * 7f + kind * 2f) : 0f;
                        v.Add(new Vector3(x, y, Wave * Mathf.Cos(k * x) + bend * Mathf.Sin(q * Mathf.PI) + ding + s * 0.0015f));
                        n.Add(new Vector3(Wave * k * Mathf.Sin(k * x), 0f, 1f).normalized * s);
                        uv.Add(new Vector2((x + kind * 0.37f) * 0.7f, (y + kind * 0.61f) * 0.7f));
                    }
                }
                for (int c = 0; c < cols; c++)
                    for (int r = 0; r < Rows; r++)
                    {
                        int a = start + c * (Rows + 1) + r, b = a + Rows + 1;   // a is the left one, b the right
                        if (side == 0) { t.Add(b); t.Add(a + 1); t.Add(a); t.Add(b); t.Add(b + 1); t.Add(a + 1); }
                        else { t.Add(b); t.Add(a); t.Add(a + 1); t.Add(b); t.Add(a + 1); t.Add(b + 1); }
                    }
            }
            return sheets[key] = Finish(v, n, uv, t);
        }

        static Mesh Finish(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t)
        {
            var mesh = new Mesh();
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>One loose sheet, anywhere, at any angle.</summary>
        public void OneSheet(Vector3 foot, Quaternion rot, float w, float h, Material mat) => m.Add(Sheet(w, h, h, 1), foot, rot.eulerAngles, Vector3.one, mat);

        /// <summary>
        /// A wall of overlapping sheets from a to b on the ground plan (x, z). `top(s)` is how high it goes at s metres
        /// from a; `gone` leaves out that share of them.
        /// </summary>
        public void SheetWall(Vector2 a, Vector2 b, Vector2 outward, float y0, Func<float, float> top, Material mat = null, float crooked = 0.5f, float gone = 0f)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.05f) return;
            d /= len;
            Vector3 face = new Vector3(outward.x, 0f, outward.y), right = Vector3.Cross(Vector3.up, face);
            bool flip = right.x * d.x + right.z * d.y < 0f;
            int n = Mathf.Max(1, Mathf.CeilToInt(len / 0.88f));
            float step = len / n;
            for (int i = 0; i < n; i++)
            {
                float s0 = i * step, s1 = s0 + step, mid = (s0 + s1) * 0.5f;
                int kind = (int)(R() * 3f);
                float lean = R(-1f, 1f) * crooked, miss = R();
                var what = mat != null ? mat : AnySheet();
                if (miss < gone) continue;
                float h0 = top(s0) - y0, h1 = top(s1) - y0;
                if (Mathf.Max(h0, h1) < 0.04f) continue;
                var mesh = flip ? Sheet(step + 0.07f, h1, h0, kind) : Sheet(step + 0.07f, h0, h1, kind);
                Vector3 p = new Vector3(a.x + d.x * mid, y0, a.y + d.y * mid) + face * (i % 2 == 0 ? 0.006f : 0.02f);
                m.Add(mesh, p, (Quaternion.LookRotation(face) * Quaternion.Euler(0f, 0f, lean)).eulerAngles, Vector3.one, what);
            }
        }

        /// <summary>
        /// One side of a tin roof: from the eave (a to b) up to the ridge above it. Two sheets to the slope, the upper
        /// lapping the lower. `gap(i, row)` says which are missing.
        /// </summary>
        public void SheetRoof(Vector3 eaveA, Vector3 eaveB, Vector3 up, Func<int, int, bool> gap = null, Material mat = null, float crooked = 0.35f)
        {
            Vector3 along = eaveB - eaveA;
            float len = along.magnitude, slope = up.magnitude;
            along /= len; up /= slope;
            Vector3 face = Vector3.Cross(up, along);
            if (face.y < 0f) face = -face;
            int n = Mathf.Max(1, Mathf.CeilToInt(len / 0.88f)), rows = slope > 5f ? 2 : 1;
            float step = len / n, part = slope / rows;
            for (int row = 0; row < rows; row++)
                for (int i = 0; i < n; i++)
                {
                    int kind = (int)(R() * 3f);
                    float turn = R(-1f, 1f) * crooked, slip = R() < 0.1f ? R(0.05f, 0.22f) : 0f;
                    var what = mat != null ? mat : AnySheet();
                    if (gap != null && gap(i, row)) continue;
                    Vector3 foot = eaveA + along * ((i + 0.5f) * step) + up * (row * part - (row > 0 ? 0.12f : 0f) - slip) + face * (0.01f + (i % 2) * 0.014f + row * 0.03f);
                    m.Add(Sheet(step + 0.07f, part + 0.1f, part + 0.1f, kind), foot, (Quaternion.LookRotation(face, up) * Quaternion.Euler(0f, 0f, turn)).eulerAngles, Vector3.one, what);
                }
        }

        // ------------------------------------------------------------ gutters

        static Mesh trough;
        static Mesh Trough
        {
            get
            {
                if (trough != null) return trough;
                var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                const int Seg = 8;
                for (int side = 0; side < 2; side++)
                {
                    int s0 = v.Count;
                    float s = side == 0 ? 1f : -1f;
                    for (int i = 0; i <= Seg; i++)
                    {
                        float a = Mathf.PI * (1f + i / (float)Seg), c = Mathf.Cos(a), sn = Mathf.Sin(a), r = side == 0 ? 0.068f : 0.065f;
                        for (int e = 0; e < 2; e++) { v.Add(new Vector3(c * r, sn * r, e - 0.5f)); n.Add(new Vector3(c, sn, 0f) * s); uv.Add(new Vector2(i * 0.1f, e)); }
                    }
                    for (int i = 0; i < Seg; i++)
                    {
                        int q = s0 + i * 2;
                        var tri = new[] { q, q + 1, q + 2, q + 2, q + 1, q + 3 };
                        // Whichever way round faces the way its normal points.
                        Vector3 g = Vector3.Cross(v[tri[1]] - v[tri[0]], v[tri[2]] - v[tri[0]]);
                        if (Vector3.Dot(g, n[q]) < 0f) { (tri[1], tri[2]) = (tri[2], tri[1]); (tri[4], tri[5]) = (tri[5], tri[4]); }
                        t.AddRange(tri);
                    }
                }
                return trough = Finish(v, n, uv, t);
            }
        }

        /// <summary>A half-round gutter from a to b, hanging from brackets and sagging `sag` metres between them; the far end can drop.</summary>
        public void Gutter(Vector3 a, Vector3 b, float sag, float drop, Material mat)
        {
            int n = Mathf.Max(2, Mathf.RoundToInt((b - a).magnitude / 1.1f));
            Vector3 At(float f)
            {
                Vector3 p = Vector3.Lerp(a, b, f);
                p.y -= sag * Mathf.Abs(Mathf.Sin(f * Mathf.PI * 3f)) + drop * Mathf.Max(0f, f - 0.6f) / 0.4f * Mathf.Max(0f, f - 0.6f) / 0.4f;
                return p;
            }
            for (int i = 0; i < n; i++)
            {
                Vector3 p = At(i / (float)n), q = At((i + 1f) / n);
                m.Add(Trough, (p + q) * 0.5f, Quaternion.LookRotation(q - p).eulerAngles, new Vector3(1f, 1f, (q - p).magnitude + 0.03f), mat);
                m.Box(p + Vector3.down * 0.005f, new Vector3(0.15f, 0.012f, 0.02f), mat);
            }
        }

        // ------------------------------------------------------------ weatherboards and shingles

        /// <summary>A hole in a wall: from s0 to s1 along it, y0 to y1 up it.</summary>
        public struct Hole { public float s0, s1, y0, y1; public Hole(float s0, float s1, float y0, float y1) { this.s0 = s0; this.s1 = s1; this.y0 = y0; this.y1 = y1; } }

        /// <summary>Overlapping boards, each a real board. `span(y)` gives where the wall starts and ends at that height (for gables).</summary>
        public void Boards(Vector2 a, Vector2 b, Vector2 outward, float y0, float y1, Func<float, Vector2> span, params Hole[] holes)
        {
            Make();
            Vector2 d = (b - a).normalized;
            float len = (b - a).magnitude;
            Vector3 face = new Vector3(outward.x, 0f, outward.y);
            var turn = Quaternion.LookRotation(face);
            const float Show = 0.15f;
            for (float y = y0; y < y1 - 0.02f; y += Show)
            {
                Vector2 sp = span != null ? span(y + Show) : new Vector2(0f, len);
                float s = sp.x;
                while (s < sp.y - 0.04f)
                {
                    // To the next hole, or the end of this board.
                    float end = Mathf.Min(sp.y, s + R(1.7f, 3.1f));
                    bool inHole = false;
                    foreach (var h in holes)
                    {
                        if (y + Show < h.y0 + 0.02f || y > h.y1 - 0.02f) continue;
                        if (s >= h.s0 - 0.01f && s < h.s1) { s = h.s1; inHole = true; break; }
                        if (h.s0 > s && h.s0 < end) end = h.s0;
                    }
                    float gone = R(), slip = R(), shade = R();
                    if (inHole) continue;
                    if (gone > 0.025f)
                    {
                        float mid = (s + end) * 0.5f, size = end - s - 0.008f;
                        Vector3 p = new Vector3(a.x + d.x * mid, y + Show * 0.5f + 0.02f, a.y + d.y * mid) + face * 0.02f;
                        float hang = slip < 0.03f ? (shade - 0.5f) * 7f / Mathf.Max(1f, size) : (shade - 0.5f) * 0.25f;
                        m.Add(Surfaces.MetricBox(new Vector3(Q(size), 0.18f, 0.02f)), p, (turn * Quaternion.Euler(6f, 0f, hang)).eulerAngles, Vector3.one, coat != null ? (shade < peel ? peeled : coat) : (shade < 0.3f ? peeled : paint));
                    }
                    s = end;
                }
            }
        }

        /// <summary>Wooden shingles up a slope from the eave (a to b), over a boarded deck.</summary>
        public void Shingles(Vector3 eaveA, Vector3 eaveB, Vector3 up, float missing = 0.02f)
        {
            Make();
            Vector3 along = eaveB - eaveA;
            float len = along.magnitude, slope = up.magnitude;
            along /= len; up /= slope;
            Vector3 face = Vector3.Cross(up, along);
            if (face.y < 0f) face = -face;
            var lie = Quaternion.LookRotation(face, up);
            m.Add(Surfaces.MetricBox(new Vector3(Q(len), Q(slope), 0.04f)), eaveA + along * len * 0.5f + up * slope * 0.5f - face * 0.02f, lie.eulerAngles, Vector3.one, dark);
            const float Show = 0.23f, Wide = 0.28f;
            int rows = Mathf.CeilToInt(slope / Show);
            for (int r = 0; r < rows; r++)
            {
                float s = r % 2 == 0 ? 0f : -Wide * 0.5f;
                while (s < len)
                {
                    float w = Wide * R(0.8f, 1.2f), gone = R(), turn = R(-2f, 2f), tint = R(), y = r * Show + R(-0.015f, 0.015f);
                    float c0 = Mathf.Max(s, -0.01f), c1 = Mathf.Min(s + w, len + 0.01f);
                    s += w;
                    if (c1 - c0 < 0.04f || gone < missing) continue;
                    // Moss grows in patches, low down.
                    bool moss = tint < 0.45f - r * 0.03f && Mathf.PerlinNoise(c0 * 0.9f + 3f, r * 0.35f) > 0.5f;
                    m.Box(eaveA + along * ((c0 + c1) * 0.5f) + up * (y + 0.17f) + face * 0.022f, new Vector3(c1 - c0 - 0.008f, 0.36f, 0.016f), moss ? shingle[2] : shingle[tint > 0.62f ? 1 : 0], (lie * Quaternion.Euler(2.8f, 0f, turn)).eulerAngles);
                }
            }
        }

        // ------------------------------------------------------------ windows

        public enum Pane { Whole, Broken, Boarded }

        /// <summary>A window in a wall: frame, sill, bars and glass, or what's left of it. `c` is its middle on the outside face.</summary>
        public void Window(Vector3 c, Vector2 outward, float w, float h, Pane state, Material frame)
        {
            Make();
            var turn = Quaternion.LookRotation(new Vector3(outward.x, 0f, outward.y));
            void B(float x, float y, float z, float sx, float sy, float sz, Material mat, float roll = 0f) => m.Box(c + turn * new Vector3(x, y, z), new Vector3(sx, sy, sz), mat, (turn * Quaternion.Euler(0f, 0f, roll)).eulerAngles);
            const float T = 0.1f;
            B(-w * 0.5f - T * 0.5f, 0f, 0.03f, T, h + T * 2f, 0.07f, frame); B(w * 0.5f + T * 0.5f, 0f, 0.03f, T, h + T * 2f, 0.07f, frame);
            B(0f, h * 0.5f + T * 0.5f, 0.035f, w + T * 2.6f, T, 0.08f, frame); B(0f, -h * 0.5f - 0.04f, 0.07f, w + T * 2.8f, 0.07f, 0.17f, frame);
            // Sash bars, then the glass in the four lights.
            B(0f, 0f, -0.02f, 0.045f, h, 0.045f, frame); B(0f, 0f, -0.02f, w, 0.045f, 0.045f, frame);
            for (int i = 0; i < 4; i++)
            {
                float x = (i % 2 == 0 ? -0.25f : 0.25f) * w, y = (i < 2 ? -0.25f : 0.25f) * h;
                if (state == Pane.Broken && i != 1)
                {
                    // Teeth left in the putty.
                    for (int k = 0; k < 3; k++) B(x + R(-0.2f, 0.2f) * w, y - h * 0.2f + R(0f, 0.05f), -0.02f, R(0.06f, 0.13f), R(0.06f, 0.16f), 0.005f, glass, R(25f, 65f));
                    continue;
                }
                B(x, y, -0.02f, w * 0.5f - 0.03f, h * 0.5f - 0.03f, 0.008f, glass);
                B(x, y, -0.027f, w * 0.5f - 0.03f, h * 0.5f - 0.03f, 0.004f, pane);   // dusty daylight, seen from the room
            }
            if (state != Pane.Boarded) return;
            for (int k = 0; k < 3; k++) B(R(-0.04f, 0.04f), (k - 1) * h * 0.34f + R(-0.04f, 0.04f), 0.085f + k * 0.004f, w + 0.34f, 0.17f, 0.025f, oldWood, R(-7f, 7f));
        }
    }
}
