using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Offroad.EditorTools
{
    /// <summary>
    /// One-click (or command line) HDRP setup: does what the HDRP Wizard's "Fix All" does for this project.
    /// Run from the menu Offroad > Setup > Configure HDRP, or with -executeMethod Offroad.EditorTools.ProjectSetup.ConfigureHdrp
    /// </summary>
    public static class ProjectSetup
    {
        const string AssetPath = "Assets/_Project/Settings/HDRP Pipeline.asset";

        [MenuItem("Offroad/Setup/Configure HDRP")]
        public static void ConfigureHdrp()
        {
            var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
                AssetDatabase.CreateAsset(asset, AssetPath);
            }
            GraphicsSettings.defaultRenderPipeline = asset;

            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = null; // every quality level uses the default HDRP asset
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowmaskMode = ShadowmaskMode.DistanceShadowmask;
            }
            QualitySettings.SetQualityLevel(current, false);

            PlayerSettings.colorSpace = ColorSpace.Linear;

            // HDRP's global settings and default volume profile (internal helpers, same as the Wizard uses).
            var hdrpRuntime = typeof(HDRenderPipelineAsset).Assembly;
            Invoke(hdrpRuntime, "UnityEngine.Rendering.HighDefinition.HDRenderPipelineGlobalSettings", "Ensure", new object[] { true });
            Invoke(hdrpRuntime, "UnityEngine.Rendering.HighDefinition.VolumeUtils", "EnsureDefaultVolumeProfile", null);

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            Debug.Log("[Offroad] HDRP configured: " + AssetPath);
        }

        static void Invoke(Assembly asm, string typeName, string method, object[] args)
        {
            var type = asm.GetType(typeName);
            var m = type?.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                         .FirstOrDefault(x => x.Name == method && x.GetParameters().Length == (args?.Length ?? 0));
            if (m == null) { Debug.LogWarning($"[Offroad] Could not find {typeName}.{method}; run Window > Rendering > HDRP Wizard > Fix All instead."); return; }
            try { m.Invoke(null, args); }
            catch (Exception e) { Debug.LogWarning($"[Offroad] {typeName}.{method} failed: {e.InnerException?.Message ?? e.Message}"); }
        }
    }
}
