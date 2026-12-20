using System;
using System.Collections.Generic;
using Offroad.Salvage;
using UnityEngine;

namespace Offroad.Vehicle.Parts.Looks
{
    /// <summary>
    /// Extra drawing tools for part looks, on top of ItemMesh: boxes and rounds whose texture is sized in metres
    /// (so grime is the same size on a bolt and on a rail), hex bolts with washers, weld beads, sawn timber with
    /// end grain, logs and rounded-edge slabs. A part's look is drawn once per shape and shared by every copy
    /// (one renderer per part), and the vehicle's own paint is dropped in where the drawing asked for PaintSlot.
    /// </summary>
    public static class LookKit
    {
        static Material paintSlot;
        /// <summary>Draw with this where the vehicle's own paint should go.</summary>
        public static Material PaintSlot => paintSlot != null ? paintSlot : paintSlot = new Material(PartMaterials.Steel) { name = "Paint slot" };

        static readonly List<Mesh> temp = new List<Mesh>();

        /// <summary>
        /// The part's look as one renderer under b.part, at `pos` turned by `rot` in the part's space. `key` must
        /// name the shape exactly (sizes included): the same key gets the same mesh.
        /// </summary>
        public static GameObject Attach(PartBuild b, string key, Action<ItemMesh> draw, Vector3 pos = default, Quaternion? rot = null)
        {
            var g = ItemMesh.Make("look:" + key, draw);
            ClearTemp();
            var r = g.GetComponent<MeshRenderer>();
            var mats = r.sharedMaterials;
            Material paint = b.Paint != null ? b.Paint : PartMaterials.Rust;
            bool swapped = false;
            for (int i = 0; i < mats.Length; i++) if (mats[i] == PaintSlot) { mats[i] = paint; swapped = true; }
            if (swapped) r.sharedMaterials = mats;
            g.name = "Look";
            g.transform.SetParent(b.part, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = rot ?? Quaternion.identity;
            return g;
        }

        /// <summary>ItemMesh.Make for looks that use the tools here (it frees their working meshes afterwards).</summary>
        public static GameObject Make(string key, Action<ItemMesh> draw)
        {
            var g = ItemMesh.Make(key, draw);
            ClearTemp();
            return g;
        }

        static void ClearTemp()
        {
            foreach (var t in temp) if (t != null) UnityEngine.Object.DestroyImmediate(t);
            temp.Clear();
        }

        static Mesh Temp(Mesh m) { temp.Add(m); return m; }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        static Quaternion Up(Vector3 dir) => Quaternion.FromToRotation(Vector3.up, dir.sqrMagnitude > 1e-8f ? dir.normalized : Vector3.up);

        /// <summary>A small repeatable number in 0..1 for a seed and an index.</summary>
        public static float Rand(int seed, int i)
        {
            uint x = (uint)(seed * 73856093) ^ (uint)(i * 19349663) ^ 0x9E3779B9u;
            x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15; x *= 0x846ca68bU; x ^= x >> 16;
            return (x & 0xFFFFFF) / (float)0xFFFFFF;
        }
        static float Signed(int seed, int i) => Rand(seed, i) * 2f - 1f;

        /// <summary>Millimetres, for keys.</summary>
        public static int Mm(float metres) => Mathf.RoundToInt(metres * 1000f);

        // ------------------------------------------------------------------ simple shapes, texture in metres

        /// <summary>A box whose texture is sized in metres.</summary>
        public static void MBox(this ItemMesh m, Vector3 pos, Vector3 size, Material mat, Vector3 euler = default)
            => m.Add(BoxMesh(Round(size)), pos, euler, Vector3.one, mat);

        /// <summary>A plank or board: a box whose grain (texture v) runs along its longest side, with its edges eased.</summary>
        public static void Board(this ItemMesh m, Vector3 pos, Vector3 size, Material grain, Material end, Vector3 euler = default, int seed = 0)
        {
            // Draw it as a slab along z, then turn it so its long side is where the caller wanted it.
            Quaternion turn = Quaternion.Euler(euler);
            Vector3 s = size; Quaternion axis = Quaternion.identity;
            if (size.x >= size.y && size.x >= size.z) { s = V(size.z, size.y, size.x); axis = Quaternion.Euler(0f, 90f, 0f); }
            else if (size.y >= size.x && size.y >= size.z) { s = V(size.x, size.z, size.y); axis = Quaternion.Euler(-90f, 0f, 0f); }
            Slab(m, pos, (turn * axis).eulerAngles, s.x, s.y, s.z, Mathf.Min(s.x, s.y) * 0.08f, Mathf.Min(s.x, s.y) * 0.006f, seed, grain, end);
        }

        /// <summary>A round bar `length` long along its own y, texture in metres, `sides` round.</summary>
        public static void MCyl(this ItemMesh m, Vector3 pos, float diameter, float length, Material mat, Vector3 euler = default, int sides = 16)
        {
            float r = diameter * 0.5f, h = length * 0.5f;
            m.Add(Temp(Lathe(new[] { new Vector2(0f, -h), new Vector2(r, -h), new Vector2(r, h), new Vector2(0f, h) }, sides, false)), pos, euler, Vector3.one, mat);
        }

        /// <summary>A round bar from a to b, texture in metres.</summary>
        public static void MBar(this ItemMesh m, Vector3 a, Vector3 b, float diameter, Material mat, int sides = 16)
        {
            Vector3 d = b - a;
            if (d.sqrMagnitude < 1e-8f) return;
            m.MCyl((a + b) * 0.5f, diameter, d.magnitude, mat, Up(d).eulerAngles, sides);
        }

        /// <summary>A shape turned round its own y (radius, height points, bottom to top on the outside), texture in metres.</summary>
        public static void Lathe(this ItemMesh m, Vector3 pos, Material mat, Vector3 euler, int sides, bool smooth, params Vector2[] profile)
            => m.Add(Temp(Lathe(profile, sides, smooth)), pos, euler, Vector3.one, mat);

        // ------------------------------------------------------------------ hardware

        static Mesh hex, dome, disc;
        static Mesh Hex => hex != null ? hex : hex = Lathe(new[] { V2(0f, 0f), V2(0.5f, 0f), V2(0.5f, 0.75f), V2(0.42f, 1f), V2(0f, 1f) }, 6, false);
        static Mesh Dome => dome != null ? dome : dome = Lathe(new[] { V2(0f, 0f), V2(0.5f, 0f), V2(0.47f, 0.35f), V2(0.36f, 0.7f), V2(0.2f, 0.93f), V2(0f, 1f) }, 8, true);
        static Mesh Disc => disc != null ? disc : disc = Lathe(new[] { V2(0f, 0f), V2(0.5f, 0f), V2(0.5f, 1f), V2(0f, 1f) }, 10, false);
        static Vector2 V2(float x, float y) => new Vector2(x, y);

        /// <summary>A hex head or nut sitting on `pos`, standing out along `dir`. `across` is its width.</summary>
        public static void HexHead(this ItemMesh m, Vector3 pos, Vector3 dir, float across, Material mat, float spin = 0f)
            => m.Add(Hex, pos, (Up(dir) * Quaternion.Euler(0f, spin, 0f)).eulerAngles, V(across, across * 0.62f, across), mat);

        /// <summary>A bolt seen from its head end: a washer and a hex head standing out along `dir` from `pos`.</summary>
        public static void Bolt(this ItemMesh m, Vector3 pos, Vector3 dir, float across, Material mat, float spin = 0f)
        {
            Vector3 n = dir.normalized;
            m.Add(Disc, pos, Up(n).eulerAngles, V(across * 1.7f, across * 0.12f, across * 1.7f), mat);
            m.HexHead(pos + n * across * 0.12f, n, across, mat, spin);
        }

        /// <summary>A nut on a bolt end: washer, nut and a little thread poking out.</summary>
        public static void Nut(this ItemMesh m, Vector3 pos, Vector3 dir, float across, Material mat, float spin = 0f)
        {
            Vector3 n = dir.normalized;
            m.Bolt(pos, n, across, mat, spin);
            m.Add(Disc, pos + n * across * 0.7f, Up(n).eulerAngles, V(across * 0.55f, across * 0.4f, across * 0.55f), mat);
        }

        /// <summary>A round domed head (carriage bolt, rivet, cap) on `pos`, standing out along `dir`.</summary>
        public static void DomeHead(this ItemMesh m, Vector3 pos, Vector3 dir, float dia, float height, Material mat)
            => m.Add(Dome, pos, Up(dir).eulerAngles, V(dia, height, dia), mat);

        /// <summary>A flat round disc (washer, plate, cap) on `pos`, `thick` deep along `dir`.</summary>
        public static void Disk(this ItemMesh m, Vector3 pos, Vector3 dir, float dia, float thick, Material mat)
            => m.Add(Disc, pos, Up(dir).eulerAngles, V(dia, thick, dia), mat);

        /// <summary>
        /// A ring round the axis `dir` through `pos` (a bead, a hose clamp, a hoop): `radius` to the middle of the
        /// ring, `thick` across it. `ripple` above 0 makes it lumpy like a weld laid in short runs.
        /// </summary>
        public static void Ring(this ItemMesh m, Vector3 pos, Vector3 dir, float radius, float thick, Material mat, float ripple = 0f, int seed = 0, float flatten = 1f)
            => m.Add(Temp(Torus(radius, thick * 0.5f, ripple, seed, flatten)), pos, Up(dir).eulerAngles, Vector3.one, mat);

        /// <summary>A weld bead round a tube end: a lumpy ring sitting where the tube meets what it is welded to.</summary>
        public static void WeldBead(this ItemMesh m, Vector3 pos, Vector3 dir, float tubeDia, Material mat, int seed = 0)
            => m.Ring(pos, dir, tubeDia * 0.5f + tubeDia * 0.03f, Mathf.Max(0.006f, tubeDia * 0.2f), mat, 0.35f, seed, 0.7f);

        // ------------------------------------------------------------------ timber and slabs

        /// <summary>
        /// A sawn timber along z, centred on `pos` turned by `euler`: rough faces with slightly eased arrises, a
        /// little wind and wobble, end grain at both ends, and ends cut not quite square.
        /// </summary>
        public static void Timber(this ItemMesh m, Vector3 pos, Vector3 euler, float width, float height, float length, int seed, Material grain, Material end)
            => Slab(m, pos, euler, width, height, length, Mathf.Min(width, height) * 0.07f, Mathf.Min(width, height) * 0.012f, seed, grain, end);

        /// <summary>A slab along z with chamfered long edges: `wobble` is how uneven it is, 0 for a pressed tank.</summary>
        public static void Slab(this ItemMesh m, Vector3 pos, Vector3 euler, float width, float height, float length, float chamfer, float wobble, int seed, Material side, Material end)
        {
            Prism(width, height, length, chamfer, wobble, seed, out var sideMesh, out var endMesh);
            m.Add(Temp(sideMesh), pos, euler, Vector3.one, side);
            m.Add(Temp(endMesh), pos, euler, Vector3.one, end != null ? end : side);
        }

        /// <summary>A log or round post from a to b: barked sides (a bit out of round) and end grain on the cut ends.</summary>
        public static void Log(this ItemMesh m, Vector3 a, Vector3 b, float dia, Material bark, Material end, int seed)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            const int sides = 10;
            float r = dia * 0.5f, h = len * 0.5f;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            int rings = Mathf.Clamp(Mathf.CeilToInt(len / 0.2f), 1, 8) + 1;
            var rad = new float[sides];
            for (int k = 0; k < sides; k++) rad[k] = r * (1f + 0.07f * Signed(seed, k));
            for (int i = 0; i < rings; i++)
            {
                float f = i / (float)(rings - 1), y = -h + f * len;
                float taper = 1f + 0.05f * (0.5f - f) + 0.03f * Signed(seed, 50 + i);
                for (int k = 0; k <= sides; k++)
                {
                    float ang = k * Mathf.PI * 2f / sides;
                    float rr = rad[k % sides] * taper;
                    Vector3 o = V(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    v.Add(o * rr + Vector3.up * y); n.Add(o); uv.Add(new Vector2(ang * r * 2f, y) * UvScale);
                    if (i == rings - 1 || k == sides) continue;
                    int q = i * (sides + 1) + k, up = q + sides + 1;
                    t.Add(q); t.Add(up); t.Add(q + 1); t.Add(q + 1); t.Add(up); t.Add(up + 1);
                }
            }
            var side = Finish(v, n, uv, t);
            // End caps: fans with the end grain picture across them.
            v = new List<Vector3>(); n = new List<Vector3>(); uv = new List<Vector2>(); t = new List<int>();
            for (int e = 0; e < 2; e++)
            {
                float y = e == 0 ? -h : h, ny = e == 0 ? -1f : 1f;
                float taper = 1f + 0.05f * (0.5f - e) + 0.03f * Signed(seed, 50 + (e == 0 ? 0 : rings - 1));
                int c = v.Count;
                float spin = Rand(seed, 90 + e) * 6.28f;
                v.Add(V(0f, y, 0f)); n.Add(V(0f, ny, 0f)); uv.Add(new Vector2(0.5f + 0.12f * Mathf.Cos(spin), 0.5f + 0.12f * Mathf.Sin(spin)));
                for (int k = 0; k < sides; k++)
                {
                    float ang = k * Mathf.PI * 2f / sides, rr = rad[k] * taper;
                    v.Add(V(Mathf.Cos(ang) * rr, y, Mathf.Sin(ang) * rr)); n.Add(V(0f, ny, 0f));
                    uv.Add(new Vector2(0.5f + 0.5f * Mathf.Cos(ang + spin), 0.5f + 0.5f * Mathf.Sin(ang + spin)));
                }
                for (int k = 0; k < sides; k++)
                {
                    int p0 = c + 1 + k, p1 = c + 1 + (k + 1) % sides;
                    if (e == 0) { t.Add(c); t.Add(p0); t.Add(p1); } else { t.Add(c); t.Add(p1); t.Add(p0); }
                }
            }
            var caps = Finish(v, n, uv, t);
            Vector3 euler = Up(d).eulerAngles;
            m.Add(Temp(side), (a + b) * 0.5f, euler, Vector3.one, bark);
            m.Add(Temp(caps), (a + b) * 0.5f, euler, Vector3.one, end != null ? end : bark);
        }

        // ------------------------------------------------------------------ mesh makers

        /// <summary>Texture repeats per metre on the shapes here: one grime picture covers about 3 m, so it reads as wear, not hammered metal.</summary>
        public const float UvScale = 0.3f;

        static readonly Dictionary<Vector3, Mesh> boxes = new Dictionary<Vector3, Mesh>();

        /// <summary>A centred box with its texture at UvScale repeats per metre (shared per size).</summary>
        static Mesh BoxMesh(Vector3 size)
        {
            if (boxes.TryGetValue(size, out var mesh) && mesh != null) return mesh;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            Vector3 h = size * 0.5f;
            // Each face gets its own corner of the picture, so neighbouring faces don't repeat the same grime.
            void Face(Vector3 normal, Vector3 right, Vector3 up, float w, float hgt, float off)
            {
                int i = v.Count;
                Vector3 c = Vector3.Scale(normal, h), r = right * (w * 0.5f), u = up * (hgt * 0.5f);
                v.Add(c - r - u); v.Add(c + r - u); v.Add(c + r + u); v.Add(c - r + u);
                for (int k = 0; k < 4; k++) n.Add(normal);
                uv.Add(new Vector2(off, off * 0.7f)); uv.Add(new Vector2(off + w * UvScale, off * 0.7f));
                uv.Add(new Vector2(off + w * UvScale, off * 0.7f + hgt * UvScale)); uv.Add(new Vector2(off, off * 0.7f + hgt * UvScale));
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 1); tri.Add(i); tri.Add(i + 3); tri.Add(i + 2);
            }
            Face(Vector3.forward, Vector3.left, Vector3.up, size.x, size.y, 0.13f);
            Face(Vector3.back, Vector3.right, Vector3.up, size.x, size.y, 0.41f);
            Face(Vector3.right, Vector3.forward, Vector3.up, size.z, size.y, 0.67f);
            Face(Vector3.left, Vector3.back, Vector3.up, size.z, size.y, 0.29f);
            Face(Vector3.up, Vector3.right, Vector3.forward, size.x, size.z, 0.83f);
            Face(Vector3.down, Vector3.right, Vector3.back, size.x, size.z, 0.55f);
            mesh = Finish(v, n, uv, tri);
            mesh.name = "Look box";
            boxes[size] = mesh;
            return mesh;
        }

        static Vector3 Round(Vector3 s) => new Vector3(Mathf.Round(s.x * 2000f) / 2000f, Mathf.Round(s.y * 2000f) / 2000f, Mathf.Round(s.z * 2000f) / 2000f);

        /// <summary>A lathe shape with its texture in metres. smooth = shared normals between profile segments.</summary>
        public static Mesh Lathe(Vector2[] p, int around, bool smooth)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            float along = 0f;
            for (int i = 0; i < p.Length - 1; i++)
            {
                Vector2 d = p[i + 1] - p[i];
                float segLen = d.magnitude;
                if (segLen < 1e-7f) continue;
                Vector2 nn = new Vector2(d.y, -d.x) / segLen, n0 = nn, n1 = nn;
                if (smooth)
                {
                    if (i > 0) { Vector2 dp = p[i] - p[i - 1]; if (dp.sqrMagnitude > 1e-12f) n0 = (nn + new Vector2(dp.y, -dp.x).normalized).normalized; }
                    if (i < p.Length - 2) { Vector2 dn = p[i + 2] - p[i + 1]; if (dn.sqrMagnitude > 1e-12f) n1 = (nn + new Vector2(dn.y, -dn.x).normalized).normalized; }
                }
                float rMax = Mathf.Max(p[i].x, p[i + 1].x, 0.001f);
                int b = v.Count;
                for (int j = 0; j <= around; j++)
                {
                    float a = j * Mathf.PI * 2f / around, c = Mathf.Cos(a), s = Mathf.Sin(a);
                    v.Add(new Vector3(p[i].x * c, p[i].y, p[i].x * s)); v.Add(new Vector3(p[i + 1].x * c, p[i + 1].y, p[i + 1].x * s));
                    n.Add(new Vector3(n0.x * c, n0.y, n0.x * s)); n.Add(new Vector3(n1.x * c, n1.y, n1.x * s));
                    uv.Add(new Vector2(a * rMax, along) * UvScale); uv.Add(new Vector2(a * rMax, along + segLen) * UvScale);
                    if (j == around) break;
                    int k = b + j * 2;
                    t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k + 2); t.Add(k + 1); t.Add(k + 3);
                }
                along += segLen;
            }
            return Finish(v, n, uv, t);
        }

        /// <summary>A ring round y: major radius R, tube radius r; ripple makes it lumpy, flatten squashes it along y.</summary>
        static Mesh Torus(float R, float r, float ripple, int seed, float flatten)
        {
            int seg = Mathf.Clamp(Mathf.CeilToInt(R * 2f * Mathf.PI / (ripple > 0.25f ? 0.01f : 0.022f)), 12, ripple > 0.25f ? 32 : 20), sides = ripple > 0.25f ? 6 : 5;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            float runs = Mathf.Max(6f, Mathf.Round(R * 2f * Mathf.PI / 0.012f));
            for (int i = 0; i <= seg; i++)
            {
                float phi = i * Mathf.PI * 2f / seg;
                float lump = ripple <= 0f ? 1f : 1f + ripple * (Mathf.Abs(Mathf.Cos(phi * runs * 0.5f)) - 0.5f) + ripple * 0.3f * Signed(seed, i % seg);
                Vector3 o = V(Mathf.Cos(phi), 0f, Mathf.Sin(phi));
                for (int j = 0; j <= sides; j++)
                {
                    float th = -Mathf.PI * 0.5f + j * Mathf.PI * 2f / sides;
                    float c = Mathf.Cos(th), s = Mathf.Sin(th);
                    v.Add(o * (R + r * lump * c) + Vector3.up * (r * lump * s * flatten));
                    n.Add((o * c + Vector3.up * s / Mathf.Max(0.3f, flatten)).normalized);
                    uv.Add(new Vector2(phi * R, th * r) * UvScale);
                    if (i == seg || j == sides) continue;
                    int q = i * (sides + 1) + j, nx = q + sides + 1;
                    // Same winding as the lathe: profile step then round step.
                    t.Add(q); t.Add(q + 1); t.Add(nx); t.Add(nx); t.Add(q + 1); t.Add(nx + 1);
                }
            }
            return Finish(v, n, uv, t);
        }

        /// <summary>
        /// A long prism along z with an eight-sided section (a rectangle with its long edges chamfered), slightly
        /// uneven by `wobble`, as two meshes: the sides (texture u round it, v along it, in metres) and the two ends.
        /// </summary>
        static void Prism(float w, float h, float len, float chamfer, float wobble, int seed, out Mesh sideMesh, out Mesh endMesh)
        {
            float hx = w * 0.5f, hy = h * 0.5f, c = Mathf.Min(chamfer, Mathf.Min(hx, hy) * 0.9f);
            var sec = new[] { V2(hx, -hy + c), V2(hx, hy - c), V2(hx - c, hy), V2(-hx + c, hy), V2(-hx, hy - c), V2(-hx, -hy + c), V2(-hx + c, -hy), V2(hx - c, -hy) };
            int P = sec.Length;
            int rings = (wobble > 0f ? Mathf.Clamp(Mathf.CeilToInt(len / 0.35f), 1, 10) : 1) + 1;
            var pts = new Vector3[rings, P];
            float uOff = Rand(seed, 1) * 7f, vOff = Rand(seed, 2) * 11f;
            for (int i = 0; i < rings; i++)
            {
                float f = i / (float)(rings - 1), z = -len * 0.5f + f * len;
                float ox = wobble * Signed(seed, 10 + i), oy = wobble * Signed(seed, 30 + i);
                float bulge = 1f + (wobble > 0f ? 0.012f * Signed(seed, 70 + i) : 0f);
                for (int k = 0; k < P; k++)
                {
                    float jx = wobble * 0.5f * Signed(seed, 100 + i * P + k), jy = wobble * 0.5f * Signed(seed, 400 + i * P + k);
                    float zz = z;
                    // Ends cut not quite square.
                    if (wobble > 0f && (i == 0 || i == rings - 1))
                        zz += (sec[k].x / Mathf.Max(hx, 1e-4f) * Signed(seed, 700 + i) + sec[k].y / Mathf.Max(hy, 1e-4f) * Signed(seed, 710 + i)) * wobble * 0.6f;
                    pts[i, k] = V(sec[k].x * bulge + ox + jx, sec[k].y * bulge + oy + jy, zz);
                }
            }
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            float u0 = 0f;
            for (int k = 0; k < P; k++)
            {
                int k1 = (k + 1) % P;
                Vector2 e = sec[k1] - sec[k];
                float faceW = e.magnitude;
                Vector3 nrm = V(e.y, -e.x, 0f).normalized;
                int b = v.Count;
                for (int i = 0; i < rings; i++)
                {
                    v.Add(pts[i, k]); v.Add(pts[i, k1]); n.Add(nrm); n.Add(nrm);
                    uv.Add(new Vector2(u0 + uOff, pts[i, k].z + vOff) * UvScale); uv.Add(new Vector2(u0 + faceW + uOff, pts[i, k1].z + vOff) * UvScale);
                    if (i == rings - 1) break;
                    int a0 = b + i * 2, b0 = a0 + 1, c0 = a0 + 2, d0 = a0 + 3;
                    t.Add(a0); t.Add(b0); t.Add(c0); t.Add(b0); t.Add(d0); t.Add(c0);
                }
                u0 += faceW;
            }
            sideMesh = Finish(v, n, uv, t);

            v = new List<Vector3>(); n = new List<Vector3>(); uv = new List<Vector2>(); t = new List<int>();
            float size = Mathf.Max(w, h);
            for (int e = 0; e < 2; e++)
            {
                int i = e == 0 ? 0 : rings - 1;
                float nz = e == 0 ? -1f : 1f;
                Vector3 mid = Vector3.zero;
                for (int k = 0; k < P; k++) mid += pts[i, k];
                mid /= P;
                float spin = Rand(seed, 200 + e) * Mathf.PI * 2f;
                float cs = Mathf.Cos(spin), sn = Mathf.Sin(spin);
                int cIdx = v.Count;
                v.Add(mid); n.Add(V(0f, 0f, nz)); uv.Add(new Vector2(0.5f, 0.5f));
                for (int k = 0; k < P; k++)
                {
                    Vector3 p = pts[i, k];
                    float x = (p.x - mid.x) / size, y = (p.y - mid.y) / size;
                    v.Add(p); n.Add(V(0f, 0f, nz)); uv.Add(new Vector2(0.5f + x * cs - y * sn, 0.5f + x * sn + y * cs));
                }
                for (int k = 0; k < P; k++)
                {
                    int p0 = cIdx + 1 + k, p1 = cIdx + 1 + (k + 1) % P;
                    if (e == 1) { t.Add(cIdx); t.Add(p0); t.Add(p1); } else { t.Add(cIdx); t.Add(p1); t.Add(p0); }
                }
            }
            endMesh = Finish(v, n, uv, t);
        }

        static Mesh Finish(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t)
        {
            var m = new Mesh();
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }
    }
}
