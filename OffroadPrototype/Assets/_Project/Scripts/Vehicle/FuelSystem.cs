using System;
using System.Collections.Generic;
using Offroad.Audio;
using Offroad.Player;
using Offroad.UI;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Vehicle
{
    /// <summary>
    /// A vehicle's petrol: what is in each tank, what the engine drinks, and what runs out of any holes.
    ///
    /// The engine burns by the power it makes, plus a little for ticking over. A hole lets fuel out at the speed the fuel
    /// above it pushes (the square root of 2 g h), so a full tank squirts, a low one dribbles, and it stops when the level
    /// reaches the hole. Roll the vehicle over and that changes too. Fuel has weight. Dry means the engine dies and you
    /// coast to a stop; nothing breaks.
    ///
    /// Only the PC that simulates the vehicle counts it; the others are told.
    /// </summary>
    public class FuelSystem : MonoBehaviour
    {
        /// <summary>Whether vehicles need fuel: yes in the scratch game, elsewhere only if you switch it on (F2).</summary>
        public static bool Needed;
        /// <summary>F2 dial: how much faster than real life engines drink (real trips are hours long).</summary>
        public static float Thirst = 5f;
        public const float KgPerLitre = 0.74f, LitresPerKwh = 0.33f, IdleLitresPerHour = 0.6f;
        const float G = 9.81f, Squeeze = 0.62f;   // a jet through a ragged hole is thinner than the hole

        public class Hole { public Vector3 at; public float mm2; public bool plugged; public FuelJet spray; }

        public class Tank
        {
            public VehiclePart part;
            /// <summary>Its inside, centred on `middle`, in the part's own space.</summary>
            public Vector3 middle, inside;
            public float capacity, litres;
            public readonly List<Hole> holes = new List<Hole>();
            public Vector3 World(Vector3 local) => part.transform.TransformPoint(local);
        }

        public readonly List<Tank> Tanks = new List<Tank>();
        PickupTruck truck;
        Rigidbody rb;
        VehicleAssembly assembly;
        bool known;
        float weighed = -1f, sputter;
        bool warnedLow, warnedDry;
        /// <summary>Fuel waiting for tanks: from a save, another PC, or a rebuild.</summary>
        float[] waiting;

        public float Litres { get { float l = 0f; foreach (var t in Tanks) l += t.litres; return l; } }
        public float Capacity { get { float l = 0f; foreach (var t in Tanks) l += t.capacity; return l; } }
        public bool Dry => Litres < 0.005f;
        public bool Leaking { get; private set; }
        /// <summary>Litres a minute the engine is drinking.</summary>
        public float Rate { get; private set; }

        /// <summary>The vehicle's fuel system, made on first use.</summary>
        public static FuelSystem On(PickupTruck t)
        {
            if (t == null) return null;
            if (!t.TryGetComponent(out FuelSystem f)) f = t.gameObject.AddComponent<FuelSystem>();
            if (!f.known) f.Look();
            return f;
        }

        /// <summary>The vehicle is about to be rebuilt: remember what's in the tanks.</summary>
        public void Keep() { if (known) waiting = State; known = false; }

        void Look()
        {
            known = true;
            truck = GetComponent<PickupTruck>(); rb = GetComponent<Rigidbody>(); assembly = GetComponent<VehicleAssembly>();
            foreach (var t in Tanks) foreach (var h in t.holes) if (h.spray != null) Destroy(h.spray.gameObject);
            Tanks.Clear();
            if (assembly != null)
                foreach (var p in assembly.parts)
                {
                    var tank = p != null ? p.Spec?.tank : null;
                    if (tank == null) continue;
                    Tanks.Add(new Tank { part = p, middle = tank.middle, inside = tank.Inside, capacity = tank.Litres });
                }
            weighed = -1f;
            if (waiting != null) { var w = waiting; waiting = null; State = w; }
        }

        /// <summary>
        /// Everything in the tanks as plain numbers, for saving and sending: for each tank its litres, how many holes, and for
        /// each hole where it is, how big (square mm), and whether it's plugged.
        /// </summary>
        public float[] State
        {
            get
            {
                var s = new List<float>();
                foreach (var t in Tanks)
                {
                    s.Add(t.litres); s.Add(t.holes.Count);
                    foreach (var h in t.holes) { s.Add(h.at.x); s.Add(h.at.y); s.Add(h.at.z); s.Add(h.mm2); s.Add(h.plugged ? 1f : 0f); }
                }
                return s.ToArray();
            }
            set
            {
                if (value == null) return;
                if (!known) { waiting = value; return; }
                int i = 0, k = 0; float over = 0f;
                while (i + 1 < value.Length)
                {
                    float litres = Mathf.Max(0f, value[i++]); int holes = Mathf.Clamp((int)value[i++], 0, 50);
                    if (k < Tanks.Count)
                    {
                        var t = Tanks[k];
                        t.litres = Mathf.Min(litres, t.capacity); over += litres - t.litres;
                        for (int h = t.holes.Count - 1; h >= holes; h--) { if (t.holes[h].spray != null) Destroy(t.holes[h].spray.gameObject); t.holes.RemoveAt(h); }
                        for (int h = 0; h < holes && i + 4 < value.Length; h++, i += 5)
                        {
                            if (h >= t.holes.Count) t.holes.Add(new Hole());
                            var o = t.holes[h];
                            o.at = new Vector3(value[i], value[i + 1], value[i + 2]); o.mm2 = value[i + 3]; o.plugged = value[i + 4] > 0.5f;
                        }
                    }
                    else { over += litres; i += holes * 5; }   // that tank is gone: its fuel goes in the others
                    k++;
                }
                if (over > 0f) Pour(over);
            }
        }

        // ------------------------------------------------------------ in and out

        /// <summary>Set by co-op: pass on what is in a vehicle, in a can, or a change to a vehicle another PC looks after.</summary>
        public static Action<PickupTruck> SendState;
        public static Action<Offroad.Salvage.LoosePart> SendCan;
        public static Action<PickupTruck, float> SendChange;
        public static void TellState(PickupTruck t) => SendState?.Invoke(t);
        public static void TellCan(Offroad.Salvage.LoosePart can) => SendCan?.Invoke(can);

        float owed;   // poured into a vehicle another PC looks after, not passed on yet

        /// <summary>Fuel into (or out of, below 0) any vehicle, whoever looks after it.</summary>
        public static void Change(PickupTruck t, float litres)
        {
            var f = On(t);
            if (f == null) return;
            if (litres > 0f) f.Pour(litres); else f.Draw(-litres);
            if (!t.Remote) return;
            f.owed += litres;
            if (Mathf.Abs(f.owed) < 0.25f) return;
            SendChange?.Invoke(t, f.owed);
            f.owed = 0f;
        }

        /// <summary>Pour fuel in. Returns how much fitted.</summary>
        public float Pour(float litres)
        {
            float left = litres;
            foreach (var t in Tanks) { float n = Mathf.Min(left, t.capacity - t.litres); if (n <= 0f) continue; t.litres += n; left -= n; }
            if (Litres > 0.5f) warnedDry = false;
            if (Litres > Capacity * 0.2f) warnedLow = false;
            return litres - left;
        }

        /// <summary>Take fuel out (the engine, or a siphon). Returns how much there was.</summary>
        public float Draw(float litres)
        {
            float want = litres;
            foreach (var t in Tanks) { float n = Mathf.Min(want, t.litres); t.litres -= n; want -= n; if (want <= 0f) break; }
            return litres - want;
        }

        /// <summary>Put a hole in a tank. `at` is in the tank part's own space.</summary>
        public void Puncture(Tank t, Vector3 at, float mm2)
        {
            if (t == null || t.holes.Count >= 4) return;
            Vector3 half = t.inside * 0.5f, l = at - t.middle;
            // On the skin of the tank: push it out to the nearest wall.
            Vector3 share = new Vector3(Mathf.Abs(l.x) / half.x, Mathf.Abs(l.y) / half.y, Mathf.Abs(l.z) / half.z);
            l = new Vector3(Mathf.Clamp(l.x, -half.x, half.x), Mathf.Clamp(l.y, -half.y, half.y), Mathf.Clamp(l.z, -half.z, half.z));
            if (share.y >= share.x && share.y >= share.z) l.y = Mathf.Sign(l.y) * half.y;
            else if (share.x >= share.z) l.x = Mathf.Sign(l.x) * half.x;
            else l.z = Mathf.Sign(l.z) * half.z;
            t.holes.Add(new Hole { at = t.middle + l, mm2 = mm2 });
            Sfx.At("clink", t.World(at), 0.8f, 0.7f, 4f);
            if (truck != null && truck.hasDriver) Notice.Show("You've holed the fuel tank!");
        }

        /// <summary>The nearest open hole within reach of a point, if any.</summary>
        public Hole HoleNear(Vector3 world, float reach, out Vector3 where)
        {
            Hole best = null; where = default;
            foreach (var t in Tanks)
                foreach (var h in t.holes)
                {
                    if (h.plugged || t.part == null) continue;
                    Vector3 p = t.World(h.at);
                    float d = Vector3.Distance(p, world);
                    if (d < reach) { reach = d; best = h; where = p; }
                }
            return best;
        }

        /// <summary>How far the fuel stands above a hole (m), however the tank is tipped. 0 or less: nothing comes out.</summary>
        public static float HeadAbove(Tank t, Hole h)
        {
            if (t.part == null || t.capacity <= 0f || t.litres <= 0f) return 0f;
            var tr = t.part.transform;
            // Half the tank's height as it lies now, and where the hole is on that.
            float half = 0.5f * (t.inside.x * Mathf.Abs(tr.right.y) + t.inside.y * Mathf.Abs(tr.up.y) + t.inside.z * Mathf.Abs(tr.forward.y));
            float surface = -half + 2f * half * Mathf.Clamp01(t.litres / t.capacity);
            return surface - tr.TransformVector(h.at - t.middle).y;
        }

        // ------------------------------------------------------------ every step

        void FixedUpdate()
        {
            if (!known) Look();
            if (truck == null) return;
            float dt = Time.fixedDeltaTime;
            Leaking = false;
            if (!Needed) { truck.engineDead = false; return; }

            foreach (var t in Tanks)
                foreach (var h in t.holes)
                {
                    float head = h.plugged ? 0f : HeadAbove(t, h), speed = head > 0f ? Mathf.Sqrt(2f * G * head) : 0f;
                    if (speed > 0f)
                    {
                        Leaking = true;
                        if (!truck.Remote) t.litres = Mathf.Max(0f, t.litres - Squeeze * h.mm2 * 1e-6f * speed * 1000f * dt);
                    }
                    Spray(t, h, speed);
                }
            if (truck.Remote) return;

            bool running = truck.hasDriver && !truck.isTrailer && truck.engineTorqueScale > 0f;
            float want = 0f;
            if (running && !Dry)
            {
                float kw = Mathf.Max(0f, truck.EngineTorqueOut) * truck.EngineRpm * Mathf.PI / 30f / 1000f;
                want = (kw * LitresPerKwh + IdleLitresPerHour) * Thirst / 3600f;
                Draw(want * dt);
            }
            Rate = Mathf.Lerp(Rate, want * 60f, dt * 1.5f);

            float left = Litres, full = Capacity;
            // The last few drops come in gulps.
            sputter -= dt;
            if (running && left < Mathf.Min(0.15f, full * 0.02f) && sputter < -0.5f) sputter = UnityEngine.Random.Range(0.1f, 0.5f);
            truck.engineDead = running && (Dry || sputter > 0f);
            if (running && !warnedLow && full > 0f && left < full * 0.15f && left > 0f) { warnedLow = true; Notice.Show("Low on fuel"); }
            if (running && Dry && !warnedDry)
            {
                warnedDry = true;
                Notice.Show(full <= 0f ? "No fuel tank: fit one on the stand" : "Out of fuel. Pour some in from a jerry can");
            }
            if (Mathf.Abs(left - weighed) > 0.4f) Weigh(left);
        }

        /// <summary>Fuel is heavy: put what's in each tank into the vehicle's weight and balance.</summary>
        void Weigh(float left)
        {
            weighed = left;
            if (assembly == null || rb == null) return;
            foreach (var t in Tanks) if (t.part != null) t.part.loadKg = t.litres * KgPerLitre;
            assembly.ComputeMass(out float mass, out Vector3 com, out Vector3 inertia, out _);
            truck.mass = mass; truck.centerOfMass = com; truck.inertia = inertia;
            truck.ApplyBody();
        }

        void OnCollisionEnter(Collision hit)
        {
            if (!Needed || !known || truck == null || truck.Remote || hit.contactCount == 0) return;
            var c = hit.GetContact(0);
            foreach (var t in Tanks)
            {
                if (t.part == null || c.thisCollider == null || !c.thisCollider.transform.IsChildOf(t.part.transform)) continue;
                // A knock has to be a proper one: more than about 4 m/s for the whole vehicle.
                float hard = hit.impulse.magnitude / Mathf.Max(rb.mass, 1f);
                if (hard < 4f) return;
                Puncture(t, t.part.transform.InverseTransformPoint(c.point), Mathf.Lerp(12f, 120f, Mathf.InverseLerp(4f, 12f, hard)));
                return;
            }
        }

        // ------------------------------------------------------------ the spray

        void Spray(Tank t, Hole h, float speed)
        {
            if (h.spray == null)
            {
                if (speed <= 0.05f) return;
                Vector3 half = t.inside * 0.5f, l = h.at - t.middle;
                Vector3 outward = Mathf.Abs(l.y) >= half.y - 0.001f ? Vector3.up * Mathf.Sign(l.y) : Mathf.Abs(l.x) >= half.x - 0.001f ? Vector3.right * Mathf.Sign(l.x) : Vector3.forward * Mathf.Sign(l.z);
                h.spray = FuelJet.Make(t.part.transform, h.at, outward);
            }
            h.spray.Flow(speed, h.mm2, Squeeze * h.mm2 * 1e-6f * speed * 1000f);
        }
    }
}
