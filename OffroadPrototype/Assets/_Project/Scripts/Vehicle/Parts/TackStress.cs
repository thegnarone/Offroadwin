using System.Collections.Generic;
using Offroad.Audio;
using Offroad.Building;
using Offroad.Garage;
using Offroad.Salvage;
using Offroad.UI;
using UnityEngine;

namespace Offroad.Vehicle.Parts
{
    /// <summary>
    /// A machine that's only tacked together drives fine, until it's knocked about: a hard enough landing or crash shakes
    /// a beam off. Only ones nothing hangs on (a brace, a bar, a bit of roll cage), so it never leaves you with three
    /// wheels. Steel lands on the ground to be picked up again. Weld it and this stops.
    /// </summary>
    public class TackStress : MonoBehaviour
    {
        /// <summary>F2 dial: 1 = normal, higher = tacks hold better.</summary>
        public static float Hold = 1f;
        const float Jolt = 75f, Knock = 4.5f;   // m/s2 felt by the whole machine; m/s taken off it in a crash

        Rigidbody rb; PickupTruck truck; VehicleAssembly assembly;
        Vector3 lastV, lastP, felt;
        float calm = 1.5f;
        public int Lost { get; private set; }

        public void Forget() => calm = 1.5f;
        void Awake() { rb = GetComponent<Rigidbody>(); truck = GetComponent<PickupTruck>(); assembly = GetComponent<VehicleAssembly>(); }
        void OnEnable() => Forget();

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (rb.isKinematic) { calm = 1f; return; }
            Vector3 v = rb.linearVelocity, p = rb.position;
            Vector3 jolt = (v - lastV) / dt;
            bool moved = (p - lastP).sqrMagnitude > Mathf.Max(1f, v.sqrMagnitude * dt * dt * 9f);
            lastV = v; lastP = p;
            if (moved) calm = Mathf.Max(calm, 1f);
            if (calm > 0f) { calm -= dt; felt = Vector3.zero; return; }
            felt = Vector3.Lerp(felt, jolt, dt / 0.05f);
            if (felt.magnitude > Jolt * Mathf.Max(Hold, 0.05f)) due = true;
            if (due) { due = false; ShakeOff(); }
        }

        bool due;
        // (Taken off in the next physics step: nothing may be pulled apart in the middle of a collision.)
        void OnCollisionEnter(Collision hit)
        {
            if (calm <= 0f && !rb.isKinematic && hit.impulse.magnitude / rb.mass > Knock * Mathf.Max(Hold, 0.05f)) due = true;
        }

        /// <summary>One loose beam drops off. False if there's none to lose.</summary>
        public bool ShakeOff()
        {
            calm = 2.5f;   // one at a time
            var bp = assembly.Blueprint;
            if (bp == null) return false;
            var loose = new List<int>();
            for (int i = 0; i < bp.parts.Count; i++) if (BuildRules.Spare(bp, bp.parts[i])) loose.Add(i);
            if (loose.Count == 0) return false;
            int gone = loose[Random.Range(0, loose.Count)];
            var p = bp.parts[gone];
            Vector3 mid = transform.TransformPoint((p.position + p.end) * 0.5f);
            if (!assembly.Shed(gone)) return false;
            Lost++;
            if (p.IsWood) { Sfx.At("crack", mid, 0.9f, 1.2f, 5f); Wilderness.Chips.Burst(mid, Wilderness.Chips.Wood, 20, 3.5f); }
            else
            {
                Sfx.At("clunk", mid, 1f, 1.3f, 5f);
                var lp = Bundles.Spawn(MatKind.Steel, p.TubeKg, mid + Vector3.up * 0.25f, transform.rotation);
                lp.Body.linearVelocity = rb.linearVelocity * 0.7f + Vector3.up * 2f + Random.insideUnitSphere;
                Grinder.Announce(lp);
            }
            if (truck.hasDriver) Notice.Show(p.IsWood ? "A timber shook off! It was only tacked on" : "Clang! A bar shook off. It was only tacked on");
            GarageBuilder.TellChanged(truck);
            return true;
        }
    }
}
