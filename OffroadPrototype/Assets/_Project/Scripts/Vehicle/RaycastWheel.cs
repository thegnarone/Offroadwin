using System.Collections.Generic;
using Offroad.Soil;
using Offroad.Terrain;
using UnityEngine;

namespace Offroad.Vehicle
{
    /// <summary>
    /// One wheel: suspension, tyre and the tyre's fight with the soil.
    /// The wheel is not a physics collider. Each physics step it feels the ground with 15 short rays
    /// spread over the tyre's shape (so it rides over rocks and gets caught by rut walls), pushes the
    /// truck up with a spring and damper, then works out grip and drag from the soil underneath.
    /// It also presses ruts into the ground and digs when it spins.
    /// This object sits where the wheel centre is when the suspension is fully compressed.
    /// </summary>
    public class RaycastWheel : MonoBehaviour
    {
        [Header("Tyre (size and pressure drive sinkage and grip)")]
        public float radius = 0.407f;
        public float width = 0.275f;
        [Tooltip("Spin inertia of tyre, wheel, brake and axle share, kg m^2.")]
        public float inertia = 2.2f;
        [Tooltip("Inflation pressure, kPa (240 = 35 psi). Lower = presses less hard on soft ground.")]
        public float tyrePressureKPa = 240f;
        [Tooltip("Length of the tyre's flat contact patch on hard ground at normal load, metres.")]
        public float flatPatchLength = 0.18f;
        [Tooltip("Sideways grip per radian of slip angle, as a multiple of load (set by the tread when the truck fits tyres).")]
        public float corneringStiffness = 9f;

        /// <summary>How far from round it is (m): a home-made wooden wheel bobs as it turns, worse the faster it goes.</summary>
        [System.NonSerialized] public float outOfRound;
        float turned;

        /// <summary>Tread pattern fitted by the truck. Null = all-terrain baseline.</summary>
        [System.NonSerialized] public TyreTread Tread;

        [Header("Suspension")]
        public float travel = 0.25f;
        public float springRate = 42000f;
        public float bumpDamping = 3000f;
        public float reboundDamping = 5200f;
        public float bumpStopLength = 0.03f;
        public float bumpStopRate = 400000f;
        [Tooltip("Share of the bump stop's push that comes back as it unloads (the rest is soaked up).")]
        public float bumpStopReturn = 0.15f;

        [Header("Brakes")]
        public float maxBrakeTorque = 3500f;
        public bool hasHandbrake;

        [Header("Visual")]
        public Transform visual;

        // ---- Live state (read by the truck and the debug readout) ----
        public bool Grounded { get; private set; }
        public float Load { get; private set; }               // N, pushing into the ground
        public float Extension { get; private set; }          // 0 = fully compressed, travel = hanging
        public float Omega;                                   // wheel spin, rad/s
        public float SteerAngle;                              // degrees
        /// <summary>A built vehicle's own tread for this wheel (its tyre index), or -1 to take the truck's.</summary>
        [System.NonSerialized] public int ownTread = -1;
        /// <summary>What this wheel does on its vehicle (set by <see cref="PickupTruck"/>, or by the factory for a build).</summary>
        [System.NonSerialized] public bool steers, driven, fourWdDriven, front;
        /// <summary>Which axle it is on (wheels on one axle share an anti-roll bar, a locker and a diff); left of centre or not.</summary>
        [System.NonSerialized] public int axle; [System.NonSerialized] public bool left;
        public float SlipRatio { get; private set; }
        public float SlipAngleDeg { get; private set; }
        public float Sinkage { get; private set; }            // m, how deep the soil lets this load sink
        public float Traction { get; private set; }           // N, forward push from the ground
        public float Resistance { get; private set; }         // N, rolling drag (tyre + soil)
        public float GripLimit { get; private set; }          // N, most force the ground can give right now
        public string Surface { get; private set; } = "-";
        /// <summary>How deep in water the bottom of the tyre is (m), 0 when dry.</summary>
        public float WaterDepth { get; private set; }
        public Vector3 ContactPoint { get; private set; }
        public Vector3 ContactNormal { get; private set; }
        public float Compression => travel - Extension;
        /// <summary>Debug: what set the grip limit last step.</summary>
        public string DebugGrip => $"mu {dbgMu:0.00} curve {dbgCurve:0.00} clog {dbgClog:0.00} lugs {dbgLugs:0.00} slipMag {dbgSlip:0.00} alpha {SlipAngleDeg:0} soilcap {dbgSoilCap / 1000f:0.00}k area {dbgArea * 10000f:0}cm2 c {dbgC:0} phi {dbgPhi:0} bite {dbgBite:0.00}";
        float dbgMu, dbgCurve, dbgClog, dbgLugs, dbgSlip, dbgSoilCap, dbgArea, dbgC, dbgPhi, dbgBite;
        /// <summary>Debug: how high the ground is under each of the 15 rays, cm above the lowest (rows: back to front).</summary>
        public string RayDebug()
        {
            float lo = float.MinValue;
            for (int i = 0; i < 15; i++) if (rayExt[i] < float.MaxValue) lo = Mathf.Max(lo, rayExt[i]);
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < 15; i++) { if (i % 3 == 0) sb.Append(i == 0 ? "[" : "] ["); sb.Append(rayExt[i] < float.MaxValue ? ((lo - rayExt[i]) * 100f).ToString("0.0") : "-").Append(i % 3 < 2 ? " " : ""); }
            return sb.Append("]").ToString();
        }

        static readonly float[] AlongSamples = { -0.65f, -0.35f, 0f, 0.35f, 0.65f };
        static readonly float[] AcrossSamples = { -0.4f, 0f, 0.4f };
        static readonly RaycastHit[] HitBuffer = new RaycastHit[8];
        /// <summary>Seconds the soil takes to give way under a tyre (momentum: fast trucks skim). A dev menu dial.</summary>
        public static float SinkTime = 0.05f;
        /// <summary>Game tuning on top of the textbook soil drag (Bekker's numbers left small tyres unable to move at all). A dev menu dial.</summary>
        public static float SoilDragScale = 0.6f;
        /// <summary>F2 dial: all shock absorbers x this. Lower = bouncier, higher = firmer.</summary>
        public static float DampingScale = 1f;
        /// <summary>Extra damping the truck asks for this step (settling after a reset, or stopped). 1 = none.</summary>
        [System.NonSerialized] public float dampingBoost = 1f;
        /// <summary>F2 dial: how much of a hard hit (a ramp, a lip, a landing) the suspension soaks up. 0 = throws it all back, 1 = tame.</summary>
        public static float SoakUp = 1f;
        float hardHit;   // 0..1, how nearly the suspension bottomed out a moment ago
        bool primed, wasAir;
        /// <summary>The truck was just put somewhere: treat the next spring position as where it already was.</summary>
        public void Prime() => primed = true;
        static readonly SoilParams HardSurface = new SoilParams { tyreFriction = 0.85f, tyreRolling = 0.015f };
        const float CastAbove = 0.5f;

        Rigidbody rb;
        Rigidbody groundBody;
        bool onDeformable;
        DeformableTerrain ground;
        Vector3 steeredForward;
        float prevCompression;
        float lastSink;
        float spinAngle;
        readonly float[] rayExt = new float[15];
        readonly RaycastHit[] rayHits = new RaycastHit[15];

        public void Init(Rigidbody body) => rb = body;

        /// <summary>Co-op: show this wheel the way the PC driving the truck reports it.</summary>
        public void ShowRemote(float extension, float omega, float steerAngle)
        {
            Extension = extension;
            Omega = omega;
            SteerAngle = steerAngle;
        }

        /// <summary>Step 1: find the ground and push the truck up. Call for all wheels before StepTyre.</summary>
        public void StepSuspension(float dt)
        {
            Transform body = rb.transform;
            Vector3 up = body.up;
            if (!float.IsFinite(SteerAngle)) SteerAngle = 0f;   // a bad angle would send every ray to nowhere and drop the corner
            steeredForward = Quaternion.AngleAxis(SteerAngle, up) * body.forward;
            Vector3 right = Vector3.Cross(up, steeredForward);
            Vector3 mount = transform.position;
            float maxDist = CastAbove + travel + radius + 0.15f;

            float round = radius;
            if (outOfRound > 0f) { turned = Mathf.Repeat(turned + Omega * dt, Mathf.PI * 2f); round = radius + outOfRound * Mathf.Sin(turned); }
            float bestL = float.MaxValue;
            Vector3 pointSum = Vector3.zero, normalSum = Vector3.zero;
            int contactCount = 0;
            Collider bestCollider = null;

            // First pass: find the highest contact (smallest extension).
            float[] ls = rayExt;
            RaycastHit[] hs = rayHits;
            int k = 0;
            foreach (float a01 in AlongSamples)
            foreach (float w01 in AcrossSamples)
            {
                float a = a01 * radius, w = w01 * width;
                Vector3 origin = mount + steeredForward * a + right * w + up * CastAbove;
                ls[k] = float.MaxValue;
                if (CastNearest(origin, -up, maxDist, out RaycastHit hit))
                {
                    float drop = Mathf.Sqrt(round * round - a * a);
                    ls[k] = hit.distance - CastAbove - drop;
                    hs[k] = hit;
                    if (ls[k] < bestL) { bestL = ls[k]; bestCollider = hit.collider; }
                }
                k++;
            }

            // Soft ground gives in front of the tyre: the soil it is rolling into is soil, not concrete, so it
            // yields by about the depth the tyre sinks (its drag is already paid as compaction). Without this a
            // tyre sat in its own hole and had to climb out of it. Only the rays ahead of the way the tyre turns
            // give, so the tyre never drops; holes deeper than its sinkage (dug by spinning, old ruts) still hold it.
            if (lastSink > 0.002f && Mathf.Abs(Omega) > 0.05f)
            {
                int first = Omega > 0f ? 3 : 0;   // along samples 3,4 are in front, 0,1 behind
                bestL = float.MaxValue;
                for (int i = 0; i < 15; i++)
                {
                    if (ls[i] == float.MaxValue) continue;
                    int along = i / 3;
                    if ((along == first || along == first + 1) && DeformableTerrain.ForCollider(hs[i].collider) != null) ls[i] += lastSink;
                    if (ls[i] < bestL) { bestL = ls[i]; bestCollider = hs[i].collider; }
                }
            }

            // Washboard: the heightmap is too coarse to hold small ripples, so the wheel feels them here.
            if (bestCollider != null)
            {
                var under = DeformableTerrain.ForCollider(bestCollider);
                if (under != null)
                {
                    Vector3 hit0 = ls[7] < float.MaxValue ? hs[7].point : mount;
                    var soil0 = under.SampleSoil(hit0).Soil;
                    bestL -= SoilModel.Ripple(soil0, hit0.z);
                }
            }

            if (bestL > travel)
            {
                Grounded = false;
                Extension = travel;
                Load = 0f;
                prevCompression = 0f; wasAir = true;
                groundBody = null;
                onDeformable = false; ground = null;
                return;
            }

            // Average the contacts that are (nearly) touching: gives a contact point and a ground normal
            // that tilts when a tyre edge rides up a rut wall or rock.
            for (int i = 0; i < 15; i++)
            {
                if (ls[i] > bestL + 0.015f) continue;
                pointSum += hs[i].point;
                normalSum += hs[i].normal;
                contactCount++;
            }
            ContactPoint = pointSum / contactCount;
            Vector3 n = normalSum.normalized;
            // In soft soil the tyre sits in the hole it pressed. The hole's floor tilts, and its normal would push the
            // truck backwards as if it were a hill. The soil ahead gives instead, so drop that fore-aft tilt (sideways tilt
            // stays: old ruts still steer you).
            if (lastSink > 0.002f && DeformableTerrain.ForCollider(bestCollider) != null)
            {
                float give = Mathf.Clamp01(lastSink / 0.02f);
                n = (n - steeredForward * (Vector3.Dot(n, steeredForward) - Vector3.Dot(up, steeredForward)) * give).normalized;
            }
            ContactNormal = n;
            Grounded = true;
            groundBody = bestCollider.attachedRigidbody;
            ground = DeformableTerrain.ForCollider(bestCollider);
            onDeformable = ground != null;

            float penetration = Mathf.Max(0f, -bestL);
            Extension = Mathf.Clamp(bestL, 0f, travel);
            float x = travel - Extension;

            if (primed) { prevCompression = x; primed = false; wasAir = false; }   // just set down: no made-up speed into the shocks
            float v = (x - prevCompression) / dt;
            if (wasAir)
            {
                // Landing: how fast it's really closing on the ground, not "from fully out to here in one step" (that
                // made a wheel that touched down 20 cm deep hit the shocks at 20 m/s and throw a light build into the air).
                Vector3 lv = rb.GetPointVelocity(ContactPoint);
                if (groundBody != null) lv -= groundBody.GetPointVelocity(ContactPoint);
                v = Mathf.Max(0f, -Vector3.Dot(lv, n));
                wasAir = false;
            }
            prevCompression = x;

            float spring = springRate * x;
            float stopStart = travel - bumpStopLength;
            float stop = (x > stopStart ? bumpStopRate * (x - stopStart) : 0f) + bumpStopRate * penetration * 2f;
            // Bump stops are rubber: they soak up a hit rather than throw it back. Without this, hitting
            // a kicker or a step fast bottomed the suspension and the stop launched the truck like a trampoline.
            if (v < 0f) stop *= bumpStopReturn;
            // A bottomed wheel may stop the truck falling and ease it out of the ground, but never throw it: the
            // push is limited to what cancels the speed it came in with. (As a plain stiff spring it added metres
            // per second in one step, which made every ramp a trampoline.)
            if (stop > 0f && SoakUp > 0f)
            {
                Vector3 vel = rb.GetPointVelocity(ContactPoint);
                if (groundBody != null) vel -= groundBody.GetPointVelocity(ContactPoint);
                float closing = -Vector3.Dot(vel, n), over = Mathf.Max(0f, x - stopStart) + penetration;
                float ease = Mathf.Min(over * 7f, 0.3f + 0.3f * Mathf.Abs(Vector3.Dot(vel, steeredForward)));
                float most = Mathf.Max(0f, closing + ease) * 0.6f * MassAt(ContactPoint, n) / dt + rb.mass * 5f * Mathf.Clamp01(1f + closing / 0.5f);
                stop = Mathf.Lerp(stop, Mathf.Min(stop, most), SoakUp);
            }
            spring += stop;
            // Shocks firm up near the end of their travel and stay firm while a hard hit unwinds. Small bumps keep their bounce.
            hardHit = Mathf.Max(Ease(0.6f, 1f, x / travel), hardHit - dt / 0.5f);
            float firm = 1f + SoakUp * hardHit * (v > 0f ? 0.6f : 1.4f);
            float damper = (v > 0f ? bumpDamping : reboundDamping) * Mathf.Clamp(v, -4f, 4f) * DampingScale * dampingBoost * firm;
            // Standing still, never more than would stop this corner moving in one step: on a light home-made frame the firm
            // shocks overshot every step, and it buzzed on the spot.
            float still = 1f - Mathf.Clamp01((rb.linearVelocity.magnitude - 0.8f) / 0.8f);
            {
                // At any speed, never more than would stop this corner moving in one step: past that a plain damper
                // overshoots and pumps energy in (light builds on firm shocks bounced about as you steered).
                float most = MassAt(ContactPoint, n) * Mathf.Abs(v) / dt;
                damper = Mathf.Clamp(damper, -most, most);
            }
            if (still > 0f)
            {
                float cap = 0.5f * MassAt(ContactPoint, n) * Mathf.Abs(v) / dt;
                damper = Mathf.Lerp(damper, Mathf.Clamp(damper, -cap, cap), still);
            }

            float f = Mathf.Max(0f, spring + damper);
            float upDot = Mathf.Max(Vector3.Dot(n, up), 0.4f);
            Load = f / upDot;
            Vector3 force = n * Load;
            rb.AddForceAtPosition(force, ContactPoint);
            if (groundBody != null) groundBody.AddForceAtPosition(-force, ContactPoint);
        }

        static float Ease(float a, float b, float t) { t = Mathf.Clamp01((t - a) / (b - a)); return t * t * (3f - 2f * t); }

        /// <summary>How heavy the truck feels to a push at this point along n (less at the corners, where a push also tips it).</summary>
        float MassAt(Vector3 point, Vector3 n)
        {
            Vector3 arm = point - rb.worldCenterOfMass;
            Vector3 turn = rb.transform.InverseTransformDirection(Vector3.Cross(arm, n)), i = rb.inertiaTensor;
            return 1f / (1f / rb.mass + turn.x * turn.x / i.x + turn.y * turn.y / i.y + turn.z * turn.z / i.z);
        }

        /// <summary>Step 2: spin the wheel with drive and brake torque, and get grip and drag from the ground.</summary>
        public void StepTyre(float driveTorque, float brakeTorque, float dt)
        {
            if (!Grounded)
            {
                Omega += driveTorque / inertia * dt;
                Omega = FrictionTowardZero(Omega, brakeTorque + 5f, dt);
                SlipRatio = 0f; SlipAngleDeg = 0f; Traction = 0f; Resistance = 0f; Sinkage = 0f; GripLimit = 0f;
                Surface = "air";
                return;
            }

            Vector3 n = ContactNormal;
            Vector3 fwd = Vector3.ProjectOnPlane(steeredForward, n).normalized;
            Vector3 side = Vector3.Cross(n, fwd);
            Vector3 vel = rb.GetPointVelocity(ContactPoint);
            if (groundBody != null) vel -= groundBody.GetPointVelocity(ContactPoint);
            float vx = Vector3.Dot(vel, fwd);
            float vy = Vector3.Dot(vel, side);

            float W = Load;
            float WkN = W * 0.001f;
            // Airing down makes the tyre bulge: a longer footprint (more soil to push on) but a vaguer, draggier tyre.
            float softness = Mathf.Sqrt(240f / Mathf.Max(tyrePressureKPa, 50f));
            float patch = flatPatchLength * softness * Mathf.Sqrt(Mathf.Clamp(W / 5500f, 0.2f, 2.5f));

            // ---- Soil under the tyre ----
            SoilParams s = HardSurface;
            float z0 = 0f, zNew = 0f, toBase = 0f, contactLen = patch;
            DeformableTerrain terrain = onDeformable ? ground : null;
            if (terrain != null)
            {
                // Read the soil just ahead of the tyre: that is the ground about to be pressed.
                float dir = Mathf.Abs(vx) > 0.05f ? Mathf.Sign(vx) : 0f;
                Vector3 lead = ContactPoint + fwd * (dir * (patch * 0.5f + terrain.Grid.Cell));
                SoilSample sample = terrain.SampleSoil(lead);
                s = sample.Soil;
                toBase = sample.DepthToBase;
                float pMax = tyrePressureKPa * 1.15f + 25f; // carcass stiffness adds a little to inflation pressure
                // Hard landings briefly multiply the load; past half the tyre's radius the axle and body take over.
                // Airing down lengthens the footprint, so the tyre presses like a much bigger wheel and floats.
                float footprintRadius = radius * Mathf.Min(softness * softness, 3f);
                z0 = Mathf.Min(SoilModel.Sinkage(s, Mathf.Min(WkN, 15f), footprintRadius, width, pMax), radius * 0.45f);
                // Momentum: the soil needs a moment to give way, so a fast tyre skims over the top.
                float dwell = patch / softness / Mathf.Max(Mathf.Abs(vx), 0.05f);
                z0 *= SoilModel.SinkShare(dwell, SinkTime);
                zNew = Mathf.Clamp(z0 - sample.Packed, 0f, toBase);
                contactLen = SoilModel.ContactLength(radius, z0, patch);
                Surface = sample.Name;
                if (s.packedGrip > 0f) s.tyreFriction += s.packedGrip * Mathf.Clamp01(sample.Packed / 0.05f);
            }
            else Surface = groundBody != null ? "object" : "hard";
            Sinkage = z0;
            lastSink = terrain != null ? z0 : 0f;

            // ---- What the tread does with this ground ----
            TyreTread tread = Tread;
            float mudClog = 1f;
            float lugsIn = Mathf.Clamp01(z0 / 0.02f);
            if (tread != null)
            {
                // Lugs only dig in once the tyre has sunk a little (lugsIn); on firm ground it is rubber against dirt.
                s.treadBite = Mathf.Lerp(1f, s.treadBite * tread.softBite, lugsIn);
                s.tyreRolling *= tread.rolling;
                s.tyreFriction *= tread.dryGrip;
                // Sticky soil fills the tread when it is spinning in it; open lugs fling it back out.
                mudClog = Mathf.Lerp(1f, tread.mudClean, s.sticky);
            }
            // A soft tyre flexes more on hard ground (more drag), but on soft ground it floats instead of ploughing (less).
            s.tyreRolling *= Mathf.Lerp(softness, 1f / softness, lugsIn);
            float cornering = (tread != null ? tread.cornering : corneringStiffness) / softness;
            // On slick ground the tyre builds side force gently, so slides are long and catchable instead of twitchy.
            cornering *= Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(s.tyreFriction / 0.6f));

            // ---- Rolling drag: tyre flexing + compacting new soil + a little rut-wall drag + soil heaped in front ----
            float soilDragKN = 0f;
            if (terrain != null)
            {
                soilDragKN = SoilModel.CompactionResistance(s, width, zNew)
                           + 0.1f * SoilModel.CompactionResistance(s, width, z0)
                           + SoilModel.BulldozeResistance(s, width, z0);
                soilDragKN *= SoilDragScale;
            }
            // Wet soil drags harder the faster you push through it (only once the tyre is in it).
            if (s.speedDrag > 0f) soilDragKN += WkN * s.speedDrag * Mathf.Abs(vx) * Mathf.Clamp01(z0 / 0.04f);
            float tyreDrag = W * s.tyreRolling;
            float soilDrag = Mathf.Min(soilDragKN * 1000f, W * 0.6f);
            Resistance = tyreDrag + soilDrag;

            // ---- Spin the wheel ----
            Omega += driveTorque / inertia * dt;
            float spinBefore = Omega;
            Omega = FrictionTowardZero(Omega, brakeTorque, dt);
            // If the brakes stopped the wheel, whatever brake torque is left over holds it still against the ground.
            bool held = Omega == 0f && brakeTorque > 0f;
            float holdTorque = held ? brakeTorque - Mathf.Abs(spinBefore) * inertia / dt : 0f;

            // ---- Grip ----
            float wr = Omega * radius;
            float slipV = wr - vx;
            float denom = Mathf.Max(Mathf.Max(Mathf.Abs(wr), Mathf.Abs(vx)), 1f);
            SlipRatio = slipV / denom;
            float alpha = Mathf.Atan2(vy, Mathf.Max(Mathf.Abs(vx), 0.5f));
            SlipAngleDeg = alpha * Mathf.Rad2Deg;

            float mShare = Mathf.Max(W / 9.81f, rb.mass * 0.04f);
            float fxStick = held
                ? slipV * mShare / dt                                           // wheel held by the brakes
                : slipV / ((1f / mShare + radius * radius / inertia) * dt);    // wheel and truck meet halfway
            float fyStick = -vy * mShare / dt;
            float fyTyre = -cornering * W * alpha;
            float fx = fxStick;
            float fy = Mathf.Abs(fyTyre) < Mathf.Abs(fyStick) ? fyTyre : fyStick;

            float tanA = Mathf.Tan(Mathf.Min(Mathf.Abs(alpha), 1.2f));
            float slipMag = Mathf.Min(1f, Mathf.Sqrt(SlipRatio * SlipRatio + tanA * tanA));
            float cap = s.tyreFriction * W * SoilModel.TyreSlipCurve(slipMag, s.peakSlip, s.slideGrip);
            if (terrain != null)
            {
                // On firm ground grip is rubber against dirt. Once the tyre has sunk in, the lugs push on
                // the soil itself, so the soil's shear strength sets the limit instead of the slick surface.
                float soilCap = SoilModel.ShearStrength(s, width * contactLen, WkN) * 1000f
                              * SoilModel.SlipFactor(Mathf.Max(slipMag, 0.04f), contactLen, s.shearK);
                // Only a tyre that has bitten into the soil is limited by how strong the soil is; one rolling on
                // firm ground (grass, hardpack) grips like rubber on that surface, so it stops properly at low speed.
                cap = Mathf.Lerp(cap, Mathf.Min(cap + soilCap, soilCap), lugsIn);
                dbgSoilCap = soilCap; dbgArea = width * contactLen; dbgC = s.cohesion; dbgPhi = s.frictionAngle * Mathf.Rad2Deg; dbgBite = s.treadBite;
            }
            cap *= mudClog;
            dbgMu = s.tyreFriction; dbgCurve = SoilModel.TyreSlipCurve(slipMag, s.peakSlip, s.slideGrip); dbgClog = mudClog; dbgLugs = lugsIn; dbgSlip = slipMag;
            WaterDepth = Water.Depth(ContactPoint);
            if (WaterDepth > 0.05f) { cap *= Water.GripInWater; Surface += " (in water)"; }
            GripLimit = cap;
            float mag = Mathf.Sqrt(fx * fx + fy * fy);
            if (mag > cap && mag > 0f) { float scale = cap / mag; fx *= scale; fy *= scale; }

            Traction = fx;
            // Rolling drag acts on the truck against its motion. Up to its full size it also holds a
            // stopped truck still, but it never pushes the truck backwards.
            // Soil drag is the work of pressing a new rut, so it only acts while rolling; a stopped tyre
            // sitting in its hole is held by the hole's shape instead (the rays feel the rut's front wall).
            float roll = -Mathf.Clamp(vx * mShare / dt, -tyreDrag, tyreDrag)
                         - Mathf.Sign(vx) * soilDrag * Mathf.Clamp01(Mathf.Abs(vx) / 0.5f);
            Vector3 force = fwd * (fx + roll) + side * fy;
            rb.AddForceAtPosition(force, ContactPoint);
            if (groundBody != null) groundBody.AddForceAtPosition(-force, ContactPoint);
            float groundTorque = fx * radius;
            if (held) groundTorque = Mathf.Sign(groundTorque) * Mathf.Max(0f, Mathf.Abs(groundTorque) - holdTorque);
            Omega -= groundTorque / inertia * dt;

            // ---- Change the ground ----
            if (terrain != null) Deform(terrain, s, fwd, vx, z0, zNew, toBase, patch, dt);
        }

        void Deform(DeformableTerrain terrain, in SoilParams s, Vector3 fwd, float vx, float z0, float zNew,
                    float toBase, float patch, float dt)
        {
            Vector2 heading = new Vector2(fwd.x, fwd.z);
            if (heading.sqrMagnitude < 1e-4f) return;
            heading.Normalize();
            float travelled = Mathf.Abs(vx) * dt;

            // Rut: the soil gives way as the tyre rolls onto it (fast), or slowly creeps if parked.
            if (zNew > 0.0005f)
            {
                float rate = Mathf.Clamp01(travelled / Mathf.Max(patch * 0.5f, 0.05f) + dt * 1.5f);
                Vector3 centre = ContactPoint - fwd * (Mathf.Sign(vx) * travelled * 0.5f);
                DeformableTerrain.ApplyStampAll(new TerrainStamp
                {
                    Kind = StampKind.Rut,
                    Center = centre,
                    Forward = heading,
                    Length = Mathf.Max(patch, travelled + patch * 0.5f),
                    Width = width,
                    Amount = zNew * rate,
                    Limit = z0,
                    SideFraction = s.displaced,
                    SoilLayer = -1,
                });
            }

            // Spinning: a tyre turning faster than the ground moves digs itself down and throws soil back.
            float wr = Omega * radius;
            float excessSlip = Mathf.Abs(wr - vx) - 0.2f * Mathf.Abs(wr);
            if (s.excavation > 0f && excessSlip > 0f && toBase > 0.002f)
            {
                // Faster spinning throws more mud, but only up to a point: past a couple of m/s it mostly sprays.
                float dig = Mathf.Min(s.excavation * Mathf.Min(excessSlip, 2f) * dt, toBase);
                Vector2 throwDir = heading * Mathf.Sign(wr);
                DeformableTerrain.ApplyStampAll(new TerrainStamp
                {
                    Kind = StampKind.Spin,
                    Center = ContactPoint,
                    Forward = throwDir,
                    Length = patch,
                    Width = width,
                    Amount = dig,
                    SideFraction = 0.3f,
                    BackFraction = 0.6f,
                    SoilLayer = -1,
                });
            }
        }

        bool CastNearest(Vector3 origin, Vector3 dir, float maxDist, out RaycastHit best)
        {
            int count = Physics.RaycastNonAlloc(origin, dir, HitBuffer, maxDist, ~0, QueryTriggerInteraction.Ignore);
            best = default;
            float bestDist = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (HitBuffer[i].rigidbody == rb) continue;
                Ride(ref HitBuffer[i], dir);
                if (HitBuffer[i].distance < bestDist) { bestDist = HitBuffer[i].distance; best = HitBuffer[i]; }
            }
            return bestDist < float.MaxValue;
        }

        static readonly Dictionary<Rigidbody, bool> junkBodies = new Dictionary<Rigidbody, bool>();
        /// <summary>Scrap lying about (a door, a hood, a tyre), not something made to drive on like plank ramps or cribbing.</summary>
        static bool IsJunk(Rigidbody body)
        {
            if (junkBodies.TryGetValue(body, out bool junk)) return junk;
            if (junkBodies.Count > 4096) junkBodies.Clear();
            var lp = body.GetComponent<Offroad.Salvage.LoosePart>();
            junk = lp != null && lp.partId != null && lp.partId.StartsWith("junk.");
            junkBodies[body] = junk;
            return junk;
        }

        /// <summary>How far a tyre rides up on light loose junk (a car door, a hood, an old tyre) before it squashes or shoves it instead.</summary>
        public const float LooseRide = 0.06f;
        /// <summary>Junk lighter than this share of the truck is "light": a bump under the tyre, not a ramp to climb.</summary>
        public const float LightShare = 0.15f;

        /// <summary>
        /// A tyre rolling onto a light loose thing feels a bump of at most LooseRide, not the thing's full height. Without
        /// this, a small truck's tyres climbed a car door lying flat and the truck could end up beached on it, every wheel
        /// in the air. The tyre still presses on the junk (its load goes into it), so it gets pushed about.
        /// </summary>
        void Ride(ref RaycastHit h, Vector3 dir)
        {
            var body = h.rigidbody;
            if (body == null || body.isKinematic || rb == null || body.mass >= rb.mass * LightShare || !IsJunk(body)) return;
            float groundY = DeformableTerrain.HeightAt(h.point, h.point.y - 1f);
            float above = h.point.y - groundY - LooseRide;
            if (above <= 0f || dir.y > -0.5f) return;
            float extra = above / -dir.y;
            h.distance += extra;
            h.point += dir * extra;
        }

        float FrictionTowardZero(float omega, float torque, float dt)
        {
            float d = torque / inertia * dt;
            if (Mathf.Abs(omega) <= d) return 0f;
            return omega - Mathf.Sign(omega) * d;
        }

        void Update()
        {
            if (visual == null) return;
            spinAngle = Mathf.Repeat(spinAngle + Omega * Mathf.Rad2Deg * Time.deltaTime, 360f);
            visual.localPosition = Vector3.down * Extension;
            visual.localRotation = Quaternion.Euler(0f, SteerAngle, 0f) * Quaternion.Euler(spinAngle, 0f, 0f);
        }
    }
}
