using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Terrain
{
    /// <summary>
    /// Still water on the map: boxes with a flat surface height. For now water only slows things down
    /// (drag on the body, a little less grip under the tyres); a map adds its water when it loads.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class Water
    {
        struct Body { public Rect rect; public float surface; }
        static readonly List<Body> bodies = new List<Body>();

        /// <summary>Grip multiplier for a tyre standing in water (the sandbox plan's "floor grip x 0.8").</summary>
        public const float GripInWater = 0.8f;

        public static void Clear() => bodies.Clear();

        /// <summary>Adds water over x0..x1, z0..z1 (metres) with its surface at the given height.</summary>
        public static void Add(float x0, float z0, float x1, float z1, float surface) =>
            bodies.Add(new Body { rect = Rect.MinMaxRect(x0, z0, x1, z1), surface = surface });

        /// <summary>How far below the water's surface a point is (0 if it's dry).</summary>
        public static float Depth(Vector3 p)
        {
            float best = 0f;
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                if (!b.rect.Contains(new Vector2(p.x, p.z))) continue;
                best = Mathf.Max(best, b.surface - p.y);
            }
            return best;
        }
    }
}
