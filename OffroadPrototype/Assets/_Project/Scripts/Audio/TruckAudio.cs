using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>
    /// All the sounds one truck makes: engine (from rpm and throttle), tyres (by surface, rolling and slipping),
    /// suspension clunks when it bottoms out or slams down, and crashes. Works the same for other players'
    /// trucks, from what co-op sends (rpm, throttle, wheel spin and suspension).
    /// </summary>
    public class TruckAudio : MonoBehaviour
    {
        PickupTruck truck;
        EngineVoice engine;
        RecordedEngine recorded;
        TyreVoice tyres;
        float[] lastCompression;
        float[] clunkWait;
        float lastImpact;
        int cylinders = 3;
        float partsCheck, slowGas, slowRpm, steady;
        bool wasShifting;

        public static TruckAudio Attach(PickupTruck t)
        {
            var a = t.GetComponent<TruckAudio>();
            if (a == null) a = t.gameObject.AddComponent<TruckAudio>();
            return a;
        }

        void Awake()
        {
            truck = GetComponent<PickupTruck>();
            engine = Voice<EngineVoice>("Engine sound", new Vector3(0f, 0.6f, 1.4f), 4f, 140f);
            tyres = Voice<TyreVoice>("Tyre sound", new Vector3(0f, 0.3f, 0f), 3f, 90f);
            if (RecordedEngine.Available)
            {
                var go = new GameObject("Engine recordings");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(0f, 0.6f, 1.4f);
                recorded = go.AddComponent<RecordedEngine>();
            }
        }

        T Voice<T>(string name, Vector3 at, float near, float far) where T : SynthVoice
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at;
            var src = go.AddComponent<AudioSource>();
            Sfx.Setup3D(src, near, far);
            return go.AddComponent<T>();
        }

        void Update()
        {
            if (truck == null) return;
            partsCheck -= Time.deltaTime;
            if (partsCheck <= 0f) { partsCheck = 2f; cylinders = CountCylinders(); if (recorded != null) { var sz = EngineSize(out float tune); recorded.Use(sz, sz == RecordedEngine.Size.Small ? 3f : 4f, sz == RecordedEngine.Size.Big ? 160f : 120f); recorded.tune = tune; } }

            // Engine: runs while someone drives it (you, or another player).
            bool running = (truck.hasDriver || truck.Remote) && !truck.engineDead;
            engine.cylinders = cylinders;
            engine.rpm = truck.EngineRpm;
            // The gas comes off for a gear change, which is most of what makes one sound like one.
            bool shifting = truck.Shifting && !truck.Remote;
            float gas = shifting ? truck.ThrottleOut * 0.12f : truck.ThrottleOut;
            if (shifting && !wasShifting && running) Sfx.At("clunk", transform.position, 0.12f, 1.25f);
            wasShifting = shifting;
            engine.throttle = gas;
            engine.redline = truck.redlineRpm;
            engine.running = running;
            float rpmShare = Mathf.Clamp01(truck.EngineRpm / Mathf.Max(truck.redlineRpm, 1000f));
            // Ears tire of a held note. If nothing has changed for a few seconds, ease the engine and tyres back; any change brings them up again.
            float frame = Mathf.Max(Time.deltaTime, 0.0001f);
            bool same = Mathf.Abs(gas - slowGas) < 0.12f && Mathf.Abs(rpmShare - slowRpm) < 0.07f;
            slowGas = Mathf.Lerp(slowGas, gas, 1f - Mathf.Exp(-frame * 1.2f));
            slowRpm = Mathf.Lerp(slowRpm, rpmShare, 1f - Mathf.Exp(-frame * 1.2f));
            steady = Mathf.Clamp(steady + (same ? frame : -frame * 8f), 0f, 8f);
            float ease = Mathf.Lerp(1f, 0.6f, Mathf.SmoothStep(0f, 1f, (steady - 2f) / 5f));
            engine.gain = running ? Mathf.Clamp01(0.26f + 0.46f * gas + 0.16f * rpmShare) * ease : 0f;
            if (recorded != null)
            {
                recorded.rpm = truck.EngineRpm; recorded.idleRpm = truck.idleRpm; recorded.redline = truck.redlineRpm;
                recorded.throttle = gas; recorded.running = running; recorded.gain = ease;
                engine.gain = 0f;   // the recordings speak instead
            }

            // Tyres: add up each wheel's rolling and slipping per ground type.
            var wheels = truck.Wheels;
            if (wheels == null) return;
            for (int g = 0; g < tyres.roll.Length; g++) { tyres.roll[g] = 0f; tyres.skid[g] = 0f; }
            float speed = truck.SpeedKmh / 3.6f;
            if (lastCompression == null || lastCompression.Length != wheels.Length) { lastCompression = new float[wheels.Length]; clunkWait = new float[wheels.Length]; }
            float dt = frame, worstSlip = 0f, tread = 0f;
            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                if (w == null) continue;
                bool grounded = truck.Remote ? w.Extension < w.travel - 0.01f : w.Grounded;
                if (grounded)
                {
                    int g = (int)TyreVoice.Classify(w.Surface);
                    if (truck.Remote) g = (int)TyreVoice.Classify(GroundUnder(w));
                    float rollSpeed = Mathf.Abs(w.Omega) * w.radius;
                    tyres.roll[g] += Mathf.Clamp01(rollSpeed / 18f) * 0.3f + (rollSpeed > 0.3f ? 0.04f : 0f);
                    // Slip: how much faster the tyre turns than the ground goes by (or sideways scrub).
                    float slip = Mathf.Abs(rollSpeed - speed);
                    if (slip > worstSlip) { worstSlip = slip; tread = rollSpeed; }
                    float side = truck.Remote ? 0f : Mathf.Abs(w.SlipAngleDeg) > 10f ? speed * Mathf.Clamp01((Mathf.Abs(w.SlipAngleDeg) - 10f) / 25f) : 0f;
                    tyres.skid[g] += Mathf.Clamp01((slip + side - 1.5f) / 8f) * 0.35f;
                }
                // Suspension: a clunk when it hits the bump stop hard or slams down after a jump.
                float comp = w.travel - w.Extension;
                float compSpeed = (comp - lastCompression[i]) / dt;
                lastCompression[i] = comp;
                clunkWait[i] -= dt;
                bool bottomed = comp > w.travel - 0.015f && compSpeed > 0.6f;
                if (clunkWait[i] <= 0f && (bottomed || compSpeed > 2.2f))
                {
                    float loud = Mathf.Clamp01((compSpeed - 0.6f) / 3f) * (bottomed ? 1f : 0.6f);
                    if (loud > 0.08f)
                    {
                        Sfx.At("clunk", w.transform.position, loud, Random.Range(0.85f, 1.1f));
                        clunkWait[i] = 0.18f;
                    }
                }
            }
            tyres.speed = speed;
            tyres.slip = worstSlip;
            tyres.tread = Mathf.Max(tread, speed);
            engine.spin = Mathf.Clamp01((worstSlip - 1.5f) / 5f);
            if (recorded != null) recorded.spin = engine.spin;
            float total = 0f;
            for (int g = 0; g < tyres.roll.Length; g++) total += tyres.roll[g] + tyres.skid[g];
            tyres.gain = Mathf.Clamp01(total * 1.5f) * ease;
        }

        /// <summary>Other players' wheels don't sample the ground, so look it up for the sound.</summary>
        static string GroundUnder(RaycastWheel w)
        {
            var t = Offroad.Terrain.DeformableTerrain.At(w.transform.position);
            if (t == null) return "hard";
            var s = t.SampleSoil(w.transform.position);
            return s.Name;
        }

        /// <summary>Which recorded engine fits this one: a moped for a little single, a car for car-sized ones, a tractor for the big ones.</summary>
        RecordedEngine.Size EngineSize(out float tune)
        {
            tune = 1f;
            var asm = GetComponent<VehicleAssembly>();
            if (asm != null)
                foreach (var p in asm.parts)
                {
                    var spec = p != null ? p.Spec : null;
                    if (spec == null || spec.kind != PartKind.Engine) continue;
                    if (spec.id == PartIds.PumpEngine) return RecordedEngine.Size.Small;
                    if (spec.id == PartIds.MicroEngine) { tune = 1.25f; return RecordedEngine.Size.Car; }
                    if (spec.id == PartIds.EngineRattler) { tune = 1.12f; return RecordedEngine.Size.Car; }
                    return RecordedEngine.Size.Big;
                }
            return RecordedEngine.Size.Big;
        }

        int CountCylinders()
        {
            var asm = GetComponent<VehicleAssembly>();
            if (asm == null) return 4;
            foreach (var p in asm.parts)
            {
                if (p == null) continue;
                var spec = p.Spec;
                if (spec == null || spec.kind != PartKind.Engine) continue;
                string n = spec.name;
                if (n.Contains("V8")) return 8;
                if (n.Contains("6-cyl") || n.Contains("V6")) return 6;
                if (n.Contains("3-cyl")) return 3;
                return 4;
            }
            return 4;
        }

        void OnCollisionEnter(Collision c)
        {
            if (Time.time - lastImpact < 0.15f) return;
            var rb = truck != null ? truck.Body : null;
            float mass = rb != null ? rb.mass : 1000f;
            float hit = c.impulse.magnitude / mass;   // change in speed, m/s
            if (hit < 0.8f) return;
            lastImpact = Time.time;
            bool soft = c.collider != null && Offroad.Terrain.DeformableTerrain.ForCollider(c.collider) != null;
            Vector3 at = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            Sfx.At(soft ? "impact_soft" : "impact", at, Mathf.Clamp01(hit / 6f), Random.Range(0.85f, 1.05f), 4f);
        }
    }
}
