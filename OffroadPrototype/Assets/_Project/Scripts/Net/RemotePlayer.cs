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
        Offroad.Player.PlayerLook person;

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
        int outfit = -1;

        public void Receive(in PlayerStateMsg msg, PickupTruck driving)
        {
            OnFoot = msg.OnFoot;
            truck = driving;
            target = msg.Position;
            targetYaw = msg.Yaw;
            if (!placed || !OnFoot) { transform.SetPositionAndRotation(target, Quaternion.Euler(0f, targetYaw, 0f)); placed = true; }
            if (person == null || outfit != msg.Outfit)
            {
                // Built on the first update, and again if they pick someone else.
                if (person != null) Destroy(person.gameObject);
                outfit = msg.Outfit;
                person = Offroad.Player.PlayerLook.Build(look.transform, outfit);
            }
            look.SetActive(OnFoot);
            if (person != null) { person.action = (Offroad.Player.PlayerLook.Action)msg.Action; person.grounded = msg.Grounded; }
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
