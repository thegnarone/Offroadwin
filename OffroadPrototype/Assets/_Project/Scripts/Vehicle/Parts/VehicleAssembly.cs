using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Vehicle.Parts
{
    /// <summary>One part on a vehicle: which kind it is and how worn.</summary>
    public class VehiclePart : MonoBehaviour
    {
        public string partId;
        [Range(0f, 1f)] public float condition = 1f;
        /// <summary>Its place in the blueprint's list (the same on every PC), and its own number there (PartPlacement.id).</summary>
        public int index, placementId;

        public PartSpec Spec => PartCatalog.Get(partId);
        /// <summary>Set for parts whose weight depends on how they were made (a drawn tube): else the catalog's.</summary>
        [System.NonSerialized] public float massOverride = -1f;
        [System.NonSerialized] public Vector3 centerOverride, sizeOverride;
        /// <summary>Side of a drawn timber (m), 0 for anything else.</summary>
        [System.NonSerialized] public float wood;
        public bool IsWood => wood > 0f;
        /// <summary>What it holds right now (petrol), on top of its own weight.</summary>
        [System.NonSerialized] public float loadKg;
        public float MassKg => (massOverride >= 0f ? massOverride : Spec != null ? Spec.massKg : 0f) + loadKg;
        public Vector3 MassCenter => massOverride >= 0f ? centerOverride : Spec != null ? transform.localRotation * Spec.massCenter : Vector3.zero;
        public Vector3 MassSize => massOverride >= 0f ? sizeOverride : Spec != null ? Turned(transform.localRotation, Spec.massSize) : Vector3.zero;
        /// <summary>The box a size spans once turned (for quarter turns, the sides just swap).</summary>
        static Vector3 Turned(Quaternion q, Vector3 s)
        {
            if (q == Quaternion.identity) return s;
            Vector3 x = q * new Vector3(s.x, 0f, 0f), y = q * new Vector3(0f, s.y, 0f), z = q * new Vector3(0f, 0f, s.z);
            return new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
        }

        /// <summary>A plain word for the condition, for the HUD.</summary>
        public static string Describe(float c) => c >= 0.9f ? "like new" : c >= 0.7f ? "good" : c >= 0.5f ? "worn" : c >= 0.3f ? "tired" : "junk";
    }

    /// <summary>
    /// The list of parts a vehicle is made of, and the blueprint it was built from.
    /// One rigid section = one physics body, so its weight and balance are the parts' added up.
    /// </summary>
    public class VehicleAssembly : MonoBehaviour
    {
        [TextArea] public string blueprintJson;
        public List<VehiclePart> parts = new List<VehiclePart>();
        /// <summary>The number its parts' wear was rolled from (kept so a rebuild in the garage rolls the same).</summary>
        public int seed;

        /// <summary>A fresh copy of the blueprint, yours to change.</summary>
        public Blueprint Blueprint => string.IsNullOrEmpty(blueprintJson) ? null : Blueprint.FromJson(blueprintJson);

        string peeked; Blueprint peek; int changes;
        /// <summary>
        /// The blueprint to look at, without copying: read it, never change it (change a copy from Blueprint, then
        /// rebuild). Parsed once per change, so it's cheap to ask every frame.
        /// </summary>
        public Blueprint Peek
        {
            get
            {
                if (!ReferenceEquals(peeked, blueprintJson)) { peeked = blueprintJson; peek = string.IsNullOrEmpty(peeked) ? null : Blueprint.FromJson(peeked); changes++; }
                return peek;
            }
        }
        /// <summary>Goes up by one each time the build changes (as far as anyone has looked): a cheap way to tell.</summary>
        public int Changes { get { _ = Peek; return changes; } }

        /// <summary>Total weight, balance point, rotational inertia and the outline of the parts, in the vehicle's own space.</summary>
        public void ComputeMass(out float mass, out Vector3 com, out Vector3 inertia, out Bounds outline)
        {
            mass = 0f;
            Vector3 moment = Vector3.zero;
            foreach (var p in parts)
            {
                if (p == null || p.Spec == null) continue;
                mass += p.MassKg;
                moment += p.MassKg * (p.transform.localPosition + p.MassCenter);
            }
            com = mass > 0f ? moment / mass : Vector3.zero;

            // Each part is treated as a solid box (its own inertia) sitting away from the balance point.
            inertia = Vector3.zero;
            outline = new Bounds(com, Vector3.zero);
            foreach (var p in parts)
            {
                if (p == null || p.Spec == null) continue;
                Vector3 c = p.transform.localPosition + p.MassCenter - com;
                Vector3 z = p.MassSize;
                float m = p.MassKg;
                inertia.x += m * (z.y * z.y + z.z * z.z) / 12f + m * (c.y * c.y + c.z * c.z);
                inertia.y += m * (z.x * z.x + z.z * z.z) / 12f + m * (c.x * c.x + c.z * c.z);
                inertia.z += m * (z.x * z.x + z.y * z.y) / 12f + m * (c.x * c.x + c.y * c.y);
            }
            foreach (var col in GetComponentsInChildren<BoxCollider>(true))
            {
                Vector3 local = transform.InverseTransformPoint(col.transform.TransformPoint(col.center));
                outline.Encapsulate(new Bounds(local, col.size));
            }
        }

        /// <summary>Drop one drawn beam (its number in the blueprint) without rebuilding: nothing else on a moving vehicle may jump.</summary>
        public bool Shed(int gone)
        {
            var bp = Blueprint;
            if (bp == null || gone < 0 || gone >= bp.parts.Count) return false;
            var part = parts.Find(p => p != null && p.index == gone);
            if (part == null) return false;
            int id = bp.parts[gone].id;
            bp.parts.RemoveAt(gone);
            bp.joints.RemoveAll(j => j.Has(id));
            blueprintJson = bp.ToJson();
            parts.Remove(part);
            foreach (var p in parts) if (p != null && p.index > gone) p.index--;
            part.gameObject.SetActive(false);
            Destroy(part.gameObject);
            ComputeMass(out float mass, out Vector3 com, out Vector3 inertia, out _);
            var truck = GetComponent<PickupTruck>();
            truck.mass = mass; truck.centerOfMass = com; truck.inertia = inertia;
            truck.ApplyBody();
            if (TryGetComponent(out WoodStress wood)) wood.Forget();
            return true;
        }

        /// <summary>
        /// The build is now `after`, which is this one less the pieces in `gone` (that fell off): those go, the rest stay
        /// exactly where they are, with no rebuild.
        /// </summary>
        public void Drop(Blueprint after, List<PartPlacement> gone)
        {
            foreach (var g in gone)
            {
                var part = parts.Find(p => p != null && p.placementId == g.id);
                if (part == null) continue;
                parts.Remove(part);
                part.gameObject.SetActive(false);
                Destroy(part.gameObject);
            }
            foreach (var p in parts) if (p != null) { int i = after.parts.FindIndex(x => x.id == p.placementId); if (i >= 0) p.index = i; }
            blueprintJson = after.ToJson();
            ComputeMass(out float mass, out Vector3 com, out Vector3 inertia, out _);
            var truck = GetComponent<PickupTruck>();
            truck.mass = mass; truck.centerOfMass = com; truck.inertia = inertia;
            truck.ApplyBody();
            if (TryGetComponent(out WoodStress wood)) wood.Forget();
        }

        public VehiclePart Find(PartKind kind)
        {
            foreach (var p in parts) if (p.Spec != null && p.Spec.kind == kind) return p;
            return null;
        }
    }
}
