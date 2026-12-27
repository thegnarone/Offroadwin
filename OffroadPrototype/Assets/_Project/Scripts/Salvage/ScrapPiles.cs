using System;
using System.Collections.Generic;
using Offroad.Terrain;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// Junk all over the map. Scrap piles are heaps of real things (sheet steel, tyres,
    /// drums, car doors, farm junk: Heaps) with useful parts lying round them: pick any of it up and carry it off. Buried scrap is
    /// stuck half in the ground: hook a winch or a rope to it and pull, and it only comes free with enough
    /// pull (BuriedScrap). Between them they hold everything a first home-made buggy needs.
    ///
    /// Same sites, parts and wear on every PC, so co-op only sends what changes.
    /// </summary>
    public static class ScrapPiles
    {
        public struct Pile
        {
            public string name;
            public Vector2 at;
            public float yaw;
            public string[] parts;
            /// <summary>Which sort of scrap the heap is (Junk.Themes).</summary>
            public int theme;
        }

        public static readonly Pile[] Piles =
        {
            new Pile { name = "Scrap pile: by the town road", at = new Vector2(603f, 468f), yaw = 20f, theme = 0,
                       parts = new[] { PartIds.MicroRearAxle, PartIds.MicroWheel, PartIds.MicroWheel, PartIds.BucketSeat, PartIds.Driveshaft } },
            new Pile { name = "Scrap pile: north of the hub", at = new Vector2(482f, 622f), yaw = -35f, theme = 1,
                       parts = new[] { PartIds.MicroFrontAxle, PartIds.MicroWheel, PartIds.MicroWheel, PartIds.SpringsStock } },
            new Pile { name = "Scrap pile: east road", at = new Vector2(778f, 468f), yaw = 70f, theme = 0,
                       parts = new[] { PartIds.MicroRearAxle, PartIds.MicroEngine, PartIds.SpringsStock } },
            new Pile { name = "Scrap pile: by the jump park", at = new Vector2(520f, 862f), yaw = 5f, theme = 2,
                       parts = new[] { PartIds.WheelAllTerrain, PartIds.WheelAllTerrain, PartIds.BucketSeat } },
            new Pile { name = "Scrap pile: south of the hub", at = new Vector2(472f, 300f), yaw = 140f, theme = 3,
                       parts = new[] { PartIds.Driveshaft, PartIds.MicroFrontAxle, PartIds.SpringsHeavy } },
            new Pile { name = "Scrap pile: under the hill", at = new Vector2(150f, 862f), yaw = -80f, theme = 1,
                       parts = new[] { PartIds.WheelMud, PartIds.WheelMud, PartIds.MicroRearAxle } },
        };

        public struct Buried
        {
            public string partId;
            public Vector2 at;
            public float yaw, tilt;
            /// <summary>How much of it is under the ground at the start, 0..1.</summary>
            public float depth;
            /// <summary>Newtons it takes to pull free when fully buried (less as you dig it out).</summary>
            public float grip;
        }

        public static readonly Buried[] BuriedScrap =
        {
            // The first buggy frame: half in the ground near the town. A micro truck can pull it with a bit of digging.
            new Buried { partId = PartIds.MicroFrontAxle, at = new Vector2(588f, 452f), yaw = 30f, tilt = 9f, depth = 0.65f, grip = 22000f },
            // A second one, deeper, out by the dig pit.
            new Buried { partId = PartIds.MicroRearAxle, at = new Vector2(470f, 330f), yaw = -50f, tilt = 14f, depth = 0.8f, grip = 30000f },
            // A pickup engine block sunk deep: needs a lot of pull, or a lot of digging.
            new Buried { partId = PartIds.EnginePickup, at = new Vector2(760f, 440f), yaw = 10f, tilt = 20f, depth = 0.75f, grip = 45000f },
        };

        /// <summary>Loose-part ids of the buried scrap (fixed, so every PC agrees).</summary>
        public const int BuriedIdBase = 950001, PileIdBase = 955000;

        public static void EnsureAll()
        {
            for (int i = 0; i < Piles.Length; i++)
            {
                if (GameObject.Find(Piles[i].name) != null) continue;
                Vector3 p = Ground(Piles[i].at);
                if (float.IsNaN(p.y)) return;   // not the sandbox map
                MakePile(i, p);
            }
            for (int i = 0; i < BuriedScrap.Length; i++)
            {
                int id = BuriedIdBase + i;
                bool have = false;
                foreach (var lp in LoosePart.All) if (lp.id == id) { have = true; break; }
                if (have) continue;
                Vector3 p = Ground(BuriedScrap[i].at);
                if (float.IsNaN(p.y)) return;
                var bs = BuriedScrap[i];
                MakeBuried(bs.partId, p, bs.yaw, bs.tilt, bs.depth, bs.grip, 0.4f + 0.1f * i, id);
            }
            ValleySalvage.EnsureAll();
            Offroad.Town.CreekPull.EnsureWagon();
        }

        public static Vector3 Ground(Vector2 at)
        {
            var p = new Vector3(at.x, 0f, at.y);
            p.y = DeformableTerrain.At(p) != null ? DeformableTerrain.HeightAt(p) : float.NaN;
            return p;
        }

        static void MakePile(int i, Vector3 ground)
        {
            var pile = Piles[i];
            uint h = Hash((uint)(i * 7919 + 17));
            float R() { h = Hash(h + 1u); return (h % 10000) / 10000f; }
            Heaps.Make(pile.name, ground, pile.yaw, i, Junk.Themes[pile.theme], 12);
            // The useful parts lie loose round the edge of the heap: pick them up.
            for (int k = 0; k < pile.parts.Length; k++)
            {
                float a = pile.yaw + (k + 0.5f) * 360f / pile.parts.Length;
                Vector3 off = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, 2.7f);
                LayDown(pile.parts[k], Ground(pile.at + new Vector2(off.x, off.z)), a + 90f + R() * 40f, 0.35f + R() * 0.45f, PileIdBase + i * 10 + k);
            }
        }

        public static Vector3 Normal(Vector3 p)
        {
            const float d = 0.6f;
            return new Vector3(HeightAt(p - Vector3.right * d) - HeightAt(p + Vector3.right * d), 2f * d, HeightAt(p - Vector3.forward * d) - HeightAt(p + Vector3.forward * d)).normalized;
        }

        internal static LoosePart SpawnLook(string partId, float condition, GameObject look, float steelKg, string steelName, Vector3 pos, Quaternion rot, int id)
        {
            bool steel = steelName != null;
            var lp = LoosePart.Spawn(steel ? Offroad.Garage.Scrap.BundleId(Offroad.Garage.MatKind.Steel) : partId, condition, look, pos, rot, id);
            lp.owner = 0;   // the host's until someone takes it
            if (steel) { lp.amount = steelKg; lp.label = steelName; lp.Body.mass = steelKg; }
            return lp;
        }

        /// <summary>A part lying on the ground, asleep until something touches it. Same place on every PC.</summary>
        public static LoosePart LayDown(string partId, Vector3 ground, float yaw, float condition, int id)
        {
            var look = Heaps.Look(partId, id, out float kg, out string steel);
            var spec = steel == null ? PartCatalog.Get(partId) : null;
            // Wheels lie on their side.
            Quaternion lie = spec != null && spec.kind == PartKind.Wheel ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.identity;
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, Normal(ground)) * Quaternion.Euler(0f, yaw, 0f) * lie;
            // Its lowest corner just touches the ground.
            var b = PartLooks.Bounds(look);
            float lift = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = rot * (b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                lift = Mathf.Max(lift, HeightAt(ground + new Vector3(c.x, 0f, c.z)) - (ground.y + c.y));
            }
            var lp = SpawnLook(partId, condition, look, kg, steel, ground + Vector3.up * (lift + 0.01f), rot, id);
            AddTie(lp, b);
            lp.LieStill();
            return lp;
        }

        public static void MakeBuried(string partId, Vector3 ground, float yaw, float tilt, float depth, float grip, float condition, int id)
        {
            var look = Heaps.Look(partId, id, out float kg, out string steel);
            var bounds = PartLooks.Bounds(look);
            float hgt = Mathf.Max(0.12f, bounds.size.y);
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, Normal(ground)) * Quaternion.Euler(tilt, yaw, 0f);
            var lp = SpawnLook(partId, condition, look, kg, steel, ground - Vector3.up * (hgt * depth), rot, id);
            var b = lp.gameObject.AddComponent<Offroad.Salvage.BuriedScrap>();
            b.grip = grip;
            b.height = hgt;
            lp.Stuck = true;
            lp.Body.isKinematic = true;
            AddTie(lp, bounds, always: true);
        }

        /// <summary>A tie point on its top for a winch hook, if it is buried or too heavy to carry far.</summary>
        internal static void AddTie(LoosePart lp, Bounds bounds, bool always = false)
        {
            if (!always && lp.Body.mass < 35f) return;
            var tie = new GameObject("Anchor: " + (lp.Spec != null ? lp.Spec.name.ToLowerInvariant() : "scrap"));
            tie.transform.SetParent(lp.transform, false);
            var an = tie.AddComponent<WinchAnchor>();
            an.tiePoint = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            an.loose = true;
            lp.SetTied();
        }

        public static float HeightAt(Vector3 p) => DeformableTerrain.At(p) != null ? DeformableTerrain.HeightAt(p) : p.y;

        public static Transform Prim(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material m, bool collide)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (!collide) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go.transform;
        }

        public static uint Hash(uint h) { h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; h ^= h >> 16; return h; }
    }
}
