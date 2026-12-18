using System.Collections.Generic;
using Offroad.Terrain;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// The valley map: the rough whole-game map built around the sandbox, which stays as the proving ground
    /// beside town. Ground comes from ValleyLayout; this adds the tiles, river water, trees, placeholder
    /// landmarks and the F2 places. Legs 1 to 3 get 1 m ground, legs 4 to 8 a rough 4 m placeholder.
    /// </summary>
    public partial class SandboxWorld
    {
        /// <summary>Builds the 1 km tiles around the sandbox; returns how many.</summary>
        int MakeValleyTiles(Transform parent)
        {
            int count = 0;
            for (int tz = 0; tz < ValleyLayout.TilesZ; tz++)
            for (int tx = 0; tx < ValleyLayout.TilesX; tx++)
            {
                var origin = new Vector2(ValleyLayout.TilesX0 + tx * ValleyLayout.TileSize, ValleyLayout.TilesZ0 + tz * ValleyLayout.TileSize);
                if (origin.x == 0f && origin.y == 0f) continue;   // the sandbox's own four tiles are there
                bool detail = origin.x >= 0f && origin.x < ValleyLayout.DetailEndX && origin.y >= 0f;
                int res = detail ? ValleyLayout.DetailHeightRes : ValleyLayout.RoughHeightRes;
                HeightBand(origin, out float lo, out float hi);
                MakeTile(parent, new TileSpec
                {
                    name = $"Valley {origin.x / 1000f:0},{origin.y / 1000f:0}" + (detail ? "" : " (rough)"),
                    origin = origin, size = ValleyLayout.TileSize,
                    baseY = lo, sizeY = hi - lo,
                    heightRes = res, alphaRes = detail ? ValleyLayout.DetailAlphaRes : ValleyLayout.RoughAlphaRes,
                    sample = ValleyLayout.Sample,
                });
                count++;
            }
            return count;
        }

        /// <summary>The heights a tile spans, with room to dig below and a margin above.</summary>
        static void HeightBand(Vector2 origin, out float lo, out float hi)
        {
            lo = float.MaxValue; hi = float.MinValue;
            const int N = 64;
            for (int j = 0; j <= N; j++)
            for (int i = 0; i <= N; i++)
            {
                float h = ValleyLayout.Height(origin.x + i * ValleyLayout.TileSize / N, origin.y + j * ValleyLayout.TileSize / N);
                lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h);
            }
            lo = Mathf.Floor(lo - 20f);
            hi = Mathf.Max(lo + 60f, Mathf.Ceil(hi + 30f));
        }

        void BuildValley()
        {
            foreach (var cam in Camera.allCameras) cam.farClipPlane = Mathf.Max(cam.farClipPlane, 9000f);
            var root = new GameObject("Valley").transform;
            AddRiver(root);
            PlaceValleyTrees(root);
            PlaceLandmarks(root);
        }

        // ------------------------------------------------------------ water

        void AddRiver(Transform root)
        {
            var parent = new GameObject("River").transform;
            parent.SetParent(root, false);
            float x = 0f;
            while (x < ValleyLayout.Length)
            {
                float step = x < ValleyLayout.DetailEndX ? 40f : 100f;
                float x1 = Mathf.Min(ValleyLayout.Length, x + step);
                ValleyLayout.RiverShape((x + x1) * 0.5f, out float hw, out _, out _, out _);
                float za = ValleyLayout.RiverZ(x), zb = ValleyLayout.RiverZ(x1);
                float sa = ValleyLayout.RiverSurface(x), sb = ValleyLayout.RiverSurface(x1);
                float w = hw + 2f;
                Water.Add(x, Mathf.Min(za, zb) - w, x1, Mathf.Max(za, zb) + w, Mathf.Max(sa, sb));
                WaterQuad(parent, "River", new Vector3(x, sa, za), new Vector3(x1, sb, zb), w * 2f);
                x = x1;
            }
            foreach (var p in ValleyLayout.Ponds)
            {
                float s = ValleyLayout.PondSurface(p);
                Water.Add(p.x - p.z, p.y - p.z, p.x + p.z, p.y + p.z, s);
                WaterQuad(parent, "Pond", new Vector3(p.x - p.z, s, p.y), new Vector3(p.x + p.z, s, p.y), p.z * 2f);
            }
        }

        /// <summary>A flat strip of water from a to b (its centre line), this wide.</summary>
        void WaterQuad(Transform parent, string name, Vector3 a, Vector3 b, float width)
        {
            if (water == null) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            Vector3 along = b - a;
            go.transform.position = (a + b) * 0.5f;
            // A quad faces -z; lay it flat (facing up) and turn it along the river, tilted with its fall.
            go.transform.rotation = Quaternion.LookRotation(Vector3.Cross(along, Vector3.Cross(Vector3.up, along)).normalized * -1f, along.normalized);
            if (Vector3.Dot(go.transform.forward, Vector3.down) < 0f) go.transform.rotation = Quaternion.LookRotation(-go.transform.forward, along.normalized);
            go.transform.localScale = new Vector3(width, along.magnitude + 1f, 1f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = water;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------ trees

        void PlaceValleyTrees(Transform root)
        {
            if (bark == null) return;
            var rng = new System.Random(11);
            var chunks = new Dictionary<int, Transform>();
            int placed = 0;
            for (int tries = 0; tries < 60000 && placed < 2200; tries++)
            {
                // Mostly the foothills forest (leg 3), some along the flats and wetlands, a few in the meadows.
                double r = rng.NextDouble();
                float x = r < 0.65 ? 3000f + (float)rng.NextDouble() * 1500f : r < 0.9 ? 1000f + (float)rng.NextDouble() * 2000f : 9000f + (float)rng.NextDouble() * 1500f;
                float z = (float)rng.NextDouble() * 3000f;
                if (ValleyLayout.InProvingGround(x + 60f, z + 60f) || ValleyLayout.InProvingGround(x - 60f, z - 60f)) continue;
                float density = r < 0.65 ? 0.12f : 0.0f;
                if (SandboxLayout.Noise(x / 140f, z / 140f, 43) < -density) continue;
                if (ValleyLayout.TrackDistance(x, z, 10f) < 8f) continue;
                if (Mathf.Abs(z - ValleyLayout.RiverZ(x)) < 70f) continue;
                if (NearCamp(x, z)) continue;
                ValleyLayout.Sample(x, z, out float y, out var s);
                if (s != SandboxLayout.S.Grass && s != SandboxLayout.S.FirmDirt && s != SandboxLayout.S.LooseDirt) continue;

                int key = (int)(x / 1000f) * 16 + (int)(z / 1000f);
                if (!chunks.TryGetValue(key, out var parent))
                {
                    parent = new GameObject($"Trees {key}").transform;
                    parent.SetParent(root, false);
                    chunks[key] = parent;
                }
                float height = 8f + (float)rng.NextDouble() * 7f;
                float trunkR = 0.25f + (float)rng.NextDouble() * 0.15f;
                var tree = new GameObject("Tree");
                tree.transform.SetParent(parent);
                tree.transform.position = new Vector3(x, y - 0.2f, z);
                tree.transform.rotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
                var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                trunk.transform.SetParent(tree.transform, false);
                trunk.transform.localPosition = new Vector3(0, height * 0.5f, 0);
                trunk.transform.localScale = new Vector3(trunkR * 2f, height * 0.5f, trunkR * 2f);
                trunk.GetComponent<MeshRenderer>().sharedMaterial = bark;
                var leaf = rng.NextDouble() < 0.5 ? leavesA : leavesB;
                for (int c = 0; c < 2; c++)
                {
                    var crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Destroy(crown.GetComponent<Collider>());
                    crown.transform.SetParent(tree.transform, false);
                    float sc = (3.4f - c * 1.1f) * (height / 10f);
                    crown.transform.localPosition = new Vector3(0f, height * (0.66f + c * 0.18f), 0f);
                    crown.transform.localScale = new Vector3(sc * 1.05f, sc * 1.2f, sc * 1.05f);
                    crown.GetComponent<MeshRenderer>().sharedMaterial = leaf;
                }
                placed++;
            }
            foreach (var c in chunks.Values) MergeMeshes(c);
        }

        static bool NearCamp(float x, float z)
        {
            foreach (var c in ValleyLayout.Camps)
                if (Mathf.Abs(x - c.x) < ValleyLayout.CampHalf + 30f && Mathf.Abs(z - c.y) < ValleyLayout.CampHalf + 30f) return true;
            return false;
        }

        // ------------------------------------------------------------ landmarks (placeholder blocks)

        void PlaceLandmarks(Transform root)
        {
            var parent = new GameObject("Landmarks").transform;
            parent.SetParent(root, false);
            Material m = ramp != null ? ramp : post;

            // Leg 1: the old town bridge (firm, but a weight limit later: heavy builds ford instead).
            {
                float bx = ValleyLayout.BridgeX, rz = ValleyLayout.RiverZ(bx);
                var a = new Vector3(bx, ValleyLayout.Height(bx, rz - 60f) + 0.03f, rz - 60f);   // ends rest on the bank: no lip to hit
                var b = new Vector3(bx, ValleyLayout.Height(bx, rz + 60f) + 0.03f, rz + 60f);
                Beam(parent, "Old town bridge", a, b, 8f, 0.6f, m);
                for (int k = -1; k <= 1; k++)
                    Block(parent, "Bridge pier", new Vector3(bx, ValleyLayout.RiverSurface(bx) - 2f, rz + k * 18f), new Vector3(2.5f, 1f, 2.5f), Vector3.zero, m, 0f,
                          (a.y + b.y) * 0.5f - (ValleyLayout.RiverSurface(bx) - 2f) - 0.6f);
            }

            // Leg 2: a half-sunk dredge in the big wetland pond.
            {
                var p = ValleyLayout.Ponds[0];
                float s = ValleyLayout.PondSurface(p);
                Block(parent, "Landmark: half-sunk dredge", new Vector3(p.x + 15f, s - 2.5f, p.y - 10f), new Vector3(24f, 8f, 11f), new Vector3(4f, 25f, -7f), m);
                Block(parent, "Dredge boom", new Vector3(p.x + 30f, s + 4f, p.y - 4f), new Vector3(22f, 1.2f, 1.2f), new Vector3(0f, 25f, 18f), m);
            }

            // Leg 3: fire lookout tower on the north ridge.
            {
                Vector2 t = ValleyLayout.Lookout;
                float y = ValleyLayout.Height(t.x, t.y);
                for (int i = 0; i < 4; i++)
                {
                    float ox = (i & 1) == 0 ? -2.5f : 2.5f, oz = (i & 2) == 0 ? -2.5f : 2.5f;
                    Block(parent, "Tower leg", new Vector3(t.x + ox, y - 1f, t.y + oz), new Vector3(0.5f, 23f, 0.5f), Vector3.zero, post != null ? post : m);
                }
                Block(parent, "Landmark: fire lookout", new Vector3(t.x, y + 22f, t.y), new Vector3(7f, 4f, 7f), Vector3.zero, m);
            }

            // Leg 4: a dead mining shovel in the quarry pit.
            {
                Vector2 q = ValleyLayout.QuarryPit;
                float y = ValleyLayout.Height(q.x, q.y);
                Block(parent, "Landmark: mining shovel", new Vector3(q.x, y - 0.5f, q.y), new Vector3(14f, 9f, 18f), new Vector3(0f, 30f, 0f), m);
                Block(parent, "Shovel boom", new Vector3(q.x + 10f, y + 9f, q.y + 12f), new Vector3(2f, 2f, 26f), new Vector3(-35f, 30f, 0f), m);
            }

            // Leg 5: the broken bridge (crossing 2) and a derailed locomotive beside it.
            {
                float gx = ValleyLayout.Gap2X, rz = ValleyLayout.RiverZ(gx), floor = ValleyLayout.Floor(gx), surface = ValleyLayout.RiverSurface(gx);
                for (int side = -1; side <= 1; side += 2)
                {
                    float z0 = rz + side * (ValleyLayout.GapHalf + 6f);
                    float top = ValleyLayout.Height(gx, rz + side * (ValleyLayout.GapHalf + 14f));
                    Block(parent, side < 0 ? "Broken bridge: south abutment" : "Broken bridge: north abutment",
                          new Vector3(gx, surface - 3f, z0), new Vector3(8f, 1f, 12f), Vector3.zero, m, 0f, top - (surface - 3f));
                }
                Vector3 loco = new Vector3(gx + 40f, 0f, rz - ValleyLayout.GapHalf - 35f);
                loco.y = ValleyLayout.Height(loco.x, loco.z) - 0.6f;
                Block(parent, "Landmark: derailed locomotive", loco, new Vector3(3.2f, 4.2f, 18f), new Vector3(0f, 70f, 18f), m);
            }

            // Leg 6: the crashed cargo plane (biggest landmark; you see it from the foothills).
            {
                Vector2 c = ValleyLayout.Plane;
                float y = ValleyLayout.Height(c.x, c.y);
                Block(parent, "Landmark: crashed cargo plane", new Vector3(c.x, y - 1.5f, c.y), new Vector3(7f, 7f, 42f), new Vector3(-6f, 115f, 8f), m);
                Block(parent, "Plane wing", new Vector3(c.x - 6f, y + 1.5f, c.y + 3f), new Vector3(48f, 1.2f, 8f), new Vector3(0f, 115f, -10f), m);
                Block(parent, "Plane tail", new Vector3(c.x + 17f, y + 4f, c.y - 8f), new Vector3(1.2f, 9f, 7f), new Vector3(0f, 115f, 0f), m);
            }

            // Leg 7: the old dam below the meadow pond.
            {
                var p = ValleyLayout.Ponds[2];
                float s = ValleyLayout.PondSurface(p);
                Block(parent, "Landmark: old dam", new Vector3(p.x, s - 4f, p.y - p.z - 6f), new Vector3(p.z * 2.4f, 7f, 5f), Vector3.zero, m);
            }

            // Leg 8: the goal.
            {
                Vector2 g = ValleyLayout.Goal;
                float y = ValleyLayout.Height(g.x, g.y);
                Block(parent, "Landmark: GOAL", new Vector3(g.x, y - 1f, g.y), new Vector3(1.5f, 16f, 1.5f), Vector3.zero, post != null ? post : m);
                Block(parent, "Goal flag", new Vector3(g.x + 3f, y + 12f, g.y), new Vector3(5f, 3f, 0.2f), Vector3.zero, water != null ? water : m);
            }

            // Camp spots: a short post at each corner of the pad.
            for (int i = 0; i < ValleyLayout.Camps.Length; i++)
            {
                Vector2 c = ValleyLayout.Camp(i);
                for (int k = 0; k < 4; k++)
                {
                    float x = c.x + ((k & 1) == 0 ? -1 : 1) * ValleyLayout.CampHalf, z = c.y + ((k & 2) == 0 ? -1 : 1) * ValleyLayout.CampHalf;
                    Block(parent, "Camp marker", new Vector3(x, ValleyLayout.Height(x, z) - 0.3f, z), new Vector3(0.3f, 2f, 0.3f), Vector3.zero, post != null ? post : m);
                }
            }
        }

        /// <summary>A solid box whose bottom sits at 'at' (height 'tall' overrides size.y when given).</summary>
        static GameObject Block(Transform parent, string name, Vector3 at, Vector3 size, Vector3 euler, Material mat, float unused = 0f, float tall = 0f)
        {
            if (tall > 0f) size.y = tall;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.rotation = Quaternion.Euler(euler);
            go.transform.position = at + go.transform.up * (size.y * 0.5f);
            go.transform.localScale = size;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>A deck from a to b (top surface on the line), this wide and thick.</summary>
        static void Beam(Transform parent, string name, Vector3 a, Vector3 b, float width, float thick, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            Vector3 along = b - a;
            go.transform.rotation = Quaternion.LookRotation(along.normalized, Vector3.up);
            go.transform.position = (a + b) * 0.5f - go.transform.up * (thick * 0.5f);
            go.transform.localScale = new Vector3(width, thick, along.magnitude);
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        // ------------------------------------------------------------ places

        void RegisterValleyPlaces()
        {
            const float N = 0f, E = 90f, S = 180f;
            const string legs = "Valley: legs";
            for (int i = 0; i < 8; i++)
            {
                float x0 = i * 1500f, x1 = x0 + 1500f;
                if (i > 0)
                {
                    float x = x0 + 30f, z = NearestTrackZ(x);
                    MapPoints.AddTeleport(legs, $"Leg {i + 1}: {ValleyLayout.LegNames[i]}", x, z, E);
                }
                MapPoints.AddArea($"Leg {i + 1}: {ValleyLayout.LegNames[i]}", i >= 3 ? "Rough placeholder ground for now." : "Open ground: the faint tracks are only a suggestion.",
                                  i == 0 ? ValleyLayout.ProvingSize : x0, -1000f, x1, 4000f, -1);
            }

            const string camps = "Valley: camp spots";
            for (int i = 0; i < ValleyLayout.Camps.Length; i++)
            {
                Vector2 c = ValleyLayout.Camp(i);
                int leg = ValleyLayout.LegAt(c.x) + 1;
                MapPoints.AddTeleport(camps, $"Camp spot {i + 1} (leg {leg})", c.x, c.y, E);
                MapPoints.AddArea("Camp spot", "Flat, firm 80 x 80 m pad.", c.x - ValleyLayout.CampHalf, c.y - ValleyLayout.CampHalf, c.x + ValleyLayout.CampHalf, c.y + ValleyLayout.CampHalf, 1);
            }

            const string cross = "Valley: crossings";
            float rz;
            rz = ValleyLayout.RiverZ(ValleyLayout.BridgeX);
            MapPoints.AddTeleport(cross, "Old town bridge", ValleyLayout.BridgeX, rz - 90f, N);
            rz = ValleyLayout.RiverZ(ValleyLayout.Ford1X);
            MapPoints.AddTeleport(cross, "Crossing 1: wetland ford", ValleyLayout.Ford1X, rz - 80f, N);
            MapPoints.AddArea("Crossing 1: wetland ford", "Wide, knee deep, mud bottom.", ValleyLayout.Ford1X - 90f, rz - 60f, ValleyLayout.Ford1X + 90f, rz + 60f, 1);
            rz = ValleyLayout.RiverZ(ValleyLayout.Gap2X);
            MapPoints.AddTeleport(cross, "Crossing 2: broken bridge (south side)", ValleyLayout.Gap2X, rz - ValleyLayout.GapHalf - 30f, N);
            MapPoints.AddArea("Crossing 2: broken bridge", "A gap over the river, deep in the gorge. Build a way across, or find a way down.",
                              ValleyLayout.Gap2X - 40f, rz - 60f, ValleyLayout.Gap2X + 40f, rz + 60f, 1);
            rz = ValleyLayout.RiverZ(ValleyLayout.Creek3X);
            MapPoints.AddTeleport(cross, "Crossing 3: rocky creek", ValleyLayout.Creek3X, rz - 40f, N);
            MapPoints.AddArea("Crossing 3: rocky creek", "Narrow and shallow, rocky bottom.", ValleyLayout.Creek3X - 40f, rz - 30f, ValleyLayout.Creek3X + 40f, rz + 30f, 1);

            const string marks = "Valley: landmarks";
            var p0 = ValleyLayout.Ponds[0];
            MapPoints.AddTeleport(marks, "Half-sunk dredge", p0.x - p0.z - 30f, p0.y, E);
            MapPoints.AddTeleport(marks, "Fire lookout", ValleyLayout.Lookout.x, ValleyLayout.Lookout.y - 30f, N);
            MapPoints.AddTeleport(marks, "Quarry and mining shovel", ValleyLayout.QuarryPit.x - ValleyLayout.QuarryRadius - 50f, ValleyLayout.QuarryPit.y, E);
            MapPoints.AddTeleport(marks, "Derailed locomotive", ValleyLayout.Gap2X + 10f, ValleyLayout.RiverZ(ValleyLayout.Gap2X) - ValleyLayout.GapHalf - 60f, E);
            MapPoints.AddTeleport(marks, "Crashed cargo plane", ValleyLayout.Plane.x - 80f, ValleyLayout.Plane.y, E);
            var p2 = ValleyLayout.Ponds[2];
            MapPoints.AddTeleport(marks, "Old dam", p2.x, p2.y - p2.z - 40f, N);
            MapPoints.AddTeleport(marks, "The goal", ValleyLayout.Goal.x - 60f, ValleyLayout.Goal.y, E);
            MapPoints.AddArea("Quarry pit", "Free gravel and rock.", ValleyLayout.QuarryPit.x - ValleyLayout.QuarryRadius, ValleyLayout.QuarryPit.y - ValleyLayout.QuarryRadius,
                              ValleyLayout.QuarryPit.x + ValleyLayout.QuarryRadius, ValleyLayout.QuarryPit.y + ValleyLayout.QuarryRadius, 1);
            MapPoints.AddArea("River gorge", "The first choke point: everyone squeezes through here.", ValleyLayout.GorgeX0 + 1500f, -1000f, ValleyLayout.GorgeX1, 4000f, 0);
            MapPoints.AddArea("The goal", "End of the valley. What's here: to be decided.", ValleyLayout.Goal.x - 40f, ValleyLayout.Goal.y - 40f, ValleyLayout.Goal.x + 40f, ValleyLayout.Goal.y + 40f, 2);
            MapPoints.AddTeleport("Proving ground", "Proving ground (the old sandbox, beside town)", 500f, 500f, S);
        }

        /// <summary>A spot on the nearest faint track at this x (or mid-floor if none is close).</summary>
        static float NearestTrackZ(float x)
        {
            float best = float.MaxValue, bz = (ValleyLayout.SouthEdge(x) + ValleyLayout.NorthEdge(x)) * 0.5f;
            for (float z = ValleyLayout.SouthEdge(x) + 20f; z < ValleyLayout.NorthEdge(x) - 20f; z += 5f)
            {
                float d = ValleyLayout.TrackDistance(x, z, 30f);
                if (d < best) { best = d; bz = z; }
            }
            return bz;
        }
    }
}
