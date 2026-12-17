using Offroad.Terrain;
using UnityEngine;

namespace Offroad.Vehicle.Parts
{
    /// <summary>
    /// Every player starts in an old micro truck. They park in a row in front of the map's pickup
    /// (which stays on the map as something to find). Names and spots are fixed, so every PC in a
    /// co-op game makes the same trucks in the same places.
    /// </summary>
    public static class StarterTrucks
    {
        public static readonly (string name, string display, Color paint)[] Trucks =
        {
            ("Micro 1 (white)", "White micro", new Color(0.86f, 0.85f, 0.8f)),
            ("Micro 2 (blue)", "Blue micro", new Color(0.32f, 0.46f, 0.62f)),
            ("Micro 3 (red)", "Red micro", new Color(0.62f, 0.16f, 0.12f)),
            ("Micro 4 (green)", "Green micro", new Color(0.45f, 0.58f, 0.42f)),
        };

        public static bool IsStarter(PickupTruck t) => t != null && t.name.StartsWith("Micro ");

        /// <summary>Make starter truck number i (0 to 3) unless it already exists. Returns the truck.</summary>
        public static PickupTruck Ensure(int i)
        {
            var (name, display, paint) = Trucks[i];
            var existing = GameObject.Find(name);
            if (existing != null && existing.TryGetComponent(out PickupTruck had)) return had;

            Vector3 basePos = new Vector3(500f, 0f, 500f);
            Quaternion rot = Quaternion.identity;
            var anchor = GameObject.Find("Pickup");
            if (anchor != null)
            {
                basePos = anchor.transform.position;
                rot = Quaternion.Euler(0f, anchor.transform.eulerAngles.y, 0f);
            }
            Vector3 fwd = rot * Vector3.forward, right = rot * Vector3.right;
            Vector3 pos = basePos + fwd * 9f + right * (i * 3.4f - 5.1f);
            pos.y = (DeformableTerrain.At(pos) != null ? DeformableTerrain.HeightAt(pos) : basePos.y) + 0.35f;
            var bp = Blueprints.MicroTruck(name, display, paint);
            return VehicleFactory.Build(bp, pos, rot, seed: i + 1);
        }
    }
}
