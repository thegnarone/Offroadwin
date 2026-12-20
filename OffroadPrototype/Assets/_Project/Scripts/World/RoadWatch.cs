using System.Collections.Generic;
using Offroad.Terrain;
using Offroad.UI;
using Offroad.Wilderness;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// Notices when a broken spot on a main road has been dealt with: the gully filled or bridged, the rocks or trees
    /// gone from the road. It only looks at the ground and what lies on it, so it works the same in co-op and after a load.
    /// </summary>
    public class RoadWatch : MonoBehaviour
    {
        readonly bool[] open = new bool[ValleyLayout.BrokenSpots.Length];
        readonly List<WildThing> near = new List<WildThing>();
        static readonly RaycastHit[] hits = new RaycastHit[16];
        float wait = 2f;
        bool first = true;

        public bool Open(int i) => open[i];

        void Update()
        {
            wait -= Time.deltaTime;
            if (wait > 0f) return;
            wait = 1.5f;
            Look();
        }

        public void Look()
        {
            for (int i = 0; i < open.Length; i++)
            {
                if (open[i] || !Fixed(ValleyLayout.BrokenSpots[i])) continue;
                open[i] = true;
                var b = ValleyLayout.BrokenSpots[i];
                MapPoints.RemoveArea($"{b.road}: {b.what.ToLowerInvariant()}");
                if (!first) Notice.Show($"{b.road} is open again!");
            }
            first = false;
        }

        bool Fixed(in ValleyLayout.Broken b)
        {
            var at = new Vector3(b.at.x, 0f, b.at.y);
            if (b.kind == ValleyLayout.BrokenKind.Washout)
            {
                // Two wheel tracks with no more than a 60 cm dip anywhere, measured from the road either side.
                Vector3 along = new Vector3(b.along.x, 0f, b.along.y), across = new Vector3(b.along.y, 0f, -b.along.x);
                float a = DeformableTerrain.HeightAt(at - along * 7f, 0f), c = DeformableTerrain.HeightAt(at + along * 7f, 0f);
                int good = 0;
                for (int s = -3; s <= 3; s++)
                {
                    bool ok = true;
                    for (int k = -8; k <= 8 && ok; k++) ok = Solid(at + across * (s * 0.8f) + along * (k * 0.5f)) > Mathf.Lerp(a, c, (k + 14f) / 28f) - 0.6f;
                    if (ok) good++;
                }
                return good >= 2;
            }
            if (Wild.Instance == null) return false;
            Wild.Instance.Near(at, 7f, near);
            Vector2 dir = b.along;
            int blocking = 0;
            foreach (var t in near)
            {
                if (t.kind != (b.kind == ValleyLayout.BrokenKind.Slide ? WildKind.Rock : WildKind.Log)) continue;
                float off = Mathf.Abs((t.pos.x - at.x) * dir.y - (t.pos.z - at.z) * dir.x);
                if (off < (b.kind == ValleyLayout.BrokenKind.Slide ? 2.4f : 5f)) blocking++;
            }
            return blocking == 0;
        }

        /// <summary>The ground, or anything laid across it that isn't a vehicle.</summary>
        static float Solid(Vector3 p)
        {
            float y = DeformableTerrain.HeightAt(p, 0f);
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, y + 4f, p.z), Vector3.down, hits, 4f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c is CharacterController || c.GetComponentInParent<Offroad.Vehicle.PickupTruck>() != null) continue;
                y = Mathf.Max(y, hits[i].point.y);
            }
            return y;
        }
    }
}
