using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Terrain
{
    /// <summary>
    /// Still water on the map: flat boxes and discs, and river stretches that slope and bend. For now water only
    /// slows things down (drag on the body, a little less grip under the tyres); a map adds its water when it loads.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class Water
    {
        enum Shape { Box, Disc, Stretch }
        struct Body
        {
            public Shape shape;
            public Rect rect;           // what it covers at most (x,z)
            public float surface;
            public Vector3 a, b;        // stretch: middle of the water at each end (a.x < b.x)
            public float halfA, halfB;  // stretch: half width across z at each end
        }
        static readonly List<Body> bodies = new List<Body>();

        /// <summary>Grip multiplier for a tyre standing in water (the sandbox plan's "floor grip x 0.8").</summary>
        public const float GripInWater = 0.8f;

        public static void Clear() => bodies.Clear();

        /// <summary>Adds water over x0..x1, z0..z1 (metres) with its surface at the given height.</summary>
        public static void Add(float x0, float z0, float x1, float z1, float surface) =>
            bodies.Add(new Body { rect = Rect.MinMaxRect(x0, z0, x1, z1), surface = surface });

        /// <summary>Adds a round pond.</summary>
        public static void AddDisc(float x, float z, float radius, float surface) =>
            bodies.Add(new Body { shape = Shape.Disc, rect = Rect.MinMaxRect(x - radius, z - radius, x + radius, z + radius), surface = surface });

        /// <summary>Adds a piece of river from a to b (middle of the surface, a west of b), sloping and bending between them.</summary>
        public static void AddStretch(Vector3 a, Vector3 b, float halfA, float halfB) =>
            bodies.Add(new Body
            {
                shape = Shape.Stretch, a = a, b = b, halfA = halfA, halfB = halfB,
                rect = Rect.MinMaxRect(a.x, Mathf.Min(a.z - halfA, b.z - halfB), b.x, Mathf.Max(a.z + halfA, b.z + halfB)),
            });

        /// <summary>How far below the water's surface a point is (0 if it's dry).</summary>
        public static float Depth(Vector3 p)
        {
            float best = 0f;
            var at = new Vector2(p.x, p.z);
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                if (!b.rect.Contains(at)) continue;
                float surface = b.surface;
                if (b.shape == Shape.Disc)
                {
                    if ((at - b.rect.center).sqrMagnitude > b.rect.width * b.rect.width * 0.25f) continue;
                }
                else if (b.shape == Shape.Stretch)
                {
                    float t = (p.x - b.a.x) / (b.b.x - b.a.x);
                    if (Mathf.Abs(p.z - Mathf.Lerp(b.a.z, b.b.z, t)) > Mathf.Lerp(b.halfA, b.halfB, t)) continue;
                    surface = Mathf.Lerp(b.a.y, b.b.y, t);
                }
                best = Mathf.Max(best, surface - p.y);
            }
            return best;
        }
    }
}
