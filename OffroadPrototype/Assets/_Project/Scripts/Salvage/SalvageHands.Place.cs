using Offroad.Player;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// Aimed placing. While you carry something, look at a spot within reach (a truck bed, a trailer deck, the
    /// grinder hopper, the ground) and the part moves to hover just over it, with a green outline where it
    /// will land. E or left click sets it down there gently. Scroll / d-pad still nudges it up or down,
    /// R (left stick click) turns it a quarter turn. Look at nothing (the sky, too far) and you just hold it.
    /// Heavy things can't be lifted above about chest height.
    /// </summary>
    public partial class SalvageHands
    {
        /// <summary>How far from your body you can set something down.</summary>
        public const float PlaceReach = 3.0f;

        /// <summary>Where the part will land, while aiming at a spot.</summary>
        public bool HasSpot { get; private set; }
        public Vector3 Spot { get; private set; }
        /// <summary>True when the spot you look at is higher than you can lift this part.</summary>
        public bool TooHigh { get; private set; }
        /// <summary>Quarter turns added to how you hold it (R).</summary>
        public int Turns;

        GameObject marker;
        Material markerMat;
        bool primaryWas;
        Vector3 lastTarget;

        /// <summary>Half the height of the carried part the way it's held now.</summary>
        static float HalfHeight(LoosePart lp, Quaternion rot)
        {
            Vector3 e = lp.Extents;
            return Mathf.Abs((rot * Vector3.right).y) * e.x + Mathf.Abs((rot * Vector3.up).y) * e.y + Mathf.Abs((rot * Vector3.forward).y) * e.z;
        }

        /// <summary>One press of the turn key: an eighth of a turn, so a part can sit at an angle, not just square.</summary>
        public const float TurnStep = 45f;
        Vector3 holdRel;
        Quaternion HoldRotation(OnFootPlayer me) => Quaternion.LookRotation(me.transform.forward, Vector3.up) * Quaternion.Euler(0f, Turns * TurnStep, 0f);

        /// <summary>Looks where the camera points for a flat-ish spot to put the carried part on. Called each frame while carrying.</summary>
        void FindSpot(OnFootPlayer me)
        {
            HasSpot = false; TooHigh = false;
            var cam = Camera.main;
            if (cam == null || Carrying == null) return;
            Vector3 body = me.transform.position;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            var hits = Physics.RaycastAll(ray, 12f, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(Carrying.transform) || h.collider.transform.IsChildOf(me.transform)) continue;
                Vector3 point = h.point;
                if (h.normal.y < 0.6f)
                {
                    // A wall: the side of a bed, the hopper's rim. Look just over it for a floor to put it on.
                    Vector3 dir = ray.direction; dir.y = 0f;
                    if (dir.sqrMagnitude < 0.01f) return;
                    if (!FloorBehind(point + dir.normalized * 0.35f, point.y, me, out point)) return;
                }
                Vector3 flat = point - body; flat.y = 0f;
                if (flat.magnitude > PlaceReach) return;
                float maxUp = MaxLiftHeight();
                if (point.y - body.y > maxUp) { TooHigh = true; return; }
                HasSpot = true;
                Spot = point;
                return;
            }
        }

        /// <summary>The first flat surface straight down from above `at`, not far below the wall that was hit.</summary>
        bool FloorBehind(Vector3 at, float wallY, OnFootPlayer me, out Vector3 floor)
        {
            floor = default;
            var hits = Physics.RaycastAll(new Vector3(at.x, wallY + 1.2f, at.z), Vector3.down, 2.4f, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(Carrying.transform) || h.collider.transform.IsChildOf(me.transform)) continue;
                if (h.normal.y < 0.6f) continue;
                if (h.point.y < wallY - 1.0f) return false;
                floor = h.point;
                return true;
            }
            return false;
        }

        /// <summary>How high above your feet you can put the bottom of the part.</summary>
        float MaxLiftHeight() { float m = Carrying != null && Carrying.Spec != null ? Carrying.Spec.massKg : 30f; return Heavy(m) ? 1.0f : 1.6f; }

        /// <summary>Where to hold the part this physics step: over the spot you aim at, or in front of you.</summary>
        Vector3 CarryTarget(OnFootPlayer me, bool heavy, Quaternion rot)
        {
            Vector3 fwd = me.transform.forward;
            // At the grinder or the shelf, looking up lifts it higher, up to over your head (less for heavy things). Anywhere
            // else it stays in your hands: the scroll wheel raises it.
            var view = Camera.main;
            float up = view != null && !snapped && (aimGrinder || aimStow) ? Mathf.Clamp01((view.transform.forward.y - 0.1f) / 0.5f) * (heavy ? 0.45f : 0.95f) : 0f;
            // Held in your hands: between them, its near side against them. Only how high and how far out they are
            // counts (smoothed), so the walk's arm swing doesn't shake it about.
            Vector3 rel = new Vector3(0f, heavy ? 0.6f : 1.05f, 0.35f);
            var hp = me.Look != null ? me.Look.HoldPoint : null;
            if (hp.HasValue) { Vector3 h = me.transform.InverseTransformPoint(hp.Value); rel = new Vector3(0f, Mathf.Clamp(h.y, 0.55f, 1.3f), Mathf.Clamp(h.z, 0.2f, 0.6f)); }
            if (heavy) rel.y = Mathf.Min(rel.y, 0.75f);   // too heavy to hold up at your chest: low, arms straight
            holdRel = holdRel == Vector3.zero ? rel : Vector3.Lerp(holdRel, rel, 0.15f);
            float depth = snapped ? 0.15f + Carrying.Size * 0.3f : Mathf.Min(Carrying.Extents.x, Carrying.Extents.z) * 0.8f + 0.03f;
            Vector3 front = me.transform.TransformPoint(holdRel) + fwd * depth + Vector3.up * Mathf.Max(lift, up);
            if (!HasSpot) return front;
            float half = HalfHeight(Carrying, rot);
            Vector3 over = Spot + Vector3.up * (half + 0.08f + Mathf.Max(0f, lift));
            // Still a way off: carry it high so it clears a bed's side or the hopper's rim on the way.
            Vector3 gap = over - Carrying.Centre; gap.y = 0f;
            if (gap.magnitude > 0.35f) over.y = Mathf.Max(over.y, Mathf.Min(Spot.y + half + 0.45f, me.transform.position.y + MaxLiftHeight() + half));
            return over;
        }

        /// <summary>Called from Update while carrying: rotate, find the spot, place on click.</summary>
        void PlaceUpdate(OnFootPlayer me, InputReader input)
        {
            if (aimCart != null || aimGrinder || aimStow) { HasSpot = false; TooHigh = false; } else FindSpot(me);
            if (input != null && input.TurnPressed) Turns = (Turns + 1) % 8;
            bool click = input != null && input.Primary && !primaryWas;
            primaryWas = input != null && input.Primary;
            UpdateMarker();
            // With a jerry can at a pump or a vehicle, the button pours instead (E still puts it down).
            // A click puts it down only where the marker shows (or into the cart, hopper or shelf you look at): a stray
            // click while you walk about never drops what you hold. E always puts it down.
            if (click && !grabbed && fuelJob == FuelJob.None && (HasSpot || aimCart != null || AtStow || AtGrinder)) LoadOrPutDown();
        }

        /// <summary>Set it down: on the spot, gently, if there is one.</summary>
        void SettleOnSpot(LoosePart lp)
        {
            if (lp == null || lp.Remote || lp.Body == null) return;
            // Not there yet (you clicked as it swung over): finish the move, then let it settle.
            Vector3 gap = lastTarget - lp.Centre; gap.y = 0f;
            if (gap.magnitude > 0.15f || lp.Centre.y < lastTarget.y - 0.3f)
            {
                Vector3 move = lastTarget - lp.Centre;
                lp.Body.position += move;
                lp.transform.position += move;
            }
            lp.Body.linearVelocity = Vector3.zero;
            lp.Body.angularVelocity = Vector3.zero;
        }

        void UpdateMarker()
        {
            bool show = Carrying != null && HasSpot;
            if (!show) { if (marker != null) marker.SetActive(false); return; }
            if (marker == null)
            {
                marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                marker.name = "Place marker";
                Destroy(marker.GetComponent<Collider>());
                var src = Resources.Load<Material>("GarageGhost");
                markerMat = src != null ? new Material(src) : new Material(Shader.Find("HDRP/Unlit"));
                Color c = new Color(0.3f, 1f, 0.4f, 0.5f);
                markerMat.SetColor("_BaseColor", c);
                markerMat.SetColor("_UnlitColor", c);
                if (markerMat.HasProperty("_EmissiveColor")) markerMat.SetColor("_EmissiveColor", new Color(0.3f, 1f, 0.4f) * 800f);
                var r = marker.GetComponent<Renderer>();
                r.sharedMaterial = markerMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            marker.SetActive(true);
            var me = Me;
            Quaternion rot = me != null ? HoldRotation(me) * Quaternion.Inverse(Carrying.CarryPose) : Quaternion.identity;
            Quaternion yaw = Quaternion.Euler(0f, rot.eulerAngles.y, 0f);
            rot = Quaternion.Inverse(yaw) * rot;
            Vector3 e = Carrying.Extents;
            Vector3 foot = new Vector3(
                Mathf.Abs((rot * Vector3.right).x) * e.x + Mathf.Abs((rot * Vector3.up).x) * e.y + Mathf.Abs((rot * Vector3.forward).x) * e.z,
                0f,
                Mathf.Abs((rot * Vector3.right).z) * e.x + Mathf.Abs((rot * Vector3.up).z) * e.y + Mathf.Abs((rot * Vector3.forward).z) * e.z);
            marker.transform.SetPositionAndRotation(Spot + Vector3.up * 0.015f, yaw);
            marker.transform.localScale = new Vector3(Mathf.Max(foot.x * 2f, 0.1f), 0.02f, Mathf.Max(foot.z * 2f, 0.1f));
        }

        void HideMarker() { if (marker != null) marker.SetActive(false); }
    }
}
