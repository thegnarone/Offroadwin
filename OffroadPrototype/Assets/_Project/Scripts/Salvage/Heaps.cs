using System;
using Offroad.Garage;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// Heaps of scrap made of the actual items. Everything in a heap is a loose part you can pick up: heavy
    /// lumps at the bottom, flat things leaning on them, small things round the edge. It's stacked by
    /// arithmetic, not by dropping it, so every PC in co-op has exactly the same heap; nothing moves (or
    /// costs anything) until somebody touches it, and then the rest of the heap settles like real things.
    /// </summary>
    public static class Heaps
    {
        /// <summary>Loose-part ids of heap items: base + heap number x 50 + place in the heap.</summary>
        public const int IdBase = 970000, PerHeap = 50;

        const float Cell = 0.1f, Half = 3.4f;
        static readonly int N = Mathf.CeilToInt(Half * 2f / Cell);

        /// <summary>How high the heap is so far, square by square.</summary>
        class Pile
        {
            readonly float[] top = new float[N * N];
            readonly Vector3 at;
            public Pile(Vector3 at) { this.at = at; Array.Fill(top, float.NaN); }

            public float Top(float x, float z)
            {
                int i = Mathf.FloorToInt((x - at.x + Half) / Cell), k = Mathf.FloorToInt((z - at.z + Half) / Cell);
                if (i < 0 || k < 0 || i >= N || k >= N) return ScrapPiles.HeightAt(new Vector3(x, at.y, z));
                ref float t = ref top[i * N + k];
                if (float.IsNaN(t)) t = ScrapPiles.HeightAt(new Vector3(at.x - Half + (i + 0.5f) * Cell, at.y, at.z - Half + (k + 0.5f) * Cell));
                return t;
            }

            /// <summary>Calls back for every square under a turned box: its bottom and top there, if it were at height 0.</summary>
            void Under(Bounds b, Quaternion rot, Vector2 c, bool round, Action<int, float, float> hit)
            {
                var inv = Quaternion.Inverse(rot);
                Vector3 up = inv * Vector3.up, e = b.extents + Vector3.one * 0.01f;
                float reach = e.magnitude + b.center.magnitude;
                int i0 = Mathf.Max(0, Mathf.FloorToInt((c.x - reach - at.x + Half) / Cell)), i1 = Mathf.Min(N - 1, Mathf.FloorToInt((c.x + reach - at.x + Half) / Cell));
                int k0 = Mathf.Max(0, Mathf.FloorToInt((c.y - reach - at.z + Half) / Cell)), k1 = Mathf.Min(N - 1, Mathf.FloorToInt((c.y + reach - at.z + Half) / Cell));
                for (int i = i0; i <= i1; i++)
                    for (int k = k0; k <= k1; k++)
                    {
                        float x = at.x - Half + (i + 0.5f) * Cell, z = at.z - Half + (k + 0.5f) * Cell;
                        Vector3 o = inv * new Vector3(x - c.x, 0f, z - c.y) - b.center;
                        float lo = float.MinValue, hi = float.MaxValue;
                        for (int a = 0; a < 3; a++)
                        {
                            if (Mathf.Abs(up[a]) < 1e-5f) { if (Mathf.Abs(o[a]) > e[a]) { lo = 1f; hi = 0f; break; } continue; }
                            float t0 = (-e[a] - o[a]) / up[a], t1 = (e[a] - o[a]) / up[a];
                            lo = Mathf.Max(lo, Mathf.Min(t0, t1)); hi = Mathf.Min(hi, Mathf.Max(t0, t1));
                        }
                        if (round && lo < hi)
                        {
                            // A tyre or a drum: nothing in the corners of its box.
                            Vector3 q = o + up * lo;
                            if (q.x * q.x + q.z * q.z > e.x * e.x * 1.05f && Mathf.Abs(up.y) > 0.7f) continue;
                        }
                        if (lo < hi) hit(i * N + k, lo, hi);
                    }
            }

            /// <summary>The height to put a thing at so it just rests on what's there, and add it to the heap.</summary>
            public float Rest(Bounds b, Quaternion rot, Vector2 c, bool round, bool add = true)
            {
                float y = float.MinValue;
                Under(b, rot, c, round, (i, lo, hi) => { Top(at.x - Half + (i / N + 0.5f) * Cell, at.z - Half + (i % N + 0.5f) * Cell); y = Mathf.Max(y, top[i] - lo); });
                if (y == float.MinValue) y = Top(c.x, c.y) - b.min.y;
                if (add) Under(b, rot, c, round, (i, lo, hi) => top[i] = Mathf.Max(top[i], y + hi));
                return y + 0.01f;
            }

            /// <summary>The slope (degrees) of a board with its foot here that leans inwards until it meets the heap.</summary>
            public float LeanAngle(Vector2 foot, Vector2 dir, float length, float halfWidth)
            {
                float g = Top(foot.x, foot.y), best = -20f;
                var side = new Vector2(-dir.y, dir.x);
                for (float t = 0.15f; t < length; t += Cell)
                    for (float s = -halfWidth; s <= halfWidth + 0.01f; s += Cell * 1.5f)
                    {
                        Vector2 p = foot + dir * t + side * s;
                        float h = Top(p.x, p.y) - g;
                        if (h * h + t * t > length * length) continue;
                        best = Mathf.Max(best, Mathf.Atan2(h, t) * Mathf.Rad2Deg);
                    }
                return best;
            }
        }

        /// <summary>Make a heap here: `items` biggest first. `number` fixes its ids (the same on every PC).</summary>
        public static Transform Make(string name, Vector3 ground, float yaw, int number, string[] items, int count)
        {
            var g = new GameObject(name).transform;
            g.SetPositionAndRotation(ground, Quaternion.Euler(0f, yaw, 0f));
            uint h = ScrapPiles.Hash((uint)(number * 7919 + 4001));
            float R() { h = ScrapPiles.Hash(h + 1u); return (h % 10000) / 10000f; }
            var pile = new Pile(ground);
            int solid = 0, leaning = 0, start = (int)(h % 3u);
            float spread = Mathf.Lerp(0.65f, 1f, count / 12f);
            count = Mathf.Min(count, items.Length);
            // Two passes: the solid things first, so there's something to lean on.
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k < count; k++)
                {
                    string id = items[k];
                    if (Junk.Leans(id) != (pass == 1)) continue;
                    int part = IdBase + number * PerHeap + k;
                    var look = Look(id, part, out float kg, out string steel);
                    var b = PartLooks.Bounds(look);
                    Vector2 c; Quaternion rot;
                    if (pass == 0)
                    {
                        // Out from the middle in a spiral; drums stand or lie, the rest sits a bit crooked.
                        float a = yaw + solid * 137.5f + R() * 25f, d = (0.12f + 0.36f * Mathf.Sqrt(solid)) * spread * 1.15f;
                        // Small things lie round the edge, not on top.
                        if (PartCatalog.Get(id)?.massKg < 10f) d = (1.15f + R() * 0.5f) * spread; else solid++;
                        if (d > 1f) a += k * 47f;
                        c = new Vector2(ground.x + Mathf.Sin(a * Mathf.Deg2Rad) * d, ground.z + Mathf.Cos(a * Mathf.Deg2Rad) * d);
                        bool lie = (id == Junk.Drum || id == Junk.MilkCan) && R() > 0.5f;
                        rot = Quaternion.Euler(lie ? 90f : 0f, R() * 360f, 0f);
                        if (!lie) rot = Quaternion.FromToRotation(Vector3.up, ScrapPiles.Normal(ground)) * rot * Quaternion.Euler(R() * 8f - 4f, 0f, R() * 8f - 4f);
                        if (lie) rot = Quaternion.Euler(0f, R() * 360f, 0f) * Quaternion.Euler(90f, 0f, 0f);
                    }
                    else
                    {
                        // Its foot out on the ground, its top against the heap.
                        bool longZ = b.size.z >= b.size.x;
                        float len = longZ ? b.size.z : b.size.x, wide = longZ ? b.size.x : b.size.z;
                        float a = yaw + 40f + (leaning++ + start) * 101f + R() * 30f;
                        var inwards = -new Vector2(Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad));
                        // Too steep or propped up in the air? Step back and try again; in the end it just lies beside the heap.
                        rot = Quaternion.identity; c = default;
                        for (int go = 0; go < 4; go++)
                        {
                            Vector2 foot = new Vector2(ground.x, ground.z) - inwards * (0.75f * spread + len * 0.38f + go * 0.3f);
                            float lean = pile.LeanAngle(foot, inwards, len, wide * 0.5f) + 2f;
                            if (go == 3) { foot = new Vector2(ground.x, ground.z) - inwards * (1.5f + len); lean = 0f; }
                            rot = Quaternion.LookRotation(new Vector3(inwards.x, 0f, inwards.y)) * Quaternion.Euler(-lean, 0f, 0f) * (longZ ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f));
                            c = foot + inwards * (len * 0.5f * Mathf.Cos(lean * Mathf.Deg2Rad));
                            if (lean > 62f) continue;
                            Vector3 m = rot * b.center;
                            float foothold = pile.Rest(b, rot, c - new Vector2(m.x, m.z), false, add: false) + m.y - len * 0.5f * Mathf.Sin(lean * Mathf.Deg2Rad) - pile.Top(foot.x, foot.y);
                            if (foothold < 0.22f) break;
                        }
                    }
                    // The bounds are round the item's own origin; put its middle over c.
                    Vector3 mid = rot * b.center;
                    c -= new Vector2(mid.x, mid.z);
                    float y = pile.Rest(b, rot, c, Junk.Round(id));
                    Put(id, part, 0.25f + R() * 0.4f, look, kg, steel, new Vector3(c.x, y, c.y), rot, b);
                }
            return g;
        }

        /// <summary>Things thrown about on the ground over a stretch, as if they came off a trailer.</summary>
        public static void Strew(Vector3 from, Vector3 to, float wide, int number, string[] items)
        {
            uint h = ScrapPiles.Hash((uint)(number * 6151 + 77));
            float R() { h = ScrapPiles.Hash(h + 1u); return (h % 10000) / 10000f; }
            Vector3 along = to - from, side = Vector3.Cross(Vector3.up, along).normalized;
            for (int k = 0; k < items.Length; k++)
            {
                Vector3 p = from + along * ((k + 0.5f) / items.Length) + side * ((k % 2 == 0 ? 1f : -1f) * (0.25f + R() * 0.75f) * wide);
                p = ScrapPiles.Ground(new Vector2(p.x, p.z));
                if (float.IsNaN(p.y)) continue;
                ScrapPiles.LayDown(items[k], p, R() * 360f, 0.3f + R() * 0.4f, IdBase + number * PerHeap + k);
            }
        }

        /// <summary>What an item looks like lying about, and for a length of steel its weight and name.</summary>
        public static GameObject Look(string id, int part, out float steelKg, out string steelName)
        {
            steelKg = 0f; steelName = null;
            return ValleySalvage.IsSteel(id) ? ValleySalvage.SteelLook(id, out steelKg, out steelName) : PartLooks.Make(id, 0.5f, part);
        }

        /// <summary>The item, lying here asleep until something touches it.</summary>
        public static LoosePart Put(string id, int part, float condition, GameObject look, float steelKg, string steelName, Vector3 pos, Quaternion rot, Bounds b)
        {
            var lp = ScrapPiles.SpawnLook(id, condition, look, steelKg, steelName, pos, rot, part);
            ScrapPiles.AddTie(lp, b);
            lp.LieStill();
            return lp;
        }
    }
}
