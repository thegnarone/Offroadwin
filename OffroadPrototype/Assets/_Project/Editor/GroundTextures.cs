using System.IO;
using UnityEditor;
using UnityEngine;

namespace Offroad.EditorTools
{
    /// <summary>
    /// Makes stand-in ground textures (grass, dirt, mud) from tiling noise: colour + normal map.
    /// Good enough to read the ground while tuning; real photo-scanned textures replace them later.
    /// </summary>
    public static class GroundTextures
    {
        public const string Folder = "Assets/_Project/Art/Ground";
        const int Size = 1024;

        public static void GenerateAll()
        {
            Directory.CreateDirectory(Folder);
            Make("Grass", GrassColor, 1.2f);
            Make("Dirt", DirtColor, 2.2f);
            Make("Mud", MudColor, 0.8f);
            AssetDatabase.Refresh();
            foreach (var n in new[] { "Grass", "Dirt", "Mud" })
            {
                SetImport($"{Folder}/{n}_Albedo.png", false);
                SetImport($"{Folder}/{n}_Normal.png", true);
            }
        }

        /// <summary>Makes the extra sandbox surfaces (gravel, pavement, sand, rock, snow) if they are not there yet.</summary>
        public static void GenerateSandboxSet()
        {
            Directory.CreateDirectory(Folder);
            var made = new System.Collections.Generic.List<string>();
            void One(string n, ColorFn fn, float bump) { if (File.Exists($"{Folder}/{n}_Albedo.png")) return; Make(n, fn, bump); made.Add(n); }
            One("Gravel", GravelColor, 2.6f);
            One("Pavement", PavementColor, 0.6f);
            One("Sand", SandColor, 0.9f);
            One("Rock", RockColor, 2.4f);
            One("Snow", SnowColor, 0.5f);
            AssetDatabase.Refresh();
            foreach (var n in made)
            {
                SetImport($"{Folder}/{n}_Albedo.png", false);
                SetImport($"{Folder}/{n}_Normal.png", true);
            }
        }

        /// <summary>Makes all the ground textures again from the code above.</summary>
        public static void Remake()
        {
            foreach (var n in new[] { "Gravel", "Pavement", "Sand", "Rock", "Snow" }) File.Delete($"{Folder}/{n}_Albedo.png");
            GenerateAll();
            GenerateSandboxSet();
        }

        delegate Color ColorFn(float u, float v, out float height);

        static void Make(string name, ColorFn fn, float bumpStrength)
        {
            var col = new Color[Size * Size];
            var h = new float[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                col[y * Size + x] = fn(u, v, out h[y * Size + x]);
            }
            var nrm = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float l = h[y * Size + (x + Size - 1) % Size], r = h[y * Size + (x + 1) % Size];
                float d = h[((y + Size - 1) % Size) * Size + x], t = h[((y + 1) % Size) * Size + x];
                Vector3 n = new Vector3((l - r) * bumpStrength * 40f, (d - t) * bumpStrength * 40f, 1f).normalized;
                nrm[y * Size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
            Save($"{Folder}/{name}_Albedo.png", col);
            Save($"{Folder}/{name}_Normal.png", nrm);
        }

        static void Save(string path, Color[] px)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static void SetImport(string path, bool normal)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            if (imp == null) return;
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !normal;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 8;
            imp.maxTextureSize = Size;
            imp.SaveAndReimport();
        }

        // ---------- Surfaces ----------

        static Color GrassColor(float u, float v, out float height)
        {
            float big = Fbm(u, v, 4, 5, 11);
            float mid = Fbm(u, v, 16, 4, 23);
            float blades = Fbm(u * 1f, v * 1f, 128, 2, 37);
            float soil = Smooth(0.62f, 0.75f, Fbm(u, v, 8, 4, 41));
            Color green = Color.Lerp(new Color(0.20f, 0.27f, 0.09f), new Color(0.33f, 0.38f, 0.14f), big);
            Color dry = new Color(0.42f, 0.38f, 0.22f);
            Color c = Color.Lerp(green, dry, Smooth(0.55f, 0.8f, mid) * 0.6f);
            c = Color.Lerp(c, new Color(0.26f, 0.20f, 0.13f), soil * 0.7f);
            c *= 0.75f + 0.5f * blades;
            height = blades * 0.6f + mid * 0.4f - soil * 0.3f;
            return c;
        }

        static Color DirtColor(float u, float v, out float height)
        {
            float big = Fbm(u, v, 4, 5, 51);
            float fine = Fbm(u, v, 64, 3, 67);
            float pebbles = Mathf.Max(Pebbles(u, v, 30, 71) * 0.8f, Pebbles(u, v, 90, 73) * 0.5f);
            Color a = new Color(0.36f, 0.27f, 0.18f), b = new Color(0.47f, 0.37f, 0.25f);
            Color c = Color.Lerp(a, b, big) * (0.85f + 0.3f * fine);
            c = Color.Lerp(c, Color.Lerp(new Color(0.40f, 0.35f, 0.29f), new Color(0.52f, 0.48f, 0.42f), fine), pebbles);
            height = big * 0.3f + fine * 0.45f + pebbles * 0.35f;
            return c;
        }

        static Color MudColor(float u, float v, out float height)
        {
            float big = Fbm(u, v, 3, 5, 83);
            float fine = Fbm(u, v, 32, 3, 97);
            float wet = Smooth(0.5f, 0.7f, Fbm(u, v, 6, 4, 101));
            Color c = Color.Lerp(new Color(0.22f, 0.16f, 0.10f), new Color(0.30f, 0.23f, 0.15f), big);
            c = Color.Lerp(c, new Color(0.12f, 0.09f, 0.06f), wet * 0.8f) * (0.9f + 0.2f * fine);
            height = big * 0.5f + fine * 0.3f - wet * 0.5f;
            return c;
        }

        static Color GravelColor(float u, float v, out float height)
        {
            float big = Fbm(u, v, 4, 4, 151);
            float stones = Pebbles(u, v, 90, 157);
            float small = Pebbles(u, v, 200, 163);
            float tone = Fbm(u, v, 128, 2, 167);
            Color baseCol = Color.Lerp(new Color(0.40f, 0.37f, 0.33f), new Color(0.52f, 0.49f, 0.44f), big);
            Color c = Color.Lerp(baseCol * 0.8f, new Color(0.58f, 0.56f, 0.52f) * (0.8f + 0.4f * tone), Mathf.Max(stones, small * 0.7f));
            height = stones * 0.9f + small * 0.5f + big * 0.2f;
            return c;
        }

        static Color PavementColor(float u, float v, out float height)
        {
            float big = Fbm(u, v, 3, 4, 171);
            float grain = Fbm(u, v, 256, 2, 173);
            float chips = Pebbles(u, v, 160, 179);
            Color c = Color.Lerp(new Color(0.16f, 0.16f, 0.17f), new Color(0.24f, 0.24f, 0.24f), big) * (0.85f + 0.3f * grain);
            c = Color.Lerp(c, new Color(0.36f, 0.35f, 0.34f), chips * 0.6f);
            height = grain * 0.4f + chips * 0.4f;
            return c;
        }

        static Color SandColor(float u, float v, out float height)
        {
            float big = Fbm(u, v, 3, 4, 181);
            float ripples = 0.5f + 0.5f * Mathf.Sin((v * 22f + Fbm(u, v, 4, 3, 187) * 3f) * Mathf.PI * 2f);
            float grain = Fbm(u, v, 256, 2, 191);
            Color c = Color.Lerp(new Color(0.62f, 0.52f, 0.36f), new Color(0.74f, 0.64f, 0.46f), big) * (0.9f + 0.15f * grain + 0.03f * ripples);
            height = ripples * 0.16f * Smooth(0.35f, 0.65f, big) + grain * 0.25f;
            return c;
        }

        static Color RockColor(float u, float v, out float height)
        {
            // Weathered stone: broken faces at several sizes, dark cracks between them, pale lichen and fine grain.
            float wu = u + (Fbm(u, v, 6, 3, 301) - 0.5f) * 0.12f, wv = v + (Fbm(u, v, 6, 3, 302) - 0.5f) * 0.12f;
            float big = Fbm(u, v, 4, 4, 303), fine = Fbm(u, v, 64, 3, 304), layers = Fbm(wu, wv, 10, 4, 305);
            float crackA = Smooth(0f, 0.05f, Mathf.Abs(Fbm(wu, wv, 5, 4, 306) - 0.5f)), crackB = Smooth(0f, 0.035f, Mathf.Abs(Fbm(wu, wv, 14, 3, 307) - 0.5f));
            float crack = Mathf.Min(0.35f + 0.65f * crackA, 0.5f + 0.5f * crackB);
            height = layers * 0.5f + fine * 0.22f + crack * 0.3f;
            var c = Color.Lerp(new Color(0.33f, 0.31f, 0.28f), new Color(0.52f, 0.49f, 0.45f), Smooth(0.3f, 0.7f, big * 0.5f + layers * 0.5f));
            c = Color.Lerp(c, new Color(0.46f, 0.38f, 0.28f), Smooth(0.56f, 0.72f, Fbm(u, v, 7, 4, 308)) * 0.45f);   // rusty stain
            c = Color.Lerp(c, new Color(0.57f, 0.58f, 0.50f), Smooth(0.6f, 0.68f, Fbm(u, v, 18, 4, 309)) * 0.5f);    // lichen
            c *= (0.8f + 0.4f * fine) * Mathf.Lerp(0.5f, 1f, crack);
            c.a = 1f;
            return c;
        }

        static Color SnowColor(float u, float v, out float height)
        {
            float big = Fbm(u, v, 3, 4, 211);
            float fine = Fbm(u, v, 128, 2, 223);
            Color c = Color.Lerp(new Color(0.80f, 0.83f, 0.88f), new Color(0.93f, 0.94f, 0.96f), big) * (0.95f + 0.07f * fine);
            height = big * 0.5f + fine * 0.2f;
            return c;
        }

        // ---------- Tiling noise ----------

        static float Smooth(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }

        internal static float Fbm(float u, float v, int period, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += Noise(u * period, v * period, period, seed + o * 131) * amp;
                norm += amp;
                amp *= 0.5f; period *= 2;
            }
            return sum / norm;
        }

        internal static float Noise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float a = Hash(x0, y0, period, seed), b = Hash(x0 + 1, y0, period, seed);
            float c = Hash(x0, y0 + 1, period, seed), d = Hash(x0 + 1, y0 + 1, period, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        internal static float Hash(int x, int y, int period, int seed)
        {
            x = ((x % period) + period) % period; y = ((y % period) + period) % period;
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }

        static float Pebbles(float u, float v, int cells, int seed)
        {
            float x = u * cells + (Fbm(u, v, cells, 2, seed + 31) - 0.5f) * 0.9f, y = v * cells + (Fbm(u, v, cells, 2, seed + 37) - 0.5f) * 0.9f;   // uneven outlines
            int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
            float best = 10f;
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int gx = cx + i, gy = cy + j;
                float px = gx + Hash(gx, gy, cells, seed), py = gy + Hash(gx, gy, cells, seed + 7);
                float r = 0.06f + 0.36f * Mathf.Pow(Hash(gx, gy, cells, seed + 13), 2.2f);           // many small, few big
                float d = Mathf.Sqrt((x - px) * (x - px) + (y - py) * (y - py)) / r;
                best = Mathf.Min(best, d);
            }
            return 1f - Smooth(0.7f, 1f, best);
        }
    }
}
