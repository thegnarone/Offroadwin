using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Vehicle.Parts
{
    /// <summary>
    /// The jig a build stands on until it can stand by itself: steel axle stands under the corners of its frame, each
    /// one reaching from the floor up to a beam. Only what you see: the build is held still by the stand it's on (see
    /// PickupTruck.Locked). When its own wheels are on, the factory takes the jig away and it comes down on them.
    /// </summary>
    public class Jig : MonoBehaviour
    {
        /// <summary>Where the stands hold it: points under its beams, in its own space.</summary>
        public readonly List<Vector3> holds = new List<Vector3>();

        readonly List<(Transform post, Transform cradle, Transform foot, Transform brace)> stands = new List<(Transform, Transform, Transform, Transform)>();
        float again;
        Rigidbody body;

        /// <summary>Put it under this build, at the four outermost corners of its frame (or under a lone beam's ends).</summary>
        public static Jig Under(GameObject root, Blueprint bp)
        {
            var jig = root.GetComponent<Jig>() ?? root.AddComponent<Jig>();
            jig.holds.Clear();
            var ends = new List<Vector3>();
            float low = float.MaxValue;
            foreach (var p in bp.parts) if (p.IsTube) { low = Mathf.Min(low, Mathf.Min(p.position.y, p.end.y)); }
            foreach (var p in bp.parts)
                if (p.IsTube)
                    foreach (var e in new[] { p.position, p.end })
                        if (e.y <= low + 0.3f) ends.Add(e - Vector3.up * p.Diameter * 0.5f);
            if (ends.Count == 0) { jig.Clear(); return jig; }
            // The four corners: the furthest points each way round (front left, front right, back left, back right).
            foreach (var (sx, sz) in new[] { (-1f, 1f), (1f, 1f), (-1f, -1f), (1f, -1f) })
            {
                Vector3 best = ends[0]; float bd = float.MinValue;
                foreach (var e in ends) { float d = sx * e.x + sz * e.z; if (d > bd) { bd = d; best = e; } }
                if (!jig.holds.Exists(h => (h - best).sqrMagnitude < 0.04f)) jig.holds.Add(best);
            }
            jig.Make();
            return jig;
        }

        /// <summary>Off the jig: the stands go.</summary>
        public static void Remove(GameObject root)
        {
            if (root.TryGetComponent<Jig>(out var jig)) { jig.Clear(); Object.DestroyImmediate(jig); }
        }

        void Clear()
        {
            foreach (var s in stands) foreach (var t in new[] { s.post, s.cradle, s.foot, s.brace }) if (t != null) Object.DestroyImmediate(t.gameObject);
            stands.Clear();
        }

        void Make()
        {
            Clear();
            foreach (var h in holds)
                stands.Add((Piece("Jig post", PrimitiveType.Cylinder, PartMaterials.Metal), Piece("Jig cradle", PrimitiveType.Cube, PartMaterials.Black),
                            Piece("Jig foot", PrimitiveType.Cube, PartMaterials.Black), Piece("Jig brace", PrimitiveType.Cube, PartMaterials.Metal)));
            again = 0f;
            Place();
        }

        Transform Piece(string name, PrimitiveType type, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        void LateUpdate()
        {
            if (Time.time < again) return;
            again = Time.time + 0.3f;
            Place();
        }

        static readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>Each stand from the beam straight down to whatever is under it (the floor, the ground).</summary>
        void Place()
        {
            if (body == null) body = GetComponent<Rigidbody>();
            for (int i = 0; i < stands.Count && i < holds.Count; i++)
            {
                Vector3 top = transform.TransformPoint(holds[i]);
                float ground = top.y - 0.6f;
                int n = Physics.RaycastNonAlloc(top + Vector3.down * 0.02f, Vector3.down, hits, 4f, ~0, QueryTriggerInteraction.Ignore);
                float nearest = float.MaxValue;
                for (int k = 0; k < n; k++)
                {
                    var c = hits[k].collider;
                    if (c == null || (body != null && c.attachedRigidbody == body) || c.transform.IsChildOf(transform)) continue;
                    if (hits[k].distance < nearest) { nearest = hits[k].distance; ground = hits[k].point.y; }
                }
                float tall = Mathf.Max(0.05f, top.y - ground);
                var (post, cradle, foot, brace) = stands[i];
                Vector3 mid = new Vector3(top.x, (top.y + ground) * 0.5f, top.z);
                post.SetPositionAndRotation(mid, Quaternion.identity);
                post.localScale = new Vector3(0.05f, tall * 0.5f, 0.05f) / Scale();
                cradle.SetPositionAndRotation(top + Vector3.down * 0.02f, transform.rotation);
                cradle.localScale = new Vector3(0.1f, 0.04f, 0.1f) / Scale();
                foot.SetPositionAndRotation(new Vector3(top.x, ground + 0.01f, top.z), transform.rotation);
                foot.localScale = new Vector3(0.28f, 0.02f, 0.28f) / Scale();
                brace.SetPositionAndRotation(new Vector3(top.x, ground + Mathf.Min(0.12f, tall * 0.3f), top.z), transform.rotation * Quaternion.Euler(0f, 45f, 0f));
                brace.localScale = new Vector3(0.24f, 0.03f, 0.03f) / Scale();
            }
        }

        float Scale() { float s = transform.lossyScale.x; return Mathf.Abs(s) > 1e-4f ? s : 1f; }

        /// <summary>How many stands hold it up (tests).</summary>
        public int Stands => stands.Count;
    }
}
