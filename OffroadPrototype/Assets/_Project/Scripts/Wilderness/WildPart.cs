using Offroad.Salvage;
using UnityEngine;

namespace Offroad.Wilderness
{
    /// <summary>
    /// A loose piece of the wild: which tree or rock it came from and what it is. A falling tree hinges on its stump
    /// until it's well over, and when it lands its branches whip and shed some leaves.
    /// </summary>
    public class WildPart : MonoBehaviour
    {
        public enum Piece { Trunk, Stump, Boulder, Log, Stone }
        public WildThing from;
        public Piece piece;

        LoosePart lp;
        HingeJoint hinge;
        float thudWait, whip, whipTime, born;

        public LoosePart Part => lp != null ? lp : lp = GetComponent<LoosePart>();
        /// <summary>It can be cut up or split where it lies.</summary>
        public bool Cuttable => !from.cut && (piece == Piece.Trunk || piece == Piece.Boulder);
        public bool Falling => hinge != null;

        void Awake() => born = Time.time;

        /// <summary>Tied to the stump along the uncut strip, so it swings over instead of sliding off.</summary>
        public void HingeOn(Vector3 at, Vector3 axis)
        {
            hinge = gameObject.AddComponent<HingeJoint>();
            hinge.anchor = transform.InverseTransformPoint(at);
            hinge.axis = transform.InverseTransformDirection(axis);
        }

        void FixedUpdate()
        {
            if (hinge == null) return;
            // The last of the wood tears when it's most of the way over (or if it has hung up on something).
            float over = Vector3.Angle(transform.up, Vector3.up);
            if (over < 62f && Time.time - born < 9f) return;
            Destroy(hinge);
            hinge = null;
            Offroad.Audio.Sfx.At("crack", transform.position, 0.8f, 0.8f, 6f);
        }

        void Update()
        {
            thudWait -= Time.deltaTime;
            if (whip <= 0f) return;
            // Branches whip and settle after it hits.
            whipTime += Time.deltaTime;
            whip = Mathf.Max(0f, whip - Time.deltaTime * 1.1f * Mathf.Max(whip, 0.15f));
            float a = whip * 3.2f;
            for (int i = 1; i < transform.childCount; i++)
            {
                var c = transform.GetChild(i);
                if (c.name == "Look") c.localRotation = Quaternion.Euler(a * Mathf.Sin(whipTime * 13f), 0f, a * Mathf.Cos(whipTime * 10f));
            }
        }

        void OnCollisionEnter(Collision c)
        {
            float v = c.relativeVelocity.magnitude;
            if (v < 2f || thudWait > 0f || Time.time - born < 0.15f) return;
            thudWait = 0.35f;
            float big = Mathf.Clamp01((Part != null && Part.Body != null ? Part.Body.mass : 50f) / 500f);
            Vector3 at = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            Offroad.Audio.Sfx.At("impact_soft", at, Mathf.Clamp01(v / 8f) * (0.5f + big * 0.5f), 1.1f - big * 0.5f, 4f + 8f * big);
            if (piece != Piece.Trunk || from.kind != WildKind.Tree || v < 3f) return;
            whip = Mathf.Clamp01(v / 9f); whipTime = 0f;
            Color leaf = from.view.name.StartsWith("Golden") ? new Color(0.62f, 0.42f, 0.08f) : Chips.Leaf;
            for (int i = 0; i < 3; i++)
                Chips.Burst(transform.position + transform.up * from.size * (0.45f + 0.2f * i) + Vector3.up * 0.4f, from.dead ? Chips.Wood : leaf, 22, 3.5f);
        }
    }
}
