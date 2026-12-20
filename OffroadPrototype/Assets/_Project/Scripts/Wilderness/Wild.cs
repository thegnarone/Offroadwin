using System;
using System.Collections.Generic;
using Offroad.Salvage;
using Offroad.Terrain;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.World;
using UnityEngine;

namespace Offroad.Wilderness
{
    /// <summary>What happens to trees, logs and boulders. The same for every player and for a saved game.</summary>
    public enum Act : byte
    {
        /// <summary>A tree comes down: a stump stays, the tree itself becomes a loose thing.</summary>
        Fell = 1,
        /// <summary>Out of the ground: a whole tree, a stump, a boulder or a fallen log becomes a loose thing.</summary>
        Uproot = 2,
        /// <summary>Cut up: a trunk into logs and brush, a boulder into stones.</summary>
        Cut = 3,
        /// <summary>A rotten log goes crack.</summary>
        Snap = 4,
    }

    /// <summary>One thing that happened. Number is which tree or rock; V and W are the throw and the tumble (V is which way it falls when felled).</summary>
    [Serializable]
    public struct WildEvent
    {
        public int Number;
        public byte What;
        public sbyte Owner;
        public Vector3 V, W, Pos;
        public Quaternion Rot;
    }

    public enum WildKind : byte { Tree, Log, Rock, Brush }

    /// <summary>One tree, fallen log or boulder the map put there, and how far you've got with it.</summary>
    public class WildThing
    {
        public int number;
        public WildKind kind;
        public NatureView.Kind view;
        public int at;
        public Vector3 pos, scale;
        public Quaternion rot;
        /// <summary>Tree: height. Log: length. Rock: width.</summary>
        public float size;
        /// <summary>How high the ground was when it was put there (digging is measured from it).</summary>
        public float ground;
        public bool dead;
        public Collider collider;

        /// <summary>A stump is all that's left standing.</summary>
        public bool felled;
        /// <summary>Nothing of it is in the ground any more.</summary>
        public bool gone;
        public bool cut;
        /// <summary>Brush only: a young tree instead of a bush, laid flat, and how far it has bent (metres pushed).</summary>
        public bool sapling, flat;
        internal float bend, shown;
        /// <summary>It came out roots and all, so cutting it up leaves a stump too.</summary>
        public bool whole;
        /// <summary>Chopping or splitting so far, 0..1.</summary>
        public float work;
        /// <summary>Its own object while something is happening to it (it's drawn with all the others until then).</summary>
        public GameObject awake;
        public GameObject stump;
        public WinchAnchor anchor;
        internal float pull, mine, strain, peak, yank, creakWait;
        internal Vector3 towards;

        public float K => size / 10f;
        public bool IsStump => kind == WildKind.Tree && felled && !gone;
        public string Name => kind == WildKind.Brush ? (sapling ? "Sapling" : "Brush") : kind == WildKind.Tree ? (felled ? "Stump" : view.name) : kind == WildKind.Log ? (dead ? "Rotten log" : "Fallen log") : size < 0.45f ? "Stone" : "Boulder";
    }

    /// <summary>
    /// The wild as something you can use. Every tree, fallen log and boulder has a number, the same on every PC.
    /// Trees fall the way you aim them and cut up into logs and brush; stumps, boulders and whole trees come out of
    /// the ground when a winch pulls harder than the ground holds them; boulders split into stones you can carry.
    ///
    /// How hard something holds is one sum: how big it is, what soil it stands in, and how much of it you've dug
    /// free. How it comes out depends on the pull: slow and steady and it flops out by its hole, a hard yank and it
    /// flies at the truck.
    ///
    /// Everything that changes is a WildEvent. Co-op sends them and a saved game replays them.
    /// </summary>
    public partial class Wild : MonoBehaviour
    {
        public static Wild Instance { get; private set; }
        public const int IdBase = 10000000, IdsEach = 32;

        readonly List<WildThing> things = new List<WildThing>();
        public IReadOnlyList<WildThing> Things => things;
        readonly Dictionary<Collider, WildThing> byCollider = new Dictionary<Collider, WildThing>();
        readonly Dictionary<long, List<WildThing>> cells = new Dictionary<long, List<WildThing>>();
        readonly List<WildThing> roped = new List<WildThing>();

        /// <summary>Everything that has happened, in order (for a saved game).</summary>
        public readonly List<WildEvent> History = new List<WildEvent>();
        /// <summary>Something happened on this PC (co-op tells the others).</summary>
        public static event Action<WildEvent> Happened;

        void Awake()
        {
            Instance = this;
            Winch.LookedAt = w => Instance != null ? Instance.LookedAt(w) : null;
            Winch.AnyAhead = w => Instance != null ? Instance.AnyAhead(w) : null;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        // ------------------------------------------------------------ the list

        const float Cell = 25f;
        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>The thing just added to `view` (its last one) is number so-and-so from now on.</summary>
        public WildThing Add(WildKind kind, NatureView.Kind view, Vector3 pos, Quaternion rot, Vector3 scale, float size, float ground, bool dead, Collider c)
        {
            var t = new WildThing { number = things.Count, kind = kind, view = view, at = view.at.Count - 1, pos = pos, rot = rot, scale = scale, size = size, ground = ground, dead = dead, collider = c };
            things.Add(t);
            if (c != null) byCollider[c] = t;
            long key = Key(Mathf.FloorToInt(pos.x / Cell), Mathf.FloorToInt(pos.z / Cell));
            if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<WildThing>();
            list.Add(t);
            return t;
        }

        public WildThing Get(int number) => number >= 0 && number < things.Count ? things[number] : null;

        public WildThing Of(Collider c) => c != null && byCollider.TryGetValue(c, out var t) && !t.gone ? t : null;

        /// <summary>Everything still in the ground within `r` metres (flat), into `into`.</summary>
        public void Near(Vector3 p, float r, List<WildThing> into)
        {
            into.Clear();
            int x0 = Mathf.FloorToInt((p.x - r) / Cell), x1 = Mathf.FloorToInt((p.x + r) / Cell), z0 = Mathf.FloorToInt((p.z - r) / Cell), z1 = Mathf.FloorToInt((p.z + r) / Cell);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    if (cells.TryGetValue(Key(x, z), out var list))
                        foreach (var t in list)
                            if (!t.gone && (t.pos.x - p.x) * (t.pos.x - p.x) + (t.pos.z - p.z) * (t.pos.z - p.z) < r * r) into.Add(t);
        }

        // ------------------------------------------------------------ how hard it holds

        /// <summary>Wet ground lets go, rock doesn't.</summary>
        public static float SoilHold(string soil)
        {
            if (string.IsNullOrEmpty(soil)) return 1f;
            string s = soil.ToLowerInvariant();
            if (s.Contains("mud")) return 0.35f;
            if (s.Contains("sand")) return 0.5f;
            if (s.Contains("snow")) return 0.6f;
            if (s.Contains("loose")) return 0.65f;
            if (s.Contains("clay")) return 0.7f;
            if (s.Contains("gravel")) return 0.85f;
            if (s.Contains("rock")) return 1.8f;
            if (s.Contains("hard")) return 1.3f;
            return 1f;
        }

        public static string SoilAt(Vector3 p) { var d = DeformableTerrain.At(p); return d != null ? d.SampleSoil(p).Name : "Grass"; }

        static float RootDepth(WildThing t) => t.kind == WildKind.Tree ? 0.75f * Mathf.Max(0.6f, t.K) : t.kind == WildKind.Rock ? 0.3f * t.size : 0.15f;

        /// <summary>How much of what holds it has been dug away, 0..1.</summary>
        public static float DugOut(WildThing t)
        {
            float r = t.kind == WildKind.Tree ? 0.7f * Mathf.Max(0.6f, t.K) : t.kind == WildKind.Rock ? t.size * 0.62f : 0.5f, sum = 0f;
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                var p = new Vector3(t.pos.x + Mathf.Cos(a) * r, 0f, t.pos.z + Mathf.Sin(a) * r);
                sum += t.ground - DeformableTerrain.HeightAt(p, t.ground);
            }
            return Mathf.Clamp01(sum / 6f / RootDepth(t));
        }

        public static float MassOf(WildThing t)
        {
            if (t.kind == WildKind.Tree) return t.felled ? StumpKg(t) : TrunkKg(t) + StumpKg(t);
            if (t.kind == WildKind.Log) return 6f * t.size * t.size;
            return RockKg(t.size);
        }

        static float TrunkKg(WildThing t) => 260f * t.K * t.K * (t.dead ? 0.6f : 1f);
        static float StumpKg(WildThing t) => Mathf.Clamp(75f * t.K * t.K, 25f, 260f);
        public static float RockKg(float size) => 1000f * size * size * size;

        /// <summary>Newtons of pull it takes to tear it out of the ground now.</summary>
        public static float Hold(WildThing t)
        {
            float soil = SoilHold(SoilAt(t.pos)), left = 1f - DugOut(t), weight = MassOf(t) * 9.81f;
            left *= left;
            switch (t.kind)
            {
                case WildKind.Tree: return weight * 0.5f + 38000f * Mathf.Pow(t.K, 2.5f) * (t.dead ? 0.4f : 1f) * (t.felled ? 0.5f : 1f) * soil * left;
                case WildKind.Log: return weight * 0.8f + 1500f * soil;
                default: return weight * 0.9f + 11000f * t.size * t.size * soil * left;
            }
        }

        /// <summary>The line for the winch readout while a rope pulls on something wild, or null.</summary>
        public static string HudLine(Winch w)
        {
            if (Instance == null || w == null || !w.Hooked || w.TargetAnchor == null || w.TargetAnchor.wildNumber < 0) return null;
            var t = Instance.Get(w.TargetAnchor.wildNumber);
            if (t == null || t.gone) return null;
            float hold = Hold(t);
            string how = w.Tension > hold * 0.75f ? "It's creaking..." : w.Tension > hold * 0.4f ? "It's straining." : $"Ground: {SoilAt(t.pos).ToLowerInvariant()}.";
            return $"{t.Name}: pulling {w.Tension / 1000f:0} kN, it holds about {hold / 1000f:0} kN. {how}";
        }

        // ------------------------------------------------------------ hooking a winch on

        static readonly RaycastHit[] looks = new RaycastHit[32];

        /// <summary>The tree, stump or boulder the driver is looking at, if the rope reaches.</summary>
        WinchAnchor LookedAt(Winch w)
        {
            var cam = Camera.main;
            if (cam == null) return null;
            Vector3 a = w.HookWorld;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            float far = w.maxLength + Vector3.Distance(ray.origin, a), stop = far;
            int n = Physics.RaycastNonAlloc(ray, looks, far, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!looks[i].collider.transform.IsChildOf(w.transform) && Of(looks[i].collider) == null) stop = Mathf.Min(stop, looks[i].distance + 3f);
            n = Physics.SphereCastNonAlloc(ray, 0.45f, looks, stop, ~0, QueryTriggerInteraction.Ignore);
            WildThing best = null; float near = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var t = Of(looks[i].collider);
                if (t == null || !Hookable(t) || looks[i].distance >= near) continue;
                Vector3 d = TieWorld(t) - a;
                if (d.magnitude > w.maxLength || Vector3.Dot(d.normalized, w.transform.forward) < -0.2f) continue;
                near = looks[i].distance; best = t;
            }
            return best != null ? AnchorFor(best) : null;
        }

        readonly List<WildThing> found = new List<WildThing>();

        /// <summary>The nearest thing worth hooking straight ahead of the truck, when there's no proper anchor.</summary>
        WinchAnchor AnyAhead(Winch w)
        {
            Vector3 a = w.HookWorld, f = w.transform.forward;
            Near(a, w.maxLength, found);
            WildThing best = null; float score = float.MaxValue;
            foreach (var t in found)
            {
                if (!Hookable(t) || t.kind == WildKind.Log) continue;
                Vector3 d = TieWorld(t) - a;
                float dist = d.magnitude, dot = Vector3.Dot(d / Mathf.Max(dist, 0.01f), f);
                if (dot < 0.75f || dist > w.maxLength || dist < w.minLength + 1f) continue;
                float s = dist * (1f + 4f * (1f - dot));
                if (s < score) { score = s; best = t; }
            }
            return best != null ? AnchorFor(best) : null;
        }

        static bool Hookable(WildThing t) => !t.gone && t.kind != WildKind.Brush && (t.kind != WildKind.Rock || t.size >= 0.5f);

        static Vector3 TieLocal(WildThing t) => t.kind == WildKind.Tree ? Vector3.up * (t.felled ? 0.3f * Mathf.Max(0.6f, t.K) : 1.1f) : Vector3.up * (t.kind == WildKind.Log ? 0.1f : t.size * 0.3f);
        static Vector3 TieWorld(WildThing t) => t.pos + TieLocal(t);

        /// <summary>Somewhere to tie a rope on this thing. Made when it's needed (there are thousands of them).</summary>
        public WinchAnchor AnchorFor(WildThing t)
        {
            if (t == null || t.gone) return null;
            if (t.anchor == null)
            {
                var go = new GameObject("Anchor");
                go.SetActive(false);
                go.transform.SetParent(transform, false);
                go.transform.position = t.pos;
                t.anchor = go.AddComponent<WinchAnchor>();
                t.anchor.wildNumber = t.number;
                go.SetActive(true);
            }
            t.anchor.name = "Anchor: " + t.Name.ToLowerInvariant();
            t.anchor.tiePoint = TieLocal(t);
            return t.anchor;
        }

        // ------------------------------------------------------------ pulling

        void FixedUpdate()
        {
            foreach (var t in roped) t.pull = t.mine = 0f;
            for (int i = 0; i < Winch.All.Count; i++)
            {
                var w = Winch.All[i];
                if (!w.Hooked || w.TargetAnchor == null || w.TargetAnchor.wildNumber < 0) continue;
                var t = Get(w.TargetAnchor.wildNumber);
                if (t == null || t.gone) continue;
                if (!roped.Contains(t)) { roped.Add(t); t.strain = t.peak = t.yank = t.pull = t.mine = 0f; }
                t.pull += w.Tension;
                t.towards = w.HookWorld - t.pos;
                if (!w.IsOwner()) continue;
                t.mine += w.Tension;
                t.yank = Mathf.Max(t.yank * 0.985f, w.Tension > 500f ? w.PullSpeed : 0f);
            }
            float dt = Time.fixedDeltaTime;
            for (int i = roped.Count - 1; i >= 0; i--)
            {
                var t = roped[i];
                if (t.gone) { roped.RemoveAt(i); continue; }
                if (t.pull <= 0f && t.strain <= 0f) { Settle(t); roped.RemoveAt(i); continue; }
                float r = t.pull / Hold(t);
                Strain(t, r, dt);
                if (t.mine <= 0f || r <= 1f) { t.strain = Mathf.Max(0f, t.strain - dt); continue; }
                // Barely enough and it takes a moment; far more than enough and it goes at once.
                t.peak = Mathf.Max(t.peak, r);
                t.strain += dt * (1f + (r - 1f) * 1.5f);
                if (t.strain > 0.65f) TearOut(t);
            }
            CheckRotten();
            PushBrush(dt);
        }

        /// <summary>Creaking, shaking and leaning towards the rope as it nears giving way.</summary>
        void Strain(WildThing t, float r, float dt)
        {
            if (r < 0.5f) return;
            Wake(t);
            var g = t.felled ? t.stump : t.awake;
            if (g != null)
            {
                float lean = Mathf.Clamp01((r - 0.5f) * 2f) * (t.kind == WildKind.Tree && !t.felled ? 5f : 8f), shake = Mathf.Clamp01((r - 0.7f) * 3f) * 1.2f;
                Vector3 axis = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(t.towards, Vector3.up).normalized);
                var tilt = Quaternion.AngleAxis(lean + shake * Mathf.Sin(Time.time * 43f), axis) * Quaternion.Euler(shake * Mathf.Sin(Time.time * 37f), 0f, shake * Mathf.Cos(Time.time * 31f));
                g.transform.rotation = tilt * t.rot;
            }
            t.creakWait -= dt;
            if (r > 0.7f && t.creakWait <= 0f)
            {
                t.creakWait = UnityEngine.Random.Range(0.25f, 0.6f) / Mathf.Clamp(r, 0.7f, 2f);
                if (t.kind == WildKind.Rock) Offroad.Audio.Sfx.At("step_gravel", t.pos, 0.9f, 0.6f, 5f);
                else Offroad.Audio.Sfx.At("creak", t.pos, 0.9f, 1.1f - 0.25f * Mathf.Clamp01(t.K), 6f);
                Chips.Burst(t.pos + Vector3.up * 0.1f, Chips.Dirt, 5, 1.5f);
            }
        }

        /// <summary>The ground lets go. How it comes out depends on how hard it was being pulled, and a bit on luck.</summary>
        void TearOut(WildThing t)
        {
            Vector3 dir = Vector3.ProjectOnPlane(t.towards, Vector3.up).normalized;
            if (dir.sqrMagnitude < 0.5f) dir = Vector3.forward;
            TearOut(t, dir, Mathf.Clamp01((t.yank - 0.8f) / 4.5f + 0.3f * Mathf.Clamp01((t.peak - 1.5f) / 1.5f)));
        }

        /// <summary>yank 0 = flops out beside its hole, 1 = slingshot.</summary>
        public LoosePart TearOut(WildThing t, Vector3 dir, float yank)
        {
            float R(float a, float b) => UnityEngine.Random.Range(a, b);
            float heavy = Mathf.Clamp(Mathf.Sqrt(220f / MassOf(t)), 0.3f, 1.1f);
            bool tree = t.kind == WildKind.Tree && !t.felled;
            float speed = Mathf.Min(11f, (0.9f + 10f * yank) * R(0.75f, 1.25f)) * heavy;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            Vector3 v = (dir + side * R(-0.12f, 0.12f)) * speed + Vector3.up * (0.8f + speed * R(0.3f, 0.65f));
            Vector3 w = side * R(1f, 3f + 9f * yank) + UnityEngine.Random.insideUnitSphere * (1f + 5f * yank);
            if (tree) { v *= 0.35f; w = side * (0.35f + 0.5f * yank); }
            string name = t.Name.ToLowerInvariant();
            float hole = t.kind == WildKind.Tree ? 0.9f * Mathf.Max(0.6f, t.K) : t.kind == WildKind.Rock ? t.size * 0.6f : 0f;
            var lp = Do(new WildEvent { Number = t.number, What = (byte)Act.Uproot, V = v, W = w });
            if (lp == null) return null;
            // The hole it leaves.
            if (hole > 0.3f) DeformableTerrain.ApplyStampAll(new TerrainStamp { Kind = StampKind.Dig, Center = t.pos, Width = Mathf.Min(hole, 2.5f), Amount = Mathf.Min(hole * 0.45f, 0.9f), SoilLayer = 1, PaintStrength = 1f });
            Notice.Show(yank > 0.65f ? $"The {name} let go all at once. DUCK!" : yank > 0.3f ? $"The {name} popped out of the ground!" : $"The {name} came up out of the ground.");
            return lp;
        }

        // ------------------------------------------------------------ rotten logs

        int rottenTick;

        /// <summary>Drive over a rotten log and it goes crack.</summary>
        void CheckRotten()
        {
            if (++rottenTick % 4 != 0) return;
            var sw = Offroad.Player.VehicleSwitcher.Instance;
            var truck = sw != null ? sw.Current : null;
            if (truck == null || truck.Remote) return;
            SnapUnder(truck);
        }

        /// <summary>Snap any rotten log under this truck's wheels.</summary>
        public int SnapUnder(PickupTruck truck)
        {
            int snapped = 0;
            Near(truck.transform.position, 9f, found);
            foreach (var t in found)
            {
                if (t.kind != WildKind.Log || !t.dead) continue;
                Vector3 along = t.rot * Vector3.forward * (t.size * 0.5f);
                foreach (var w in truck.Wheels)
                {
                    Vector3 p = (w.visual != null ? w.visual.position : w.transform.position) - Vector3.up * w.radius;
                    float s = Mathf.Clamp(Vector3.Dot(p - t.pos, along) / along.sqrMagnitude, -1f, 1f);
                    Vector3 gap = p - (t.pos + along * s);
                    if (Mathf.Abs(gap.y) > 0.6f || gap.x * gap.x + gap.z * gap.z > 0.3f) continue;
                    Do(new WildEvent { Number = t.number, What = (byte)Act.Snap, Pos = p });
                    snapped++;
                    break;
                }
            }
            return snapped;
        }
    }
}
