using Offroad.Vehicle;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Offroad.EditorTools
{
    /// <summary>
    /// Builds the stand-in pickup prefab from simple shapes, at real full-size half-ton proportions:
    /// 3.68 m wheelbase, 1.72 m track, 815 mm tyres (275/65R18), about 5.9 m long.
    /// The truck's origin is on the ground under the middle of the wheelbase; +Z is forward.
    /// </summary>
    public static class TruckBuilder
    {
        public const string PrefabPath = "Assets/_Project/Prefabs/Pickup.prefab";
        const string MatFolder = "Assets/_Project/Art/Materials";

        const float Wheelbase = 3.68f, Track = 1.72f, TyreRadius = 0.407f, TyreWidth = 0.275f;

        public static GameObject Build()
        {
            System.IO.Directory.CreateDirectory(MatFolder);
            var paint = Mat("TruckPaint", new Color(0.45f, 0.06f, 0.05f), 0.72f, 0.3f);
            var black = Mat("TruckTrim", new Color(0.05f, 0.05f, 0.055f), 0.35f, 0f);
            var chrome = Mat("TruckChrome", new Color(0.7f, 0.7f, 0.72f), 0.85f, 1f);
            var glass = Mat("TruckGlass", new Color(0.04f, 0.06f, 0.08f), 0.95f, 0f);
            var tyre = Mat("Tyre", new Color(0.035f, 0.035f, 0.035f), 0.25f, 0f);
            var rim = Mat("Rim", new Color(0.5f, 0.5f, 0.52f), 0.7f, 1f);
            var lamp = Mat("Headlamp", new Color(0.95f, 0.95f, 0.85f), 0.9f, 0f);
            var tail = Mat("Taillamp", new Color(0.6f, 0.02f, 0.02f), 0.85f, 0f);

            var root = new GameObject("Pickup");
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 2400f;

            // ---- Collision shape (simple boxes; the bed is open so cargo can sit in it later) ----
            var cols = new GameObject("Colliders");
            cols.transform.SetParent(root.transform, false);
            var bodyMat = new PhysicsMaterial("TruckBody") { dynamicFriction = 0.4f, staticFriction = 0.5f };
            Box(cols, "Frame", new Vector3(0, 0.85f, 0f), new Vector3(1.9f, 0.6f, 2.8f), bodyMat);
            Box(cols, "Front", new Vector3(0, 1.05f, 2.2f), new Vector3(2.0f, 0.65f, 1.5f), bodyMat);
            Box(cols, "Cab", new Vector3(0, 1.55f, 0.2f), new Vector3(1.9f, 0.8f, 1.6f), bodyMat);
            Box(cols, "BedFloor", new Vector3(0, 1.0f, -2.15f), new Vector3(2.0f, 0.35f, 1.6f), bodyMat);
            Box(cols, "BedLeft", new Vector3(-0.96f, 1.38f, -1.85f), new Vector3(0.08f, 0.45f, 2.2f), bodyMat);
            Box(cols, "BedRight", new Vector3(0.96f, 1.38f, -1.85f), new Vector3(0.08f, 0.45f, 2.2f), bodyMat);
            Box(cols, "Tailgate", new Vector3(0, 1.38f, -2.92f), new Vector3(2.0f, 0.45f, 0.08f), bodyMat);
            Box(cols, "CabBack", new Vector3(0, 1.38f, -0.72f), new Vector3(2.0f, 0.45f, 0.08f), bodyMat);

            // ---- Looks ----
            var look = new GameObject("Body");
            look.transform.SetParent(root.transform, false);
            // Lower body split around the wheel arches.
            Shape(look, "Rocker", new Vector3(0, 0.88f, 0f), new Vector3(2.0f, 0.62f, 2.85f), paint);
            Shape(look, "FrontArchTop", new Vector3(0, 1.1f, 1.84f), new Vector3(2.02f, 0.2f, 0.95f), paint);
            Shape(look, "RearArchTop", new Vector3(0, 1.1f, -1.84f), new Vector3(2.02f, 0.2f, 0.95f), paint);
            Shape(look, "FrontNose", new Vector3(0, 0.98f, 2.62f), new Vector3(2.0f, 0.62f, 0.62f), paint);
            Shape(look, "RearTail", new Vector3(0, 1.0f, -2.6f), new Vector3(2.0f, 0.55f, 0.62f), paint);
            Shape(look, "Hood", new Vector3(0, 1.3f, 2.0f), new Vector3(1.96f, 0.22f, 1.9f), paint, new Vector3(3f, 0, 0));
            Shape(look, "CabLower", new Vector3(0, 1.3f, 0.2f), new Vector3(2.0f, 0.3f, 1.85f), paint);
            Shape(look, "CabUpper", new Vector3(0, 1.67f, 0.12f), new Vector3(1.86f, 0.46f, 1.55f), glass);
            Shape(look, "Roof", new Vector3(0, 1.93f, 0.05f), new Vector3(1.88f, 0.07f, 1.5f), paint);
            Shape(look, "PillarFL", new Vector3(-0.9f, 1.67f, 0.86f), new Vector3(0.07f, 0.48f, 0.1f), paint, new Vector3(-30f, 0, 0));
            Shape(look, "PillarFR", new Vector3(0.9f, 1.67f, 0.86f), new Vector3(0.07f, 0.48f, 0.1f), paint, new Vector3(-30f, 0, 0));
            Shape(look, "PillarB", new Vector3(0, 1.67f, 0.12f), new Vector3(1.9f, 0.48f, 0.08f), paint);
            Shape(look, "BedSideL", new Vector3(-0.97f, 1.38f, -1.85f), new Vector3(0.07f, 0.48f, 2.2f), paint);
            Shape(look, "BedSideR", new Vector3(0.97f, 1.38f, -1.85f), new Vector3(0.07f, 0.48f, 2.2f), paint);
            Shape(look, "Tailgate", new Vector3(0, 1.38f, -2.93f), new Vector3(2.0f, 0.48f, 0.07f), paint);
            Shape(look, "BedFloor", new Vector3(0, 1.16f, -1.85f), new Vector3(1.86f, 0.04f, 2.2f), black);
            Shape(look, "Grille", new Vector3(0, 1.05f, 2.94f), new Vector3(1.6f, 0.5f, 0.04f), chrome);
            Shape(look, "FrontBumper", new Vector3(0, 0.62f, 2.95f), new Vector3(2.0f, 0.22f, 0.18f), black);
            Shape(look, "RearBumper", new Vector3(0, 0.66f, -2.95f), new Vector3(2.0f, 0.18f, 0.18f), chrome);
            Shape(look, "HeadlampL", new Vector3(-0.78f, 1.12f, 2.94f), new Vector3(0.32f, 0.16f, 0.05f), lamp);
            Shape(look, "HeadlampR", new Vector3(0.78f, 1.12f, 2.94f), new Vector3(0.32f, 0.16f, 0.05f), lamp);
            Shape(look, "TailL", new Vector3(-0.97f, 1.36f, -2.94f), new Vector3(0.07f, 0.38f, 0.06f), tail);
            Shape(look, "TailR", new Vector3(0.97f, 1.36f, -2.94f), new Vector3(0.07f, 0.38f, 0.06f), tail);
            Shape(look, "MirrorL", new Vector3(-1.1f, 1.62f, 0.75f), new Vector3(0.22f, 0.26f, 0.08f), black);
            Shape(look, "MirrorR", new Vector3(1.1f, 1.62f, 0.75f), new Vector3(0.22f, 0.26f, 0.08f), black);
            Shape(look, "FrameRailL", new Vector3(-0.5f, 0.55f, 0f), new Vector3(0.12f, 0.2f, 5.4f), black);
            Shape(look, "FrameRailR", new Vector3(0.5f, 0.55f, 0f), new Vector3(0.12f, 0.2f, 5.4f), black);
            Shape(look, "RearAxle", new Vector3(0, 0.42f, -Wheelbase / 2), new Vector3(Track - 0.3f, 0.12f, 0.12f), black);
            Shape(look, "RearDiff", new Vector3(0, 0.4f, -Wheelbase / 2), new Vector3(0.32f, 0.3f, 0.3f), black);

            // ---- Wheels ----
            var truck = root.AddComponent<PickupTruck>();
            // Mount height = wheel centre at full bump: rest height minus the static sag, plus travel.
            truck.frontLeft = Wheel(root, "WheelFL", new Vector3(-Track / 2, 0.50f, Wheelbase / 2), true, false, tyre, rim, 42000f);
            truck.frontRight = Wheel(root, "WheelFR", new Vector3(Track / 2, 0.50f, Wheelbase / 2), true, false, tyre, rim, 42000f);
            truck.rearLeft = Wheel(root, "WheelRL", new Vector3(-Track / 2, 0.52f, -Wheelbase / 2), false, true, tyre, rim, 36000f);
            truck.rearRight = Wheel(root, "WheelRR", new Vector3(Track / 2, 0.52f, -Wheelbase / 2), false, true, tyre, rim, 36000f);

            System.IO.Directory.CreateDirectory("Assets/_Project/Prefabs");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static RaycastWheel Wheel(GameObject root, string name, Vector3 pos, bool front, bool handbrake,
                                  Material tyreMat, Material rimMat, float spring)
        {
            var mount = new GameObject(name);
            mount.transform.SetParent(root.transform, false);
            mount.transform.localPosition = pos;
            var w = mount.AddComponent<RaycastWheel>();
            w.radius = TyreRadius;
            w.width = TyreWidth;
            w.springRate = spring;
            w.maxBrakeTorque = front ? 3800f : 2400f;
            w.hasHandbrake = handbrake;

            var pivot = new GameObject("Visual");
            pivot.transform.SetParent(mount.transform, false);
            w.visual = pivot.transform;
            float outward = Mathf.Sign(pos.x);
            var t = Shape(pivot, "Tyre", Vector3.zero, new Vector3(TyreRadius * 2f, TyreWidth * 0.5f, TyreRadius * 2f), tyreMat,
                          new Vector3(0, 0, 90f), PrimitiveType.Cylinder);
            Shape(pivot, "Rim", new Vector3(outward * 0.02f, 0, 0), new Vector3(0.48f, TyreWidth * 0.5f + 0.01f, 0.48f), rimMat,
                  new Vector3(0, 0, 90f), PrimitiveType.Cylinder);
            // Lug blocks so you can see the wheel turn.
            for (int i = 0; i < 6; i++)
                Shape(pivot, "Lug" + i, Quaternion.Euler(i * 60f, 0, 0) * new Vector3(outward * 0.15f, 0, 0.16f),
                      new Vector3(0.03f, 0.06f, 0.06f), tyreMat);
            return w;
        }

        static void Box(GameObject parent, string name, Vector3 center, Vector3 size, PhysicsMaterial mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var b = go.AddComponent<BoxCollider>();
            b.center = center; b.size = size; b.sharedMaterial = mat;
        }

        static Transform Shape(GameObject parent, string name, Vector3 pos, Vector3 scale, Material mat,
                               Vector3 euler = default, PrimitiveType type = PrimitiveType.Cube)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos;
            go.transform.localEulerAngles = euler;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        public static Material Mat(string name, Color color, float smoothness, float metallic)
        {
            string path = $"{MatFolder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                System.IO.Directory.CreateDirectory(MatFolder);
                m = new Material(Shader.Find("HDRP/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
