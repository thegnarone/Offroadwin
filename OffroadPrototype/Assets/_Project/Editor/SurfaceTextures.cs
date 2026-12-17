using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Offroad.EditorTools
{
    /// <summary>
    /// Makes the worn-surface textures that take the plastic look off trucks, parts, trees and buildings:
    /// grime and scuffs that break up the shine, plus corrugated metal, brick, lap siding, bark and leaf bumps.
    /// Also makes the template material the game copies at runtime, and puts the grime on the older
    /// hand-made materials. Menu: Offroad > Make Worn Surfaces.
    /// </summary>
    public static class SurfaceTextures
    {
        public const string Folder = "Assets/_Project/Resources/Surfaces";
        const int Size = 512;

        [MenuItem("Offroad/Make Worn Surfaces")]
        public static void Generate()
        {
            Directory.CreateDirectory(Folder);

            // Grime: mostly white (the material's colour shows through), with darker smudges and scuffs.
            var albedo = new Color[Size * Size];
            var mask = new Color[Size * Size];
            var grimeHeight = new float[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                float big = GroundTextures.Fbm(u, v, 3, 4, 101);
                float mid = GroundTextures.Fbm(u, v, 12, 3, 211);
                float fine = GroundTextures.Fbm(u, v, 64, 2, 307);
                float stain = Mathf.Clamp01((big - 0.5f) * 3.2f);           // broad dirty patches
                float speck = Mathf.Clamp01((fine - 0.62f) * 6f);            // small chips
                float scratch = Scratches(u, v);
                float shade = 1f - 0.12f * stain - 0.05f * (mid - 0.5f) - 0.07f * speck;
                Color dirt = new Color(0.86f, 0.8f, 0.72f);
                Color c = Color.Lerp(Color.white, dirt, stain * 0.4f) * shade;
                c = Color.Lerp(c, new Color(0.95f, 0.95f, 0.95f), scratch * 0.35f);
                c.a = 1f;
                albedo[y * Size + x] = c;
                // Mask map: R metal, G ambient occlusion, B detail mask, A smoothness.
                float smooth = Mathf.Clamp01(0.85f - 0.55f * stain - 0.25f * speck - 0.15f * (mid - 0.5f) + 0.15f * scratch);
                float ao = 1f - 0.25f * speck - 0.1f * stain;
                mask[y * Size + x] = new Color(1f, ao, 0f, smooth);
                grimeHeight[y * Size + x] = mid * 0.4f + fine * 0.6f - speck * 0.5f - scratch * 0.3f;
            }
            Save("Grime_Albedo", albedo);
            Save("Grime_Mask", mask);
            Save("Grime_Normal", Normals(grimeHeight, 0.6f));

            // Corrugated metal (ridges run up the texture), 12 ridges per tile.
            Save("Corrugated_Normal", Normals(Height((u, v) => 0.5f + 0.5f * Mathf.Sin(u * Mathf.PI * 2f * 12f) + 0.05f * GroundTextures.Fbm(u, v, 16, 2, 5)), 2.2f));

            // Brick: 4 bricks across and 8 courses per tile, staggered, with mortar between.
            var brick = new Color[Size * Size];
            var brickH = new float[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                float row = v * 8f; int r = Mathf.FloorToInt(row);
                float col = u * 4f + (r % 2 == 0 ? 0f : 0.5f); int cIdx = Mathf.FloorToInt(col);
                float fu = col - cIdx, fv = row - r;
                float edge = Mathf.Min(Mathf.Min(fu, 1f - fu) * 2.4f, Mathf.Min(fv, 1f - fv));
                float mortar = 1f - Smooth(0.04f, 0.08f, edge);
                float tone = GroundTextures.Hash(cIdx & 3, r & 7, 4, 17);
                float grain = GroundTextures.Fbm(u, v, 32, 3, 23);
                Color b = Color.Lerp(new Color(0.78f, 0.74f, 0.7f), Color.white, tone) * (0.85f + 0.25f * grain);
                Color m = new Color(0.82f, 0.8f, 0.76f);
                Color c = Color.Lerp(b, m * 1.15f, mortar);
                c.a = 1f;
                brick[y * Size + x] = c;
                brickH[y * Size + x] = (1f - mortar) * 0.7f + grain * 0.3f;
            }
            Save("Brick_Albedo", brick);
            Save("Brick_Normal", Normals(brickH, 1.6f));

            // Lap siding: 8 overlapping boards per tile, each a gentle wedge.
            Save("Siding_Normal", Normals(Height((u, v) => { float f = v * 8f - Mathf.Floor(v * 8f); return f * 0.8f + 0.1f * GroundTextures.Fbm(u, v, 32, 2, 41); }), 1.4f));

            // Bark: long vertical ridges.
            Save("Bark_Normal", Normals(Height((u, v) => GroundTextures.Fbm(u * 1f, v * 0.125f, 16, 4, 61) * 0.6f + GroundTextures.Fbm(u, v, 32, 2, 67) * 0.4f), 3f));

            // Leaves: clumps.
            Save("Leaves_Normal", Normals(Height((u, v) => GroundTextures.Fbm(u, v, 24, 3, 71)), 3f));

            AssetDatabase.Refresh();
            foreach (var n in new[] { "Grime_Albedo", "Brick_Albedo" }) Import(n, false, true);
            Import("Grime_Mask", false, false);
            foreach (var n in new[] { "Grime_Normal", "Corrugated_Normal", "Brick_Normal", "Siding_Normal", "Bark_Normal", "Leaves_Normal" }) Import(n, true, false);

            MakeTemplate();
            WearOldMaterials();
            AssetDatabase.SaveAssets();
            Debug.Log("[Surfaces] made worn surface textures and the WornLit template");
        }

        static Texture2D Tex(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/{n}.png");

        static void MakeTemplate()
        {
            string path = $"{Folder}/WornLit.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, path); }
            Wear(m, Color.white, 0.3f, 0f, "Grime_Normal", 0.7f);
            EditorUtility.SetDirty(m);
        }

        /// <summary>Puts the grime maps on a material and turns its shine down. Keeps its colour.</summary>
        static void Wear(Material m, Color? color, float smooth, float metal, string normal, float normalScale)
        {
            if (color.HasValue) m.SetColor("_BaseColor", color.Value);
            if (m.GetTexture("_BaseColorMap") == null) m.SetTexture("_BaseColorMap", Tex("Grime_Albedo"));
            m.SetTexture("_MaskMap", Tex("Grime_Mask"));
            m.SetTexture("_NormalMap", Tex(normal));
            m.SetFloat("_NormalScale", normalScale);
            m.SetFloat("_SmoothnessRemapMin", smooth * 0.3f);
            m.SetFloat("_SmoothnessRemapMax", smooth);
            m.SetFloat("_MetallicRemapMin", 0f);
            m.SetFloat("_MetallicRemapMax", metal);
            m.SetFloat("_AORemapMin", 0f);
            m.SetFloat("_AORemapMax", 1f);
            HDMaterial.ValidateMaterial(m);
        }

        /// <summary>The materials made by hand earlier: same colours, less shine, a little grime and bump.</summary>
        static void WearOldMaterials()
        {
            const string dir = "Assets/_Project/Art/Materials";
            void One(string name, float smooth, float metal, string normal, float scale)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>($"{dir}/{name}.mat");
                if (m == null || m.shader == null || m.shader.name != "HDRP/Lit") return;
                Wear(m, null, smooth, metal, normal, scale);
                EditorUtility.SetDirty(m);
            }
            One("TruckPaint", 0.45f, 0.1f, "Grime_Normal", 0.35f);
            One("TruckTrim", 0.3f, 0f, "Grime_Normal", 0.5f);
            One("Tyre", 0.15f, 0f, "Grime_Normal", 0.8f);
            One("Rim", 0.45f, 0.6f, "Grime_Normal", 0.4f);
            One("Bark", 0.12f, 0f, "Bark_Normal", 1.2f);
            One("LeavesA", 0.15f, 0f, "Leaves_Normal", 1.2f);
            One("LeavesB", 0.15f, 0f, "Leaves_Normal", 1.2f);
            One("Boulder", 0.15f, 0f, "Grime_Normal", 1f);
            One("Rock", 0.15f, 0f, "Grime_Normal", 1f);
            One("Kicker", 0.2f, 0f, "Grime_Normal", 0.8f);
            One("WinchPost", 0.2f, 0f, "Bark_Normal", 1f);
        }

        // ---------- helpers ----------

        static float Smooth(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }

        /// <summary>A few thin straight scuffs, tiling.</summary>
        static float Scratches(float u, float v)
        {
            float best = 0f;
            for (int i = 0; i < 14; i++)
            {
                float a = GroundTextures.Hash(i, 0, 64, 91) * Mathf.PI, cx = GroundTextures.Hash(i, 1, 64, 91), cy = GroundTextures.Hash(i, 2, 64, 91);
                float len = 0.05f + 0.12f * GroundTextures.Hash(i, 3, 64, 91);
                float dx = Wrap(u - cx), dy = Wrap(v - cy);
                float along = dx * Mathf.Cos(a) + dy * Mathf.Sin(a), across = -dx * Mathf.Sin(a) + dy * Mathf.Cos(a);
                if (Mathf.Abs(along) > len) continue;
                best = Mathf.Max(best, 1f - Smooth(0.0006f, 0.0018f, Mathf.Abs(across)));
            }
            return best;
        }

        static float Wrap(float d) => d - Mathf.Round(d);

        static float[] Height(System.Func<float, float, float> fn)
        {
            var h = new float[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                h[y * Size + x] = fn(x / (float)Size, y / (float)Size);
            return h;
        }

        static Color[] Normals(float[] h, float strength)
        {
            var n = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float l = h[y * Size + (x + Size - 1) % Size], r = h[y * Size + (x + 1) % Size];
                float d = h[((y + Size - 1) % Size) * Size + x], t = h[((y + 1) % Size) * Size + x];
                Vector3 v = new Vector3((l - r) * strength * 20f, (d - t) * strength * 20f, 1f).normalized;
                n[y * Size + x] = new Color(v.x * 0.5f + 0.5f, v.y * 0.5f + 0.5f, v.z * 0.5f + 0.5f, 1f);
            }
            return n;
        }

        static void Save(string name, Color[] px)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes($"{Folder}/{name}.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static void Import(string name, bool normal, bool srgb)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath($"{Folder}/{name}.png");
            if (imp == null) return;
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = srgb;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 4;
            imp.maxTextureSize = Size;
            imp.SaveAndReimport();
        }
    }
}
