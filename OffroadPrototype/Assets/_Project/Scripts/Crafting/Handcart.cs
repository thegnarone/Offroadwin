using System.Collections.Generic;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.UI;
using UnityEngine;

namespace Offroad.Crafting
{
    /// <summary>
    /// A two-wheeled cart you push: how you get an engine home before you have anything with an engine in it. Look at
    /// it while you carry something and it goes aboard, stacked; park it at the garage and it unloads itself. A heavy
    /// load is slow uphill and in a hurry downhill, and if you let go on a steep bank it leaves without you.
    /// The origin is on the ground under the axle.
    /// </summary>
    public class Handcart : MonoBehaviour
    {
        public const float MaxLoad = 250f, PileHeight = 1.5f;
        public const float HalfWidth = 0.4f, Back = -0.48f, Front = 0.74f, FloorY = 0.5f, WheelR = 0.31f, HandleZ = -1.12f;
        public static readonly List<Handcart> All = new List<Handcart>();

        public LoosePart Part { get; private set; }
        /// <summary>What's aboard, bottom first (LoosePart keeps this up to date).</summary>
        public readonly List<LoosePart> Cargo = new List<LoosePart>();
        public float Load { get { float kg = 0f; foreach (var c in Cargo) if (c != null) kg += c.Kg; return kg; } }
        public bool Parked => Part.HeldBy < 0 && Part.StrappedTo == null;
        public Vector3 HandlePoint => transform.TransformPoint(0f, 0.8f, HandleZ);
        public Vector3 TrayPoint => transform.TransformPoint(0f, FloorY + 0.15f, 0.12f);
        /// <summary>When the last thing was lifted out at the garage (they go one at a time).</summary>
        public float lastOut;

        readonly List<Transform> wheels = new List<Transform>();
        readonly List<Collider> feet = new List<Collider>();
        Vector3 lastPos; float squeak;

        public void SetUp(LoosePart lp)
        {
            Part = lp;
            var roll = new PhysicsMaterial("Cart wheel") { staticFriction = 0f, dynamicFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
            var foot = new PhysicsMaterial("Cart leg") { staticFriction = 1f, dynamicFriction = 0.9f, frictionCombine = PhysicsMaterialCombine.Maximum };
            foreach (Transform t in transform) if (t.name == "Wheel") wheels.Add(t);
            foreach (var w in wheels)
            {
                var c = gameObject.AddComponent<SphereCollider>();
                c.center = w.localPosition; c.radius = WheelR; c.sharedMaterial = roll;
                feet.Add(c);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                var c = gameObject.AddComponent<SphereCollider>();
                c.center = new Vector3(s * 0.3f, 0.05f, Back + 0.02f); c.radius = 0.05f; c.sharedMaterial = foot;
                feet.Add(c);
            }
            Balance();
            lastPos = transform.position;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        // ------------------------------------------------------------ the load

        /// <summary>Why this can't go on, or null if it can.</summary>
        public string WhyNot(LoosePart lp)
        {
            if (lp == null || lp.GetComponent<Handcart>() != null) return "A cart on a cart? No";
            if (lp.Kg > MaxLoad) return $"{lp.Kg:0} kg is too much for the cart ({MaxLoad:0} kg)";
            if (Load + lp.Kg > MaxLoad) return $"That's too much: the cart has {Load:0} of {MaxLoad:0} kg on it";
            if (Mathf.Max(lp.Extents.x, lp.Extents.y, lp.Extents.z) > 1.7f) return "Too long for the cart: cut it up first";
            return Fit(lp, out _, out _) ? null : "It's piled as high as it'll go";
        }

        /// <summary>Put it aboard, on top of what's there.</summary>
        public bool Put(LoosePart lp)
        {
            string no = WhyNot(lp);
            if (no != null) { Notice.Show(no); return false; }
            Fit(lp, out Vector3 at, out Quaternion rot);
            lp.Board(this, at, rot);
            Offroad.Audio.Sfx.At("thud", TrayPoint, 0.6f, lp.Kg > 50f ? 0.8f : 1.15f, 4f);
            return true;
        }

        static float Along(Vector3 e, int axis) => axis == 0 ? e.x : axis == 1 ? e.y : e.z;
        static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;

        /// <summary>Lying down: its long side along the cart, its thin side up (unless it stands about as well the right way up).</summary>
        static Quaternion LieDown(Vector3 e, out Vector3 half)
        {
            int up = e.x < e.y && e.x < e.z ? 0 : e.y <= e.z ? 1 : 2;
            if (e.y <= Along(e, up) * 1.6f) up = 1;
            int a = (up + 1) % 3, b = (up + 2) % 3;
            int along = Along(e, a) >= Along(e, b) ? a : b, side = along == a ? b : a;
            half = new Vector3(Along(e, side), Along(e, up), Along(e, along));
            return Quaternion.Inverse(Quaternion.LookRotation(Axis(along), Axis(up)));
        }

        /// <summary>The lowest place it fits, up against one end. Goes by the pieces each thing is made of, so a seat rests on the engine, not above it.</summary>
        bool Fit(LoosePart lp, out Vector3 at, out Quaternion rot)
        {
            rot = LieDown(lp.Extents, out Vector3 half);
            Vector3 toMiddle = rot * lp.LocalCentre;
            Boxes(lp, -toMiddle, rot, mine);
            below.Clear();
            foreach (var c in Cargo) if (c != null) Boxes(c, c.strapPos, c.strapRot, below, true);
            float bestScore = float.MaxValue; Vector3 best = default;
            float midZ = (Front + Back) * 0.5f;
            for (int ix = -2; ix <= 2; ix++)
                for (int iz = -4; iz <= 4; iz++)
                {
                    float x = ix * 0.1f, z = midZ + iz * 0.12f;
                    // Inside the boards if it's small enough, else hanging over evenly.
                    if (ix != 0 && Mathf.Abs(x) + half.x > HalfWidth) continue;
                    if (iz != 0 && Mathf.Abs(z - midZ) + half.z > (Front - Back) * 0.5f + 0.12f) continue;   // a bit over the end is fine
                    float y = FloorY + half.y;
                    foreach (var c in below)
                        foreach (var m in mine)
                            if (x + m.max.x > c.min.x + 0.04f && x + m.min.x < c.max.x - 0.04f && z + m.max.z > c.min.z + 0.04f && z + m.min.z < c.max.z - 0.04f)
                                y = Mathf.Max(y, c.max.y - m.min.y);
                    if (half.x > HalfWidth || half.z > (Front - Back) * 0.5f) y = Mathf.Max(y, FloorY + 0.22f + half.y);   // rests on the boards
                    float score = y + Mathf.Abs(x) * 0.1f - Mathf.Abs(z - midZ) * 0.06f;   // low down, and at one end, so the next thing fits beside it
                    if (score < bestScore) { bestScore = score; best = new Vector3(x, y, z); }
                }
            at = best - toMiddle;
            return best.y + half.y <= FloorY + PileHeight;
        }

        readonly List<Bounds> mine = new List<Bounds>(), below = new List<Bounds>();

        /// <summary>The boxes round each piece of it, as it would lie at this place on the cart.</summary>
        static void Boxes(LoosePart lp, Vector3 at, Quaternion rot, List<Bounds> to, bool add = false)
        {
            if (!add) to.Clear();
            var place = Matrix4x4.TRS(at, rot, lp.transform.localScale) * lp.transform.worldToLocalMatrix;
            foreach (var f in lp.GetComponentsInChildren<MeshFilter>())
            {
                if (f.sharedMesh == null) continue;
                var m = place * f.transform.localToWorldMatrix;
                var b = f.sharedMesh.bounds;
                Vector3 x = m.MultiplyVector(Vector3.right * b.extents.x), y = m.MultiplyVector(Vector3.up * b.extents.y), z = m.MultiplyVector(Vector3.forward * b.extents.z);
                to.Add(new Bounds(m.MultiplyPoint3x4(b.center), 2f * new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z))));
            }
        }

        /// <summary>Its weight and where it sits, after the load changed.</summary>
        public void Balance()
        {
            Cargo.RemoveAll(c => c == null);
            float load = Load, own = Part.own != null ? Part.own.massKg : 34f;
            Part.Body.mass = own + load;
            // A little of it on the legs, the rest on the wheels.
            Part.Body.centerOfMass = new Vector3(0f, Mathf.Lerp(0.45f, 0.75f, load / MaxLoad), -0.1f);
            Part.Body.WakeUp();
        }

        // ------------------------------------------------------------ pushing

        float heading; bool held;

        static bool GroundAt(Vector3 p, Transform notMe, Transform notYou, out RaycastHit best)
        {
            best = default; float near = float.MaxValue; bool any = false;
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 1.1f, Vector3.down, hits, 3.2f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (hits[i].distance >= near || hits[i].normal.y < 0.5f || hits[i].collider.transform.IsChildOf(notMe) || hits[i].collider.transform.IsChildOf(notYou)) continue;
                var body = hits[i].collider.attachedRigidbody;
                if (body != null && !body.isKinematic && body.mass < 400f) continue;   // junk in the way is shoved aside, not climbed
                near = hits[i].distance; best = hits[i]; any = true;
            }
            return any;
        }
        static readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>One physics step of somebody pushing. False if the cart got away from them.</summary>
        public bool Push(OnFootPlayer me, Vector3 wish, float dt)
        {
            if (Part.Remote || Part.Body.isKinematic) return true;
            float load = Load;
            if (!held) { held = true; heading = transform.eulerAngles.y; foreach (var f in feet) f.enabled = false; }
            // It turns at its own pace, slower with a load on. Walk straight back and you pull it after you.
            if (wish.sqrMagnitude > 0.04f)
            {
                float want = Quaternion.LookRotation(wish).eulerAngles.y;
                if (Mathf.Abs(Mathf.DeltaAngle(heading, want)) < 130f) heading = Mathf.MoveTowardsAngle(heading, want, Mathf.Lerp(200f, 95f, load / MaxLoad) * dt);
            }
            Vector3 fwd = Quaternion.Euler(0f, heading, 0f) * Vector3.forward, you = me.transform.position;
            OnFootPlayer.Face = fwd;
            Vector3 axle = you + fwd * 1.2f, up = Vector3.up;
            axle.y = you.y;
            if (GroundAt(axle, transform, me.transform, out var g)) { axle.y = Mathf.Clamp(g.point.y, you.y - 0.9f, you.y + 0.9f); up = Vector3.RotateTowards(Vector3.up, Vector3.Slerp(Vector3.up, g.normal, 0.7f), 25f * Mathf.Deg2Rad, 0f); }
            float slope = (axle.y - you.y) / 1.2f;
            Vector3 along = (fwd + Vector3.up * slope).normalized;
            var rot = Quaternion.LookRotation(along, up) * Quaternion.Euler(6f, 0f, 0f);   // legs off the ground
            var b = Part.Body;
            b.linearVelocity = Vector3.ClampMagnitude((axle - b.position) / Mathf.Max(dt, 0.005f) * 0.4f, 7f);
            (rot * Quaternion.Inverse(b.rotation)).ToAngleAxis(out float ang, out Vector3 axis);
            if (ang > 180f) ang -= 360f;
            b.angularVelocity = float.IsNaN(axis.x) || float.IsInfinity(axis.x) ? Vector3.zero : axis * (ang * Mathf.Deg2Rad * 9f);
            // Uphill it fights you, downhill it's keen.
            float pace = 0.95f - load / 430f;
            pace *= slope > 0f ? Mathf.Max(0.3f, 1f - slope * (1f + load / 70f)) : 1f - slope * load / 160f;
            OnFootPlayer.SpeedScale = Mathf.Clamp(pace, 0.22f, 1.5f);
            return Vector3.Distance(b.position, axle) < 1.8f;
        }

        /// <summary>
        /// While you push it, junk it runs into is shoved out of the way to the side, not climbed: a cart that rides up
        /// onto a seat lying in the road tips its whole load off.
        /// </summary>
        void OnCollisionStay(Collision c)
        {
            if (!held || Part == null || Part.Remote) return;
            var other = c.rigidbody;
            if (other == null || other.isKinematic || other.mass > 120f) return;
            if (other.TryGetComponent(out LoosePart lp) && Cargo.Contains(lp)) return;
            Vector3 fwd = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            Vector3 off = other.worldCenterOfMass - Part.Body.worldCenterOfMass; off.y = 0f;
            Vector3 side = Vector3.Dot(off, transform.right) >= 0f ? transform.right : -transform.right;
            Vector3 want = fwd * Mathf.Max(1.2f, Vector3.Dot(Part.Body.linearVelocity, fwd) + 0.4f) + side * 1.6f;
            Vector3 v = other.linearVelocity;
            other.linearVelocity = new Vector3(want.x, Mathf.Min(v.y, 0.5f), want.z);
        }

        /// <summary>Let go of.</summary>
        void LetGo()
        {
            held = false;
            foreach (var f in feet) f.enabled = true;
        }

        void FixedUpdate()
        {
            if (Part == null) return;
            if (held && (Part.HeldBy < 0 || Part.Remote)) LetGo();
            if (Part.Remote || Cargo.Count == 0 || Part.Body.IsSleeping()) return;
            if (transform.up.y > 0.45f) return;
            // Over it goes.
            Notice.Show("There goes the load.");
            foreach (var c in Cargo.ToArray()) if (c != null) { c.Unboard(); c.Body.linearVelocity = Part.Body.linearVelocity + Random.insideUnitSphere * 0.6f; }
            Offroad.Audio.Sfx.At("impact", TrayPoint, 0.6f, 1.2f, 6f);
        }

        void Update()
        {
            // The wheels turn with the ground, whoever is pushing.
            Vector3 d = transform.position - lastPos;
            lastPos = transform.position;
            if (d.sqrMagnitude > 4f) return;
            float roll = Vector3.Dot(d, transform.forward);
            foreach (var w in wheels) w.Rotate(roll / WheelR * Mathf.Rad2Deg, 0f, 0f, Space.Self);
            squeak += Mathf.Abs(roll);
            if (squeak > 2.4f) { squeak = Random.Range(0f, 0.6f); Offroad.Audio.Sfx.At("ratchet", transform.position, 0.18f, Random.Range(0.6f, 0.75f), 2f); }
        }
    }
}
