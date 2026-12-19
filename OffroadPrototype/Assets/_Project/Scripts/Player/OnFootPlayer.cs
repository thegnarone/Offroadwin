using UnityEngine;

namespace Offroad.Player
{
    /// <summary>
    /// The person you play when out of a vehicle: walks, sprints and jumps, moving the way the camera faces.
    /// Uses Unity's CharacterController, which walks up slopes and steps and slides along walls.
    /// The look is a placeholder capsule until there's a real character.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class OnFootPlayer : MonoBehaviour
    {
        /// <summary>Slows you down while carrying something heavy (1 = normal).</summary>
        public static float SpeedScale = 1f;
        /// <summary>The person you see (animated from how you move; its action is set by what you're doing).</summary>
        public PlayerLook Look;
        public float walkSpeed = 4.5f;
        public float sprintSpeed = 8f;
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
            Vector2 stick = input.Move;
            Vector3 fwd = cam != null ? Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized : transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Wish = fwd * stick.y + right * stick.x;
            Vector3 wish = (fwd * stick.y + right * stick.x) * (input.Sprint ? sprintSpeed : walkSpeed) * SpeedScale;

            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
            flat = Vector3.MoveTowards(flat, wish, acceleration * (body.isGrounded ? 1f : 0.3f) * walkSpeed * dt);
            velocity.x = flat.x; velocity.z = flat.z;

            if (body.isGrounded)
            {
                velocity.y = -2f; // keep pressed to the ground on slopes
                if (input.JumpPressed) velocity.y = Mathf.Sqrt(2f * gravity * jumpHeight);
            }
            else velocity.y -= gravity * dt;

            body.Move(velocity * dt);
            if (Look != null) Look.grounded = body.isGrounded;

            if (Face.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(new Vector3(Face.x, 0f, Face.z), Vector3.up), turnSpeed * dt);
            else if (wish.sqrMagnitude > 0.01f)
            {
                Quaternion face = Quaternion.LookRotation(new Vector3(wish.x, 0f, wish.z), Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, face, turnSpeed * dt);
            }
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
            Color overalls = clothes != null && clothes.HasProperty("_BaseColor") ? clothes.GetColor("_BaseColor") : new Color(0.9f, 0.45f, 0.08f);
            p.Look = PlayerLook.Build(go.transform, overalls);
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
