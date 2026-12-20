using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Offroad.EditorTools
{
    /// <summary>
    /// The postcard look's two decal templates, which the game copies at runtime: caked mud (thick at the bottom,
    /// splashes thinning upward) and a fine dust film. Saved as materials so their shader variants go in the build.
    /// Menu: Offroad > Make Mud And Dust.
    /// </summary>
    public static class LookAssets
    {
        public const string Folder = "Assets/_Project/Resources/Look";
        const int Size = 256;

        [MenuItem("Offroad/Make Mud And Dust")]
        public static void Make()
        {
            Directory.CreateDirectory(Folder);
            var mud = Picture("MudSplash", Mud);
            var dust = Picture("DustFilm", Dust);
            Template("MudDecal", mud, new Color(0.30f, 0.22f, 0.14f), 0.45f);
            Template("DustDecal", dust, new Color(0.62f, 0.55f, 0.44f), 0.08f);
            AssetDatabase.SaveAssets();
            Debug.Log("[Look] made the mud and dust decal templates");
        }

        static void Template(string name, Texture2D tex, Color c, float smooth)
        {
            string path = $"{Folder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("HDRP/Decal")); AssetDatabase.CreateAsset(m, path); }
            m.SetTexture("_BaseColorMap", tex);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_AffectAlbedo", 1f);
            m.SetFloat("_AffectNormal", 0f);
            m.SetFloat("_AffectMetal", 1f);
            m.SetFloat("_AffectSmoothness", 1f);
            m.SetFloat("_AffectAO", 0f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_DecalBlend", 1f);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
        }

        static Texture2D Picture(string name, System.Func<float, float, Color> f)
        {
            string path = $"{Folder}/{name}.png";
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var px = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    px[y * Size + x] = f(x / (float)Size, y / (float)Size);
            t.SetPixels(px); t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = true;
            imp.wrapModeU = TextureWrapMode.Repeat; imp.wrapModeV = TextureWrapMode.Clamp;
            imp.sRGBTexture = true;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ---------------------------------------------------------------- pictures (v = 0 is the bottom)

        static float H(int x, int y, int s) { uint h = (uint)(x * 374761393 + y * 668265263 + s * 2246822519u); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f; }
        static float N(float u, float v, int cu, int cv, int s)
        {
            float x = u * cu, y = v * cv; int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float C(int i, int j) => H(((i % cu) + cu) % cu, j, s);
            return Mathf.Lerp(Mathf.Lerp(C(x0, y0), C(x0 + 1, y0), fx), Mathf.Lerp(C(x0, y0 + 1), C(x0 + 1, y0 + 1), fx), fy);
        }
        static float S(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        /// <summary>Caked at the bottom, a ragged edge, then flung drops and streaks thinning out upward.</summary>
        static Color Mud(float u, float v)
        {
            float blot = N(u, v, 6, 6, 1) * 0.55f + N(u, v, 17, 17, 2) * 0.3f + N(u, v, 48, 48, 3) * 0.15f;
            float cake = S(0.62f, 0.38f, v + (blot - 0.5f) * 0.45f);                       // solid low down
            float drops = S(0.72f, 0.86f, N(u, v, 40, 40, 4) * 0.7f + N(u, v, 90, 90, 5) * 0.3f) * S(0.95f, 0.2f, v);
            float streak = S(0.78f, 0.95f, N(u, v * 0.25f, 60, 6, 6)) * S(0.7f, 0.15f, v) * 0.6f;
            float a = Mathf.Clamp01(Mathf.Max(cake, Mathf.Max(drops, streak)));
            float shade = 0.82f + 0.18f * N(u, v, 30, 30, 7);                               // darker where it's thick and wet
            shade *= Mathf.Lerp(1f, 0.8f, cake);
            return new Color(shade, shade * 0.97f, shade * 0.93f, a);
        }

        /// <summary>A thin, even film with soft blotches and fine grit.</summary>
        static Color Dust(float u, float v)
        {
            float film = 0.45f + 0.35f * N(u, v, 5, 5, 11) + 0.2f * N(u, v, 23, 23, 12);
            float grit = N(u, v, 128, 128, 13);
            float a = Mathf.Clamp01(film * 0.75f + (grit - 0.5f) * 0.3f);
            float s = 0.9f + 0.1f * grit;
            return new Color(s, s, s, a);
        }
    }
}
