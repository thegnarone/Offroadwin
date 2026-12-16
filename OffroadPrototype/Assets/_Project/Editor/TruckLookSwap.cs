using Offroad.Vehicle;
using UnityEditor;
using UnityEngine;

namespace Offroad.EditorTools
{
    /// <summary>
    /// Puts the fictional pickup model (Art/Vehicles/Pickup/PickupVisual) on the drivable truck prefab in place
    /// of the old box look. The truck's physics, colliders and wheel settings are not touched. Each wheel of
    /// the model goes onto the matching wheel's spinning "Visual" object, and the body uses the red
    /// TruckPaint material so the game can still repaint trucks.
    /// </summary>
    public static class TruckLookSwap
    {
        const string TruckPath = "Assets/_Project/Prefabs/Pickup.prefab";
        const string ModelPath = "Assets/_Project/Art/Vehicles/Pickup/PickupVisual.prefab";
        const string PaintPath = "Assets/_Project/Art/Materials/TruckPaint.mat";

        [MenuItem("Offroad/Put New Pickup Look On Truck")]
        public static void Apply()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var paint = AssetDatabase.LoadAssetAtPath<Material>(PaintPath);
            if (model == null || paint == null) { Debug.LogError("[LookSwap] model or paint material missing"); return; }

            GameObject truck = PrefabUtility.LoadPrefabContents(TruckPath);
            try
            {
                // Old box look.
                var oldBody = truck.transform.Find("Body");
                if (oldBody != null) Object.DestroyImmediate(oldBody.gameObject);

                var look = (GameObject)PrefabUtility.InstantiatePrefab(model, truck.transform);
                PrefabUtility.UnpackPrefabInstance(look, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                look.name = "Body";
                look.transform.localPosition = Vector3.zero;
                look.transform.localRotation = Quaternion.identity;

                foreach (var r in look.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        if (mats[i] != null && mats[i].name == "PickupPaint") mats[i] = paint;
                    r.sharedMaterials = mats;
                }

                // Wheels: model wheel onto each physics wheel's spinning pivot.
                foreach (var w in truck.GetComponentsInChildren<RaycastWheel>(true))
                {
                    var src = look.transform.Find("Wheels/" + w.name);
                    if (src == null || w.visual == null) { Debug.LogError("[LookSwap] no model wheel for " + w.name); continue; }
                    for (int i = w.visual.childCount - 1; i >= 0; i--) Object.DestroyImmediate(w.visual.GetChild(i).gameObject);
                    Quaternion keep = src.localRotation;
                    src.SetParent(w.visual, false);
                    src.localPosition = Vector3.zero;
                    src.localRotation = keep;
                    src.name = "Wheel";
                }
                var empty = look.transform.Find("Wheels");
                if (empty != null && empty.childCount == 0) Object.DestroyImmediate(empty.gameObject);

                PrefabUtility.SaveAsPrefabAsset(truck, TruckPath);
                Debug.Log("[LookSwap] new pickup look is on " + TruckPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(truck);
            }
        }
    }
}
