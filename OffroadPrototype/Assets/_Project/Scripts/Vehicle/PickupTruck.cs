using Offroad.Player;
using UnityEngine;

namespace Offroad.Vehicle
{
    public enum DriveMode { TwoHigh, FourHigh, FourLow }

    /// <summary>
    /// The driving model for a truck: engine, automatic gearbox with a torque converter, part-time 4x4
    /// with low range, open diffs and a selectable rear locker. Its defaults are a full-size half-ton
    /// pickup (V8, 10-speed); trucks built from parts (Parts/VehicleFactory) fill these numbers in from
    /// their engine, axles and tyres. All of them can be tuned while driving.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class PickupTruck : MonoBehaviour
    {
        [Header("Wheels")]
        public RaycastWheel frontLeft;
        public RaycastWheel frontRight;
        public RaycastWheel rearLeft;
        public RaycastWheel rearRight;

        [Header("Driver")]
        [Tooltip("Someone is at the wheel. With nobody in it, the truck ignores the controls and holds its brakes.")]
        public bool hasDriver = true;
        [Tooltip("Name shown on screen.")]
        public string displayName = "Pickup";
        [Tooltip("Dev menu: saved tweaks are kept apart per kind of truck by this prefix (empty = the pickup).")]
        public string tuningKey = "";
        [Tooltip("A trailer: nobody drives it, it rolls free while towed and holds its brakes when parked.")]
        public bool isTrailer;
        /// <summary>Set by its hitch while a truck tows it: brakes off.</summary>
        [System.NonSerialized] public bool towed;
        /// <summary>
        /// No wheels of its own (a finished machine): it rests on its frame like a sled. Nothing holds it but the ground,
        /// its anchor or a rope, so a winch can drag it anywhere. Set by the factory from the blueprint, so every PC agrees.
        /// </summary>
        [System.NonSerialized] public bool Skids;
        /// <summary>Set by its hitch: how hard the towing truck is braking (0-1). Trailer brakes follow it.</summary>
        [System.NonSerialized] public float towBrake;
        /// <summary>How hard this truck is braking right now, 0-1 (a trailer behind it brakes with it).</summary>
        public float BrakeOut { get; private set; }

        [Header("Tyres (index into TyreCatalog)")]
        public int tyreSize = TyreCatalog.StockSize;
        [Tooltip("The size this truck left the factory on: bigger or smaller tyres are judged against it.")]
        public int stockTyreSize = TyreCatalog.StockSize;
        public int tyreTread = TyreCatalog.StockTread;
        [Tooltip("Inflation pressure, kPa (240 = 35 psi). Air down for soft ground.")]
        public float tyrePressureKPa = 240f;

        [Header("Body")]
        public float mass = 2400f;
        [Tooltip("Centre of mass, relative to the truck's origin (origin = ground level under the middle of the wheelbase).")]
        public Vector3 centerOfMass = new Vector3(0f, 0.78f, 0.25f);
        [Tooltip("Rotational inertia: pitch, yaw, roll (kg m^2).")]
        public Vector3 inertia = new Vector3(5600f, 6200f, 1250f);
        [Tooltip("Drag coefficient x frontal area (m^2).")]
        public float dragArea = 1.55f;
        [Tooltip("Body size for water drag (m).")]
        public float bodyWidth = 2.0f, bodyLength = 5.8f;
        /// <summary>How deep in water the truck is standing (m), for the HUD.</summary>
        public float InWater { get; private set; }

        [Header("Engine (5.0 V8 class)")]
        [Tooltip("Engine speeds (rpm) for the torque table below.")]
        public float[] torqueRpm = { 700f, 1500f, 2500f, 4000f, 5500f, 6500f };
        [Tooltip("Engine torque (Nm) at each of those speeds, full throttle.")]
        public float[] torqueNm = { 330f, 430f, 500f, 555f, 525f, 450f };
        [Tooltip("Multiplies the whole torque table: a quick way to try a weaker or stronger engine.")]
        public float engineTorqueScale = 1f;
        public float idleRpm = 700f;
        public float redlineRpm = 6300f;
        [Tooltip("Engine speed the torque converter lets the engine reach at full throttle with the wheels held still.")]
        public float stallRpm = 2400f;
        [Tooltip("Torque converter multiplication at stall.")]
        public float stallTorqueRatio = 2.0f;
        [Tooltip("Engine braking torque at 3000 rpm with throttle closed, Nm.")]
        public float engineBraking = 70f;

        [Header("Transmission")]
        public float[] gearRatios = { 4.70f, 2.99f, 2.15f, 1.80f, 1.52f, 1.28f, 1.00f, 0.85f, 0.69f, 0.64f };
        public float reverseRatio = 4.87f;
        public float finalDrive = 3.55f;
        public float lowRangeRatio = 2.64f;
        public float drivelineEfficiency = 0.85f;
        public float shiftTime = 0.25f;
        [Tooltip("Shortest time the automatic stays in a gear before shifting again.")]
        public float minTimeInGear = 0.8f;

        [Header("4x4")]
        public DriveMode driveMode = DriveMode.TwoHigh;
        public bool rearLocker;
        [Tooltip("Highest gear the automatic uses in 4L (low range is for crawling).")]
        public int maxGearInLow = 3;
        [Tooltip("In 4L the first half of the pedal gives only a quarter of the power, for crawling.")]
        public bool gentleLowRangePedal = true;

        [Header("Steering")]
        public float maxSteerAngle = 34f;
        public float steerSpeed = 110f;
        [Tooltip("Share of full steering left at 100 km/h.")]
        public float highSpeedSteer = 0.35f;

        [Header("Anti-roll bars, N/m")]
        public float frontAntiRoll = 24000f;
        public float rearAntiRoll = 9000f;

        [Header("Brakes")]
        public float brakeFrontShare = 0.62f;
        public float handbrakeTorque = 3500f;

        // ---- Readouts ----
        public int Gear { get; private set; } = 1;     // -1 reverse, 1..10 forward
        public float EngineRpm { get; private set; }
        /// <summary>Out of fuel: it makes no power and rolls to a stop.</summary>
        [System.NonSerialized] public bool engineDead;
        public float SpeedKmh { get; private set; }
        public float ThrottleOut { get; private set; }
        public float EngineTorqueOut { get; private set; }
        public float WheelTorqueOut { get; private set; }
        public bool Shifting => shiftTimer > 0f;

        Rigidbody rb;
        RaycastWheel[] wheels;
        /// <summary>
        /// Set by the factory for a vehicle built from parts: every wheel it has, any number (a one-axle trailer, a trike, a
        /// six-wheeler), each knowing whether it steers, drives and which axle it's on. Null: the four named wheels.
        /// </summary>
        [System.NonSerialized] public RaycastWheel[] builtWheels;
        // Wheels sorted by axle (for anti-roll bars, lockers and diffs), and the left/right pair of each axle (null if it has one wheel).
        readonly System.Collections.Generic.List<(RaycastWheel l, RaycastWheel r)> axlePairs = new System.Collections.Generic.List<(RaycastWheel, RaycastWheel)>();
        float steer;
        /// <summary>The steering angle right now, degrees (sent to other PCs, which point each wheel from it).</summary>
        public float SteerNow => steer;
        float shiftTimer;
        float reverseHold;
        float inGearTime;
        float stockRadius, stockWidth, stockInertia;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.solverIterations = 12;
            rb.maxDepenetrationVelocity = 2f;   // a belly touching a ramp slides off it instead of being shot away
            rb.linearDamping = 0f;
            rb.angularDamping = 0.05f;
            Treads = new TyreTread[TyreCatalog.Treads.Length];
            for (int i = 0; i < Treads.Length; i++) Treads[i] = TyreCatalog.Treads[i].Copy();
            SetUpWheels();
            EngineRpm = idleRpm;
            if (GetComponent<Winch>() == null) gameObject.AddComponent<Winch>();
        }

        void SetUpWheels()
        {
            ApplyBody();
            if (builtWheels != null && builtWheels.Length > 0) wheels = builtWheels;   // a build: its own wheels, roles set by the factory
            else
            {
                wheels = new[] { frontLeft, frontRight, rearLeft, rearRight };
                // A stock truck: the front axle steers (and drives in 4x4), the rear always drives.
                for (int i = 0; i < 4; i++)
                {
                    var w = wheels[i];
                    w.front = i < 2; w.steers = i < 2; w.driven = i >= 2; w.fourWdDriven = i < 2;
                    w.axle = i < 2 ? 0 : 1; w.left = i % 2 == 0;
                }
            }
            foreach (var w in wheels) w.Init(rb);
            stockRadius = wheels[0].radius; stockWidth = wheels[0].width; stockInertia = wheels[0].inertia;
            Group();
            ApplyTyres();
        }

        /// <summary>Garage: the parts were swapped (new wheels, weight, engine). Pick everything up again.</summary>
        public void Reinit()
        {
            SetUpWheels();
            steer = 0f; Gear = 1; shiftTimer = 0f;
            EngineRpm = idleRpm;
        }

        /// <summary>Push mass, centre of mass and inertia to the physics body (after changing them).</summary>
        public void ApplyBody()
        {
            rb.mass = mass;
            rb.centerOfMass = centerOfMass;
            rb.inertiaTensor = inertia;
            rb.inertiaTensorRotation = Quaternion.identity;
        }

        public TyreSize CurrentSize => TyreCatalog.Sizes[Mathf.Clamp(tyreSize, 0, TyreCatalog.Sizes.Length - 1)];
        /// <summary>This truck's own copy of the tread list, so tuning one in the dev menu never changes the catalog.</summary>
        public TyreTread[] Treads { get; private set; }
        /// <summary>Built from parts: every wheel keeps its own size and tread (see <see cref="ApplyTyres"/>).</summary>
        [System.NonSerialized] public bool ownTyres;
        public TyreTread CurrentTread => Treads[Mathf.Clamp(tyreTread, 0, Treads.Length - 1)];

        /// <summary>
        /// Fit the chosen tyres to all four wheels. Bigger tyres lift the truck (the wheel centres sit
        /// higher off the ground), gear it taller and are heavier to spin; wider ones sink less.
        /// </summary>
        public void ApplyTyres()
        {
            // A built vehicle keeps each wheel as it was bolted on (a wooden wheel at the back, a tyre at the front),
            // until someone fits a new set.
            if (ownTyres && tyreSize == stockTyreSize)
            {
                foreach (var wheel in wheels)
                {
                    wheel.tyrePressureKPa = tyrePressureKPa;
                    wheel.Tread = Treads[Mathf.Clamp(wheel.ownTread >= 0 ? wheel.ownTread : tyreTread, 0, Treads.Length - 1)];
                }
                return;
            }
            TyreSize size = CurrentSize;
            TyreTread tread = CurrentTread;
            var stock = TyreCatalog.Sizes[Mathf.Clamp(stockTyreSize, 0, TyreCatalog.Sizes.Length - 1)];
            float r = size.Radius, w = size.Width;
            float inertiaScale = size.massKg / stock.massKg * (r * r) / (stock.Radius * stock.Radius);
            foreach (var wheel in wheels)
            {
                wheel.radius = r;
                wheel.width = w;
                wheel.inertia = stockInertia * inertiaScale;
                wheel.tyrePressureKPa = tyrePressureKPa;
                wheel.Tread = tread;
                if (wheel.visual != null)
                    wheel.visual.localScale = new Vector3(w / stockWidth, r / stockRadius, r / stockRadius);
            }
        }

        /// <summary>
        /// Co-op: another PC is driving this truck (or parking it). It stops simulating here and just
        /// shows where that PC says it is; its body becomes kinematic.
        /// </summary>
        public bool Remote { get; private set; }

        public void SetRemote(bool remote, Vector3 velocity = default, Vector3 angularVelocity = default)
        {
            if (remote == Remote) return;
            Remote = remote;
            rb.isKinematic = remote;
            if (!remote)
            {
                rb.linearVelocity = velocity;
                rb.angularVelocity = angularVelocity;
            }
        }

        /// <summary>Co-op: the speed another PC reports for this truck, for labels and the HUD.</summary>
        public void ShowRemoteSpeed(float kmh) => SpeedKmh = kmh;

        /// <summary>Co-op: engine rpm and throttle another PC reports, for the engine sound.</summary>
        public void ShowRemoteEngine(float rpm, float throttle) { EngineRpm = rpm; ThrottleOut = throttle; }

        public Rigidbody Body => rb;

        void Update()
        {
            if (Remote) return;
            var input = hasDriver ? InputReader.Instance : null;
            if (input == null) return;
            if (input.DriveModePressed)
                driveMode = (DriveMode)(((int)driveMode + 1) % 3);
            if (input.LockerPressed) rearLocker = !rearLocker;
            // In the garage bay (or on a test drive) the controller's Back button opens the garage instead.
            if (input.ResetPressed && !(input.UsingPad && Offroad.Garage.GarageBuilder.WantsBackButton(this))) Recover();
            WatchForBeached(input);
        }

        /// <summary>
        /// Safety net: if something wild happens in the physics (a part wedged inside something solid can kick a light
        /// home-made vehicle at hundreds of km/h), take the impossible speed away instead of letting it fly off the map.
        /// Nothing in this game should pass 250 km/h, spin ~3 turns a second, or gain 36 km/h in one physics step.
        /// </summary>
        void CatchRunaway(float dt)
        {
            Vector3 v = rb.linearVelocity, w = rb.angularVelocity;
            Vector3 before = lastVelocity;
            lastVelocity = v;
            const float MaxSpeed = 70f, MaxSpin = 18f, MaxGain = 10f;   // m/s, rad/s, m/s of speed gained in one physics step
            bool kicked = v.magnitude > before.magnitude + MaxGain;     // a crash slows you; only a glitch speeds you up that fast
            bool wild = kicked || v.magnitude > MaxSpeed || w.magnitude > MaxSpin;
            if (!wild) return;
            Debug.LogWarning($"[Truck] {displayName} caught a physics kick ({v.magnitude:0} m/s, spin {w.magnitude:0.0}); calming it");
            rb.linearVelocity = kicked ? Vector3.ClampMagnitude(before, MaxSpeed * 0.5f) : Vector3.ClampMagnitude(v, MaxSpeed * 0.5f);
            rb.angularVelocity = Vector3.ClampMagnitude(w, 3f);
            lastVelocity = rb.linearVelocity;
        }

        Vector3 lastVelocity;

        void FixedUpdate()
        {
            if (setDownPending)
            {
                // Wait until its axles have taken their places (a frame or two), holding it still, then set it down.
                if (Time.frameCount <= setDownFrame + 1 && !rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; return; }
                setDownPending = false;
                if (!Remote && !rb.isKinematic) SetDown(transform.position, transform.rotation);
            }
            if (Remote) return;
            if (Locked) { SpeedKmh = 0f; return; }
            if (Skids) { SpeedKmh = rb.linearVelocity.magnitude * 3.6f; return; }   // a sled: the ground and its frame do the rest
            float dt = Time.fixedDeltaTime;
            CatchRunaway(dt);
            var input = hasDriver ? InputReader.Instance : null;
            float throttleIn = input != null ? input.Throttle : 0f;
            float brakeIn = input != null ? input.Brake : 0f;
            float steerIn = input != null ? input.Steer : 0f;
            bool handbrake = input != null && input.Handbrake;

            float fwdSpeed = Vector3.Dot(rb.linearVelocity, transform.forward);
            SpeedKmh = rb.linearVelocity.magnitude * 3.6f;

            // ---- Forward / reverse like a game automatic: hold brake when stopped to back up ----
            if (Gear > 0 && brakeIn > 0.1f && throttleIn < 0.05f && fwdSpeed < 0.5f)
            {
                reverseHold += dt;
                if (reverseHold > 0.25f) { Gear = -1; reverseHold = 0f; }
            }
            else if (Gear < 0 && throttleIn > 0.1f && brakeIn < 0.05f && fwdSpeed > -0.5f)
            {
                reverseHold += dt;
                if (reverseHold > 0.25f) { Gear = 1; reverseHold = 0f; }
            }
            else reverseHold = 0f;

            float throttle = Gear > 0 ? throttleIn : brakeIn;
            if (engineDead) throttle = 0f;
            // Low range softens the pedal (as real trucks do) so you can crawl without spinning the tyres.
            if (driveMode == DriveMode.FourLow && gentleLowRangePedal) throttle *= throttle;
            float brake = Gear > 0 ? brakeIn : throttleIn;
            if (towed) brake = Mathf.Max(brake, towBrake);
            BrakeOut = brake;
            ThrottleOut = throttle;

            // ---- Steering (Ackermann: inside wheel turns more) ----
            float speedFactor = Mathf.Lerp(1f, highSpeedSteer, Mathf.Clamp01(Mathf.Abs(fwdSpeed) / 27.8f));
            steer = Mathf.MoveTowards(steer, steerIn * maxSteerAngle * speedFactor, steerSpeed * dt);
            ApplyAckermann(steer);

            // ---- Suspension for all wheels first, then anti-roll bars ----
            float boost = DampingBoost(throttle, brake);
            foreach (var w in wheels) { w.dampingBoost = boost; w.StepSuspension(dt); }
            foreach (var (l, r) in axlePairs) if (l != null && r != null) AntiRoll(l, r, l.front ? frontAntiRoll : rearAntiRoll);

            // ---- Engine, converter and gearbox ----
            bool fourWd = driveMode != DriveMode.TwoHigh;
            float ratio = (Gear < 0 ? -reverseRatio : gearRatios[Gear - 1]) * finalDrive
                          * (driveMode == DriveMode.FourLow ? lowRangeRatio : 1f);

            // The wheels the engine turns: the driven ones, and in 4x4 the ones a transfer case adds.
            float omegaSum = 0f; int nDriven = 0;
            foreach (var w in wheels) if (Drives(w, fourWd)) { omegaSum += w.Omega; nDriven++; }
            float wheelOmega = nDriven > 0 ? omegaSum / nDriven : 0f;
            float shaftRpm = Mathf.Abs(wheelOmega * ratio) * 60f / (2f * Mathf.PI);
            float stall = idleRpm + throttle * (stallRpm - idleRpm);
            float targetRpm = engineDead ? 0f : Mathf.Min(Mathf.Max(shaftRpm, stall), redlineRpm + 300f);
            EngineRpm = Mathf.Lerp(EngineRpm, targetRpm, 1f - Mathf.Exp(-dt * 10f));

            float coupling = Mathf.Clamp01(shaftRpm / Mathf.Max(stall, 1f));
            float multiply = Mathf.Lerp(stallTorqueRatio, 1f, coupling);
            float engineTorque = EngineRpm < redlineRpm ? throttle * TorqueAt(EngineRpm) : 0f;
            if (Shifting) engineTorque *= 0.5f;

            float wheelTorque = engineTorque * multiply * ratio * drivelineEfficiency;
            if (throttle < 0.05f && shaftRpm > idleRpm * 1.1f)
                wheelTorque -= Mathf.Sign(wheelOmega) * engineBraking * (shaftRpm / 3000f) * Mathf.Abs(ratio);

            EngineTorqueOut = engineTorque * multiply;
            WheelTorqueOut = wheelTorque;
            // Upshift on wheel speed (like a real gearbox), downshift on road speed so wheelspin doesn't make it hunt.
            float roadRpm = Mathf.Abs(fwdSpeed) / (nDriven > 0 ? DrivenRadius(fourWd) : wheels[0].radius) * Mathf.Abs(ratio) * 60f / (2f * Mathf.PI);
            UpdateGearbox(throttle, shaftRpm, roadRpm, dt);

            // ---- Split torque: open diffs give every driven wheel the same torque ----
            float perWheel = nDriven > 0 ? wheelTorque / nDriven : 0f;

            // Brakes: the pedal's total is shared front and rear by brakeFrontShare, then evenly across each end's wheels.
            int nFront = 0, nRear = 0; float maxSum = 0f;
            foreach (var w in wheels) { if (w.front) nFront++; else nRear++; maxSum += w.maxBrakeTorque; }
            float brakeTotal = brake * maxSum * 0.5f;
            float share = nFront == 0 ? 0f : nRear == 0 ? 1f : brakeFrontShare;
            float bf = nFront > 0 ? brakeTotal * share / nFront : 0f;
            float br = (nRear > 0 ? brakeTotal * (1f - share) / nRear : 0f) + (handbrake ? handbrakeTorque : 0f);
            bool parked = !towed && throttle < 0.05f && Mathf.Abs(fwdSpeed) < 0.3f, empty = !hasDriver && !towed;

            foreach (var w in wheels)
            {
                float b = w.front ? bf : br;
                // Keep the truck parked: hold the brakes when there's no throttle and it's almost stopped.
                if (parked) b = Mathf.Max(b, 800f);
                // Nobody inside: parking brake and all brakes on.
                if (empty) b = Mathf.Max(b, w.maxBrakeTorque + (w.front ? 0f : handbrakeTorque));
                w.StepTyre(Drives(w, fourWd) ? perWheel : 0f, b, dt);
            }

            // ---- Locked parts make wheels turn together ----
            if (rearLocker) foreach (var (l, r) in axlePairs) if (l != null && r != null && !l.front && Drives(l, fourWd)) LockPair(l, r);
            if (fourWd)
            {
                // Part-time transfer case: every driven axle's shaft is locked together.
                float all = 0f; int axles = 0;
                foreach (var (l, r) in axlePairs) if (AxleDrives(l, r, true)) { all += AxleOmega(l, r); axles++; }
                if (axles > 1)
                {
                    float shared = all / axles;
                    foreach (var (l, r) in axlePairs)
                        if (AxleDrives(l, r, true)) { float d = shared - AxleOmega(l, r); if (l != null) l.Omega += d; if (r != null) r.Omega += d; }
                }
            }

            // ---- Air drag ----
            Vector3 v = rb.linearVelocity;
            rb.AddForce(-0.5f * 1.2f * dragArea * v.magnitude * v);

            // ---- Water drag ----
            // Pushing the body through water: the wet part of the truck's front (or side, if it's
            // sliding) times the speed squared. About 0.9 m deep brings a stock pickup down to a crawl.
            float wet = 0f;
            foreach (var w in wheels)
            {
                Vector3 bottom = w.Grounded ? w.ContactPoint : w.transform.position - transform.up * w.radius;
                wet += Offroad.Terrain.Water.Depth(bottom);
            }
            wet = Mathf.Min(wet / wheels.Length, 1.7f);
            InWater = wet;
            if (wet > 0.02f)
            {
                Vector3 flat = Vector3.ProjectOnPlane(v, Vector3.up);
                Vector3 fwdFlat = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                float vf = Vector3.Dot(flat, fwdFlat);
                Vector3 vs = flat - fwdFlat * vf;
                const float rho = 1000f, cd = 0.9f;
                float frontArea = bodyWidth * wet, sideArea = bodyLength * wet;
                rb.AddForce(-0.5f * rho * cd * frontArea * Mathf.Abs(vf) * vf * fwdFlat
                            - 0.5f * rho * cd * sideArea * vs.magnitude * vs);
            }
        }

        float TorqueAt(float rpm)
        {
            if (rpm <= torqueRpm[0]) return torqueNm[0] * engineTorqueScale;
            for (int i = 1; i < torqueRpm.Length; i++)
                if (rpm <= torqueRpm[i])
                    return Mathf.Lerp(torqueNm[i - 1], torqueNm[i], (rpm - torqueRpm[i - 1]) / (torqueRpm[i] - torqueRpm[i - 1])) * engineTorqueScale;
            return torqueNm[torqueNm.Length - 1] * engineTorqueScale;
        }

        void UpdateGearbox(float throttle, float wheelRpm, float shaftRpm, float dt)
        {
            inGearTime += dt;
            if (shiftTimer > 0f) { shiftTimer -= dt; return; }
            if (inGearTime < minTimeInGear) return;
            if (Gear < 1) return;
            float up = Mathf.Lerp(2000f, 5800f, throttle);
            float down = Mathf.Lerp(1100f, 2800f, throttle);
            int topGear = driveMode == DriveMode.FourLow ? Mathf.Min(maxGearInLow, gearRatios.Length) : gearRatios.Length;
            if (Gear > topGear) { Gear = topGear; shiftTimer = shiftTime; return; }
            if (wheelRpm > up && shaftRpm > up * 0.6f && Gear < topGear) { Gear++; shiftTimer = shiftTime; inGearTime = 0f; }
            else if (shaftRpm < down && Gear > 1)
            {
                float rpmAfter = shaftRpm * gearRatios[Gear - 2] / gearRatios[Gear - 1];
                if (rpmAfter < up * 0.9f) { Gear--; shiftTimer = shiftTime; inGearTime = 0f; }
            }
        }

        void ApplyAckermann(float angle) { if (wheels != null) Steer(wheels, transform, angle); }

        /// <summary>
        /// Point every steering wheel at one turning centre (Ackermann: the inside wheel turns more), for any number of wheels.
        /// The centre lies on the line through the wheels that don't steer; `angle` is how far a wheel in the middle of the
        /// steering ones would turn. A rear-steering axle turns the other way by itself. Also used to show a remote truck.
        /// Positions are where the hubs really are on the body (their own local positions are only mount heights on a
        /// built vehicle: a rod-axle buggy once measured 0 by 0 and steered NaN).
        /// </summary>
        public static void Steer(RaycastWheel[] ws, Transform body, float angle)
        {
            if (Mathf.Abs(angle) < 0.01f) { foreach (var w in ws) if (w.steers) w.SteerAngle = 0f; return; }
            float refZ = 0f, midX = 0f; int nRef = 0;
            foreach (var w in ws) { Vector3 p = body.InverseTransformPoint(w.transform.position); midX += p.x; if (!w.steers) { refZ += p.z; nRef++; } }
            midX /= ws.Length;
            if (nRef == 0) { foreach (var w in ws) refZ += body.InverseTransformPoint(w.transform.position).z; refZ /= ws.Length; } else refZ /= nRef;
            float reach = 0f; int nSteer = 0;
            foreach (var w in ws) if (w.steers) { reach += body.InverseTransformPoint(w.transform.position).z - refZ; nSteer++; }
            if (nSteer == 0) return;
            reach = Mathf.Abs(reach / nSteer);
            if (reach < 0.3f) { foreach (var w in ws) if (w.steers) w.SteerAngle = angle; return; }
            float r = reach / Mathf.Tan(angle * Mathf.Deg2Rad);   // signed: + = turning centre to the right
            foreach (var w in ws)
            {
                if (!w.steers) continue;
                Vector3 p = body.InverseTransformPoint(w.transform.position);
                float across = r - (p.x - midX);
                if (Mathf.Abs(across) < 0.05f || Mathf.Sign(across) != Mathf.Sign(r)) across = Mathf.Sign(r) * 0.05f;   // the centre never inside the wheels
                float a = Mathf.Atan((p.z - refZ) / across) * Mathf.Rad2Deg;
                w.SteerAngle = float.IsFinite(a) ? Mathf.Clamp(a, -60f, 60f) : angle;
            }
        }

        static bool Drives(RaycastWheel w, bool fourWd) => w != null && (w.driven || fourWd && w.fourWdDriven);
        static bool AxleDrives(RaycastWheel l, RaycastWheel r, bool fourWd) => Drives(l, fourWd) || Drives(r, fourWd);
        static float AxleOmega(RaycastWheel l, RaycastWheel r) => l != null && r != null ? (l.Omega + r.Omega) * 0.5f : l != null ? l.Omega : r.Omega;
        float DrivenRadius(bool fourWd) { foreach (var w in wheels) if (Drives(w, fourWd)) return w.radius; return wheels[0].radius; }

        /// <summary>Sort the wheels into axles, each with its left and right wheel (one of them null on a single-wheel axle).</summary>
        void Group()
        {
            axlePairs.Clear();
            var seen = new System.Collections.Generic.List<int>();
            foreach (var w in wheels) if (!seen.Contains(w.axle)) seen.Add(w.axle);
            foreach (int a in seen)
            {
                RaycastWheel l = null, r = null;
                foreach (var w in wheels) if (w.axle == a) { if (w.left && l == null) l = w; else if (!w.left && r == null) r = w; }
                axlePairs.Add((l, r));
            }
        }

        void AntiRoll(RaycastWheel left, RaycastWheel right, float stiffness)
        {
            if (!left.Grounded && !right.Grounded) return;
            float diff = (left.Compression - right.Compression) * stiffness;
            Vector3 up = transform.up;
            if (left.Grounded) rb.AddForceAtPosition(up * diff, left.transform.position);
            if (right.Grounded) rb.AddForceAtPosition(-up * diff, right.transform.position);
        }

        static void LockPair(RaycastWheel a, RaycastWheel b)
        {
            float avg = (a.Omega + b.Omega) * 0.5f;
            a.Omega = avg; b.Omega = avg;
        }

        /// <summary>Moves the truck to a spot on the ground, facing `yaw` degrees (0 = north), stopped.</summary>
        public void TeleportTo(Vector3 ground, float yaw)
        {
            GetComponent<Winch>()?.Release();
            float y = Terrain.DeformableTerrain.HeightAt(ground, ground.y);
            SetDown(new Vector3(ground.x, y, ground.z), Quaternion.Euler(0f, yaw, 0f));
        }

        /// <summary>
        /// Backspace: put the truck back on its wheels. Where it is if that spot is clear; if it's beached on junk (a car
        /// door, a hood) it goes down beside the junk instead, a little back or to one side, so it doesn't land on it again
        /// or squash it. Only the truck moves, so it's the same for everyone in co-op.
        /// </summary>
        public void Recover()
        {
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up);
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 pos = transform.position;
            pos.y = Mathf.Max(pos.y, Terrain.DeformableTerrain.HeightAt(pos, pos.y));
            Vector3 half = FootprintHalf();
            float step = half.z * 2f + 0.4f, side = half.x * 2f + 0.4f;
            foreach (var off in new[] { Vector3.zero, -fwd * step, right * side, -right * side, fwd * step, -fwd * step * 2f })
            {
                Vector3 at = pos + off;
                if (!LooseUnder(at, rot, half)) { pos = at; break; }
            }
            SetDown(pos, rot);
            beachedFor = 0f;
        }

        /// <summary>Half the truck's size flat on the ground (x across, z along), from where its wheels and body reach.</summary>
        Vector3 FootprintHalf()
        {
            float hx = 0.5f, hz = 0.8f;
            Quaternion inv = Quaternion.Inverse(transform.rotation);
            foreach (var c in GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger || !c.enabled) continue;
                Vector3 l = inv * (c.bounds.center - transform.position);
                hx = Mathf.Max(hx, Mathf.Abs(l.x) + 0.2f); hz = Mathf.Max(hz, Mathf.Abs(l.z) + 0.3f);
            }
            if (wheels != null) foreach (var w in wheels) if (w != null)
            {
                Vector3 l = inv * (w.transform.position - transform.position);
                hx = Mathf.Max(hx, Mathf.Abs(l.x) + w.width * 0.5f); hz = Mathf.Max(hz, Mathf.Abs(l.z) + w.radius);
            }
            return new Vector3(Mathf.Min(hx, 3f), 0.8f, Mathf.Min(hz, 5f));
        }

        static readonly Collider[] looseHits = new Collider[32];
        /// <summary>Is anything loose (junk, a dropped part, another truck) lying where the truck would sit at `at`?</summary>
        bool LooseUnder(Vector3 at, Quaternion rot, Vector3 half)
        {
            float ground = GroundBelow(at, at.y - 2f);
            Vector3 centre = new Vector3(at.x, ground + 0.03f + half.y, at.z);
            int n = Physics.OverlapBoxNonAlloc(centre, half, looseHits, rot, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = looseHits[i];
                if (c.attachedRigidbody == rb || c.transform.IsChildOf(transform)) continue;
                if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) return true;
            }
            return false;
        }

        float beachedFor;
        /// <summary>The driver tries to go but no tyre touches anything: tell them how to get it back on its wheels.</summary>
        void WatchForBeached(InputReader input)
        {
            bool anyDown = false;
            if (wheels != null) foreach (var w in wheels) if (w != null && w.Grounded) { anyDown = true; break; }
            bool trying = Mathf.Abs(input.Throttle) > 0.1f || Mathf.Abs(input.Brake) > 0.1f;
            if (anyDown || wheels == null || wheels.Length == 0 || Skids || rb.linearVelocity.sqrMagnitude > 1f) { beachedFor = 0f; return; }
            if (!trying) return;
            float was = beachedFor;
            beachedFor += Time.deltaTime;
            if (was < BeachedHintAfter && beachedFor >= BeachedHintAfter)
                Offroad.UI.Notice.Show(input.UsingPad ? "Beached, no wheel on the ground! Press View to put it back on its wheels" : "Beached, no wheel on the ground! Backspace puts it back on its wheels");
        }
        /// <summary>Seconds stuck with every wheel in the air, pedal down, before the hint comes up.</summary>
        public const float BeachedHintAfter = 2.5f;


        // ---- Settling: a truck put somewhere (reset, teleport, garage) lands on its springs, not dropped onto them ----

        /// <summary>F2: seconds of extra-firm shocks after the truck is reset, teleported or put down.</summary>
        public static float SettleSeconds = 1f;
        /// <summary>F2: shocks x this when the truck is stopped with no pedal (it stops rocking sooner).</summary>
        public static float StillDamping = 1.8f;
        float settleLeft;

        /// <summary>Firm the shocks up for a moment, fading back to normal (after a reset, a build, a teleport).</summary>
        public void Settle() => settleLeft = SettleSeconds;

        bool setDownPending;
        /// <summary>A new truck: set it down on its springs once its parts have all woken up (its first physics step).</summary>
        public void SetDownOnFirstStep() { setDownPending = true; setDownFrame = Time.frameCount; Settle(); }
        int setDownFrame;

        /// <summary>
        /// Puts the truck at `pos` (x, z), turned `rot`, with its body at the height where the springs already hold
        /// its weight, stopped, and settles it. Nothing drops, so nothing bounces.
        /// </summary>
        public void SetDown(Vector3 pos, Quaternion rot)
        {
            GetComponent<Winch>()?.Release();
            pos.y = RestHeight(pos, rot, pos.y);
            rb.position = pos;
            rb.rotation = rot;
            transform.SetPositionAndRotation(pos, rot);
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            foreach (var w in wheels) if (w != null) { w.Omega = 0f; w.Prime(); }
            Physics.SyncTransforms();
            Settle();
        }

        /// <summary>Exactly where it was when the game was saved, at rest.</summary>
        public void PutExactly(Vector3 pos, Quaternion rot)
        {
            SetDown(pos, rot);
            rb.position = pos;
            transform.position = pos;
            foreach (var w in wheels) if (w != null) w.Prime();
            Physics.SyncTransforms();
        }

        /// <summary>The body height at (x, z) where every tyre touches and the springs carry the truck's weight.</summary>
        public float RestHeight(Vector3 pos, Quaternion rot, float fallback)
        {
            if (Skids) return SkidHeight(pos, rot, fallback);
            if (wheels == null || wheels.Length == 0) return fallback;
            Quaternion inv = Quaternion.Inverse(transform.rotation);
            float perWheel = rb.mass * -Physics.gravity.y / wheels.Length;
            float best = float.NegativeInfinity;
            foreach (var w in wheels)
            {
                if (w == null) continue;
                Vector3 local = rot * (inv * (w.transform.position - transform.position));
                Vector3 at = pos + local;
                float ground = GroundBelow(at, fallback - 2f);
                float sag = Mathf.Clamp(perWheel / Mathf.Max(w.springRate, 1f), 0f, w.travel * 0.9f);
                float y = ground + w.radius + (w.travel - sag) - local.y;
                if (y > best) best = y;
            }
            return best == float.NegativeInfinity ? fallback : best + 0.01f;
        }

        /// <summary>On its frame: the body height where its lowest point sits on the ground under it.</summary>
        float SkidHeight(Vector3 pos, Quaternion rot, float fallback)
        {
            Quaternion inv = Quaternion.Inverse(transform.rotation);
            float best = float.NegativeInfinity;
            foreach (var c in GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger || !c.enabled) continue;
                Bounds b = c.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    if (corner.y > b.min.y + 0.001f) continue;   // only the bottom corners can touch
                    Vector3 local = rot * (inv * (corner - transform.position));
                    float ground = GroundBelow(pos + local, fallback - 2f);
                    float y = ground - local.y;
                    if (y > best) best = y;
                }
            }
            return best == float.NegativeInfinity ? fallback : best + 0.02f;
        }

        static readonly RaycastHit[] groundHits = new RaycastHit[16];
        float GroundBelow(Vector3 p, float fallback)
        {
            // From a little above the ground (not the sky: tree tops and roofs are not ground).
            float top = Mathf.Max(Terrain.DeformableTerrain.HeightAt(p, p.y), p.y) + 2f;
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, top, p.z), Vector3.down, groundHits, 12f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                var c = groundHits[i].collider;
                if (c.attachedRigidbody == rb || c.transform.IsChildOf(transform)) continue;
                if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue;   // loose junk, other trucks
                if (groundHits[i].point.y > best) best = groundHits[i].point.y;
            }
            if (best > float.NegativeInfinity) return best;
            return Terrain.DeformableTerrain.HeightAt(p, fallback);
        }

        /// <summary>
        /// On the garage dolly, castors locked: it stays exactly where it was put. (An empty stand is far too light for its
        /// shocks, and hopped round the garage by itself.) A build that gets its own wheels is let go.
        /// </summary>
        public bool Locked
        {
            get => rb != null && rb.constraints == RigidbodyConstraints.FreezeAll;
            set
            {
                if (rb == null) rb = GetComponent<Rigidbody>();   // still being put together
                if (Locked == value) return;
                rb.constraints = value ? RigidbodyConstraints.FreezeAll : RigidbodyConstraints.None;
                if (value && !rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            }
        }

        /// <summary>Extra shock damping this step: settling after a reset, or stopped with no pedal.</summary>
        float DampingBoost(float throttle, float brake)
        {
            float boost = 1f;
            if (settleLeft > 0f)
            {
                float k = SettleSeconds > 0f ? settleLeft / SettleSeconds : 0f;
                boost += 3f * k;   // 4x fading to 1x
                settleLeft -= Time.fixedDeltaTime;
            }
            float still = 1f - Mathf.Clamp01((SpeedKmh - 2f) / 4f);   // full below 2 km/h, none above 6
            if (throttle < 0.05f) boost *= Mathf.Lerp(1f, StillDamping, still);
            return boost;
        }

        public RaycastWheel[] Wheels => wheels;
    }
}
