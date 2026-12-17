using UnityEngine;

namespace Offroad.Player
{
    /// <summary>
    /// A placeholder person (until real models): a smooth grey mannequin in coloured overalls, with human
    /// proportions (1.75 m), built from capsules on a jointed skeleton and animated in code. It walks, runs,
    /// jumps, carries things in front of it, and crouches to work a wrench, so other players can see what
    /// you're doing. Moves on its own from how its root moves; set <see cref="action"/> for the rest.
    /// </summary>
    public class Mannequin : MonoBehaviour
    {
        public enum Action : byte { None, Carry, Work }

        public Action action;
        /// <summary>Set false while in the air (the legs tuck up).</summary>
        public bool grounded = true;

        Transform hips, spine, neck, head;
        Transform shoulderL, shoulderR, elbowL, elbowR, wristL, wristR;
        Transform hipL, hipR, kneeL, kneeR, ankleL, ankleR;
        Vector3 lastPos;
        float speed, phase, crouch, carry, work;
        bool started;

        const float HipHeight = 0.93f, Thigh = 0.44f, Shin = 0.43f, UpperArm = 0.3f, Forearm = 0.27f;

        /// <summary>Make a mannequin under `parent` (its feet at the parent's origin, facing +Z).</summary>
        public static Mannequin Build(Transform parent, Color overalls)
        {
            var root = new GameObject("Mannequin");
            root.transform.SetParent(parent, false);
            var m = root.AddComponent<Mannequin>();
            var skin = Mat(new Color(0.72f, 0.72f, 0.74f), 0.45f);       // smooth grey, like a shop mannequin
            var cloth = Mat(overalls, 0.15f);
            var boot = Mat(new Color(0.16f, 0.13f, 0.11f), 0.2f);
            var belt = Mat(new Color(0.1f, 0.1f, 0.1f), 0.3f);

            m.hips = Joint(root.transform, "Hips", new Vector3(0f, HipHeight, 0f));
            Seg(m.hips, PrimitiveType.Capsule, new Vector3(0f, 0.02f, 0f), new Vector3(0.34f, 0.12f, 0.22f), cloth);   // pelvis
            Seg(m.hips, PrimitiveType.Cube, new Vector3(0f, 0.1f, 0f), new Vector3(0.33f, 0.05f, 0.21f), belt);         // belt
            m.spine = Joint(m.hips, "Spine", new Vector3(0f, 0.1f, 0f));
            Seg(m.spine, PrimitiveType.Capsule, new Vector3(0f, 0.24f, 0f), new Vector3(0.36f, 0.27f, 0.22f), cloth);   // torso
            m.neck = Joint(m.spine, "Neck", new Vector3(0f, 0.46f, 0f));
            Seg(m.neck, PrimitiveType.Capsule, new Vector3(0f, 0.04f, 0f), new Vector3(0.1f, 0.07f, 0.1f), skin);
            m.head = Joint(m.neck, "Head", new Vector3(0f, 0.1f, 0f));
            Seg(m.head, PrimitiveType.Sphere, new Vector3(0f, 0.1f, 0.01f), new Vector3(0.19f, 0.24f, 0.22f), skin);
            Seg(m.head, PrimitiveType.Sphere, new Vector3(0f, 0.06f, 0.08f), new Vector3(0.1f, 0.08f, 0.08f), skin);   // jaw and nose: shows the face side
            Seg(m.head, PrimitiveType.Capsule, new Vector3(0f, 0.2f, -0.01f), new Vector3(0.2f, 0.06f, 0.23f), cloth); // cap

            foreach (int side in new[] { -1, 1 })
            {
                var sh = Joint(m.spine, side < 0 ? "ShoulderL" : "ShoulderR", new Vector3(side * 0.21f, 0.43f, 0f));
                Seg(sh, PrimitiveType.Capsule, new Vector3(0f, -UpperArm * 0.5f, 0f), new Vector3(0.1f, UpperArm * 0.55f, 0.1f), cloth);
                var el = Joint(sh, "Elbow", new Vector3(0f, -UpperArm, 0f));
                Seg(el, PrimitiveType.Capsule, new Vector3(0f, -Forearm * 0.5f, 0f), new Vector3(0.085f, Forearm * 0.55f, 0.085f), skin);
                var wr = Joint(el, "Wrist", new Vector3(0f, -Forearm, 0f));
                Seg(wr, PrimitiveType.Cube, new Vector3(0f, -0.05f, 0.01f), new Vector3(0.05f, 0.1f, 0.08f), skin);
                var hp = Joint(m.hips, side < 0 ? "HipL" : "HipR", new Vector3(side * 0.1f, -0.02f, 0f));
                Seg(hp, PrimitiveType.Capsule, new Vector3(0f, -Thigh * 0.5f, 0f), new Vector3(0.15f, Thigh * 0.56f, 0.15f), cloth);
                var kn = Joint(hp, "Knee", new Vector3(0f, -Thigh, 0f));
                Seg(kn, PrimitiveType.Capsule, new Vector3(0f, -Shin * 0.5f, 0f), new Vector3(0.115f, Shin * 0.56f, 0.115f), cloth);
                var an = Joint(kn, "Ankle", new Vector3(0f, -Shin, 0f));
                Seg(an, PrimitiveType.Cube, new Vector3(0f, -0.03f, 0.06f), new Vector3(0.11f, 0.09f, 0.27f), boot);
                if (side < 0) { m.shoulderL = sh; m.elbowL = el; m.wristL = wr; m.hipL = hp; m.kneeL = kn; m.ankleL = an; }
                else { m.shoulderR = sh; m.elbowR = el; m.wristR = wr; m.hipR = hp; m.kneeR = kn; m.ankleR = an; }
            }
            return m;
        }

        static Transform Joint(Transform parent, string name, Vector3 at)
        {
            var j = new GameObject(name).transform;
            j.SetParent(parent, false);
            j.localPosition = at;
            return j;
        }

        static void Seg(Transform parent, PrimitiveType type, Vector3 at, Vector3 scale, Material mat)
        {
            var g = GameObject.CreatePrimitive(type);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = at;
            g.transform.localScale = scale;
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = mat;
        }

        static Material Mat(Color c, float smooth)
        {
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            var m = new Material(sh);
            m.SetColor("_BaseColor", c);
            m.SetColor("_Color", c);
            m.SetFloat("_Smoothness", smooth);
            return m;
        }

        // ------------------------------------------------------------------ animation

        void LateUpdate()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 p = transform.position;
            if (!started) { lastPos = p; started = true; }
            Vector3 v = (p - lastPos) / dt;
            lastPos = p;
            float flat = new Vector2(v.x, v.z).magnitude;
            if (flat > 20f) flat = 0f;   // teleported
            speed = Mathf.Lerp(speed, flat, 1f - Mathf.Exp(-10f * dt));

            // Blend the poses in and out smoothly.
            carry = Mathf.MoveTowards(carry, action == Action.Carry ? 1f : 0f, dt * 4f);
            work = Mathf.MoveTowards(work, action == Action.Work ? 1f : 0f, dt * 3f);
            crouch = Mathf.MoveTowards(crouch, action == Action.Work && speed < 0.5f ? 1f : 0f, dt * 3f);

            float walk = Mathf.Clamp01(speed / 4.5f);
            float run = Mathf.Clamp01((speed - 4.5f) / 3f);
            float stride = Mathf.Lerp(1.3f, 2.4f, run);
            phase += speed * dt / stride * Mathf.PI * 2f;
            if (phase > Mathf.PI * 200f) phase -= Mathf.PI * 200f;
            float s = Mathf.Sin(phase), c = Mathf.Cos(phase);
            float t = Time.time;
            float air = grounded ? 0f : 1f;

            // Legs: swing forward (-X) and back, knee folds as the leg comes through.
            float swing = (32f + 14f * run) * walk * (1f - crouch);
            float kneeLift = (35f + 45f * run) * walk * (1f - crouch);
            float hipCrouch = -95f * crouch, kneeCrouch = 120f * crouch, ankleCrouch = -30f * crouch;
            hipL.localRotation = Quaternion.Euler(-s * swing + hipCrouch - 25f * air, 0f, -2f);
            hipR.localRotation = Quaternion.Euler(s * swing + hipCrouch - 10f * air, 0f, 2f);
            kneeL.localRotation = Quaternion.Euler(Mathf.Max(0f, -c) * kneeLift + 6f * walk + kneeCrouch + 50f * air, 0f, 0f);
            kneeR.localRotation = Quaternion.Euler(Mathf.Max(0f, c) * kneeLift + 6f * walk + kneeCrouch + 30f * air, 0f, 0f);
            ankleL.localRotation = Quaternion.Euler(ankleCrouch + s * 8f * walk, 0f, 0f);
            ankleR.localRotation = Quaternion.Euler(ankleCrouch - s * 8f * walk, 0f, 0f);

            // Body: bob with each step, lean into a run, sink into a crouch, lean forward to work.
            float bob = Mathf.Abs(s) * (0.035f + 0.03f * run) * walk;
            float breathe = Mathf.Sin(t * 1.6f) * 0.006f * (1f - walk);
            hips.localPosition = new Vector3(0f, HipHeight - bob + breathe - 0.42f * crouch, 0f);
            hips.localRotation = Quaternion.Euler(4f * walk + 10f * run + 20f * crouch, s * 6f * walk, 0f);
            spine.localRotation = Quaternion.Euler(4f * run - 6f * carry + 25f * crouch + 10f * work * (1f - crouch), -s * 8f * walk * (1f - carry), 0f);
            head.localRotation = Quaternion.Euler(-6f * run + 15f * work - 10f * crouch, 0f, 0f);

            // Arms: swing opposite the legs; held out in front to carry; reaching down and twisting a wrench to work.
            float armSwing = (28f + 20f * run) * walk * (1f - carry) * (1f - work);
            float wrench = Mathf.Sin(t * 11f) * 35f * work;
            Quaternion shoulderBase(float side, float swingNow) => Quaternion.Euler(
                swingNow - 40f * carry - 65f * work, 0f, side * (6f + 4f * walk) - side * 12f * carry);
            shoulderL.localRotation = shoulderBase(-1f, s * armSwing);
            shoulderR.localRotation = shoulderBase(1f, -s * armSwing);
            float elbow = -(12f + 28f * walk + 25f * run) * (1f - carry) * (1f - work) - 55f * carry - 55f * work;
            elbowL.localRotation = Quaternion.Euler(elbow, 0f, 0f);
            elbowR.localRotation = Quaternion.Euler(elbow, wrench, 0f);
            wristL.localRotation = Quaternion.Euler(0f, 0f, 15f * carry);
            wristR.localRotation = Quaternion.Euler(0f, wrench * 0.5f, -15f * carry);
        }
    }
}
