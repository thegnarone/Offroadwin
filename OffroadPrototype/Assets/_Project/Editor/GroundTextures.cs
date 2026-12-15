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
            float pebbles = Pebbles(u, v, 24, 71);
            Color a = new Color(0.36f, 0.27f, 0.18f), b = new Color(0.47f, 0.37f, 0.25f);
            Color c = Color.Lerp(a, b, big) * (0.85f + 0.3f * fine);
            c = Color.Lerp(c, new Color(0.52f, 0.49f, 0.45f), pebbles);
            height = big * 0.3f + fine * 0.3f + pebbles * 0.8f;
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

        // ---------- Tiling noise ----------

        static float Smooth(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }

        static float Fbm(float u, float v, int period, int octaves, int seed)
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

        static float Noise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float a = Hash(x0, y0, period, seed), b = Hash(x0 + 1, y0, period, seed);
            float c = Hash(x0, y0 + 1, period, seed), d = Hash(x0 + 1, y0 + 1, period, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Hash(int x, int y, int period, int seed)
        {
            x = ((x % period) + period) % period; y = ((y % period) + period) % period;
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }

        static float Pebbles(float u, float v, int cells, int seed)
        {
            float x = u * cells, y = v * cells;
            int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
            float best = 10f;
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int gx = cx + i, gy = cy + j;
                float px = gx + Hash(gx, gy, cells, seed), py = gy + Hash(gx, gy, cells, seed + 7);
                float r = 0.18f + 0.2f * Hash(gx, gy, cells, seed + 13);
                float d = Mathf.Sqrt((x - px) * (x - px) + (y - py) * (y - py)) / r;
                best = Mathf.Min(best, d);
            }
            return 1f - Smooth(0.7f, 1f, best);
        }
    }
}
