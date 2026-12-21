using UnityEngine;

namespace Offroad.Player
{
    /// <summary>
    /// The person you play when out of a vehicle: walks, sprints and jumps, moving the way the camera faces.
    /// Uses Unity's CharacterController, which walks up slopes and steps and slides along walls.
    /// Who you look like is picked in <see cref="CharacterPicker"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class OnFootPlayer : MonoBehaviour
    {
        /// <summary>Slows you down while carrying something heavy (1 = normal).</summary>
        public static float SpeedScale = 1f;
        /// <summary>Set while Shift means something else (placing a part freely): no running off.</summary>
        public static bool NoSprint;
        /// <summary>The person you see (animated from how you move; its action is set by what you're doing).</summary>
        public PlayerLook Look;
        [Tooltip("A brisk walk; the body walks, it doesn't jog.")]
        public float walkSpeed = 2.8f;
        [Tooltip("A run (shift or the stick click).")]
        public float sprintSpeed = 5.6f;
        [Tooltip("How high a jump goes, metres.")]
        public float jumpHeight = 1.1f;
        public float gravity = 22f;
        [Tooltip("How quickly you reach full speed (higher = snappier).")]
        public float acceleration = 12f;
        public float turnSpeed = 720f;

        CharacterController body;
        Vector3 velocity;
        Transform cam;

        public float Speed => new Vector2(velocity.x, velocity.z).magnitude;

        void Awake()
        {
            body = GetComponent<CharacterController>();
        }

        /// <summary>Hands on something you push: you face it, not the way you walk. Zero when you're free.</summary>
        public static Vector3 Face;
        /// <summary>The way you're asking to walk, flat, length 0 to 1.</summary>
        public Vector3 Wish { get; private set; }

        /// <summary>Put the player somewhere (used when climbing out of a vehicle).</summary>
        public void Teleport(Vector3 position, float yaw)
        {
            body.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            body.enabled = true;
            velocity = Vector3.zero;
        }

        void Update()
        {
            var input = InputReader.Instance;
            if (input == null) return;
            if (cam == null && Camera.main != null) cam = Camera.main.transform;
            float dt = Time.deltaTime;

            // Move relative to where the camera looks.
            Vector2 stick = CharacterPicker.IsOpen ? Vector2.zero : input.Move;
            Vector3 fwd = cam != null ? Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized : transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Wish = fwd * stick.y + right * stick.x;
            Vector3 wish = (fwd * stick.y + right * stick.x) * (input.Sprint && !NoSprint ? sprintSpeed : walkSpeed) * SpeedScale;

            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
            flat = Vector3.MoveTowards(flat, wish, acceleration * (body.isGrounded ? 1f : 0.3f) * walkSpeed * dt);
            velocity.x = flat.x; velocity.z = flat.z;

            if (body.isGrounded)
            {
                velocity.y = -2f; // keep pressed to the ground on slopes
                if (input.JumpPressed && !CharacterPicker.IsOpen) velocity.y = Mathf.Sqrt(2f * gravity * jumpHeight);
            }
            else velocity.y -= gravity * dt;

            body.Move(velocity * dt);
            if (Look != null) Look.grounded = body.isGrounded;

            if (CharacterPicker.IsOpen && cam != null)
            {
                // Picking who you are: turn to face the camera so you can see them.
                Vector3 toCam = cam.position - transform.position; toCam.y = 0f;
                if (toCam.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(toCam), 360f * dt);
            }
            else             if (Face.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(new Vector3(Face.x, 0f, Face.z), Vector3.up), turnSpeed * dt);
            else if (wish.sqrMagnitude > 0.01f)
            {
                Quaternion face = Quaternion.LookRotation(new Vector3(wish.x, 0f, wish.z), Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, face, turnSpeed * dt);
            }
        }

        /// <summary>Swap who you look like (from the picker). Everything that uses the look finds the new one through <see cref="Look"/>.</summary>
        public void SetOutfit(int outfit)
        {
            var old = Look;
            var keep = old != null ? old.action : PlayerLook.Action.None;
            if (old != null) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
            Look = PlayerLook.Build(transform, outfit);
            if (Look != null) Look.action = keep;
        }

        /// <summary>Build a player with a placeholder look. Used at start-up so scenes don't need one placed.</summary>
        public static OnFootPlayer Create(Material skin, Material clothes)
        {
            var go = new GameObject("Player");
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.slopeLimit = 50f;
            cc.stepOffset = 0.4f;

            var p = go.AddComponent<OnFootPlayer>();
            go.AddComponent<CharacterPicker>();
            p.Look = PlayerLook.Build(go.transform, Outfits.Mine);
            return p;
        }

        static void Part(GameObject parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
        {
            var p = GameObject.CreatePrimitive(type);
            Destroy(p.GetComponent<Collider>());
            p.transform.SetParent(parent.transform, false);
            p.transform.localPosition = pos;
            p.transform.localScale = scale;
            if (mat != null) p.GetComponent<Renderer>().sharedMaterial = mat;
        }
    }
}
