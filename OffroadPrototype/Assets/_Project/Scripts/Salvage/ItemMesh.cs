using System;
using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// Draws one item out of boxes, cylinders, turned shapes and coils, and bakes it into a single mesh that
    /// every copy of the item shares. A map full of scrap is then one small renderer per thing lying about,
    /// not dozens of little boxes each.
    /// </summary>
    public class ItemMesh
    {
        struct Baked { public Mesh mesh; public Material[] mats; }
        static readonly Dictionary<string, Baked> cache = new Dictionary<string, Baked>();

        readonly List<Material> order = new List<Material>();
        readonly Dictionary<Material, List<CombineInstance>> pieces = new Dictionary<Material, List<CombineInstance>>();

        /// <summary>An object showing this item. `draw` only runs the first time `key` is asked for.</summary>
        public static GameObject Make(string key, Action<ItemMesh> draw)
        {
            if (!cache.TryGetValue(key, out var b) || b.mesh == null)
            {
                var im = new ItemMesh();
                draw(im);
                cache[key] = b = im.Bake(key);
            }
            var g = new GameObject(key);
            g.AddComponent<MeshFilter>().sharedMesh = b.mesh;
            g.AddComponent<MeshRenderer>().sharedMaterials = b.mats;
            return g;
        }

        Baked Bake(string key)
        {
            var subs = new CombineInstance[order.Count];
            for (int i = 0; i < order.Count; i++)
            {
                var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.CombineMeshes(pieces[order[i]].ToArray(), true, true);
                subs[i] = new CombineInstance { mesh = m, transform = Matrix4x4.identity };
            }
            var whole = new Mesh { name = key, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            whole.CombineMeshes(subs, false, false);
            whole.RecalculateBounds();
            foreach (var s in subs) UnityEngine.Object.DestroyImmediate(s.mesh);
            return new Baked { mesh = whole, mats = order.ToArray() };
        }

        public void Add(Mesh mesh, Vector3 pos, Vector3 euler, Vector3 scale, Material m)
        {
            if (!pieces.TryGetValue(m, out var list)) { pieces[m] = list = new List<CombineInstance>(); order.Add(m); }
            list.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(pos, Quaternion.Euler(euler), scale) });
        }

        public void Box(Vector3 pos, Vector3 size, Material m, Vector3 euler = default) => Add(Cube, pos, euler, size, m);
        /// <summary>A round bar `length` long, standing up unless turned.</summary>
        public void Cyl(Vector3 pos, float diameter, float length, Material m, Vector3 euler = default)
            => Add(Round, pos, euler, new Vector3(diameter, length * 0.5f, diameter), m);
        /// <summary>A straight bar from a to b.</summary>
        public void Bar(Vector3 a, Vector3 b, float diameter, Material m)
            => Add(Round, (a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, (b - a).normalized).eulerAngles, new Vector3(diameter, (b - a).magnitude * 0.5f, diameter), m);
        /// <summary>A shape turned on a lathe round the y axis: (radius, height) points, bottom to top on the outside.</summary>
        public void Turned(Vector3 pos, Material m, Vector3 euler, params Vector2[] profile) => Add(Lathe(profile), pos, euler, Vector3.one, m);
        /// <summary>A coil spring (or a roll of wire) standing up, its bottom at `pos`.</summary>
        public void Coil(Vector3 pos, float radius, float wire, float turns, float height, Material m, Vector3 euler = default)
            => Add(Helix(radius, wire, turns, height), pos, euler, Vector3.one, m);

        /// <summary>A tyre round the x axis: rounded shoulders, a hole in the middle, and lugs if it's a chunky one.</summary>
        public void Tyre(Vector3 pos, float radius, float width, float hole, int lugs, float lugHeight, Material m, bool flat = false)
        {
            Vector3 euler = flat ? Vector3.zero : new Vector3(0f, 0f, 90f);
            float w = width * 0.5f, r = radius - lugHeight;
            Turned(pos, m, euler, new Vector2(hole, -w * 0.7f), new Vector2(hole + (r - hole) * 0.5f, -w), new Vector2(r * 0.95f, -w * 0.9f), new Vector2(r, -w * 0.62f),
                   new Vector2(r, w * 0.62f), new Vector2(r * 0.95f, w * 0.9f), new Vector2(hole + (r - hole) * 0.5f, w), new Vector2(hole, w * 0.7f), new Vector2(hole, -w * 0.7f));
            var turn = Quaternion.Euler(euler);
            for (int i = 0; i < lugs; i++)
            {
                float a = i * 360f / lugs;
                float side = i % 2 == 0 ? 1f : -1f;
                var spin = turn * Quaternion.Euler(0f, a, 0f);
                Add(Cube, pos + spin * new Vector3(r, side * w * 0.46f, 0f), (spin * Quaternion.Euler(side * 18f, 0f, 0f)).eulerAngles,
                    new Vector3(lugHeight * 2f, w * 0.95f, radius * 3.6f / lugs), m);
            }
        }

        // ------------------------------------------------------------------ meshes

        static Mesh cube, round;
        static Mesh Cube => cube != null ? cube : cube = Builtin(PrimitiveType.Cube);
        static Mesh Round => round != null ? round : round = Lathe(new[] { new Vector2(0f, -1f), new Vector2(0.5f, -1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f) }, 14);

        static Mesh Builtin(PrimitiveType t)
        {
            var g = GameObject.CreatePrimitive(t);
            var m = g.GetComponent<MeshFilter>().sharedMesh;
            UnityEngine.Object.DestroyImmediate(g);
            return m;
        }

        static Mesh Lathe(Vector2[] p, int around = 20)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i < p.Length - 1; i++)
            {
                Vector2 d = p[i + 1] - p[i];
                if (d.sqrMagnitude < 1e-8f) continue;
                Vector2 nn = new Vector2(d.y, -d.x).normalized;
                int b = v.Count;
                for (int j = 0; j <= around; j++)
                {
                    float a = j * Mathf.PI * 2f / around, c = Mathf.Cos(a), s = Mathf.Sin(a);
                    v.Add(new Vector3(p[i].x * c, p[i].y, p[i].x * s)); v.Add(new Vector3(p[i + 1].x * c, p[i + 1].y, p[i + 1].x * s));
                    var nrm = new Vector3(nn.x * c, nn.y, nn.x * s); n.Add(nrm); n.Add(nrm);
                    uv.Add(new Vector2(j * 2f / around, 0f)); uv.Add(new Vector2(j * 2f / around, 1f));
                    if (j == around) break;
                    int k = b + j * 2;
                    t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k + 2); t.Add(k + 1); t.Add(k + 3);
                }
            }
            return Finish(v, n, uv, t);
        }

        static Mesh Helix(float radius, float wire, float turns, float height)
        {
            const int sides = 6;
            int steps = Mathf.CeilToInt(turns * 14f);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= steps; i++)
            {
                float f = i / (float)steps, a = f * turns * Mathf.PI * 2f;
                Vector3 outw = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 along = (new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius * turns * Mathf.PI * 2f + Vector3.up * height).normalized;
                Vector3 bi = Vector3.Cross(along, outw);
                Vector3 c = outw * radius + Vector3.up * (wire * 0.5f + f * Mathf.Max(0f, height - wire));
                for (int k = 0; k <= sides; k++)
                {
                    float p = k * Mathf.PI * 2f / sides;
                    Vector3 nn = outw * Mathf.Cos(p) + bi * Mathf.Sin(p);
                    v.Add(c + nn * wire * 0.5f); n.Add(nn); uv.Add(new Vector2(f * turns, k / (float)sides));
                    if (i == steps || k == sides) continue;
                    int q = i * (sides + 1) + k;
                    t.Add(q); t.Add(q + 1); t.Add(q + sides + 1); t.Add(q + sides + 1); t.Add(q + 1); t.Add(q + sides + 2);
                }
            }
            return Finish(v, n, uv, t);
        }

        static Mesh Finish(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t)
        {
            var m = new Mesh();
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateTangents();
            return m;
        }

        static readonly Dictionary<Vector2, Mesh> discs = new Dictionary<Vector2, Mesh>();

        /// <summary>A solid round collider (tyres, drums) standing on its flat end: Unity has no cylinder one.</summary>
        public static void RoundCollider(GameObject g, Vector3 centre, float radius, float length, Vector3 euler = default)
        {
            var key = new Vector2(radius, length);
            if (!discs.TryGetValue(key, out var m) || m == null)
                discs[key] = m = Lathe(new[] { new Vector2(0f, -length * 0.5f), new Vector2(radius, -length * 0.5f), new Vector2(radius, length * 0.5f), new Vector2(0f, length * 0.5f) }, 12);
            var c = new GameObject("Collider");
            c.transform.SetParent(g.transform, false);
            c.transform.localPosition = centre;
            c.transform.localRotation = Quaternion.Euler(euler);
            var mc = c.AddComponent<MeshCollider>();
            mc.convex = true;
            mc.sharedMesh = m;
        }

        /// <summary>Stop drawing it when it is this small on screen (share of the screen's height).</summary>
        public static void HideFarAway(GameObject g, float share)
        {
            var rs = g.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0 || g.GetComponent<LODGroup>() != null) return;
            var lod = g.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(share, rs) });
            lod.RecalculateBounds();
        }
    }
}
