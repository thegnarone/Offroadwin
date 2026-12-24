using System.IO;
using UnityEditor;
using UnityEngine;

namespace Offroad.EditorTools
{
    /// <summary>
    /// Sets up the ground photos in Art/Ground/Photo (see SOURCES.txt there): import settings, HDRP mask maps
    /// (shade and smoothness) made from the downloaded "arm" pictures, and the paint layers pointed at them. Rock keeps the
    /// coded picture: the photo stretched badly down the cliffs.
    /// </summary>
    static class GroundPhotos
    {
        public const string Folder = "Assets/_Project/Art/Ground/Photo";
        public const string LeavesLayer = "Assets/_Project/Resources/Nature/Layer_Leaves.terrainlayer";

        [MenuItem("Offroad/Set Up Ground Photos")]
        public static void Make()
        {
            string originals = System.Environment.GetEnvironmentVariable("OFFROAD_PHOTOS");
            if (string.IsNullOrEmpty(originals)) originals = Path.GetFullPath(Path.Combine(Application.dataPath, "../../downloads/polyhaven_ground"));
            var sets = new (string name, string id)[]
            {
                ("Grass", "grass_ground"), ("Dirt", "dirt_aerial_03"), ("Mud", "brown_mud_03"), ("Gravel", "ganges_river_pebbles"),
                ("Sand", "aerial_sand"), ("Snow", "snow_02"), ("Leaves", "forest_leaves_04"),
            };
            foreach (var (name, id) in sets)
            {
                string arm = $"{originals}/{id}_arm_2k.jpg", mask = $"{Folder}/{name}_Mask.png";
                if (File.Exists(arm) && !File.Exists(mask)) MakeMask(arm, mask);
            }
            AssetDatabase.Refresh();
            foreach (var (name, _) in sets)
            {
                Import($"{Folder}/{name}_Albedo.jpg", TextureImporterType.Default, true);
                Import($"{Folder}/{name}_Normal.jpg", TextureImporterType.NormalMap, false);
                Import($"{Folder}/{name}_Mask.png", TextureImporterType.Default, false);
            }
            foreach (var n in new[] { "Grass", "Dirt", "Mud", "Gravel", "Sand", "Snow" }) Apply($"Assets/_Project/Map/Layer_{n}.terrainlayer", n);
            if (AssetDatabase.LoadAssetAtPath<TerrainLayer>(LeavesLayer) == null) AssetDatabase.CreateAsset(new TerrainLayer(), LeavesLayer);
            Apply(LeavesLayer, "Leaves");
            MapBuilder.TerrainMaterial();
            AssetDatabase.SaveAssets();
            Debug.Log("[Nature] ground photos set up");
        }

        static void Apply(string path, string name)
        {
            var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (l == null || !Use(l, name)) { Debug.LogError("[Nature] no photo layer for " + name); return; }
            EditorUtility.SetDirty(l);
        }

        /// <summary>Points a paint layer at its photo, if there is one.</summary>
        public static bool Use(TerrainLayer l, string name)
        {
            Texture2D T(string f) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/{name}_{f}");
            var albedo = T("Albedo.jpg");
            if (albedo == null) return false;
            l.diffuseTexture = albedo;
            l.normalMapTexture = T("Normal.jpg");
            l.maskMapTexture = T("Mask.png");
            l.smoothnessSource = TerrainLayerSmoothnessSource.ConstantOnly;
            l.metallic = 0f;
            l.normalScale = 1f;
            // How many metres one photo covers, its tint, and how shiny its smoothest spots may get.
            var (metres, tint, shine) = name switch
            {
                "Grass" => (9f, new Vector4(0.7f, 1.12f, 0.6f, 1f), 0.25f),
                "Dirt" => (8f, new Vector4(1.02f, 0.98f, 0.90f, 1f), 0.2f),     // dry: pale and dusty
                "Mud" => (4f, new Vector4(0.72f, 0.62f, 0.52f, 1f), 0.9f),      // wet: dark and glossy
                "Gravel" => (1.6f, new Vector4(0.92f, 0.90f, 0.86f, 1f), 0.25f),
                "Sand" => (9f, new Vector4(1.12f, 1.1f, 0.84f, 1f), 0.2f),
                "Snow" => (7f, new Vector4(1.15f, 1.17f, 1.2f, 1f), 0.5f),
                _ => (4f, new Vector4(0.8f, 0.8f, 0.8f, 1f), 0.25f),
            };
            l.tileSize = new Vector2(metres, metres);
            l.diffuseRemapMin = Vector4.zero;
            l.diffuseRemapMax = tint;
            // Wet ground has a sheen all over, not just on its smoothest spots.
            l.maskMapRemapMin = new Vector4(0f, 0f, 0f, name == "Mud" ? 0.4f : 0f);
            l.maskMapRemapMax = new Vector4(0f, 1f, 1f, shine);
            l.smoothness = shine * 0.5f;
            return true;
        }

        static Texture2D Load(string path, bool linear)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGB24, false, linear);
            t.LoadImage(File.ReadAllBytes(path));
            return t;
        }

        /// <summary>arm (shade, rough, metal) to HDRP's mask (metal, shade, detail, smooth), at half size.</summary>
        static void MakeMask(string from, string to)
        {
            var a = Load(from, true);
            int w = a.width, n = w / 2;
            var p = a.GetPixels32();
            var o = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * 2 * w + x * 2;
                Color32 c0 = p[i], c1 = p[i + 1], c2 = p[i + w], c3 = p[i + w + 1];
                o[y * n + x] = new Color32(0, (byte)((c0.r + c1.r + c2.r + c3.r) / 4), 128, (byte)(255 - (c0.g + c1.g + c2.g + c3.g) / 4));
            }
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
            t.SetPixels32(o);
            File.WriteAllBytes(to, t.EncodeToPNG());
            Object.DestroyImmediate(a); Object.DestroyImmediate(t);
        }

        static void Import(string path, TextureImporterType type, bool colour)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter imp) { Debug.LogError("[Nature] missing " + path); return; }
            imp.textureType = type;
            imp.sRGBTexture = colour;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 8;
            imp.maxTextureSize = 2048;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
        }
    }
}
