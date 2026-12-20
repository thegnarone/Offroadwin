using UnityEditor;
using UnityEngine;

namespace Offroad.EditorTools
{
    /// <summary>
    /// Import rules for the player character (Quaternius Universal Base Characters + Universal Animation Library, CC0).
    /// Both use the same humanoid skeleton, so the body and the animations get Unity's Humanoid rig and any clip
    /// plays on any body. Swapping the body later means dropping a new humanoid FBX in Resources/Worker.
    /// </summary>
    public class WorkerImport : AssetPostprocessor
    {
        static bool Ours(string path) => path.Replace('\\', '/').Contains("/Resources/Worker/");

        void OnPreprocessModel()
        {
            if (!Ours(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;   // materials are made in code for HDRP
            mi.importCameras = false;
            mi.importLights = false;
            mi.isReadable = true;   // WorkerLook splits the body mesh into skin and clothes by bone
            if (assetPath.Replace('\\', '/').Contains("/Worker/Hair/"))
            {
                // Hair, beards and brows: skinned to their own copy of the skeleton; WorkerLook swaps in the body's bones.
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                mi.importAnimation = false;
                return;
            }
            bool anims = assetPath.Contains("UAL");
            mi.importAnimation = anims;
        }

        void OnPreprocessAnimation()
        {
            if (!Ours(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            for (int i = 0; i < clips.Length; i++)
            {
                string n = clips[i].name.ToLowerInvariant();
                bool loop = n.Contains("loop") || n.Contains("fixing");
                clips[i].loopTime = loop;
                clips[i].lockRootRotation = true;
                clips[i].lockRootHeightY = true;
                clips[i].lockRootPositionXZ = true;
                clips[i].keepOriginalOrientation = true;
                clips[i].keepOriginalPositionY = true;
                clips[i].keepOriginalPositionXZ = true;
            }
            mi.clipAnimations = clips;
        }

        void OnPreprocessTexture()
        {
            if (!Ours(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            if (assetPath.Contains("Normal")) ti.textureType = TextureImporterType.NormalMap;
            if (assetPath.Contains("Roughness")) ti.sRGBTexture = false;
            ti.maxTextureSize = 2048;
        }
    }
}
