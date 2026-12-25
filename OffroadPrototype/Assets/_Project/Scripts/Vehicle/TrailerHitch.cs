using System;
using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Vehicle
{
    /// <summary>
    /// The coupler on a trailer's tongue. Hitched, it is a ball joint to the towing truck's tow hook and
    /// the trailer's brakes come off. Works for any build with a coupler, not only the small trailer.
    ///
    /// Co-op: the joint is made only on the PC that simulates the trailer (the towing driver's PC, see
    /// CoopSession); everyone else just shows it. <see cref="Changed"/> fires for changes made on this PC
    /// so co-op can tell the others.
    /// </summary>
    public class TrailerHitch : MonoBehaviour
    {
        static readonly List<TrailerHitch> all = new List<TrailerHitch>();
        public static IReadOnlyList<TrailerHitch> All => all;
        /// <summary>A change made on this PC (not one that arrived from another PC).</summary>
        public static event Action<TrailerHitch> Changed;

        [Tooltip("Where the coupler sits, in the trailer's own space.")]
        public Vector3 coupler;
        /// <summary>How close (m) the coupler must be to a tow hook to hitch up.</summary>
        public const float Reach = 2.5f;

        /// <summary>The truck towing this one (or holding it, in the garage), or null.</summary>
        public PickupTruck TowedBy { get; private set; }
        /// <summary>Up on the garage lift: held by the builder, no joint.</summary>
        public bool OnLift { get; set; }

        PickupTruck self;
        Rigidbody body;
        ConfigurableJoint joint;

        public PickupTruck Trailer => self;
        public Vector3 CouplerWorld => transform.TransformPoint(coupler);

        void Awake() { self = GetComponent<PickupTruck>(); body = GetComponent<Rigidbody>(); }
        void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        void OnDisable() { all.Remove(this); Strip(); }

        /// <summary>The tow hook on a truck, in the truck's own space.</summary>
        public static Vector3 TowPointOf(PickupTruck truck)
        {
            var w = truck.GetComponent<Winch>();
            return w != null ? w.rearTiePoint : new Vector3(0f, 0.45f, -2f);
        }

        /// <summary>The unhitched trailer whose coupler is nearest this truck's tow hook, within reach.</summary>
        public static TrailerHitch NearestFree(PickupTruck truck) => NearestFree(truck, Reach, out _);

        /// <summary>The nearest unhitched trailer coupler within `within` m of this truck's tow hook, and how far.</summary>
        public static TrailerHitch NearestFree(PickupTruck truck, float within, out float dist)
        {
            Vector3 hook = truck.transform.TransformPoint(TowPointOf(truck));
            TrailerHitch best = null;
            float bestDist = within;
            foreach (var h in all)
            {
                if (h.TowedBy != null || h.self == truck) continue;
                float d = Vector3.Distance(h.CouplerWorld, hook);
                if (d < bestDist) { bestDist = d; best = h; }
            }
            dist = bestDist;
            return best;
        }

        /// <summary>The trailer this truck is towing, if any.</summary>
        public static TrailerHitch TowedByTruck(PickupTruck truck)
        {
            foreach (var h in all) if (h.TowedBy == truck && !h.OnLift) return h;
            return null;
        }

        public void Attach(PickupTruck truck, bool fromNetwork = false)
        {
            if (truck == TowedBy) return;
            Strip();
            TowedBy = truck;
            GetComponent<EarthAnchor>()?.SetPlanted(false, fromNetwork);
            if (!fromNetwork) Changed?.Invoke(this);
        }

        public void Detach(bool fromNetwork = false)
        {
            if (TowedBy == null && !OnLift) return;
            Strip();
            TowedBy = null;
            OnLift = false;
            if (!fromNetwork) Changed?.Invoke(this);
        }

        /// <summary>Drop the joint (it is made again next physics step if still hitched).</summary>
        public void Strip()
        {
            if (joint != null) Destroy(joint);
            joint = null;
        }

        void FixedUpdate()
        {
            if (self == null) return;
            bool towing = TowedBy != null && !OnLift;
            self.towed = towing;
            self.towBrake = towing ? TowedBy.BrakeOut : 0f;
            bool want = towing && body != null && !body.isKinematic && TowedBy.Body != null;
            if (want && joint == null) MakeJoint();
            else if (!want && joint != null) Strip();
        }

        void MakeJoint()
        {
            // Backed up close but not spot on: lift the tongue onto the ball, keeping the trailer's heading.
            Vector3 gap = TowedBy.transform.TransformPoint(TowPointOf(TowedBy)) - CouplerWorld;
            if (gap.sqrMagnitude > 0.0025f)
            {
                body.position += gap;
                transform.position += gap;
                body.linearVelocity = TowedBy.Body.linearVelocity;
                body.angularVelocity = Vector3.zero;
            }
            joint = gameObject.AddComponent<ConfigurableJoint>();
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedBody = TowedBy.Body;
            joint.anchor = coupler;
            joint.connectedAnchor = TowPointOf(TowedBy);
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
            // A ball on a hook: it swings and tips, up to where the tongue would hit the truck.
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;
            joint.lowAngularXLimit = new SoftJointLimit { limit = -30f };
            joint.highAngularXLimit = new SoftJointLimit { limit = 30f };
            joint.angularYLimit = new SoftJointLimit { limit = 80f };
            joint.angularZLimit = new SoftJointLimit { limit = 25f };
            joint.enableCollision = false;
            // Axles far apart (a wagon): its own wheels carry the front, so the drawbar hinges up and down on a real one.
            // Locked solid, a coupler a little higher or lower than the hook made the trailer's front axle lever the
            // tow vehicle's back wheels off the ground (a light buggy couldn't pull at all: its driven wheels just spun).
            if (TwoAxles())
            {
                joint.yMotion = ConfigurableJointMotion.Limited;
                joint.linearLimit = new SoftJointLimit { limit = DrawbarPlay };
                joint.angularXMotion = ConfigurableJointMotion.Free;
            }
        }

        /// <summary>How far a wagon's drawbar end can ride up or down on the hook, m.</summary>
        public const float DrawbarPlay = 0.35f;

        bool TwoAxles()
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var w in GetComponentsInChildren<RaycastWheel>())
            {
                float z = transform.InverseTransformPoint(w.transform.position).z;
                lo = Mathf.Min(lo, z); hi = Mathf.Max(hi, z);
            }
            return hi - lo > 1.2f;   // a close tandem pair still rides on the hook like a single axle
        }
    }

    /// <summary>
    /// An earth anchor: a spike that drives into the ground and holds its rig still, so a winch can pull
    /// against it anywhere. Planting adds a joint to the world on the PC that simulates the rig.
    /// </summary>
    public class EarthAnchor : MonoBehaviour
    {
        public static event Action<EarthAnchor> Changed;
        public Transform spike;
        public bool Planted { get; private set; }

        Rigidbody body;
        FixedJoint joint;
        Vector3 spikeHome;
        bool haveHome;

        void Awake() => body = GetComponent<Rigidbody>();
        void OnDisable() { if (joint != null) Destroy(joint); joint = null; }

        /// <summary>Player action: plant or pull up. Returns a line for the screen.</summary>
        public string Toggle()
        {
            if (!Planted)
            {
                var hitch = GetComponent<TrailerHitch>();
                if (hitch != null && hitch.TowedBy != null) return "Unhitch it first (X in the truck)";
                if (body != null && body.linearVelocity.magnitude > 0.6f) return "Stop it first";
            }
            SetPlanted(!Planted, false);
            return Planted ? "Anchor planted: hook a winch to the yellow post" : "Anchor pulled up";
        }

        public void SetPlanted(bool planted, bool fromNetwork)
        {
            if (planted == Planted) return;
            Planted = planted;
            if (!fromNetwork) Changed?.Invoke(this);
        }

        void FixedUpdate()
        {
            bool want = Planted && body != null && !body.isKinematic;
            if (want && joint == null)
            {
                joint = gameObject.AddComponent<FixedJoint>();   // no connected body: held to the world where it is
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            else if (!want && joint != null) { Destroy(joint); joint = null; }
        }

        void Update()
        {
            if (spike == null) return;
            if (!haveHome) { spikeHome = spike.localPosition; haveHome = true; }
            Vector3 target = spikeHome + (Planted ? Vector3.down * 0.55f : Vector3.zero);
            spike.localPosition = Vector3.MoveTowards(spike.localPosition, target, Time.deltaTime * 1.5f);
        }
    }
}
