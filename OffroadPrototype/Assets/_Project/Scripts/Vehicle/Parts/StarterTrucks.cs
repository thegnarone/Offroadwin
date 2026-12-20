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

        /// <summary>Small trailers parked by the town garage, for anyone to build on and tow.</summary>
        public static readonly (string name, string display, Vector3 spot)[] Trailers =
        {
            ("Trailer 1", "Trailer 1", new Vector3(683f, 0f, 522f)),
            ("Trailer 2", "Trailer 2", new Vector3(687.5f, 0f, 522f)),
        };

        /// <summary>Make the parked trailers unless they exist. Same names and spots on every PC.</summary>
        public static void EnsureTrailers()
        {
            for (int i = 0; i < Trailers.Length; i++)
            {
                var (name, display, spot) = Trailers[i];
                if (GameObject.Find(name) != null) continue;
                Vector3 pos = spot;
                if (DeformableTerrain.At(pos) == null) continue;   // not the sandbox map
                pos.y = DeformableTerrain.HeightAt(pos) + 0.3f;
                var t = VehicleFactory.Build(Blueprints.Trailer(name, display, new Color(0.25f + i * 0.2f, 0.3f, 0.28f)), pos, Quaternion.Euler(0f, 180f, 0f), seed: 101 + i);
                if (t != null) t.hasDriver = false;
            }
            // The garage dolly stand a scratch build starts on, inside the garage by the closed bay.
            if (GameObject.Find("Stand 1") == null) MakeStand("Stand 1");
        }

        /// <summary>Where the garage dolly stand goes.</summary>
        public static Vector3 StandSpot => Offroad.World.SandboxTown.AtYard ? Offroad.World.SandboxYard.Stand : new Vector3(668f, 0f, 525f);

        public static PickupTruck MakeStand(string name, Vector3? at = null)
        {
            Vector3 sp = at ?? StandSpot;
            if (DeformableTerrain.At(sp) == null) return null;
            sp.y = DeformableTerrain.HeightAt(sp) + 0.3f;
            var s = VehicleFactory.Build(Blueprints.Stand(name), sp, Quaternion.Euler(0f, 180f, 0f), seed: 201);
            if (s != null) s.hasDriver = false;
            return s;
        }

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
