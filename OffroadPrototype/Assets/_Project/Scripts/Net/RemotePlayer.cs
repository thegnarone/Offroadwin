using Offroad.Vehicle;
using UnityEngine;

namespace Offroad.Net
{
    /// <summary>Another player as seen on this PC: a person when they're on foot, a name over their truck when driving.</summary>
    public class RemotePlayer : MonoBehaviour
    {
        public int Id { get; private set; }
        public bool OnFoot { get; private set; } = true;
        public string Label => $"Player {Id + 1}";
        /// <summary>Where the name tag goes: over their head, or over the truck they drive.</summary>
        public Vector3 LabelPoint => OnFoot || truck == null ? transform.position + Vector3.up * 2.2f : truck.transform.position + Vector3.up * 2.6f;

        PickupTruck truck;
        Vector3 target;
        float targetYaw;
        GameObject look;

        static readonly Color[] Colours =
        {
            new Color(0.9f, 0.45f, 0.08f), new Color(0.2f, 0.55f, 0.95f),
            new Color(0.35f, 0.8f, 0.3f), new Color(0.9f, 0.25f, 0.6f),
        };

        public static Color ColourOf(int id) => Colours[((id % Colours.Length) + Colours.Length) % Colours.Length];

        public static RemotePlayer Create(int id)
        {
            var go = new GameObject($"Player {id + 1} (remote)");
            var p = go.AddComponent<RemotePlayer>();
            p.Id = id;
            p.look = new GameObject("Look");
            p.look.transform.SetParent(go.transform, false);
            var clothes = Material(ColourOf(id));
            var skin = Material(new Color(0.85f, 0.66f, 0.52f));
            Part(p.look, PrimitiveType.Capsule, new Vector3(0f, 0.75f, 0f), new Vector3(0.6f, 0.62f, 0.45f), clothes);
            Part(p.look, PrimitiveType.Sphere, new Vector3(0f, 1.58f, 0f), new Vector3(0.32f, 0.36f, 0.32f), skin);
            Part(p.look, PrimitiveType.Cube, new Vector3(0f, 1.62f, 0.15f), new Vector3(0.22f, 0.08f, 0.08f), clothes);
            return p;
        }

        static Material Material(Color c)
        {
            var shader = Shader.Find("HDRP/Lit");
            if (shader == null) return null;
            var m = new Material(shader);
            m.SetColor("_BaseColor", c);
            return m;
        }

        static void Part(GameObject parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
        {
            var g = GameObject.CreatePrimitive(type);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent.transform, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            if (mat != null) g.GetComponent<Renderer>().sharedMaterial = mat;
        }

        bool placed;

        public void Receive(in PlayerStateMsg msg, PickupTruck driving)
        {
            OnFoot = msg.OnFoot;
            truck = driving;
            target = msg.Position;
            targetYaw = msg.Yaw;
            if (!placed || !OnFoot) { transform.SetPositionAndRotation(target, Quaternion.Euler(0f, targetYaw, 0f)); placed = true; }
            look.SetActive(OnFoot);
        }

        void Update()
        {
            if (!OnFoot) return;
            // Updates come 20 times a second: glide between them.
            float k = 1f - Mathf.Exp(-15f * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, target, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, targetYaw, 0f), k);
        }
    }
}
