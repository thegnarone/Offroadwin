using Offroad.Terrain;
using UnityEngine;

namespace Offroad.Player
{
    /// <summary>Orbit camera around the truck. Mouse/right stick looks around, scroll zooms,
    /// and it swings back behind the truck when you drive and leave the mouse alone.</summary>
    public class ChaseCamera : MonoBehaviour
    {
        public Transform target;
        public Vector3 pivotOffset = new Vector3(0f, 1.6f, 0f);
        public float distance = 9f;
        public float minDistance = 4f, maxDistance = 25f;
        public float pitch = 14f;
        public float returnDelay = 1.5f;
        public float returnSpeed = 2.5f;

        float yaw;
        float idle;
        public bool FreeCursor { get; set; }
        /// <summary>Set by the dev menu: frees the mouse and stops the camera reacting to it.</summary>
        public bool MenuOpen { get; set; }
        /// <summary>A full-screen card is up (the workbench, the start question): the same.</summary>
        public bool PanelOpen { get; set; }
        bool Free => FreeCursor || MenuOpen || PanelOpen;

        [Header("On foot")]
        public Vector3 onFootPivot = new Vector3(0f, 1.5f, 0f);
        public float onFootDistance = 4.5f;

        [Header("Feel")]
        [Tooltip("Extra degrees of view at speed.")]
        public float speedView = 9f;

        Camera cam;
        float restView, shownDistance = -1f;
        Vector3 lastTarget;

        /// <summary>0 to 1: how far round your shoulder the camera is, so you can see what your hands are doing.</summary>
        public float Shoulder { get; private set; }

        Vector3 vehiclePivot;
        float vehicleDistance, vehicleMin;

        void Awake()
        {
            cam = GetComponent<Camera>();
            if (cam != null) restView = cam.fieldOfView;
            vehiclePivot = pivotOffset;
            vehicleDistance = distance;
            vehicleMin = minDistance;
        }

        void Start()
        {
            if (target != null) yaw = target.eulerAngles.y;
        }

        /// <summary>Follow something else: a vehicle, or the player on foot (closer, lower camera).</summary>
        public void Follow(Transform newTarget, bool onFoot)
        {
            target = newTarget;
            if (newTarget != null) lastTarget = newTarget.position;   // changing who we follow is not a teleport
            pivotOffset = onFoot ? onFootPivot : vehiclePivot;
            distance = onFoot ? onFootDistance : vehicleDistance;
            minDistance = onFoot ? 1.5f : vehicleMin;
        }

        /// <summary>Look this way (test pictures).</summary>
        public void Face(float toYaw, float toPitch) { yaw = toYaw; pitch = toPitch; idle = 0f; }

        void LateUpdate()
        {
            if (target == null) return;
            var input = InputReader.Instance;
            Vector2 look = input != null && !Free ? input.Look : Vector2.zero;
            float zoom = input != null && !Free && !Offroad.Salvage.SalvageHands.HoldingSomething ? input.Zoom : 0f;

            Cursor.lockState = Free ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = Free;

            if (look.sqrMagnitude > 0.0001f) { yaw += look.x; pitch = Mathf.Clamp(pitch - look.y, -10f, 70f); idle = 0f; }
            else idle += Time.deltaTime;
            distance = Mathf.Clamp(distance * (1f - zoom), minDistance, maxDistance);

            // Put somewhere else on the map: look the way the truck faces, not the way we were looking before.
            if ((target.position - lastTarget).sqrMagnitude > 900f) { yaw = target.eulerAngles.y; shownDistance = -1f; }
            lastTarget = target.position;

            // Swing back behind the truck while driving.
            var rb = target.GetComponent<Rigidbody>();
            float speed = rb != null ? rb.linearVelocity.magnitude : 0f;
            if (idle > returnDelay && speed > 2f)
            {
                Vector3 vel = rb.linearVelocity; vel.y = 0f;
                float travelYaw = Vector3.Dot(vel, target.forward) >= 0f ? target.eulerAngles.y : target.eulerAngles.y + 180f;
                yaw = Mathf.LerpAngle(yaw, travelYaw, 1f - Mathf.Exp(-returnSpeed * Time.deltaTime));
            }

            // A little wider at speed, so fast feels fast.
            if (cam != null)
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, restView + speedView * Mathf.InverseLerp(6f, 28f, speed), 1f - Mathf.Exp(-2.5f * Time.deltaTime));

            Vector3 pivot = target.position + pivotOffset;
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Shoulder = Mathf.MoveTowards(Shoulder, Offroad.Salvage.SalvageHands.AtABuild ? 1f : 0f, Time.deltaTime * 3f);
            float far = distance;
            if (Shoulder > 0f)
            {
                float s = Shoulder * Shoulder * (3f - 2f * Shoulder);
                Vector3 over = Quaternion.Euler(0f, yaw, 0f) * new Vector3(0.62f, 0.22f, 0f) * s;
                if (Physics.SphereCast(pivot, 0.15f, over.normalized, out RaycastHit side, over.magnitude, ~0, QueryTriggerInteraction.Ignore) && side.transform != target && side.rigidbody == null)
                    over = over.normalized * Mathf.Max(0f, side.distance - 0.05f);
                pivot += over;
                far = Mathf.Lerp(distance, Mathf.Min(distance, 2.7f), s);
            }
            Vector3 wanted = pivot - rot * Vector3.forward * far;

            // Don't go through hills or below the ground.
            Vector3 dir = wanted - pivot;
            float room = dir.magnitude;
            if (Physics.SphereCast(pivot, 0.3f, dir.normalized, out RaycastHit hit, dir.magnitude, ~0, QueryTriggerInteraction.Ignore)
                && (rb != null ? hit.rigidbody != rb : hit.transform != target))
                room = Mathf.Max(hit.distance - 0.1f, 1f);
            // In at once when something is in the way, back out gently: no popping past trees and posts.
            shownDistance = shownDistance < 0f || room < shownDistance ? room : Mathf.Lerp(shownDistance, room, 1f - Mathf.Exp(-5f * Time.deltaTime));
            wanted = pivot + dir.normalized * shownDistance;
            wanted.y = Mathf.Max(wanted.y, DeformableTerrain.HeightAt(wanted) + 0.5f);

            transform.SetPositionAndRotation(wanted, Quaternion.LookRotation(pivot - wanted, Vector3.up));
        }
    }
}
