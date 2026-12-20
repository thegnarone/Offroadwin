using System.Collections.Generic;
using Offroad.Terrain;
using UnityEngine;
using UnityEngine.Rendering;
using S = Offroad.World.SandboxLayout.S;

namespace Offroad.World
{
    /// <summary>
    /// The small stuff round you: grass, dry grass, reeds at the water, flowers, little bushes and loose stones. Only
    /// the ground near the camera has it, filled in square by square as you move, the same every time you come back.
    /// What grows depends on the soil. It sways in the wind, and wheels press it flat for good (until the ground is reset).
    /// </summary>
    public class GroundCover : MonoBehaviour
    {
        public static GroundCover Instance { get; private set; }

        const float Cell = 16f, Reach = 88f, Full = 26f;
        const int PerCell = 700;
        enum K { Grass, Dry, Reeds, Flowers, Bush, Sage, Stones, Sticks, Count }
        const int Kinds = (int)K.Count;

        class Square
        {
            public Vector2Int key;
            public bool filled;
            public readonly List<Matrix4x4>[] at = new List<Matrix4x4>[Kinds];
            public float lowest, highest;
        }

        readonly Dictionary<Vector2Int, Square> squares = new Dictionary<Vector2Int, Square>();
        readonly Stack<Square> spare = new Stack<Square>();
        readonly List<Vector2Int> gone = new List<Vector2Int>();
        readonly Queue<Square> dirty = new Queue<Square>();
        /// <summary>Half-metre squares a wheel or shovel has been over.</summary>
        readonly HashSet<long> flattened = new HashSet<long>();

        readonly NatureView.Part[][] parts = new NatureView.Part[Kinds][];
        readonly Matrix4x4[][] now = new Matrix4x4[Kinds][];
        readonly int[] count = new int[Kinds];
        Transform eye;

        /// <summary>How many plants and stones were drawn last frame, and how many squares are pressed flat (for tests).</summary>
        public int Drawn { get; private set; }
        public int Flattened => flattened.Count;

        void Awake()
        {
            Instance = this;
            void Look(K k, Mesh mesh, string mat) { parts[(int)k] = new[] { new NatureView.Part(mesh, NatureView.Mat(mat)) }; now[(int)k] = new Matrix4x4[1024]; }
            var tuft = NatureMeshes.Tuft(3, 0.6f);
            var bush = NatureMeshes.Bush(1);
            Look(K.Grass, tuft, "Grass");
            Look(K.Dry, tuft, "DryGrass");
            Look(K.Reeds, NatureMeshes.Tuft(3, 0.42f), "Reeds");
            Look(K.Flowers, NatureMeshes.Tuft(2, 0.5f), "Flowers");
            Look(K.Bush, bush, "Leaves");
            Look(K.Sage, bush, "Sage");
            Look(K.Stones, NatureMeshes.Rock(31, 1, 0.6f), "Stone");
            Look(K.Sticks, NatureMeshes.Log(5), "DeadWood");
        }

        void Start()
        {
            foreach (var t in DeformableTerrain.All) t.StampApplied += Stamped;
            DeformableTerrain.GroundReset += Regrow;
        }

        void OnDestroy()
        {
            foreach (var t in DeformableTerrain.All) t.StampApplied -= Stamped;
            DeformableTerrain.GroundReset -= Regrow;
            if (Instance == this) Instance = null;
        }

        static long Half(float x, float z) => ((long)Mathf.FloorToInt(x * 2f) << 32) ^ (uint)Mathf.FloorToInt(z * 2f);

        void Stamped(TerrainStamp s)
        {
            float r = Mathf.Max(0.3f, s.Width * 0.6f);
            bool news = false;
            for (float z = -r; z <= r; z += 0.45f)
            for (float x = -r; x <= r; x += 0.45f)
                news |= flattened.Add(Half(s.Center.x + x, s.Center.z + z));
            if (news && squares.TryGetValue(Key(s.Center.x, s.Center.z), out var q)) Redo(q);
        }

        void Redo(Square q)
        {
            if (!q.filled) return;
            q.filled = false;
            dirty.Enqueue(q);
        }

        /// <summary>Which squares are pressed flat (for saving), and pressing them again.</summary>
        public long[] PressedFlat() { var a = new long[flattened.Count]; flattened.CopyTo(a); return a; }
        public void PressFlat(long[] halves) { foreach (long l in halves) flattened.Add(l); foreach (var q in squares.Values) Redo(q); }

        /// <summary>The ground was put back as it was: the plants stand up again.</summary>
        public void Regrow()
        {
            flattened.Clear();
            foreach (var q in squares.Values) Redo(q);
        }

        static Vector2Int Key(float x, float z) => new Vector2Int(Mathf.FloorToInt(x / Cell), Mathf.FloorToInt(z / Cell));

        void LateUpdate()
        {
            if (eye == null) { var c = Camera.main; if (c == null) return; eye = c.transform; }
            DrawFor(eye.position, 3);
        }

        /// <summary>Fills in squares near a point (at most 'budget' of them) and draws what is there.</summary>
        public void DrawFor(Vector3 from, int budget)
        {
            Stream(from, budget);
            System.Array.Clear(count, 0, Kinds);
            float time = Time.time;
            foreach (var q in squares.Values)
            {
                float cx = (q.key.x + 0.5f) * Cell - from.x, cz = (q.key.y + 0.5f) * Cell - from.z;
                float cy = Mathf.Max(0f, Mathf.Max(q.lowest - from.y, from.y - q.highest));
                float d = Mathf.Max(0f, Mathf.Sqrt(cx * cx + cz * cz + cy * cy) - Cell * 0.5f);
                if (d > Reach) continue;
                // Each square's list is in random order, so drawing only the first part of it thins it evenly with distance.
                float share = Mathf.Lerp(1f, 0.12f, SandboxLayout.Smooth(Full, Reach, d));
                for (int k = 0; k < Kinds; k++)
                {
                    var list = q.at[k];
                    if (list == null || list.Count == 0) continue;
                    bool big = k == (int)K.Bush || k == (int)K.Sage;
                    int take = big ? list.Count : Mathf.CeilToInt(list.Count * share);
                    float grow = big ? 1f : Mathf.Lerp(1.45f, 1f, share);   // the few left in the distance are a little bigger
                    if (count[k] + take > now[k].Length) System.Array.Resize(ref now[k], Mathf.Max(now[k].Length * 2, count[k] + take));
                    var to = now[k];
                    bool sway = d < 24f && k < (int)K.Stones;
                    for (int i = 0; i < take; i++)
                    {
                        var m = list[i];
                        if (grow > 1.01f) { m.m00 *= grow; m.m02 *= grow; m.m11 *= grow; m.m20 *= grow; m.m22 *= grow; }
                        if (sway)
                        {
                            float gust = Mathf.Sin(time * 1.7f + m.m03 * 0.35f + m.m23 * 0.2f) * 0.07f + Mathf.Sin(time * 4.3f + m.m03 * 1.3f + m.m23 * 1.7f) * 0.03f;
                            m.m01 = gust * m.m11; m.m21 = m.m01 * 0.5f;
                        }
                        to[count[k]++] = m;
                    }
                }
            }
            Drawn = 0;
            for (int k = 0; k < Kinds; k++)
            {
                Drawn += count[k];
                NatureView.Draw(parts[k], now[k], count[k], k == (int)K.Bush || k == (int)K.Sage ? ShadowCastingMode.On : ShadowCastingMode.Off);
            }
        }

        void Stream(Vector3 from, int budget)
        {
            int n = Mathf.CeilToInt(Reach / Cell);
            Vector2Int mid = Key(from.x, from.z);
            gone.Clear();
            foreach (var k in squares.Keys) if (Mathf.Abs(k.x - mid.x) > n + 1 || Mathf.Abs(k.y - mid.y) > n + 1) gone.Add(k);
            foreach (var k in gone) squares.Remove(k);

            while (budget > 0 && dirty.Count > 0)
            {
                var q = dirty.Dequeue();
                if (!q.filled && squares.TryGetValue(q.key, out var same) && same == q) { Fill(q); budget--; }
            }
            for (int ring = 0; ring <= n && budget > 0; ring++)
                for (int z = -ring; z <= ring; z++)
                for (int x = -ring; x <= ring; x++)
                {
                    if (budget <= 0 || Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) != ring) continue;
                    var k = new Vector2Int(mid.x + x, mid.y + z);
                    if (squares.ContainsKey(k)) continue;
                    var q = new Square { key = k };
                    squares[k] = q;
                    Fill(q);
                    budget--;
                }
        }

        // ------------------------------------------------------------ what grows where

        void Fill(Square q)
        {
            for (int k = 0; k < Kinds; k++) q.at[k]?.Clear();
            q.filled = true;
            float x0 = q.key.x * Cell, z0 = q.key.y * Cell;
            q.lowest = float.MaxValue; q.highest = float.MinValue;
            var t = DeformableTerrain.At(x0 + Cell * 0.5f, z0 + Cell * 0.5f);
            if (t == null || t.soilMap == null) { q.lowest = q.highest = 0f; return; }
            Vector3 corner = t.transform.position;
            float size = t.UnityTerrain.terrainData.size.x;
            int res = Mathf.RoundToInt(Mathf.Sqrt(t.soilMap.Length));
            uint h = (uint)(q.key.x * 73856093) ^ (uint)(q.key.y * 19349663) ^ 0x9E3779B9u;
            if (h == 0u) h = 1u;
            float R() { h ^= h << 13; h ^= h >> 17; h ^= h << 5; return (h & 0xFFFFFF) / 16777216f; }
            for (int i = 0; i < PerCell; i++)
            {
                float x = x0 + R() * Cell, z = z0 + R() * Cell, a = R(), b = R(), c = R(), yaw = R() * 6.283f;
                int sx = Mathf.Clamp((int)((x - corner.x) / size * res), 0, res - 1), sz = Mathf.Clamp((int)((z - corner.z) / size * res), 0, res - 1);
                var soil = (S)t.soilMap[sz * res + sx];
                float patch = SandboxLayout.Noise(x / 9f, z / 9f, 201) + 0.5f * SandboxLayout.Noise(x / 2.6f, z / 2.6f, 203);   // clumps and gaps
                if (!Pick(soil, ValleyLayout.LegAt(x), a, b, patch, out K kind, out float tall, out float wide)) continue;

                var p = new Vector3(x, 0f, z);
                p.y = t.SampleHeight(p);
                q.lowest = Mathf.Min(q.lowest, p.y); q.highest = Mathf.Max(q.highest, p.y);
                // Under the trees, sticks take the place of some of the grass.
                if (c > 0.86f && kind != K.Stones && soil != S.Snow && SandboxWorld.Woods(x, z) > 0.5f) { kind = K.Sticks; tall = wide = 0.07f + a * 0.22f; p.y += 0.12f * tall; }
                if (Water.Depth(p) > (kind == K.Reeds ? 0.55f : kind == K.Stones ? 0.8f : 0.02f)) continue;
                float k = 0.7f + c * 0.6f;
                tall *= k; wide *= k;
                if (flattened.Contains(Half(x, z)))
                {
                    if (kind >= K.Stones) p.y -= tall * 0.25f; else tall *= 0.16f;
                }
                float ca = Mathf.Cos(yaw) * wide, sa = Mathf.Sin(yaw) * wide;
                var m = Matrix4x4.identity;
                m.m00 = ca; m.m02 = sa; m.m20 = -sa; m.m22 = ca; m.m11 = tall;
                m.m03 = p.x; m.m13 = p.y; m.m23 = p.z;
                (q.at[(int)kind] ??= new List<Matrix4x4>()).Add(m);
            }
            if (q.lowest > q.highest) q.lowest = q.highest = t.SampleHeight(new Vector3(x0 + Cell * 0.5f, 0f, z0 + Cell * 0.5f));
        }

        /// <summary>One dice roll for one spot: what grows there, if anything.</summary>
        static bool Pick(S soil, int leg, float a, float b, float patch, out K kind, out float tall, out float wide)
        {
            kind = K.Grass; tall = 0.4f; wide = 0.7f;
            switch (soil)
            {
                case S.Grass:
                    if (b < 0.035f && leg != 1) { kind = K.Flowers; tall = 0.42f; wide = 0.6f; return patch > 0.05f || leg == 6; }
                    if (b > 0.996f) { kind = K.Bush; tall = 1f; wide = 1.15f; return true; }
                    kind = patch > 0.28f || (leg == 1 && b < 0.4f) ? K.Dry : K.Grass;
                    tall = kind == K.Dry ? 0.62f : 0.3f + Mathf.Max(0f, patch) * 0.45f;
                    return a < (patch < -0.3f ? 0.2f : 0.92f);
                case S.FirmDirt: case S.LooseDirt:
                    if (b > 0.985f) { kind = K.Stones; tall = 0.16f; wide = 0.24f; return true; }
                    if (b > 0.981f && leg < 5) { kind = K.Bush; tall = 0.9f; wide = 1f; return a < 0.4f; }
                    kind = patch > 0.02f ? K.Grass : K.Dry; tall = patch > 0.02f ? 0.26f + patch * 0.3f : 0.4f; wide = 0.65f;
                    return a < (patch > 0.02f ? 0.45f + patch : 0.12f);
                case S.Mud: case S.BogMud: case S.Clay: case S.BogClay:
                    kind = K.Reeds; tall = 1.25f; wide = 1f;
                    if (leg > 2) { kind = K.Dry; tall = 0.5f; wide = 0.7f; }
                    return patch > 0.16f && a < 0.55f;       // in clumps: the mud between them stays plain to see
                case S.Gravel: case S.Rock:
                    if (b < 0.5f) { kind = K.Stones; tall = 0.05f + b * b * 1.3f; wide = tall * 1.5f; return a < 0.24f + Mathf.Max(0f, patch) * 0.5f; }
                    if (b > 0.99f && leg < 7) { kind = K.Sage; tall = 0.6f; wide = 0.8f; return true; }
                    kind = K.Dry; tall = 0.38f; wide = 0.55f;
                    return leg < 7 && patch > 0f && a < 0.12f + patch * 0.6f;
                case S.Sand:
                    if (b > 0.93f) { kind = K.Sage; tall = 0.75f; wide = 0.95f; return a < 0.12f && leg > 0; }
                    if (b > 0.84f) { kind = K.Stones; tall = 0.12f; wide = 0.18f; return a < 0.2f; }
                    kind = K.Dry; tall = 0.5f; wide = 0.5f;
                    return patch > 0.24f && a < 0.25f;
                case S.Snow:
                    if (b > 0.9f) { kind = K.Stones; tall = 0.22f; wide = 0.34f; return a < 0.1f; }
                    kind = K.Dry; tall = 0.36f; wide = 0.45f;
                    return patch > 0.26f && a < 0.12f;
                default: return false;
            }
        }
    }
}
