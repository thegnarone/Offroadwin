using Offroad.Terrain;
using UnityEngine;
using S = Offroad.World.SandboxLayout.S;

namespace Offroad.World
{
    /// <summary>
    /// What goes with the hard edges: rock standing out of the cliff faces, broken stone at their feet, boulder
    /// fields, rock stacks out on the dry bench, and tangles of fallen trees in the woods.
    /// </summary>
    public partial class SandboxWorld
    {
        /// <summary>How thick the woods are here: 0 in the open, 1 in the middle of them (by leg and clump).</summary>
        public static float Woods(float x, float z)
        {
            if (ValleyLayout.InProvingGround(x, z)) return 0f;
            return Mathf.Min(1f, TreeShare[ValleyLayout.LegAt(x)] * 7f) * Clump(x, z);
        }

        static float Top(float x, float z) => DeformableTerrain.HeightAt(new Vector3(x, 0f, z), float.NaN);

        void PlaceEdges()
        {
            var r = new System.Random(61);
            int faces = 0, scree = 0, field = 0;
            const float Step = 6.5f;
            for (float gx = 1100f; gx < 11950f; gx += Step)
            {
                float south = ValleyLayout.SouthEdge(gx) + 8f, north = ValleyLayout.NorthEdge(gx) - 8f;
                for (float gz = south; gz < north; gz += Step)
                {
                    // Same number of rolls whatever happens, so one change doesn't move every other rock.
                    float x = gx + R(r, -2f, 2f), z = gz + R(r, -2f, 2f), q = (float)r.NextDouble(), q2 = (float)r.NextDouble(), turn = R(r, -24f, 24f), lean = R(r, -9f, 9f), side = R(r, -5f, 5f);
                    int pick = r.Next(rocks.Length);
                    float h = Top(x, z), dx = Top(x + 2f, z) - Top(x - 2f, z), dz = Top(x, z + 2f) - Top(x, z - 2f);
                    float slope = Mathf.Sqrt(dx * dx + dz * dz) / 4f;
                    if (!(slope > 1f) || FromWater(x, z) < 1f) continue;
                    Vector3 down = new Vector3(-dx, 0f, -dz).normalized;
                    // From the foot to the lip.
                    float foot = h, lip = h, run = 0f;
                    for (float d = 1.5f; d <= 12f; d += 1.5f)
                    {
                        float a = Top(x + down.x * d, z + down.z * d), b = Top(x - down.x * d, z - down.z * d);
                        if (foot - a > 0.7f) { foot = a; run = d; }
                        if (b > lip) lip = b;
                    }
                    float tall = lip - foot;
                    if (tall < 3f) continue;
                    if (q < 0.22f && Clear(x, z, 4f))
                    {
                        // A slab let into the face, standing out by a metre or so.
                        float size = Mathf.Clamp(tall * (0.4f + q2 * 0.35f), 2.2f, 6.5f);
                        var rot = Quaternion.LookRotation(down) * Quaternion.Euler(lean * 0.6f - 12f, turn, lean);
                        Vector3 scale = new Vector3(1.3f + q * 2f, 1.25f + q2 * 0.5f, 0.9f) * size, p = new Vector3(x, Mathf.Lerp(foot, lip, 0.25f + q2 * 0.4f), z) - down * (size * 0.36f);
                        PutCrag(pick, p, rot, scale, size);
                        faces++;
                    }
                    if (q2 < 0.55f)
                    {
                        // Broken stone below it, smaller the further it rolled.
                        Vector3 across = new Vector3(-down.z, 0f, down.x);
                        float far = run + 1f + q * 8f;
                        Vector3 s = new Vector3(x, 0f, z) + down * far + across * side;
                        float size = Mathf.Lerp(0.45f + tall * 0.16f, 0.4f, q) * (0.7f + q2);
                        s.y = Top(s.x, s.z);
                        if (!float.IsNaN(s.y) && FromWater(s.x, s.z) > 2f && Clear(s.x, s.z, size * 0.6f)) { PutRock(s, size, 0.2f, r, true); scree++; }
                        else { r.Next(); for (int k = 0; k < 3; k++) r.NextDouble(); }
                    }
                }
            }

            // Boulder fields: patches of the upper valley where the ground is more stone than earth.
            for (int i = 0; i < 5200; i++)
            {
                float x = R(r, 3000f, 11900f), z = Mathf.Lerp(ValleyLayout.SouthEdge(x) + 10f, ValleyLayout.NorthEdge(x) - 10f, (float)r.NextDouble()), q = (float)r.NextDouble();
                if (SandboxLayout.Noise(x / 210f, z / 210f, 151) < 0.2f || FromWater(x, z) < 14f) continue;
                float size = 0.5f + q * q * q * 4.2f;
                if (!Clear(x, z, size * 0.6f)) continue;
                float y = Top(x, z), dx = Top(x + 2f, z) - y, dz = Top(x, z + 2f) - y;
                if (float.IsNaN(y) || dx * dx + dz * dz > 3.2f) continue;
                PutRock(new Vector3(x, y, z), size, 0.24f, r, true);
                field++;
            }

            // Rock stacks on the dry bench: harder stone left standing on a worn neck.
            int stacks = 0;
            for (int i = 0; i < 400 && stacks < 34; i++)
            {
                float x = R(r, 7600f, 9100f), z = Mathf.Lerp(ValleyLayout.SouthEdge(x) + 30f, ValleyLayout.NorthEdge(x) - 30f, (float)r.NextDouble()), k = R(r, 0.7f, 1.5f), yaw = R(r, 0f, 360f);
                if (SandboxLayout.Noise(x / 120f, z / 120f, 152) < 0.08f || FromWater(x, z) < 60f || !Clear(x, z, 6f)) continue;
                float y = Top(x, z), high = y - 0.6f;
                if (float.IsNaN(y) || Mathf.Abs(Top(x + 4f, z) - y) > 1.6f || Mathf.Abs(Top(x, z + 4f) - y) > 1.6f) continue;
                int n = 3 + i % 3;
                for (int s = 0; s < n; s++)
                {
                    bool cap = s == n - 1;
                    float wide = k * (cap ? 3.4f : Mathf.Lerp(3.8f, 1.9f, s / (n - 1f))), part = k * (cap ? 1.7f : 3f);
                    // Rock is about 1 wide and 0.75 tall before it is stretched.
                    PutCrag((i + s) % rocks.Length, new Vector3(x + R(r, -0.3f, 0.3f) * k, high + part * 0.4f, z + R(r, -0.3f, 0.3f) * k), Quaternion.Euler(0f, yaw + s * 50f, 0f), new Vector3(wide, part * 1.35f, wide), wide);
                    high += part * 0.72f;
                }
                stacks++;
            }
            Debug.Log($"[Nature] edges: {faces} slabs on cliffs, {scree} stones below them, {field} in boulder fields, {stacks} rock stacks");
        }

        /// <summary>Rock that is part of the hill: solid, and nothing you can take away.</summary>
        void PutCrag(int shape, Vector3 p, Quaternion rot, Vector3 scale, float size)
        {
            crags[shape].Add(p, rot, scale, size);
            RockCount++;
            var go = new GameObject("Crag");
            go.transform.SetParent(natureRoot, false);
            go.transform.SetPositionAndRotation(p, rot);
            go.transform.localScale = scale;
            var c = go.AddComponent<MeshCollider>();
            c.convex = true;
            c.sharedMesh = rockShapes[shape];
        }

        /// <summary>Where the wind has been through: a few trees down together, lying mostly the same way. More of it up the valley.</summary>
        void PlaceDeadfall()
        {
            var r = new System.Random(67);
            int down = 0;
            for (int i = 0; i < 900; i++)
            {
                float x = R(r, 1600f, 11400f), z = Mathf.Lerp(ValleyLayout.SouthEdge(x) + 15f, ValleyLayout.NorthEdge(x) - 15f, (float)r.NextDouble()), wind = R(r, 0f, 360f), roll = (float)r.NextDouble();
                int n = 2 + r.Next(4);
                bool here = Woods(x, z) > 0.45f && roll < 0.35f + x / 12000f;
                for (int k = 0; k < n; k++)
                {
                    float lx = x + R(r, -5f, 5f), lz = z + R(r, -5f, 5f), yaw = wind + R(r, -35f, 35f), size = R(r, 0.7f, 1.5f);
                    bool rotten = r.NextDouble() < 0.5;
                    if (here && PutLog(lx, lz, yaw, size, i + k, rotten, 0.1f * k)) down++;
                }
            }
            Debug.Log($"[Nature] {down} fallen trees in tangles");
        }

        bool PutLog(float x, float z, float yaw, float k, int shape, bool rotten, float up, bool onRoad = false)
        {
            if (!onRoad && !Clear(x, z, 4.5f) || FromWater(x, z) < 6f) return false;
            Vector3 d = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (2.4f * k);
            Vector3 a = new Vector3(x - d.x, Top(x - d.x, z - d.z), z - d.z), b = new Vector3(x + d.x, Top(x + d.x, z + d.z), z + d.z);
            float mid = Top(x, z);
            if (float.IsNaN(a.y + b.y + mid) || Mathf.Abs(a.y - b.y) > 2.6f * k) return false;
            Vector3 p = (a + b) * 0.5f;
            if (p.y - mid > 1f) return false;
            p.y = Mathf.Max(p.y, mid) + 0.14f * k;
            float ground = p.y - 0.14f * k;
            p.y += up;
            var rot = Quaternion.LookRotation((b - a).normalized, Vector3.up);
            var kind = logs[shape % logs.Length];
            kind.Add(p, rot, Vector3.one * k, 6f * k);
            var go = new GameObject("Log");
            go.transform.SetParent(natureRoot, false);
            go.transform.SetPositionAndRotation(p, rot);
            var c = go.AddComponent<CapsuleCollider>();
            c.direction = 2; c.radius = 0.24f * k; c.height = 6f * k;
            wild.Add(Offroad.Wilderness.WildKind.Log, kind, p, rot, Vector3.one * k, 6f * k, ground, rotten, c);
            return true;
        }
    }
}
