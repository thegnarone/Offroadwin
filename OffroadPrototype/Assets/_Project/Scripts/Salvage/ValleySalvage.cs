using System.Collections.Generic;
using Offroad.Terrain;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// Salvage lying about the valley as real things: wheels, axles, engines, seats and lengths of steel, some
    /// on the ground and some half sunk in it. They lie where people gave up: at the foot of the climbs and the
    /// edge of the mud, and round the landmarks. Better parts and deeper burials further up the valley. A tall
    /// pole with an orange rag marks each spot so you can see it from a way off.
    ///
    /// The list is worked out the same way on every PC, so co-op only sends what players move.
    /// </summary>
    public static class ValleySalvage
    {
        /// <summary>Loose-part ids: base + spot x 10 + place in the spot.</summary>
        public const int IdBase = 960000;

        public struct Spot
        {
            public string name;
            public float x, z;
            public int leg;
        }

        /// <summary>A length of steel: stock for drawing tube in the garage.</summary>
        public const string SteelTube = "steel.tube", SteelBeam = "steel.beam";

        static readonly string[][] Pools =
        {
            new[] { PartIds.MicroWheel, SteelTube, PartIds.BucketSeat, PartIds.MicroRearAxle, PartIds.MicroWheel, PartIds.MicroEngine, SteelTube, PartIds.Driveshaft, PartIds.MicroFrontAxle },
            new[] { PartIds.WheelAllTerrain, PartIds.SpringsHeavy, PartIds.MicroFrontAxle, SteelTube, PartIds.BucketSeat, PartIds.MicroEngine, PartIds.WheelAllTerrain, SteelBeam, PartIds.MicroRearAxle },
            new[] { PartIds.WheelMud, SteelTube, PartIds.EngineRattler, PartIds.SpringsLift, PartIds.BenchSeat, SteelBeam, PartIds.WheelMud, PartIds.SmallWinch, PartIds.MicroRearAxle },
            new[] { PartIds.WheelPickup, SteelBeam, PartIds.EngineRattler, PartIds.WheelMud, PartIds.SpringsLift, SteelBeam, PartIds.SmallWinch, PartIds.WheelPickup, PartIds.MicroFrontAxle },
            new[] { PartIds.WheelPickup, PartIds.SmallWinch, PartIds.EnginePickup, SteelBeam, PartIds.AnchorPost, PartIds.WheelMud, PartIds.SpringsLift, PartIds.WheelPickup, SteelBeam },
        };

        static List<Spot> spots;
        public static IReadOnlyList<Spot> Spots => spots ??= MakeSpots();

        static List<Spot> MakeSpots()
        {
            var list = new List<Spot>();
            void Add(string name, float x, float z) => list.Add(new Spot { name = name, x = x, z = z, leg = ValleyLayout.LegAt(x) });

            // Leg 1: easy pickings just out of town.
            Add("Scrap by the wetlands track", 1140f, 540f);
            Add("Scrap by the bridge track", 1225f, 975f);
            Add("Scrap on the flats", 1390f, 690f);
            Add("Scrap over the bridge", 1370f, 1500f);
            // Where each barrier stopped somebody: short of it, and every third one past it too.
            var bars = ValleyLayout.Barriers;
            for (int i = 0; i < bars.Length; i++)
            {
                bool north = i % 2 == 1;
                float before = bars[i].kind == ValleyLayout.BarrierKind.Climb ? 58f : 60f + bars[i].size;
                float x = bars[i].x - before;
                Add($"Scrap below the {What(bars[i].kind)}", x, ValleyLayout.TrackZ(x, north) + (i % 4 < 2 ? 14f : -14f));
                if (i % 3 != 2) continue;
                x = bars[i].x + 165f;
                Add($"Scrap past the {What(bars[i].kind)}", x, ValleyLayout.TrackZ(x, !north) - 14f);
            }
            // Round the landmarks.
            var p0 = ValleyLayout.Ponds[0];
            Add("The dredge", p0.x - p0.z - 22f, p0.y + 10f);
            Add("The fire lookout", ValleyLayout.Lookout.x - 11f, ValleyLayout.Lookout.y - 9f);
            Add("The mining shovel", ValleyLayout.QuarryPit.x - 22f, ValleyLayout.QuarryPit.y - 8f);
            Add("The cargo plane", ValleyLayout.Plane.x - 26f, ValleyLayout.Plane.y - 14f);
            return list;
        }

        static string What(ValleyLayout.BarrierKind k) => k == ValleyLayout.BarrierKind.Mud ? "mud" : k == ValleyLayout.BarrierKind.Climb ? "climb" : k == ValleyLayout.BarrierKind.Wash ? "wash" : "rocks";

        static Transform root;

        public static void EnsureAll()
        {
            if (!SandboxWorld.ValleyLoaded || root != null) return;
            root = new GameObject("Valley salvage").transform;
            var next = new int[Pools.Length];
            for (int i = 0; i < Spots.Count; i++)
            {
                var s = Spots[i];
                Vector3 at = ScrapPiles.Ground(new Vector2(s.x, s.z));
                if (float.IsNaN(at.y)) continue;
                uint h = ScrapPiles.Hash((uint)(i * 6151 + 91));
                float R() { h = ScrapPiles.Hash(h + 1u); return (h % 10000) / 10000f; }
                Heaps.Make(s.name, at, R() * 360f, 10 + i, Junk.Themes[(i + s.leg) % Junk.Themes.Length], 6 + i % 3).SetParent(root, true);
                Marker(at + new Vector3(1.2f, 0f, 1.2f), R() * 360f);

                int pool = Mathf.Min(s.leg, Pools.Length - 1), count = 3 + (i % 2);
                float a0 = R() * 360f;
                for (int k = 0; k < count; k++)
                {
                    string id = Pools[pool][next[pool]++ % Pools[pool].Length];
                    float cond = Mathf.Clamp(0.3f + s.leg * 0.05f + R() * 0.3f, 0.2f, 0.95f);
                    Vector3 off = Quaternion.Euler(0f, a0 + k * 360f / count, 0f) * new Vector3(0f, 0f, 2.6f + R() * 1.8f);
                    Vector3 p = ScrapPiles.Ground(new Vector2(at.x + off.x, at.z + off.z));
                    if (float.IsNaN(p.y)) continue;
                    int part = IdBase + i * 10 + k;
                    // One in three is half sunk; heavy things sink more often.
                    bool heavy = !IsSteel(id) && PartCatalog.Get(id).massKg > 35f;
                    if (k == count - 1 || (heavy && R() < 0.4f))
                        ScrapPiles.MakeBuried(id, p, R() * 360f, 6f + R() * 14f, 0.5f + Mathf.Min(0.3f, s.leg * 0.05f), 7000f + s.leg * 5000f + R() * 4000f, cond, part);
                    else
                        ScrapPiles.LayDown(id, p, R() * 360f, cond, part);
                }
            }
        }

        public static bool IsSteel(string id) => id == SteelTube || id == SteelBeam;

        static Material rag;

        /// <summary>A bent pole with an orange rag on top.</summary>
        static void Marker(Vector3 at, float yaw)
        {
            at.y = ScrapPiles.HeightAt(at);
            if (rag == null) rag = Surfaces.Worn("Marker rag", new Color(0.95f, 0.4f, 0.08f), 0.1f, 0f, Surfaces.Bump.Grime, 0.4f);
            var g = new GameObject("Salvage marker").transform;
            g.SetParent(root, false);
            g.SetPositionAndRotation(at, Quaternion.Euler(4f, yaw, 5f));
            ScrapPiles.Prim(g, PrimitiveType.Cylinder, "Pole", new Vector3(0f, 2.2f, 0f), new Vector3(0.06f, 2.4f, 0.06f), PartMaterials.Rust, false);
            ScrapPiles.Prim(g, PrimitiveType.Cube, "Rag", new Vector3(0.38f, 4.2f, 0f), new Vector3(0.75f, 0.5f, 0.03f), rag, false).localRotation = Quaternion.Euler(0f, 12f, -8f);
        }

        /// <summary>A rusty length of tube (9 kg) or channel beam (22 kg), lying along z with its bottom at y 0.</summary>
        public static GameObject SteelLook(string id, out float kg, out string name)
        {
            var g = new GameObject("Steel");
            Vector3 size;
            if (id == SteelTube)
            {
                kg = 9f; name = "Steel tube, 2.2 m"; size = new Vector3(0.14f, 0.07f, 2.2f);
                foreach (float x in new[] { -0.036f, 0.036f })
                    ScrapPiles.Prim(g.transform, PrimitiveType.Cylinder, "Tube", new Vector3(x, 0.035f, 0f), new Vector3(0.065f, 1.1f, 0.065f), PartMaterials.Rust, false).localRotation = Quaternion.Euler(90f, 0f, 0f);
            }
            else
            {
                kg = 22f; name = "Steel beam, 2 m"; size = new Vector3(0.14f, 0.14f, 2f);
                ScrapPiles.Prim(g.transform, PrimitiveType.Cube, "Web", new Vector3(0f, 0.07f, 0f), new Vector3(0.02f, 0.12f, 2f), PartMaterials.Rust, false);
                foreach (float y in new[] { 0.01f, 0.13f })
                    ScrapPiles.Prim(g.transform, PrimitiveType.Cube, "Flange", new Vector3(0f, y, 0f), new Vector3(0.14f, 0.02f, 2f), PartMaterials.Rust, false);
            }
            var col = g.AddComponent<BoxCollider>();
            col.size = size; col.center = new Vector3(0f, size.y * 0.5f, 0f);
            return g;
        }
    }
}
