using System.Collections.Generic;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// Worn-looking materials made while the game runs: a copy of the WornLit template (grime, scuffs and
    /// a broken-up shine, made by Offroad > Make Worn Surfaces) in any colour, with an optional surface bump
    /// such as corrugated metal or brick. Falls back to a plain material if the template is missing.
    /// </summary>
    public static class Surfaces
    {
        public enum Bump { Grime, Corrugated, Brick, Siding, Bark, Leaves }

        static Material template;
        static bool looked;
        static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();

        static Material Template
        {
            get
            {
                if (!looked) { template = Resources.Load<Material>("Surfaces/WornLit"); looked = true; }
                return template;
            }
        }

        static Texture2D Tex(string name)
        {
            if (!textures.TryGetValue(name, out var t)) textures[name] = t = Resources.Load<Texture2D>("Surfaces/" + name);
            return t;
        }

        /// <summary>
        /// A worn material. smooth is the shine at its cleanest spots (dirty spots are duller);
        /// metres is how many metres one copy of the texture covers on a box from MetricBox (0 = once per face).
        /// </summary>
        public static Material Worn(string name, Color color, float smooth, float metallic = 0f, Bump bump = Bump.Grime,
                                    float bumpScale = 0.6f, float metres = 0f, bool brickColours = false)
        {
            Material m;
            if (Template != null)
            {
                m = new Material(Template) { name = name };
                m.SetFloat("_SmoothnessRemapMin", smooth * 0.3f);
                m.SetFloat("_SmoothnessRemapMax", smooth);
                m.SetFloat("_MetallicRemapMin", 0f);
                m.SetFloat("_MetallicRemapMax", metallic);
                var normal = Tex(bump switch
                {
                    Bump.Corrugated => "Corrugated_Normal",
                    Bump.Brick => "Brick_Normal",
                    Bump.Siding => "Siding_Normal",
                    Bump.Bark => "Bark_Normal",
                    Bump.Leaves => "Leaves_Normal",
                    _ => "Grime_Normal",
                });
                if (normal != null) m.SetTexture("_NormalMap", normal);
                m.SetFloat("_NormalScale", bumpScale);
                if (brickColours && Tex("Brick_Albedo") != null) m.SetTexture("_BaseColorMap", Tex("Brick_Albedo"));
                if (metres > 0f) m.SetTextureScale("_BaseColorMap", new Vector2(1f / metres, 1f / metres));
            }
            else
            {
                var shader = Shader.Find("HDRP/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                m = new Material(shader) { name = name };
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth * 0.7f);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            return m;
        }

        /// <summary>A material showing a picture (a sign), still a little worn.</summary>
        public static Material Picture(string name, Texture2D picture, float smooth = 0.25f)
        {
            var m = Worn(name, Color.white, smooth, 0f, Bump.Grime, 0.3f);
            if (m.HasProperty("_BaseColorMap")) { m.SetTexture("_BaseColorMap", picture); m.SetTextureScale("_BaseColorMap", Vector2.one); }
            if (m.HasProperty("_MainTex")) m.mainTexture = picture;
            return m;
        }

        static readonly Dictionary<Vector3, Mesh> boxes = new Dictionary<Vector3, Mesh>();

        /// <summary>
        /// A box mesh of the given size, centred, whose texture coordinates are in metres, so a texture
        /// keeps the same size on a long wall and a short one (Unity's cube stretches it over each face).
        /// </summary>
        public static Mesh MetricBox(Vector3 size)
        {
            if (boxes.TryGetValue(size, out var mesh)) return mesh;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            Vector3 h = size * 0.5f;
            void Face(Vector3 normal, Vector3 right, Vector3 up, float w, float hgt)
            {
                int i = v.Count;
                Vector3 c = Vector3.Scale(normal, h);
                Vector3 r = right * (w * 0.5f), u = up * (hgt * 0.5f);
                v.Add(c - r - u); v.Add(c + r - u); v.Add(c + r + u); v.Add(c - r + u);
                for (int k = 0; k < 4; k++) n.Add(normal);
                uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(w, 0f)); uv.Add(new Vector2(w, hgt)); uv.Add(new Vector2(0f, hgt));
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 1); tri.Add(i); tri.Add(i + 3); tri.Add(i + 2);
            }
            Face(Vector3.forward, Vector3.left, Vector3.up, size.x, size.y);
            Face(Vector3.back, Vector3.right, Vector3.up, size.x, size.y);
            Face(Vector3.right, Vector3.forward, Vector3.up, size.z, size.y);
            Face(Vector3.left, Vector3.back, Vector3.up, size.z, size.y);
            Face(Vector3.up, Vector3.right, Vector3.forward, size.x, size.z);
            Face(Vector3.down, Vector3.right, Vector3.back, size.x, size.z);
            mesh = new Mesh { name = $"Box {size.x:0.##}x{size.y:0.##}x{size.z:0.##}" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            boxes[size] = mesh;
            return mesh;
        }
    }
}
