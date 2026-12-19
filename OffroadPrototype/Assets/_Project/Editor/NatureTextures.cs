using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Offroad.EditorTools
{
    /// <summary>
    /// Draws the plant pictures (leaves, pine branches, grass, reeds, flowers, far-away trees), the water ripples
    /// and the materials the valley's plants and rocks use, and sets the sky's haze and clouds.
    /// Menu: Offroad > Make Nature Looks. Everything is saved in Resources/Nature, where the game loads it from.
    /// </summary>
    public static class NatureTextures
    {
        const string Folder = "Assets/_Project/Resources/Nature";
        const int Size = 512;
        static Color[] px;
        static System.Random rng;

        static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        [MenuItem("Offroad/Make Nature Looks")]
        public static void Make()
        {
            Directory.CreateDirectory(Folder);
            GroundTextures.Remake();
            Card("Leaves", 1, Leaves);
            Card("PineBranch", 2, PineBranch);
            Card("Grass", 3, () => Blades(46, 0.45f, 0.98f, 0.014f, new Color(0.16f, 0.21f, 0.07f), new Color(0.45f, 0.5f, 0.2f), 0f));
            Card("DryGrass", 4, () => Blades(40, 0.4f, 0.98f, 0.010f, new Color(0.3f, 0.25f, 0.13f), new Color(0.72f, 0.62f, 0.38f), 0.35f));
            Card("Reeds", 5, Reeds);
            Card("Flowers", 6, Flowers);
            Card("FarPine", 7, FarPine);
            Card("FarBroad", 8, FarBroad);
            Card("PineBranchSnow", 2, () => { PineBranch(); Snowed(0.75f); });
            Card("FarPineSnow", 7, () => { FarPine(); Snowed(0.6f); });
            Ripples();
            Streaks();
            AssetDatabase.Refresh();
            foreach (var n in new[] { "Leaves", "PineBranch", "Grass", "DryGrass", "Reeds", "Flowers", "FarPine", "FarBroad", "PineBranchSnow", "FarPineSnow" }) Import(n, false, true);
            Import("Ripples_Normal", true, false);
            Import("Streaks", false, false);

            Plant("Leaves", "Leaves", new Color(0.95f, 1f, 0.85f));
            Plant("LeavesGold", "Leaves", new Color(1.5f, 1.2f, 0.6f));
            Plant("Sage", "Leaves", new Color(1.5f, 1f, 1.6f));
            Plant("Pine", "PineBranch", Color.white);
            Plant("PineSnow", "PineBranchSnow", Color.white);
            Plant("Grass", "Grass", Color.white);
            Plant("DryGrass", "DryGrass", Color.white);
            Plant("Reeds", "Reeds", Color.white);
            Plant("Flowers", "Flowers", Color.white);
            Plant("FarPine", "FarPine", new Color(0.62f, 0.66f, 0.62f));
            Plant("FarPineSnow", "FarPineSnow", Color.white);
            Plant("FarBroad", "FarBroad", new Color(0.95f, 1f, 0.85f));
            Plant("FarBroadGold", "FarBroad", new Color(1.5f, 1.2f, 0.6f));

            Solid("Stone", "Rock", 3f, Color.white, true);
            Solid("Trunk", null, 0f, new Color(0.3f, 0.23f, 0.17f), false);
            Solid("DeadWood", null, 0f, new Color(0.5f, 0.46f, 0.41f), false);
            Solid("Feathers", null, 0f, new Color(0.07f, 0.07f, 0.08f), false);
            Solid("Wing", null, 0f, new Color(0.9f, 0.62f, 0.15f), false);
            WaterMats();
            Sky();
            AssetDatabase.SaveAssets();
            Debug.Log("[Nature] made plant pictures and materials");
        }

        // ------------------------------------------------------------ drawing

        static void Card(string name, int seed, Action draw)
        {
            px = new Color[Size * Size];
            rng = new System.Random(seed * 7919);
            draw();
            // Clear pixels take the average colour, so edges don't get a pale or dark rim.
            Color sum = Color.clear; float n = 0f;
            foreach (var c in px) if (c.a > 0.5f) { sum += c; n++; }
            sum /= Mathf.Max(1f, n);
            for (int i = 0; i < px.Length; i++) if (px[i].a < 0.02f) px[i] = new Color(sum.r, sum.g, sum.b, 0f);
            Write(name, px);
        }

        static void Write(string name, Color[] p)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            tex.SetPixels(p); tex.Apply();
            File.WriteAllBytes($"{Folder}/{name}.png", tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        static void Dot(int x, int y, Color c, float a)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size || a <= 0f) return;
            ref Color o = ref px[y * Size + x];
            a = Mathf.Clamp01(a);
            Color m = o.a < 0.02f ? c : Color.Lerp(o, c, a);
            m.a = Mathf.Max(o.a, a);
            o = m;
        }

        /// <summary>A leaf: pointed oval, lighter along one half, with a pale midrib.</summary>
        static void Leaf(float cx, float cy, float len, float wide, float angle, Color c)
        {
            float ca = Mathf.Cos(angle), sa = Mathf.Sin(angle);
            int r = Mathf.CeilToInt(len * 0.5f * Size) + 1, ix = (int)(cx * Size), iy = (int)(cy * Size);
            for (int y = iy - r; y <= iy + r; y++)
            for (int x = ix - r; x <= ix + r; x++)
            {
                float dx = x / (float)Size - cx, dy = y / (float)Size - cy;
                float u = (dx * ca + dy * sa) / (len * 0.5f), v = (-dx * sa + dy * ca) / (wide * 0.5f);
                if (Mathf.Abs(u) > 1f) continue;
                float edge = (1f - u * u) * (1f - 0.35f * u);
                float d = edge - Mathf.Abs(v);
                if (d < 0f) continue;
                Color k = c * (v > 0f ? 1.12f : 0.9f);
                if (Mathf.Abs(v) < 0.1f) k *= 1.2f;
                Dot(x, y, k, d * wide * Size * 0.5f);
            }
        }

        /// <summary>A tapering stroke from a to b, bowed sideways, going from one colour to another.</summary>
        static void Stroke(Vector2 a, Vector2 b, float bow, float w0, float w1, Color c0, Color c1)
        {
            Vector2 d = b - a, side = new Vector2(-d.y, d.x);
            int n = Mathf.CeilToInt(d.magnitude * Size * 1.3f) + 1;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                Vector2 p = (a + d * t + side * (bow * t * t)) * Size;
                float w = Mathf.Lerp(w0, w1, t) * Size * 0.5f;
                Color c = Color.Lerp(c0, c1, t);
                int r = Mathf.CeilToInt(w) + 1;
                for (int y = -r; y <= r; y++)
                for (int x = -r; x <= r; x++)
                {
                    int X = Mathf.RoundToInt(p.x) + x, Y = Mathf.RoundToInt(p.y) + y;
                    float e = w + 0.5f - Vector2.Distance(p, new Vector2(X, Y));
                    Dot(X, Y, c, e);
                }
            }
        }

        static void Leaves()
        {
            Color twig = new Color(0.25f, 0.18f, 0.11f);
            Stroke(new Vector2(0.5f, 0.02f), new Vector2(0.5f, 0.8f), 0.05f, 0.014f, 0.006f, twig, twig);
            for (int i = 0; i < 9; i++)
            {
                float y = 0.12f + i * 0.075f, s = i % 2 == 0 ? 1f : -1f;
                Stroke(new Vector2(0.5f, y), new Vector2(0.5f + s * R(0.2f, 0.36f), y + R(0.1f, 0.2f)), 0.1f * s, 0.007f, 0.004f, twig, twig);
            }
            for (int i = 0; i < 190; i++)
            {
                float a = R(0f, 6.283f), r = Mathf.Sqrt(R(0f, 1f)) * 0.41f;
                float light = (i / 190f) * 0.6f + R(0f, 0.4f);
                Color c = Color.Lerp(new Color(0.10f, 0.17f, 0.05f), new Color(0.27f, 0.36f, 0.12f), light);
                Leaf(0.5f + Mathf.Cos(a) * r, 0.52f + Mathf.Sin(a) * r, R(0.07f, 0.11f), R(0.035f, 0.05f), a + R(-0.9f, 0.9f), c);
            }
        }

        static void PineBranch()
        {
            Color twig = new Color(0.22f, 0.16f, 0.1f);
            void Needles(Vector2 a, Vector2 b, float len, int n)
            {
                Vector2 d = (b - a).normalized;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)n, s = i % 2 == 0 ? 1f : -1f, ang = s * R(0.5f, 1f);
                    Vector2 p = Vector2.Lerp(a, b, t);
                    Vector2 q = new Vector2(d.x * Mathf.Cos(ang) - d.y * Mathf.Sin(ang), d.x * Mathf.Sin(ang) + d.y * Mathf.Cos(ang));
                    float k = R(0f, 1f);
                    Color c = Color.Lerp(new Color(0.07f, 0.13f, 0.06f), new Color(0.17f, 0.26f, 0.11f), k);
                    Stroke(p, p + q * len * R(0.7f, 1.1f), 0f, 0.007f, 0.004f, c * 0.8f, c);
                }
            }
            Vector2 root = new Vector2(0.5f, 0.01f), tip = new Vector2(0.5f, 0.97f);
            for (int i = 0; i < 22; i++)
            {
                float t = 0.06f + i * 0.041f, s = i % 2 == 0 ? 1f : -1f, len = Mathf.Lerp(0.44f, 0.08f, t) * R(0.85f, 1.1f) * Mathf.Clamp01(t * 6f);
                Vector2 a = Vector2.Lerp(root, tip, t), b = a + new Vector2(s * len, len * 0.55f);
                Stroke(a, b, 0f, 0.008f, 0.004f, twig, twig);
                Needles(a, b, 0.055f, (int)(len * 190f));
            }
            Stroke(root, tip, 0f, 0.016f, 0.006f, twig, twig);
            Needles(Vector2.Lerp(root, tip, 0.1f), tip, 0.06f, 150);
        }

        /// <summary>Lays snow over what is drawn, in clumps.</summary>
        static void Snowed(float amount)
        {
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                ref Color c = ref px[y * Size + x];
                if (c.a < 0.02f) continue;
                float n = GroundTextures.Fbm(x / (float)Size, y / (float)Size, 14, 3, 941), s = Mathf.Clamp01((n - 0.52f + amount * 0.22f) * 7f);
                c = new Color(Mathf.Lerp(c.r, 0.72f, s), Mathf.Lerp(c.g, 0.76f, s), Mathf.Lerp(c.b, 0.82f, s), c.a);
            }
        }

        static void Blades(int count, float min, float max, float wide, Color low, Color high, float seedHeads)
        {
            for (int i = 0; i < count; i++)
            {
                float x = 0.5f + R(-0.34f, 0.34f), h = R(min, max) * (1f - Mathf.Abs(x - 0.5f) * 0.7f);
                float lean = (x - 0.5f) * 0.5f + R(-0.1f, 0.1f);
                Color top = Color.Lerp(high * 0.75f, high, R(0f, 1f));
                var b = new Vector2(Mathf.Clamp(x + lean, 0.03f, 0.97f), h);
                Stroke(new Vector2(x, 0f), b, R(-0.12f, 0.12f), wide * R(0.8f, 1.3f), wide * 0.25f, low, top);
                if (R(0f, 1f) < seedHeads) for (int k = 0; k < 7; k++) Leaf(b.x + R(-0.012f, 0.012f), Mathf.Min(0.97f, b.y - k * 0.014f), 0.03f, 0.012f, 1.2f + R(-0.5f, 0.5f), high * 0.9f);
            }
        }

        static void Reeds()
        {
            Blades(26, 0.5f, 0.97f, 0.017f, new Color(0.22f, 0.22f, 0.1f), new Color(0.47f, 0.48f, 0.22f), 0f);
            for (int i = 0; i < 5; i++)
            {
                float x = R(0.25f, 0.75f), h = R(0.72f, 0.93f);
                Stroke(new Vector2(x, 0f), new Vector2(x, h), 0f, 0.009f, 0.006f, new Color(0.3f, 0.3f, 0.14f), new Color(0.45f, 0.4f, 0.22f));
                Stroke(new Vector2(x, h - 0.17f), new Vector2(x, h - 0.04f), 0f, 0.034f, 0.03f, new Color(0.24f, 0.14f, 0.07f), new Color(0.3f, 0.18f, 0.09f));
            }
        }

        static void Flowers()
        {
            Blades(20, 0.25f, 0.6f, 0.011f, new Color(0.15f, 0.2f, 0.07f), new Color(0.36f, 0.43f, 0.16f), 0f);
            for (int i = 0; i < 13; i++)
            {
                float x = R(0.12f, 0.88f), h = R(0.5f, 0.92f);
                Stroke(new Vector2(Mathf.Lerp(0.5f, x, 0.5f), 0f), new Vector2(x, h), 0f, 0.007f, 0.005f, new Color(0.17f, 0.22f, 0.08f), new Color(0.3f, 0.36f, 0.13f));
                Color petal = i % 3 == 0 ? new Color(0.9f, 0.88f, 0.8f) : i % 3 == 1 ? new Color(0.88f, 0.67f, 0.12f) : new Color(0.5f, 0.38f, 0.72f);
                for (int k = 0; k < 7; k++) { float a = k * 0.8976f; Leaf(x + Mathf.Cos(a) * 0.02f, h + Mathf.Sin(a) * 0.016f, 0.04f, 0.02f, a, petal); }
                Leaf(x, h, 0.02f, 0.02f, 0f, new Color(0.6f, 0.42f, 0.08f));
            }
        }

        static void FarPine()
        {
            Stroke(new Vector2(0.5f, 0f), new Vector2(0.5f, 0.9f), 0f, 0.035f, 0.008f, new Color(0.2f, 0.15f, 0.1f), new Color(0.15f, 0.12f, 0.08f));
            for (int i = 0; i < 1500; i++)
            {
                float t = Mathf.Pow(R(0f, 1f), 1.35f), y = 0.1f + t * 0.87f, tier = Mathf.Repeat(t * 13f, 1f);
                float half = (1f - t) * 0.46f * (1f - tier * 0.55f) + 0.01f, x = R(-1f, 1f);
                Color c = Color.Lerp(new Color(0.06f, 0.1f, 0.05f), new Color(0.17f, 0.25f, 0.11f), R(0f, 0.55f) + (1f - tier) * 0.45f);
                Leaf(0.5f + x * half, y, R(0.04f, 0.08f), 0.02f, (x > 0f ? -0.45f : 3.6f) + R(-0.3f, 0.3f), c);
            }
        }

        static void FarBroad()
        {
            Color bark = new Color(0.22f, 0.16f, 0.11f);
            Stroke(new Vector2(0.5f, 0f), new Vector2(0.5f, 0.65f), 0.02f, 0.05f, 0.02f, bark, bark);
            var c = new Vector3[11];
            for (int i = 0; i < c.Length; i++) { float a = i * 2.4f, r = Mathf.Sqrt(i / 11f) * 0.25f; c[i] = new Vector3(0.5f + Mathf.Cos(a) * r, 0.64f + Mathf.Sin(a) * r * 0.85f, R(0.12f, 0.17f)); }
            for (int i = 0; i < 2600; i++)
            {
                var b = c[rng.Next(c.Length)];
                float a = R(0f, 6.283f), r = Mathf.Sqrt(R(0f, 1f)) * b.z, up = Mathf.Sin(a) * r / b.z;
                Color k = Color.Lerp(new Color(0.08f, 0.13f, 0.04f), new Color(0.27f, 0.35f, 0.12f), Mathf.Clamp01(0.4f + up * 0.45f + R(-0.2f, 0.2f)));
                Leaf(b.x + Mathf.Cos(a) * r, b.y + Mathf.Sin(a) * r, 0.035f, 0.022f, R(0f, 6.283f), k);
            }
        }

        static void Ripples()
        {
            var h = new float[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                float a = 1f - Mathf.Abs(GroundTextures.Fbm(u, v, 5, 4, 901) * 2f - 1f), b = GroundTextures.Fbm(u, v, 14, 3, 907);
                h[y * Size + x] = a * 0.6f + b * 0.4f;
            }
            var n = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float l = h[y * Size + (x + Size - 1) % Size], r = h[y * Size + (x + 1) % Size], d = h[((y + Size - 1) % Size) * Size + x], t = h[((y + 1) % Size) * Size + x];
                Vector3 k = new Vector3((l - r) * 9f, (d - t) * 9f, 1f).normalized;
                n[y * Size + x] = new Color(k.x * 0.5f + 0.5f, k.y * 0.5f + 0.5f, k.z * 0.5f + 0.5f, 1f);
            }
            Write("Ripples_Normal", n);
        }

        /// <summary>Falling water: white threads with gaps between them.</summary>
        static void Streaks()
        {
            var p = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                float threads = 0.5f * GroundTextures.Noise(u * 48f, v * 3f, 48, 911) + 0.3f * GroundTextures.Noise(u * 96f, v * 6f, 96, 919) + 0.2f * GroundTextures.Noise(u * 12f, v * 2f, 12, 929);
                float side = Mathf.Clamp01(Mathf.Min(u, 1f - u) * 6f);
                float w = Mathf.Lerp(0.72f, 0.98f, threads);
                p[y * Size + x] = new Color(w, w, w, Mathf.Clamp01((threads - 0.25f) * 2.2f) * side);
            }
            Write("Streaks", p);
        }

        // ------------------------------------------------------------ importing and materials

        static void Import(string name, bool normal, bool cutout)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath($"{Folder}/{name}.png");
            if (imp == null) return;
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !normal;
            imp.wrapMode = cutout ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.alphaIsTransparency = cutout;
            imp.mipMapsPreserveCoverage = cutout;   // far plants keep their leaves instead of thinning out
            imp.alphaTestReferenceValue = 0.4f;
            imp.anisoLevel = 4;
            imp.maxTextureSize = Size;
            imp.SaveAndReimport();
        }

        static Texture2D Tex(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/{n}.png");

        static Material Mat(string name)
        {
            string path = $"{Folder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.enableInstancing = true;
            m.SetFloat("_Metallic", 0f);
            return m;
        }

        static void Done(Material m) { HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m); }

        static void Plant(string name, string picture, Color tint)
        {
            var m = Mat("M_" + name);
            m.SetTexture("_BaseColorMap", Tex(picture));
            m.SetColor("_BaseColor", new Color(tint.r, tint.g, tint.b, 1f));
            m.SetFloat("_Smoothness", 0.05f);
            m.SetFloat("_MaterialID", 4f);              // own specular colour, nearly none: leaves facing the sun don't glare white
            m.SetColor("_SpecularColor", new Color(0.001f, 0.001f, 0.001f));
            m.SetFloat("_EnergyConservingSpecularColor", 1f);
            m.SetFloat("_AlphaCutoffEnable", 1f);
            m.SetFloat("_AlphaCutoff", 0.4f);
            m.SetFloat("_DoubleSidedEnable", 1f);
            // Both sides lit the same: soft, no black backs. Pine branches lie flat, so seen from below against the sun that turned them pale.
            m.SetFloat("_DoubleSidedNormalMode", name == "Pine" || name == "PineSnow" ? 1f : 2f);
            Done(m);
        }

        static void Solid(string name, string ground, float metres, Color tint, bool triplanar)
        {
            var m = Mat("M_" + name);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", 0.12f);
            if (ground != null)
            {
                m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{GroundTextures.Folder}/{ground}_Albedo.png"));
                m.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{GroundTextures.Folder}/{ground}_Normal.png"));
                m.SetFloat("_NormalScale", 1f);
            }
            else if (name == "Trunk" || name == "DeadWood")
            {
                m.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{SurfaceTextures.Folder}/Bark_Normal.png"));
                m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{SurfaceTextures.Folder}/Grime_Albedo.png"));
                m.SetFloat("_NormalScale", 1.4f);
            }
            else m.SetFloat("_DoubleSidedEnable", 1f);
            if (triplanar) { m.SetFloat("_UVBase", 5f); m.SetFloat("_TexWorldScale", 1f / metres); }
            Done(m);
        }

        static void WaterMats()
        {
            foreach (var n in new[] { "River", "Pond" })
            {
                var m = Mat("M_" + n);
                m.SetColor("_BaseColor", n == "River" ? new Color(0.10f, 0.17f, 0.16f, 0.72f) : new Color(0.08f, 0.13f, 0.11f, 0.8f));
                m.SetFloat("_Smoothness", 0.93f);
                m.SetTexture("_NormalMap", Tex("Ripples_Normal"));
                m.SetFloat("_NormalScale", n == "River" ? 0.8f : 0.35f);
                m.SetTextureScale("_BaseColorMap", new Vector2(6f, 6f));
                m.SetFloat("_SurfaceType", 1f); m.SetFloat("_BlendMode", 0f); m.SetFloat("_EnableFogOnTransparent", 1f);
                Done(m);
            }
            var f = Mat("M_Falls");
            f.SetColor("_BaseColor", new Color(0.92f, 0.96f, 1f, 0.95f));
            f.SetTexture("_BaseColorMap", Tex("Streaks"));
            f.SetFloat("_Smoothness", 0.4f);
            f.SetFloat("_SurfaceType", 1f); f.SetFloat("_BlendMode", 0f); f.SetFloat("_EnableFogOnTransparent", 1f); f.SetFloat("_DoubleSidedEnable", 1f);
            Done(f);
        }

        /// <summary>Blue distance haze all the way up the valley, and some high cloud.</summary>
        static void Sky()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Project/Settings/SandboxVolume.asset");
            if (profile == null) return;
            if (profile.TryGet<Fog>(out var fog))
            {
                fog.meanFreePath.Override(5200f);
                fog.baseHeight.Override(0f);
                fog.maximumHeight.Override(2600f);
                fog.maxFogDistance.Override(12000f);
            }
            if (profile.TryGet<VisualEnvironment>(out var env)) env.cloudType.Override((int)CloudType.CloudLayer);
            if (!profile.TryGet<CloudLayer>(out var clouds))
            {
                clouds = profile.Add<CloudLayer>(false);
                AssetDatabase.AddObjectToAsset(clouds, profile);
            }
            clouds.opacity.Override(0.75f);
            // Named outright: the editor fills in this default by itself, but a built game gets a blank and paints the whole sky grey.
            clouds.layerA.cloudMap.Override(AssetDatabase.LoadAssetAtPath<Texture2D>("Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipelineResources/Texture/DefaultCloudMap.png"));
            EditorUtility.SetDirty(clouds);
            EditorUtility.SetDirty(profile);
        }
    }
}
