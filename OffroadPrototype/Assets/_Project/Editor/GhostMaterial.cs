using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Offroad.EditorTools
{
    /// <summary>
    /// Makes the see-through material the garage draws part previews ("ghosts") with, as a saved asset in
    /// Resources, so the game build keeps the shader settings it needs. Runs by itself when Unity loads.
    /// </summary>
    static class GhostMaterial
    {
        const string Path = "Assets/_Project/Resources/GarageGhost.mat";

        [InitializeOnLoadMethod]
        static void Ensure() => EditorApplication.delayCall += Make;

        static void Make()
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(Path) != null) return;
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) return;
            var m = new Material(sh) { name = "GarageGhost" };
            var c = new Color(0.35f, 0.85f, 1f, 0.35f);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", 0.2f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SurfaceType", 1f);   // transparent
            m.SetFloat("_BlendMode", 0f);     // alpha
            m.SetFloat("_EnableFogOnTransparent", 0f);
            m.SetFloat("_DoubleSidedEnable", 1f);
            m.SetColor("_EmissiveColor", new Color(c.r, c.g, c.b) * 0.5f);
            HDMaterial.ValidateMaterial(m);
            AssetDatabase.CreateAsset(m, Path);
            AssetDatabase.SaveAssets();
            Debug.Log("[Garage] made " + Path);
        }
    }
}
