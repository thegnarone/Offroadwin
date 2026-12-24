using System;
using System.Collections.Generic;
using Offroad.Player;
using UnityEngine;

namespace Offroad.Vehicle
{
    /// <summary>
    /// Something a winch rope can be hooked to that isn't a truck: a post, a stump, a rock.
    /// Every PC builds the map the same way, so an anchor's place in <see cref="All"/> names it in co-op.
    /// </summary>
    public class WinchAnchor : MonoBehaviour
    {
        static readonly List<WinchAnchor> all = new List<WinchAnchor>();
        public static IReadOnlyList<WinchAnchor> All => all;

        [Tooltip("Where the rope ties on, in this object's own space.")]
        public Vector3 tiePoint;

        /// <summary>Something that moves (salvage): only hooked when you point the truck at it, so it never steals a recovery hook.</summary>
        [System.NonSerialized] public bool loose;
        /// <summary>A tree, stump or boulder (its number in Wild), or -1. These are made when a rope goes on them.</summary>
        [System.NonSerialized] public int wildNumber = -1;

        public Vector3 TiePointWorld => transform.TransformPoint(tiePoint);

        void OnEnable() { if (wildNumber < 0 && !all.Contains(this)) all.Add(this); }
        void OnDisable() => all.Remove(this);
    }

    /// <summary>
    /// A winch: a rope from a hook on this body to a truck or an anchor, which can be reeled in or let out.
    /// The rope only pulls (a stretchy cable, never a rod), is strong enough to drag a stuck truck out,
    /// and gives a little so a yank doesn't feel like a wall.
    ///
    /// Built as a part: it needs a Rigidbody and a hook point and nothing else, so anything (a truck, a
    /// trailer, a home-made build) can carry one. It runs on every PC for every winch and pushes only on
    /// bodies this PC simulates, so in co-op each player's PC pulls its own truck and the rope agrees
    /// on both screens. Co-op sets the rope (hooked target and length) on the PCs that don't own it.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class Winch : MonoBehaviour
    {
        static readonly List<Winch> all = new List<Winch>();
        public static IReadOnlyList<Winch> All => all;

        [Header("Mounting")]
        [Tooltip("Where the rope leaves the winch, in this object's own space (front bumper).")]
        public Vector3 hookPoint = new Vector3(0f, 0.85f, 2.95f);
        [Tooltip("Where another winch hooks onto this body when it pulls it from behind (tow hitch).")]
        public Vector3 rearTiePoint = new Vector3(0f, 0.8f, -2.97f);

        [Header("Rope and motor")]
        [Tooltip("Rope on the drum, metres.")]
        public float maxLength = 40f;
        [Tooltip("Strongest pull, newtons. 60 kN drags a bogged pickup out; a real one is a bit weaker.")]
        public float maxPull = 60000f;
        [Tooltip("Reeling speed under load, metres a second.")]
        public float reelSpeed = 1.2f;
        [Tooltip("Slack rope is taken up this fast.")]
        public float slackSpeed = 4f;
        [Tooltip("Newtons per metre of stretch.")]
        public float stiffness = 120000f;
        [Tooltip("Newtons per metre a second the ends separate: stops the rope twanging.")]
        public float damping = 15000f;
        [Tooltip("The shortest the rope gets (stops the truck just short of what it is hooked to).")]
        public float minLength = 2.5f;

        /// <summary>A come-along (hand winch) riding on the thing it pulls, not a truck's: trucks don't hook onto it.</summary>
        [System.NonSerialized] public bool hand;

        public Rigidbody Body { get; private set; }
        public bool Hooked => targetTransform != null;
        /// <summary>The truck the rope is hooked to, if it is a truck.</summary>
        public Winch TargetWinch { get; private set; }
        /// <summary>The anchor the rope is hooked to, if it is one.</summary>
        public WinchAnchor TargetAnchor { get; private set; }
        /// <summary>Where on the target the rope ties on, in the target's own space.</summary>
        public Vector3 TargetLocalPoint { get; private set; }
        public float Length { get; private set; }
        /// <summary>-1 letting out, 0 holding, 1 reeling in.</summary>
        public int Reel { get; private set; }
        /// <summary>Pull in the rope right now, newtons (for the HUD).</summary>
        public float Tension { get; private set; }
        public float Distance { get; private set; }
        /// <summary>How fast the two ends are being dragged apart, metres a second (a truck taking a run at it).</summary>
        public float PullSpeed { get; private set; }
        /// <summary>Set by the wild: the tree or boulder the driver is looking at, and the nearest one ahead.</summary>
        public static Func<Winch, WinchAnchor> LookedAt, AnyAhead;

        /// <summary>
        /// True when this PC drives the winch (reads the player's buttons and decides the rope length).
        /// Defaults to "this PC simulates the body"; co-op can leave it that way.
        /// </summary>
        public Func<bool> IsOwner;

        /// <summary>Raised by the owning PC when the hook, the reel or (now and then) the length changes, for co-op.</summary>
        public static event Action<Winch, bool> Changed;

        /// <summary>Set by the HUD/tools: shoulder buttons belong to the dig tool while it is on.</summary>
        public static Func<bool> PadButtonsBusy;

        public string Message { get; private set; }
        float messageTime;

        Transform targetTransform;
        Rigidbody targetBody;
        Vector3 lastA, lastB;
        bool haveLast;
        float sendTimer, sentLength;
        LineRenderer rope;
        static Material ropeMaterial, strapMaterial;
        PickupTruck truck;

        public Vector3 HookWorld => transform.TransformPoint(hookPoint);
        public Vector3 TargetWorld => targetTransform != null ? targetTransform.TransformPoint(TargetLocalPoint) : HookWorld;

        void Awake()
        {
            Body = GetComponentInParent<Rigidbody>();
            truck = GetComponent<PickupTruck>();
            IsOwner ??= () => Body != null && !Body.isKinematic;
        }

        void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        void OnDisable() { all.Remove(this); if (rope != null) rope.enabled = false; }
        void OnDestroy() { if (hand && rope != null) Destroy(rope.gameObject); }

        // ------------------------------------------------------------------ hooking

        /// <summary>Hook the nearest truck or anchor ahead within reach. Returns false (with a message) if none.</summary>
        public bool HookNearest()
        {
            Vector3 a = HookWorld, fwd = transform.forward;
            float best = maxLength;
            // Looking right at a tree, a stump or a boulder? That one.
            var looked = LookedAt?.Invoke(this);
            if (looked != null) { HookTo(null, looked, looked.tiePoint, Vector3.Distance(a, looked.TiePointWorld) + 0.3f); Say($"Hooked to the {looked.name.Replace("Anchor: ", "")} you're looking at"); return true; }
            Transform pick = null; Vector3 local = default; Winch pickWinch = null; WinchAnchor pickAnchor = null;
            foreach (var w in all)
            {
                if (w == this || w.hand) continue;
                foreach (var p in new[] { w.rearTiePoint, w.hookPoint })
                {
                    Vector3 b = w.transform.TransformPoint(p);
                    if (!Consider(a, fwd, b, ref best)) continue;
                    pick = w.transform; local = p; pickWinch = w; pickAnchor = null;
                }
            }
            foreach (var an in WinchAnchor.All)
            {
                Vector3 b = an.TiePointWorld;
                // Already pulled right up to this one: look for the next, so you can go from stump to stump up a climb.
                if (!an.loose && Vector3.Distance(a, b) < minLength + 1.5f) continue;
                if (an.loose && Vector3.Dot((b - a).normalized, fwd) < 0.8f) continue;
                if (!Consider(a, fwd, b, ref best)) continue;
                pick = an.transform; local = an.tiePoint; pickWinch = null; pickAnchor = an;
            }
            if (pick == null)
            {
                var ahead = AnyAhead?.Invoke(this);
                if (ahead != null) { HookTo(null, ahead, ahead.tiePoint, Vector3.Distance(a, ahead.TiePointWorld) + 0.3f); Say($"Hooked to a {ahead.name.Replace("Anchor: ", "")}"); return true; }
            }
            if (pick == null) { Say($"Nothing to hook within {maxLength:0} m ahead"); return false; }
            HookTo(pickWinch, pickAnchor, local, Vector3.Distance(a, pick.TransformPoint(local)) + 0.3f);
            Say(pickWinch != null ? $"Hooked to {pickWinch.DisplayName}" : $"Hooked to {pickAnchor.name.Replace("Anchor: ", "")}");
            return true;
        }

        static bool Consider(Vector3 a, Vector3 fwd, Vector3 b, ref float best)
        {
            Vector3 d = b - a;
            float dist = d.magnitude;
            if (dist >= best || dist < 0.3f) return false;
            // In front, or off to the side: the rope runs through a fairlead that swings about 100° each way.
            if (Vector3.Dot(d / dist, fwd) < -0.2f) return false;
            best = dist;
            return true;
        }

        /// <summary>Hook to a truck's winch body or an anchor at a point in its own space. Co-op uses this on other PCs.</summary>
        public void HookTo(Winch other, WinchAnchor anchor, Vector3 localPoint, float length)
        {
            if (other == null && anchor == null) { Release(); return; }
            TargetWinch = other;
            TargetAnchor = anchor;
            targetTransform = other != null ? other.transform : anchor.transform;
            targetBody = other != null ? other.Body : anchor.GetComponentInParent<Rigidbody>();
            TargetLocalPoint = localPoint;
            Length = Mathf.Clamp(length, minLength, maxLength + 5f);
            haveLast = false;
            sentLength = Length;
            if (IsOwner()) Changed?.Invoke(this, true);
        }

        public void Release()
        {
            bool was = Hooked;
            targetTransform = null; targetBody = null; TargetWinch = null; TargetAnchor = null;
            Reel = 0; Tension = 0f;
            if (rope != null) rope.enabled = false;
            if (was && IsOwner()) Changed?.Invoke(this, true);
        }

        /// <summary>Co-op: the owner's rope length and reel direction.</summary>
        public void SetFromNetwork(float length, int reel)
        {
            Length = Mathf.Clamp(length, minLength, maxLength + 5f);
            Reel = Mathf.Clamp(reel, -1, 1);
        }

        public string DisplayName => truck != null && !string.IsNullOrEmpty(truck.displayName) ? truck.displayName : name;

        void Say(string text) { Message = text; messageTime = Time.unscaledTime; }
        public bool HasMessage => Message != null && Time.unscaledTime - messageTime < 3f;

        // ------------------------------------------------------------------ controls

        void Update()
        {
            if (!IsOwner() || truck == null || !truck.hasDriver) return;
            var input = InputReader.Instance;
            if (input == null) return;
            if (input.WinchPressed)
            {
                if (Hooked) { Release(); Say("Rope let go"); }
                else HookNearest();
            }
            int reel = 0;
            if (Hooked)
            {
                bool padFree = input.UsingPad && (PadButtonsBusy == null || !PadButtonsBusy());
                bool reelIn = input.ReelIn || (padFree && input.Primary);
                bool reelOut = input.ReelOut || (padFree && input.Secondary);
                reel = reelIn && !reelOut ? 1 : reelOut && !reelIn ? -1 : 0;
            }
            if (reel != Reel) { Reel = reel; Changed?.Invoke(this, true); }
        }

        // ------------------------------------------------------------------ physics

        void FixedUpdate()
        {
            if (!Hooked) { Tension = 0f; return; }
            if (targetTransform == null || !targetTransform.gameObject.activeInHierarchy) { Release(); return; }
            float dt = Time.fixedDeltaTime;
            Vector3 a = HookWorld, b = TargetWorld;
            Vector3 d = b - a;
            float dist = d.magnitude;
            Distance = dist;
            // Teleported away or dragged far past the rope: let go rather than fling anything.
            if (dist > maxLength + 15f) { if (IsOwner()) { Release(); Say("Rope let go (too far)"); } return; }
            Vector3 dir = dist > 1e-3f ? d / dist : transform.forward;

            // Velocities from how far each end moved, which works the same for trucks this PC
            // simulates and for ones shown from another PC.
            Vector3 va = haveLast ? (a - lastA) / dt : Vector3.zero;
            Vector3 vb = haveLast ? (b - lastB) / dt : Vector3.zero;
            lastA = a; lastB = b; haveLast = true;

            if (IsOwner())
            {
                if (Reel > 0)
                {
                    // Take up slack quickly, then pull at reeling speed (slower while straining).
                    float rate = dist < Length - 0.05f ? slackSpeed : reelSpeed * Mathf.Lerp(1f, 0.5f, Tension / maxPull);
                    Length = Mathf.Max(minLength, Length - rate * dt);
                }
                else if (Reel < 0) Length = Mathf.Min(maxLength, Length + reelSpeed * 1.5f * dt);
                // The motor can't stretch the rope past its strongest pull: it stalls instead.
                float stall = dist - maxPull / stiffness;
                if (Length < stall) Length = stall;
                sendTimer += dt;
                if (sendTimer >= 0.1f && Mathf.Abs(sentLength - Length) > 0.05f) { sendTimer = 0f; sentLength = Length; Changed?.Invoke(this, false); }
            }

            float stretch = dist - Length;
            if (stretch <= 0f) { Tension = 0f; return; }
            float separating = Vector3.Dot(vb - va, dir);
            PullSpeed = separating;
            // Something light on the end: a rope this stiff would shake it to bits, so it gives more.
            float soft = 1f;
            if (targetBody != null && !targetBody.isKinematic) soft = Mathf.Clamp01(targetBody.mass / 600f);
            float t = stiffness * soft * stretch + damping * soft * separating;
            Tension = Mathf.Clamp(t, 0f, maxPull);
            if (Tension <= 0f) return;
            Vector3 f = dir * Tension;
            if (Body != null && !Body.isKinematic) Body.AddForceAtPosition(f, a);
            if (targetBody != null && !targetBody.isKinematic) targetBody.AddForceAtPosition(-f, b);
        }

        // ------------------------------------------------------------------ rope on screen

        const int RopePoints = 16;

        void LateUpdate()
        {
            if (!Hooked) return;
            if (rope == null) MakeRope();
            rope.enabled = true;
            Vector3 a = HookWorld, b = TargetWorld;
            float dist = Vector3.Distance(a, b);
            // A slack rope hangs; a tight one is straight.
            float sag = Length > dist ? Mathf.Min(2.5f, 0.5f * Mathf.Sqrt(Length * Length - dist * dist)) : 0f;
            for (int i = 0; i < RopePoints; i++)
            {
                float s = i / (RopePoints - 1f);
                rope.SetPosition(i, Vector3.Lerp(a, b, s) + Vector3.down * (sag * 4f * s * (1f - s)));
            }
        }

        void MakeRope()
        {
            var go = new GameObject("Winch rope");
            // A come-along's strap lives on its own, so it never counts as part of what it pulls (its size, its look).
            if (!hand) go.transform.SetParent(transform, false);
            rope = go.AddComponent<LineRenderer>();
            rope.positionCount = RopePoints;
            rope.useWorldSpace = true;
            rope.widthMultiplier = hand ? 0.05f : 0.035f;
            rope.numCapVertices = 2;
            rope.generateLightingData = true;
            rope.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (ropeMaterial == null)
            {
                var shader = Shader.Find("HDRP/Lit");
                if (shader != null)
                {
                    ropeMaterial = new Material(shader) { name = "Winch rope" };
                    ropeMaterial.SetColor("_BaseColor", new Color(0.1f, 0.1f, 0.1f));
                    ropeMaterial.SetFloat("_Smoothness", 0.2f);
                }
            }
            if (hand)
            {
                if (strapMaterial == null && ropeMaterial != null) { strapMaterial = new Material(ropeMaterial) { name = "Come-along strap" }; strapMaterial.SetColor("_BaseColor", new Color(0.85f, 0.62f, 0.1f)); }
                if (strapMaterial != null) { rope.sharedMaterial = strapMaterial; return; }
            }
            if (ropeMaterial != null) rope.sharedMaterial = ropeMaterial;
        }
    }
}
