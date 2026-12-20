using System.Collections.Generic;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// Where the bigger finds are: dead cars and pickups, old tractors, a trailer that tipped its load along the
    /// road, crates nobody came back for. A few are close to town; up the valley every leg has its own. The
    /// list is worked out, not random, so every PC has the same one and a wreck's number means the same wreck.
    /// </summary>
    public static class ScrapSites
    {
        public enum Kind { Pickup, Micro, Tractor, Trailer, Crate }

        public struct Site
        {
            public string name;
            public Kind kind;
            public Vector2 at;
            public float yaw, pitch, roll;
            /// <summary>Metres sunk into the ground.</summary>
            public float sink;
            /// <summary>Paint, and which bits are missing.</summary>
            public int variant;
            /// <summary>What's in a crate.</summary>
            public string inside;
        }

        /// <summary>Loose things thrown along a line on the ground.</summary>
        public struct Spill { public Vector2 from, to; public float wide; public string[] items; }
        public struct HeapSpot { public string name; public Vector2 at; public string[] items; public int count; }

        static List<Site> all; static List<Spill> spills; static List<HeapSpot> heaps;
        /// <summary>Every find, the town's first. Its place in the list + 1 is its wreck number (0 is the pickup by the east road).</summary>
        public static IReadOnlyList<Site> All { get { if (all == null) MakeList(); return all; } }
        public static IReadOnlyList<Spill> Spills { get { if (all == null) MakeList(); return spills; } }
        public static IReadOnlyList<HeapSpot> HeapSpots { get { if (all == null) MakeList(); return heaps; } }

        static readonly string[] Load = { Junk.Planks, ValleySalvage.SteelBeam, Junk.Drum, Junk.Sheet, ValleySalvage.SteelTube, Junk.Tyre, Junk.Planks, Junk.Drum, ValleySalvage.SteelTube, Junk.Pipe };

        /// <summary>What crates hold, better further up.</summary>
        static readonly string[][] Crates =
        {
            new[] { Junk.Motor, PartIds.SpringsStock }, new[] { PartIds.Driveshaft, PartIds.SpringsHeavy }, new[] { PartIds.SmallWinch, Junk.Motor }, new[] { PartIds.SpringsLift, PartIds.SmallWinch },
            new[] { PartIds.EngineRattler, Junk.Pipe }, new[] { PartIds.SpringsLift, PartIds.AnchorPost }, new[] { PartIds.SmallWinch, PartIds.EngineRattler }, new[] { PartIds.EnginePickup, PartIds.SpringsHeavy },
        };

        static void MakeList()
        {
            all = new List<Site>(); spills = new List<Spill>(); heaps = new List<HeapSpot>();
            void Add(Kind k, string name, float x, float z, float yaw, float pitch = 0f, float roll = 0f, float sink = 0f, int variant = 0, string inside = null)
                => all.Add(new Site { kind = k, name = name, at = new Vector2(x, z), yaw = yaw, pitch = pitch, roll = roll, sink = sink, variant = variant, inside = inside });

            // Round town.
            Add(Kind.Micro, "Wreck: rolled micro truck", 572f, 562f, 35f, 0f, 84f, 0f, 1);
            Add(Kind.Tractor, "Wreck: old tractor", 830f, 560f, 205f, 0f, 3f, 0.12f, 1);
            heaps.Add(new HeapSpot { name = "Farm dump", at = new Vector2(837f, 567f), items = Junk.Farm, count = 12 });
            Add(Kind.Trailer, "Wreck: tipped trailer", 862f, 487f, 100f, 0f, 97f, 0f, 0);
            spills.Add(new Spill { from = new Vector2(866f, 488f), to = new Vector2(900f, 489f), wide = 3.5f, items = Load });
            Add(Kind.Crate, "Crate", 871f, 484f, 12f, 0f, 4f, 0f, 0, PartIds.MicroWheel);
            Add(Kind.Crate, "Crate", 884f, 491f, 60f, 0f, -5f, 0f, 1, PartIds.MicroWheel);
            Add(Kind.Crate, "Crate", 684f, 541f, 4f, 0f, 0f, 0f, 2, PartIds.SpringsStock);
            Add(Kind.Crate, "Crate", 686.2f, 542f, -20f, 0f, 0f, 0f, 3, Junk.Motor);

            // Up the valley: a dead vehicle, a place with a story and two crates at the camp, in every leg.
            for (int leg = 0; leg < 8; leg++)
            {
                bool north = leg % 2 == 1;
                float x0 = leg == 0 ? 1130f : leg * 1500f + 420f, x1 = leg == 0 ? 1440f : leg * 1500f + 960f;
                Vector2 a = Flat(x0, north), b = Flat(x1, !north);
                float yaw = leg * 73f;
                if (leg % 2 == 0) Add(Kind.Micro, "Wreck: dead micro truck", a.x, a.y, yaw, leg == 4 ? 12f : 0f, leg == 2 ? 178f : leg == 6 ? 86f : 6f, leg == 2 ? -1.75f : 0.1f, leg);
                else Add(Kind.Pickup, "Wreck: dead pickup", a.x, a.y, yaw, leg == 3 ? -8f : 4f, leg == 5 ? 88f : -6f, leg == 5 ? -0.95f : 0.15f, leg);
                switch (leg % 3)
                {
                    case 0:
                        Add(Kind.Tractor, "Wreck: old tractor", b.x, b.y, yaw + 40f, 2f, -4f, 0.15f, leg);
                        heaps.Add(new HeapSpot { name = "Farm dump", at = b + new Vector2(8f, 3f), items = Junk.Farm, count = 11 });
                        break;
                    case 1:
                        Add(Kind.Trailer, "Wreck: tipped trailer", b.x, b.y, 90f + leg * 9f, 0f, 96f, 0f, leg);
                        spills.Add(new Spill { from = b + new Vector2(5f, 0f), to = b + new Vector2(34f, 2f), wide = 4f, items = Load });
                        break;
                    default:
                        // Bogged to the axles and left.
                        Add(Kind.Tractor, "Wreck: sunken tractor", b.x, b.y, yaw, 9f, 13f, 0.62f, leg);
                        heaps.Add(new HeapSpot { name = "Works dump", at = b + new Vector2(-9f, 2f), items = Junk.Works, count = 10 });
                        break;
                }
                Vector2 camp = leg < 7 ? ValleyLayout.Camp(leg) : ValleyLayout.Goal;
                Add(Kind.Crate, "Crate", camp.x + 22f, camp.y - 25f, leg * 31f, 0f, 0f, 0f, leg, Crates[leg][0]);
                Add(Kind.Crate, "Crate", camp.x + 24.5f, camp.y - 23.6f, leg * 47f + 20f, 0f, 0f, 0f, leg + 1, Crates[leg][1]);
            }

            // Off the trails near town, in the thick of it: you only see these if you push in and look.
            void Stash(string name, float x, float z, string[] items, int count, string crate)
            {
                heaps.Add(new HeapSpot { name = name, at = new Vector2(x, z), items = items, count = count });
                if (crate != null) Add(Kind.Crate, "Crate", x + 3.5f, z - 2.5f, x * 7f % 360f, 0f, 3f, 0f, (int)x % 4, crate);
            }
            Stash("Old hunting camp", 1262f, 478f, Junk.House, 9, PartIds.SpringsStock);
            Stash("Logger's dump", 1428f, 356f, Junk.Works, 11, PartIds.SmallWinch);
            Stash("Overgrown farmyard", 1452f, 566f, Junk.Farm, 11, Junk.Motor);
            Stash("Car dump", 1420f, 905f, Junk.Cars, 12, PartIds.MicroWheel);
            Stash("Riverman's shed", 1540f, 1592f, Junk.House, 10, PartIds.SpringsHeavy);
        }

        /// <summary>A dry, fairly level spot beside the track near x, clear of the barriers and the other salvage.</summary>
        static Vector2 Flat(float x0, bool north)
        {
            Vector2 best = default; float bestScore = float.MaxValue;
            for (int n = 0; n < 25; n++)
            {
                float x = x0 + (n % 2 == 0 ? 1f : -1f) * ((n + 1) / 2) * 16f;
                if (x < 1080f || x > 11900f) continue;
                foreach (float off in new[] { 17f, 26f })
                {
                    float z = ValleyLayout.TrackZ(x, north) + (north ? off : -off);
                    float score = n * 0.15f + Trouble(x, z);
                    if (score < bestScore) { bestScore = score; best = new Vector2(x, z); }
                }
            }
            return best;
        }

        static float Trouble(float x, float z)
        {
            float h = ValleyLayout.Height(x, z), bad = 0f;
            foreach (var d in new[] { new Vector2(7f, 0f), new Vector2(-7f, 0f), new Vector2(0f, 7f), new Vector2(0f, -7f) })
                bad = Mathf.Max(bad, Mathf.Abs(ValleyLayout.Height(x + d.x, z + d.y) - h));
            bad *= 6f;
            ValleyLayout.RiverShape(x, out float hw, out _, out _, out _);
            if (Mathf.Abs(z - ValleyLayout.RiverZ(x)) / ValleyLayout.RiverSkew(x) - hw < 16f) bad += 100f;
            foreach (var p in ValleyLayout.Ponds) if ((x - p.x) * (x - p.x) + (z - p.y) * (z - p.y) < (p.z + 20f) * (p.z + 20f)) bad += 100f;
            foreach (var b in ValleyLayout.Barriers)
                if (Mathf.Abs(x - ValleyLayout.BarrierX(b, z)) < (b.kind == ValleyLayout.BarrierKind.Climb ? 110f : b.size + 25f)) bad += 50f;
            foreach (var s in ValleySalvage.Spots) if ((x - s.x) * (x - s.x) + (z - s.z) * (z - s.z) < 45f * 45f) bad += 30f;
            foreach (var c in ValleyLayout.Camps) if ((x - c.x) * (x - c.x) + (z - c.y) * (z - c.y) < 65f * 65f) bad += 30f;
            if (ValleyLayout.TrackDistance(x, z, 20f) < 11f) bad += 20f;
            if (x < ValleyLayout.WildX1 && (ValleyLayout.TrailDistance(x, z) < 6f || ValleyLayout.LotDistance(x, z) < 8f)) bad += 60f;
            return bad;
        }

        /// <summary>Is this ground taken by one of the finds? (Nothing is planted on it.)</summary>
        public static bool Near(float x, float z, float room)
        {
            if (SandboxLayout.InYard(x, z, 2f + room)) return true;
            foreach (var s in All) if (Mathf.Abs(s.at.x - x) < 5f + room && Mathf.Abs(s.at.y - z) < 5f + room) return true;
            foreach (var s in HeapSpots) if (Mathf.Abs(s.at.x - x) < 5f + room && Mathf.Abs(s.at.y - z) < 5f + room) return true;
            foreach (var s in Spills) if (x > s.from.x - 3f - room && x < s.to.x + 3f + room && Mathf.Abs(s.from.y - z) < s.wide + 3f + room) return true;
            return false;
        }

        /// <summary>The heaps and spills that go with the finds. (Wreck.EnsureAll makes the vehicles and crates.)</summary>
        public static void EnsureLoose()
        {
            if (GameObject.Find("Scrap finds") != null) return;
            new GameObject("Scrap finds");
            for (int i = 0; i < HeapSpots.Count; i++)
            {
                Vector3 p = ScrapPiles.Ground(HeapSpots[i].at);
                if (!float.IsNaN(p.y)) Heaps.Make(HeapSpots[i].name, p, i * 50f, 100 + i, HeapSpots[i].items, HeapSpots[i].count);
            }
            for (int i = 0; i < Spills.Count; i++)
            {
                var s = Spills[i];
                Vector3 p = ScrapPiles.Ground(s.from);
                if (!float.IsNaN(p.y)) Heaps.Strew(p, new Vector3(s.to.x, 0f, s.to.y), s.wide, 130 + i, s.items);
            }
        }
    }
}
