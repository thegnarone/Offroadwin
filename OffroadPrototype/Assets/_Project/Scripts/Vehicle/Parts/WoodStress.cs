using System.Collections.Generic;
using Offroad.Audio;
using Offroad.Garage;
using Offroad.UI;
using Offroad.Wilderness;
using UnityEngine;

namespace Offroad.Vehicle.Parts
{
    /// <summary>
    /// What the timbers in a build go through. Every beam carries its share of the vehicle's weight, which a hard landing
    /// multiplies, and a hit on the beam itself counts too. Past about two thirds of what it can take it creaks and weakens;
    /// past all of it, it snaps in a shower of splinters and is gone. The rest of the vehicle drives on, a bit looser.
    /// Only the PC that simulates the vehicle decides; the others are told what it is made of now.
    /// </summary>
    public class WoodStress : MonoBehaviour
    {
        /// <summary>F2 dial: 1 = real timber, higher = tougher.</summary>
        public static float Toughness = 1f;

        struct Beam { public VehiclePart part; public Vector3 along; public float length, share; }
        readonly List<Beam> beams = new List<Beam>();
        Rigidbody rb;
        PickupTruck truck;
        VehicleAssembly assembly;
        Winch winch;
        Vector3 lastV, lastP, felt;
        float calm = 1f, quiet;
        bool known;

        /// <summary>The hardest any beam is working right now: 1 = about to snap (for the readout and tests).</summary>
        public float Worst { get; private set; }
        public int Snapped { get; private set; }

        /// <summary>The vehicle was rebuilt: look at its beams again, and don't count the jolt of being set down.</summary>
        public void Forget() { known = false; calm = 1f; }

        /// <summary>Count everything from this moment, even just after being moved (tests).</summary>
        public void Listen() { calm = 0f; lastV = rb.linearVelocity; lastP = rb.position; }

        void OnEnable() => Forget();

        void Look()
        {
            known = true;
            rb = GetComponent<Rigidbody>(); truck = GetComponent<PickupTruck>(); assembly = GetComponent<VehicleAssembly>(); winch = GetComponent<Winch>();
            beams.Clear();
            var all = new List<(VehiclePart part, Vector3 along, float length)>();
            foreach (var p in assembly.parts)
                if (p != null && p.partId == PartIds.Tube)
                {
                    Vector3 d = p.centerOverride * 2f;
                    if (d.magnitude > 0.05f) all.Add((p, d.normalized, d.magnitude));
                }
            foreach (var b in all)
            {
                if (!b.part.IsWood) continue;
                // Beams lying the same way carry together. Steel among them takes three times a timber's part.
                float together = 0f;
                foreach (var o in all)
                    if (Mathf.Abs(Vector3.Dot(o.along, b.along)) > 0.85f && o.length > b.length * 0.6f) together += o.part.IsWood ? 1f : 3f;
                // Uprights are pushed end on, which timber hardly minds.
                float across = Mathf.Lerp(1f, 0.25f, Mathf.Abs(b.along.y));
                beams.Add(new Beam { part = b.part, along = b.along, length = b.length, share = across / Mathf.Max(2f, together) });
            }
            lastV = rb.linearVelocity; lastP = rb.position; felt = Vector3.up * 9.81f;
        }

        static float Strength(in Beam b) => TubeSizes.SnapsAt(b.part.wood, b.length) * Mathf.Lerp(0.35f, 1f, b.part.condition) * Mathf.Max(Toughness, 0.05f);

        void FixedUpdate()
        {
            if (!known) Look();
            if (beams.Count == 0 || rb.isKinematic) { Worst = 0f; calm = 0.5f; return; }
            float dt = Time.fixedDeltaTime;
            Vector3 v = rb.linearVelocity, p = rb.position;
            Vector3 jolt = (v - lastV) / dt + Vector3.up * 9.81f;
            bool moved = (p - lastP).sqrMagnitude > Mathf.Max(1f, v.sqrMagnitude * dt * dt * 9f);   // reset or teleported
            lastV = v; lastP = p;
            if (moved) calm = 1f;
            if (calm > 0f) { calm -= dt; felt = Vector3.up * 9.81f; Worst = 0f; return; }
            // Wood gives for a moment before it breaks, so it feels the push over about a twentieth of a second.
            felt = Vector3.Lerp(felt, jolt, dt / 0.05f);
            float load = rb.mass * felt.magnitude + (winch != null ? winch.Tension * 0.5f : 0f);
            quiet -= dt;
            Worst = 0f;
            for (int i = 0; i < beams.Count; i++)
            {
                var b = beams[i];
                if (b.part == null) continue;
                Strain(b, load * b.share, dt);
                if (!known) return;   // one went: the rest are looked at afresh
            }
        }

        void OnCollisionEnter(Collision hit)
        {
            if (!known || beams.Count == 0 || rb == null || rb.isKinematic || calm > 0f || hit.contactCount == 0) return;
            var on = hit.GetContact(0).thisCollider;
            for (int i = 0; i < beams.Count; i++)
                if (beams[i].part != null && on != null && on.transform.IsChildOf(beams[i].part.transform))
                {
                    Strain(beams[i], hit.impulse.magnitude / 0.06f, 0.06f);
                    return;
                }
        }

        void Strain(in Beam b, float newtons, float seconds)
        {
            float k = newtons / Strength(b);
            Worst = Mathf.Max(Worst, k);
            if (k < 0.65f) return;
            b.part.condition = Mathf.Max(0f, b.part.condition - (k - 0.6f) * seconds * 4f);
            if (k >= 1f) { Snap(b); return; }
            if (quiet > 0f) return;
            quiet = 0.7f;
            Sfx.At("creak", b.part.transform.position, 0.9f, Random.Range(0.95f, 1.15f), 4f);
            Remember();
        }

        /// <summary>Keep each beam's wear in the blueprint, so saving and the garage know about it.</summary>
        void Remember()
        {
            var bp = assembly.Blueprint;
            if (bp == null) return;
            foreach (var b in beams)
                if (b.part != null && b.part.index >= 0 && b.part.index < bp.parts.Count) bp.parts[b.part.index].condition = b.part.condition;
            assembly.blueprintJson = bp.ToJson();
        }

        void Snap(in Beam b)
        {
            Remember();
            var bp = assembly.Blueprint;
            int gone = b.part.index;
            if (bp == null || gone < 0 || gone >= bp.parts.Count || !bp.parts[gone].IsWood) return;
            Vector3 mid = transform.TransformPoint(b.part.transform.localPosition + b.part.centerOverride);
            bp.parts.RemoveAt(gone);
            assembly.blueprintJson = bp.ToJson();
            // Take just that beam off, without rebuilding: nothing else on the moving vehicle may jump.
            assembly.parts.Remove(b.part);
            foreach (var p in assembly.parts) if (p != null && p.index > gone) p.index--;
            b.part.gameObject.SetActive(false);
            Destroy(b.part.gameObject);
            assembly.ComputeMass(out float mass, out Vector3 com, out Vector3 inertia, out _);
            truck.mass = mass; truck.centerOfMass = com; truck.inertia = inertia;
            truck.ApplyBody();
            Snapped++;
            known = false;
            calm = 0.25f;   // one at a time: the jolt that broke this one doesn't take the next as well
            Sfx.At("crack", mid, 1f, Random.Range(1f, 1.2f), 6f);
            for (int i = -1; i <= 1; i++) Chips.Burst(mid + transform.TransformDirection(b.along) * (i * b.length * 0.25f), Chips.Wood, 14, 4f);
            if (truck.hasDriver) Notice.Show("A timber snapped! Patch it on the stand");
            GarageBuilder.TellChanged(truck);
        }
    }
}
