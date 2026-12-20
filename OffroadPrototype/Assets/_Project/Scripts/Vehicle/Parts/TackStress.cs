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
    /// A drawn machine feels every knock. A hard enough landing or crash makes the joint working hardest for its
    /// strength give (tacks first, welds hardly ever; see Building.Joinery). Beams that hung on it alone fall off and land
    /// on the ground to be picked up again; the running gear never does, so it never leaves you with three wheels.
    /// </summary>
    public class TackStress : MonoBehaviour
    {
        /// <summary>F2 dial: 1 = normal, higher = tacks hold better.</summary>
        public static float Hold { get => Joinery.Hold; set => Joinery.Hold = value; }
        const float Feel = 40f, Crash = 0.05f;   // m/s2 below which nothing is checked; a crash felt as its speed change over this many seconds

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
            if (felt.magnitude > Feel) due = Mathf.Max(due, felt.magnitude);
            if (due > 0f) { float k = due; due = 0f; ShakeOff(k); }
        }

        float due;
        // (Taken off in the next physics step: nothing may be pulled apart in the middle of a collision.)
        void OnCollisionEnter(Collision hit)
        {
            if (calm <= 0f && !rb.isKinematic) { float k = hit.impulse.magnitude / rb.mass / Crash; if (k > Feel) due = Mathf.Max(due, k); }
        }

        /// <summary>
        /// A knock this hard (m/s2): the joint working hardest for its strength gives, if any is past its limit. A broken
        /// joint stays on the build to be fixed; beams that hung on it alone fall off. False if everything held.
        /// </summary>
        public bool ShakeOff(float knock)
        {
            calm = 2.5f;   // one at a time
            var bp = assembly.Blueprint;
            if (bp == null) return false;
            var worst = Joinery.Weakest(bp, knock);
            if (worst == null) return false;
            var j = worst.Value.joint;
            Vector3 at = transform.TransformPoint(j.at);
            var fell = Joinery.Break(bp, j);
            assembly.Drop(bp, fell);
            Lost++;
            bool wood = bp.ById(j.a)?.IsWood == true || bp.ById(j.b)?.IsWood == true || fell.Exists(p => p.IsWood);
            if (wood) { Sfx.At("crack", at, 0.9f, 1.2f, 5f); Wilderness.Chips.Burst(at, Wilderness.Chips.Wood, 20, 3.5f); }
            else Sfx.At("clunk", at, 1f, 1.3f, 5f);
            foreach (var p in fell)
            {
                Vector3 mid = transform.TransformPoint((p.position + p.end) * 0.5f);
                var lp = Bundles.Spawn(p.Mat, p.TubeKg, mid + Vector3.up * 0.25f, transform.rotation);
                lp.Body.linearVelocity = rb.linearVelocity * 0.7f + Vector3.up * 2f + Random.insideUnitSphere;
                Grinder.Announce(lp);
            }
            if (truck.hasDriver)
                Notice.Show(fell.Count > 0 ? (wood ? "Crack! A timber joint split and a piece fell off" : $"Clang! A {Joinery.Called(j.kind)} joint let go and a bar fell off")
                                           : (wood ? "Crack! A timber joint split. Fix it with an axe and a board" : $"A {Joinery.Called(j.kind)} joint let go. Weld it back at the shop"));
            GarageBuilder.TellChanged(truck);
            return true;
        }
    }
}
