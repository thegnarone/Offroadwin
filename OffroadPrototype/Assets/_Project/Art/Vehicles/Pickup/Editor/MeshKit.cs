using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Offroad.Art.Pickup
{
    /// <summary>
    /// A small mesh-making toolkit for models built by code. Shapes are added as triangles that face a
    /// given "outward" direction, so the caller never has to think about winding order. When the mesh is
    /// finished, normals are smoothed across edges flatter than the smoothing angle (like Blender's
    /// auto smooth) and kept sharp across steeper ones. Each shape call is its own smoothing group, so
    /// two touching shapes never blend into each other.
    /// </summary>
    public class MeshKit
    {
        struct Face { public Vector3 a, b, c, n; public float area; public int mat, group; }

        readonly List<Face> tris = new List<Face>();
        int group;

        public int TriangleCount => tris.Count;
        public void NewGroup() => group++;

        // ------------------------------------------------------------------ raw triangles

        /// <summary>Adds a triangle, flipped if needed so its front faces along <paramref name="outward"/>.</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, int mat)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            float len = n.magnitude;
            if (len < 1e-10f) return;
            if (Vector3.Dot(n, outward) < 0f) { (b, c) = (c, b); n = -n; }
            tris.Add(new Face { a = a, b = b, c = c, n = n / len, area = len * 0.5f, mat = mat, group = group });
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, int mat)
        {
            Tri(a, b, c, outward, mat);
            Tri(a, c, d, outward, mat);
        }

        // ------------------------------------------------------------------ shapes

        /// <summary>
        /// Sweeps a closed 2D outline through a row of stations. <paramref name="map"/> turns
        /// (station, outline point) into a 3D point. Covers extrusions (2 stations), sweeps along curves
        /// and, with <paramref name="closedLoop"/>, lathes. Ends are capped unless the loop is closed.
        /// </summary>
        public void Loft(IList<Vector2> outline, int stations, Func<int, Vector2, Vector3> map, int mat,
                         bool closedLoop = false, bool capStart = true, bool capEnd = true)
        {
            NewGroup();
            var p = new List<Vector2>(outline);
            if (SignedArea(p) < 0f) p.Reverse();
            int n = p.Count;
            int spans = closedLoop ? stations : stations - 1;
            for (int s = 0; s < spans; s++)
            {
                int s1 = (s + 1) % stations;
                for (int k = 0; k < n; k++)
                {
                    Vector2 p0 = p[k], p1 = p[(k + 1) % n];
                    Vector2 e = p1 - p0;
                    if (e.sqrMagnitude < 1e-12f) continue;
                    Vector2 out2 = new Vector2(e.y, -e.x).normalized;
                    Vector2 mid = (p0 + p1) * 0.5f;
                    Vector3 outward = map(s, mid + out2 * 1e-3f) - map(s, mid);
                    Quad(map(s, p0), map(s, p1), map(s1, p1), map(s1, p0), outward, mat);
                }
            }
            if (closedLoop) return;
            var idx = Triangulate(p);
            Vector2 c = Vector2.zero;
            foreach (var q in p) c += q;
            c /= n;
            if (capStart)
            {
                NewGroup();
                Vector3 outward = map(0, c) - map(1, c);
                for (int i = 0; i < idx.Count; i += 3)
                    Tri(map(0, p[idx[i]]), map(0, p[idx[i + 1]]), map(0, p[idx[i + 2]]), outward, mat);
            }
            if (capEnd)
            {
                NewGroup();
                int last = stations - 1;
                Vector3 outward = map(last, c) - map(last - 1, c);
                for (int i = 0; i < idx.Count; i += 3)
                    Tri(map(last, p[idx[i]]), map(last, p[idx[i + 1]]), map(last, p[idx[i + 2]]), outward, mat);
            }
        }

        /// <summary>Turns an outline of (distance along axis, radius) points around an axis.</summary>
        public void Lathe(IList<Vector2> outline, int segments, Vector3 origin, Vector3 axis, int mat, float startDeg = 0f)
        {
            axis.Normalize();
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 w = Vector3.Cross(axis, u);
            float a0 = startDeg * Mathf.Deg2Rad;
            Loft(outline, segments, (s, p) =>
            {
                float th = a0 + s * Mathf.PI * 2f / segments;
                return origin + axis * p.x + (u * Mathf.Cos(th) + w * Mathf.Sin(th)) * p.y;
            }, mat, closedLoop: true);
        }

        /// <summary>A point on a lathe surface: the same frame Lathe uses, for pieces placed around a wheel.</summary>
        public static Vector3 LathePoint(Vector3 origin, Vector3 axis, float along, float radius, float angleRad)
        {
            axis.Normalize();
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 w = Vector3.Cross(axis, u);
            return origin + axis * along + (u * Mathf.Cos(angleRad) + w * Mathf.Sin(angleRad)) * radius;
        }

        /// <summary>Axis-aligned box.</summary>
        public void Box(Vector3 center, Vector3 size, int mat) => ChamferBox(center, size, 0f, mat);

        /// <summary>Box whose four edges along Z are bevelled by <paramref name="chamfer"/>.</summary>
        public void ChamferBox(Vector3 center, Vector3 size, float chamfer, int mat)
        {
            float hx = size.x / 2, hy = size.y / 2, c = Mathf.Min(chamfer, Mathf.Min(hx, hy) * 0.9f);
            var prof = c <= 0f
                ? new List<Vector2> { new(-hx, -hy), new(hx, -hy), new(hx, hy), new(-hx, hy) }
                : new List<Vector2> { new(-hx + c, -hy), new(hx - c, -hy), new(hx, -hy + c), new(hx, hy - c),
                                      new(hx - c, hy), new(-hx + c, hy), new(-hx, hy - c), new(-hx, -hy + c) };
            Loft(prof, 2, (s, p) => center + new Vector3(p.x, p.y, s == 0 ? -size.z / 2 : size.z / 2), mat);
        }

        /// <summary>A grid of points joined into one smooth surface; faces point away from <paramref name="inside"/>.</summary>
        public void Surface(Vector3[,] g, Vector3 inside, int mat)
        {
            NewGroup();
            int R = g.GetLength(0), C = g.GetLength(1);
            for (int i = 0; i < R - 1; i++)
                for (int j = 0; j < C - 1; j++)
                {
                    Vector3 a = g[i, j], b = g[i, j + 1], c = g[i + 1, j + 1], d = g[i + 1, j];
                    Quad(a, b, c, d, (a + b + c + d) * 0.25f - inside, mat);
                }
        }

        /// <summary>A flat (or nearly flat) polygon facing <paramref name="outward"/>.</summary>
        public void Polygon(IList<Vector3> pts, Vector3 outward, int mat)
        {
            NewGroup();
            Vector3 nrm = outward.normalized;
            Vector3 u = Vector3.Cross(nrm, Mathf.Abs(nrm.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 w = Vector3.Cross(nrm, u);
            var flat = new List<Vector2>();
            foreach (var p in pts) flat.Add(new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, w)));
            var idx = Triangulate(flat);
            for (int i = 0; i < idx.Count; i += 3) Tri(pts[idx[i]], pts[idx[i + 1]], pts[idx[i + 2]], outward, mat);
        }

        // ------------------------------------------------------------------ output

        public Bounds Bounds()
        {
            if (tris.Count == 0) return new Bounds();
            var b = new Bounds(tris[0].a, Vector3.zero);
            foreach (var t in tris) { b.Encapsulate(t.a); b.Encapsulate(t.b); b.Encapsulate(t.c); }
            return b;
        }

        /// <summary>
        /// Builds the Unity mesh, with vertices relative to <paramref name="pivot"/>. One sub-mesh per
        /// material used, in material-index order; <paramref name="usedMats"/> lists those indices.
        /// </summary>
        public Mesh ToMesh(string name, Vector3 pivot, out int[] usedMats, float smoothDeg = 40f)
        {
            float cosT = Mathf.Cos(smoothDeg * Mathf.Deg2Rad);
            var corners = new Dictionary<(long, long, long, int), List<int>>();
            void Note(Vector3 p, int t)
            {
                var key = (Q(p.x), Q(p.y), Q(p.z), tris[t].group);
                if (!corners.TryGetValue(key, out var l)) corners[key] = l = new List<int>();
                if (l.Count == 0 || l[l.Count - 1] != t) l.Add(t);
            }
            for (int t = 0; t < tris.Count; t++) { Note(tris[t].a, t); Note(tris[t].b, t); Note(tris[t].c, t); }

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var lookup = new Dictionary<(long, long, long, long, long, long, long, long), int>();
            var sub = new SortedDictionary<int, List<int>>();

            for (int t = 0; t < tris.Count; t++)
            {
                var tr = tris[t];
                if (!sub.TryGetValue(tr.mat, out var list)) sub[tr.mat] = list = new List<int>();
                foreach (var p in new[] { tr.a, tr.b, tr.c })
                {
                    Vector3 n = Vector3.zero;
                    foreach (int u in corners[(Q(p.x), Q(p.y), Q(p.z), tr.group)])
                        if (Vector3.Dot(tris[u].n, tr.n) >= cosT) n += tris[u].n * tris[u].area;
                    n = n.sqrMagnitude > 1e-20f ? n.normalized : tr.n;
                    Vector2 uv = BoxUV(p, tr.n);
                    var key = (Q(p.x), Q(p.y), Q(p.z), Q(n.x), Q(n.y), Q(n.z), Q(uv.x), Q(uv.y));
                    if (!lookup.TryGetValue(key, out int vi))
                    {
                        vi = verts.Count;
                        lookup[key] = vi;
                        verts.Add(p - pivot); norms.Add(n); uvs.Add(uv);
                    }
                    list.Add(vi);
                }
            }

            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = sub.Count;
            usedMats = new int[sub.Count];
            int si = 0;
            foreach (var kv in sub) { usedMats[si] = kv.Key; mesh.SetTriangles(kv.Value, si, false); si++; }
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        static long Q(float v) => (long)Mathf.Round(v * 20000f);

        static Vector2 BoxUV(Vector3 p, Vector3 n)
        {
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            if (ax >= ay && ax >= az) return new Vector2(p.z, p.y);
            if (ay >= az) return new Vector2(p.x, p.z);
            return new Vector2(p.x, p.y);
        }

        // ------------------------------------------------------------------ 2D helpers

        public static float SignedArea(IList<Vector2> p)
        {
            float a = 0f;
            for (int i = 0; i < p.Count; i++) { var q = p[i]; var r = p[(i + 1) % p.Count]; a += q.x * r.y - r.x * q.y; }
            return a * 0.5f;
        }

        /// <summary>Ear-clipping triangulation of a simple polygon (any winding). Returns index triples.</summary>
        public static List<int> Triangulate(IList<Vector2> pts)
        {
            var res = new List<int>();
            var idx = new List<int>();
            for (int i = 0; i < pts.Count; i++) idx.Add(i);
            if (SignedArea(pts) < 0f) idx.Reverse();
            int guard = 0;
            while (idx.Count > 3 && guard++ < 100000)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int a = idx[(i - 1 + idx.Count) % idx.Count], b = idx[i], c = idx[(i + 1) % idx.Count];
                    Vector2 A = pts[a], B = pts[b], C = pts[c];
                    if (Cross(B - A, C - B) <= 1e-10f) continue;
                    bool blocked = false;
                    foreach (int j in idx)
                    {
                        if (j == a || j == b || j == c) continue;
                        if (StrictlyInside(pts[j], A, B, C)) { blocked = true; break; }
                    }
                    if (blocked) continue;
                    res.Add(a); res.Add(b); res.Add(c);
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped)
                {
                    // Only straight-through or doubled points are left at the tip: drop the flattest one.
                    int best = 0; float bestAbs = float.MaxValue;
                    for (int i = 0; i < idx.Count; i++)
                    {
                        Vector2 A = pts[idx[(i - 1 + idx.Count) % idx.Count]], B = pts[idx[i]], C = pts[idx[(i + 1) % idx.Count]];
                        float cr = Mathf.Abs(Cross(B - A, C - B));
                        if (cr < bestAbs) { bestAbs = cr; best = i; }
                    }
                    idx.RemoveAt(best);
                }
            }
            if (idx.Count == 3) res.AddRange(idx);
            return res;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static bool StrictlyInside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            const float e = 1e-7f;
            return Cross(b - a, p - a) > e && Cross(c - b, p - b) > e && Cross(a - c, p - c) > e;
        }
    }
}
