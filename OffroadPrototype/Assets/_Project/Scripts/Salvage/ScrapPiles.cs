using System;
using System.Collections.Generic;
using Offroad.Terrain;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// Junk all over the map. Scrap piles are heaps of rusty sheet, old tyres and drums with useful parts
    /// in them that you unbolt on foot, like the pickup wreck (they are wrecks to the code). Buried scrap is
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
        }

        public static readonly Pile[] Piles =
        {
            new Pile { name = "Scrap pile: by the town road", at = new Vector2(603f, 468f), yaw = 20f,
                       parts = new[] { PartIds.MicroRearAxle, PartIds.MicroWheel, PartIds.MicroWheel, PartIds.BucketSeat, PartIds.Driveshaft } },
            new Pile { name = "Scrap pile: north of the hub", at = new Vector2(482f, 622f), yaw = -35f,
                       parts = new[] { PartIds.MicroFrontAxle, PartIds.MicroWheel, PartIds.MicroWheel, PartIds.SpringsStock } },
            new Pile { name = "Scrap pile: east road", at = new Vector2(778f, 468f), yaw = 70f,
                       parts = new[] { PartIds.MicroRearAxle, PartIds.MicroEngine, PartIds.SpringsStock } },
            new Pile { name = "Scrap pile: by the jump park", at = new Vector2(520f, 862f), yaw = 5f,
                       parts = new[] { PartIds.WheelAllTerrain, PartIds.WheelAllTerrain, PartIds.BucketSeat } },
            new Pile { name = "Scrap pile: south of the hub", at = new Vector2(472f, 300f), yaw = 140f,
                       parts = new[] { PartIds.Driveshaft, PartIds.MicroFrontAxle, PartIds.SpringsHeavy } },
            new Pile { name = "Scrap pile: under the hill", at = new Vector2(150f, 862f), yaw = -80f,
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
        public const int BuriedIdBase = 950001;

        static Material rust, sheet, drum, tyre;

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
                MakeBuried(i, p);
            }
        }

        static Vector3 Ground(Vector2 at)
        {
            var p = new Vector3(at.x, 0f, at.y);
            p.y = DeformableTerrain.At(p) != null ? DeformableTerrain.HeightAt(p) : float.NaN;
            return p;
        }

        static void Materials()
        {
            if (rust != null) return;
            rust = PartMaterials.Rust;
            sheet = Offroad.World.Surfaces.Worn("Scrap sheet", new Color(0.45f, 0.3f, 0.2f), 0.15f, 0.3f, Offroad.World.Surfaces.Bump.Grime, 1f);
            drum = Offroad.World.Surfaces.Worn("Scrap drum", new Color(0.2f, 0.32f, 0.42f), 0.25f, 0.3f, Offroad.World.Surfaces.Bump.Grime, 0.8f);
            tyre = PartMaterials.Rubber;
        }

        static void MakePile(int i, Vector3 ground)
        {
            Materials();
            var pile = Piles[i];
            var g = new GameObject(pile.name);
            g.SetActive(false);
            g.transform.SetPositionAndRotation(ground, Quaternion.Euler(0f, pile.yaw, 0f));
            uint h = Hash((uint)(i * 7919 + 17));
            float R() { h = Hash(h + 1u); return (h % 10000) / 10000f; }

            // The heap: leaning sheets, tyres, a drum and some rusty lumps.
            for (int k = 0; k < 5; k++)
            {
                float a = k * 72f + R() * 30f, d = 0.4f + R() * 0.8f;
                var s = Prim(g.transform, PrimitiveType.Cube, "Sheet", Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0.35f, d),
                             new Vector3(1.2f + R() * 0.6f, 0.04f, 0.8f + R() * 0.5f), sheet, true);
                s.localRotation = Quaternion.Euler(-30f - R() * 40f, a, R() * 20f);
            }
            for (int k = 0; k < 3; k++)
            {
                var t = Prim(g.transform, PrimitiveType.Cylinder, "Old tyre", new Vector3(-1.6f + k * 0.15f, 0.12f + k * 0.22f, -0.8f + R() * 0.2f),
                             new Vector3(0.75f, 0.11f, 0.75f), tyre, true);
                t.localRotation = Quaternion.Euler(R() * 10f, 0f, R() * 10f);
            }
            var dr = Prim(g.transform, PrimitiveType.Cylinder, "Drum", new Vector3(1.7f, 0.42f, -0.6f), new Vector3(0.58f, 0.43f, 0.58f), drum, true);
            dr.localRotation = Quaternion.Euler(0f, 0f, R() > 0.5f ? 90f : 8f);
            for (int k = 0; k < 4; k++)
                Prim(g.transform, PrimitiveType.Cube, "Lump", new Vector3(R() * 2f - 1f, 0.12f, R() * 2f - 1f), new Vector3(0.3f + R() * 0.3f, 0.25f, 0.3f + R() * 0.3f), rust, true)
                    .localRotation = Quaternion.Euler(R() * 30f, R() * 360f, R() * 30f);

            // The useful parts, round the edge of the heap where you can get at them.
            var w = g.AddComponent<Wreck>();
            w.index = Wreck.Sites.Length + i;
            for (int k = 0; k < pile.parts.Length; k++)
            {
                float a = (k + 0.5f) * 360f / pile.parts.Length;
                Vector3 spot = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, 1.7f);
                var look = PartLooks.Make(pile.parts[k], 0.5f);
                look.name = "Pile part";
                look.transform.SetParent(g.transform, false);
                spot.y = HeightAt(g.transform.TransformPoint(spot)) - ground.y;
                look.transform.localPosition = spot;
                look.transform.localRotation = Quaternion.Euler(R() * 14f - 7f, a + 90f, R() * 14f - 7f);
                var b = PartLooks.Bounds(look);
                w.points.Add(new Wreck.Point
                {
                    partId = pile.parts[k],
                    condition = 0.35f + R() * 0.45f,
                    local = spot + Vector3.up * Mathf.Max(0.15f, b.size.y * 0.6f),
                    look = look.transform,
                    freshLook = true,
                });
            }
            g.SetActive(true);
        }

        static void MakeBuried(int i, Vector3 ground)
        {
            var bs = BuriedScrap[i];
            var spec = PartCatalog.Get(bs.partId);
            var look = bs.partId == PartIds.EnginePickup ? PartLooks.Make(PartIds.EngineRattler, 0.4f) : PartLooks.Make(bs.partId, 0.4f);
            var bounds = PartLooks.Bounds(look);
            float hgt = Mathf.Max(0.2f, bounds.size.y);
            Quaternion rot = Quaternion.Euler(bs.tilt, bs.yaw, 0f);
            Vector3 pos = ground - Vector3.up * (hgt * bs.depth);
            var lp = LoosePart.Spawn(bs.partId, 0.4f + 0.1f * i, look, pos, rot, BuriedIdBase + i);
            lp.owner = 0;   // the host's until someone pulls it free
            var b = lp.gameObject.AddComponent<Offroad.Salvage.BuriedScrap>();
            b.grip = bs.grip;
            b.height = hgt;
            lp.Stuck = true;
            lp.Body.isKinematic = true;
            // A tie point on its top for a winch hook.
            var tie = new GameObject("Anchor: " + (spec != null ? spec.name.ToLowerInvariant() : "scrap"));
            tie.transform.SetParent(lp.transform, false);
            var an = tie.AddComponent<WinchAnchor>();
            an.tiePoint = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
        }

        public static float HeightAt(Vector3 p) => DeformableTerrain.At(p) != null ? DeformableTerrain.HeightAt(p) : p.y;

        static Transform Prim(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material m, bool collide)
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

        static uint Hash(uint h) { h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; h ^= h >> 16; return h; }
    }
}
