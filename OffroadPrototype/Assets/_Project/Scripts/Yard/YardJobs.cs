using System;
using System.Collections.Generic;
using Offroad.Audio;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.UI;
using Offroad.World;
using UnityEngine;

namespace Offroad.Yard
{
    /// <summary>
    /// Putting the yard right, a job at a time, out of what you've hauled in: free the grinder, mend the roof and the
    /// wiring, put up a second bay. Each has a board at the place it happens. Walk up, hold the button, and it's built.
    /// What's been done is a few bits, so it saves and travels to other players easily.
    /// </summary>
    public class YardJobs : MonoBehaviour
    {
        [Flags] public enum Job { None = 0, Grinder = 1, Roof = 2, SecondBay = 4, Hoist = 8 }

        public class Plan
        {
            public Job job, after;
            public string name, gives;
            public float seconds;
            public (MatKind mat, float kg)[] cost;
            /// <summary>Where you work, and where its board stands (its foot on the ground) and faces.</summary>
            public Vector3 at, board;
            public float yaw;
        }

        public static YardJobs Instance { get; private set; }
        public static Job Done { get; private set; }
        public static bool Has(Job j) => (Done & j) != 0;
        /// <summary>A job was finished here (for telling other players).</summary>
        public static event Action<Job> Finished;

        const float G = SandboxLayout.Base;
        public static readonly Plan[] Plans =
        {
            new Plan { job = Job.Grinder, name = "Fix up the old grinder", gives = "nearly three times as quick, and half as much again out of everything", seconds = 5f,
                       cost = new[] { (MatKind.Steel, 40f) }, at = SandboxYard.GrinderAt + new Vector3(0f, 1.1f, -0.7f), board = Vector3.zero },
            new Plan { job = Job.Roof, name = "Mend the roof and the wiring", gives = "dry, and you can see what you're doing", seconds = 6f,
                       cost = new[] { (MatKind.Steel, 60f), (MatKind.Timber, 25f) }, at = new Vector3(812.2f, G + 1.35f, 533.2f), board = new Vector3(812.2f, G, 533.2f), yaw = 0f },
            new Plan { job = Job.SecondBay, after = Job.Roof, name = "Put up a second bay", gives = "a second build stand, so two things can be on the go", seconds = 9f,
                       cost = new[] { (MatKind.Steel, 140f), (MatKind.Timber, 120f) }, at = new Vector3(827.8f, G + 1.35f, 533f), board = new Vector3(827.8f, G, 533f), yaw = 0f },
            new Plan { job = Job.Hoist, after = Job.Roof, name = "Put up a hoist", gives = "lift heavy engines on your own, and room on the stand for longer builds", seconds = 6f,
                       cost = new[] { (MatKind.Steel, 85f) }, at = new Vector3(812.2f, G + 1.35f, 533.2f), board = new Vector3(812.2f, G, 533.2f), yaw = 0f },
        };

        readonly Dictionary<Job, GameObject> boards = new Dictionary<Job, GameObject>();
        readonly Dictionary<Job, GameObject> built = new Dictionary<Job, GameObject>();
        Light[] lamps; float[] full; float flicker, knock;

        public static void EnsureExists()
        {
            YardSpots.SetUp();
            Done = Job.None;
            Grinder.Old = SandboxTown.AtYard;
            if (Instance != null) Destroy(Instance.gameObject);
            Instance = null;
            if (!SandboxTown.AtYard || GameObject.Find("Junkyard") == null) { Grinder.Old = false; return; }
            Instance = new GameObject("Yard jobs").AddComponent<YardJobs>();
            Instance.SetUp();
        }

        void OnDestroy() { if (Instance == this) { Instance = null; Grinder.Old = false; } }

        void SetUp()
        {
            foreach (var p in Plans)
            {
                var plan = p;
                if (plan.board != Vector3.zero) boards[plan.job] = SandboxYard.JobBoard(transform, plan.board, plan.yaw);
                YardSpots.All.Add(new YardSpot
                {
                    at = plan.at, reach = 2.6f, seconds = plan.seconds,
                    text = () => Has(plan.job) || plan.job == Job.Hoist && !Has(plan.after) ? null : Words(plan),
                    may = () => { string no = WhyNot(plan); if (no != null) Notice.Show(no); return no == null; },
                    working = dt => Hammer(plan, dt), done = () => Finish(plan),
                });
            }
            lamps = new[] { SandboxYard.GarageLamp(transform, new Vector3(807f, 3.45f, 538f)), SandboxYard.GarageLamp(transform, new Vector3(813.4f, 3.45f, 542f)) };
            full = new[] { 1700000f, 1700000f };
            Show();
        }

        static string Cost(Plan p)
        {
            var s = new List<string>();
            foreach (var (m, kg) in p.cost) s.Add($"{MaterialStock.Name(m).ToLowerInvariant()} {Mathf.Min(MaterialStock.Kg(m), kg):0} of {kg:0} kg");
            return string.Join(",  ", s);
        }

        static string Words(Plan p)
        {
            string hold = InputReader.Button("left click", "RB", "R"), no = WhyNot(p);
            return $"{p.name}: {p.gives}\n" + (no != null ? $"{Cost(p)}.   {no}" : $"{Cost(p)}.   Hold {hold}: do it");
        }

        /// <summary>Junk lying on the ground the second bay needs.</summary>
        public static int InTheWay()
        {
            int n = 0;
            foreach (var lp in LoosePart.All)
                if (lp != null && !lp.Delivered && lp.HeldBy < 0 && SandboxYard.SecondBay.Contains(new Vector2(lp.Centre.x, lp.Centre.z)) && lp.Centre.y < G + 4f) n++;
            return n;
        }

        /// <summary>What's stopping you, in a few words, or null.</summary>
        public static string WhyNot(Plan p)
        {
            if (p.after != Job.None && !Has(p.after)) return "The roof first";
            if (p.job == Job.SecondBay) { int n = InTheWay(); if (n > 0) return $"Clear the ground first: {n} thing{(n == 1 ? "" : "s")} in the way"; }
            foreach (var (m, kg) in p.cost) if (MaterialStock.Kg(m) < kg - 0.05f) return $"Not enough {MaterialStock.Name(m).ToLowerInvariant()} yet";
            return null;
        }

        void Hammer(Plan p, float dt)
        {
            knock -= dt;
            if (knock > 0f) return;
            knock = UnityEngine.Random.Range(0.22f, 0.42f);
            Sfx.At("clink", p.at, 0.75f, UnityEngine.Random.Range(0.7f, 0.95f), 4f);
            JoinFx.Sparks(p.at, Vector3.up, 5);
        }

        /// <summary>Pay for it and build it. False if you can't yet.</summary>
        public bool Finish(Plan p)
        {
            if (Has(p.job) || WhyNot(p) != null) return false;
            foreach (var (m, kg) in p.cost) MaterialStock.Take(m, kg);
            Set(Done | p.job);
            Sfx.At("clunk", p.at, 1f, 0.8f, 6f);
            JoinFx.Sparks(p.at, Vector3.up, 24);
            Notice.Show(p.job == Job.Grinder ? "It groans, coughs out a dead bird's nest, and runs like new. Well, newer" : p.job == Job.Roof ? "No more sky in the garage. And the lights stay on" : p.job == Job.Hoist ? "It lifts. The chain only slips a bit" : "Two bays. Getting to look like a business");
            Saving.SaveGame.Soon();
            Finished?.Invoke(p.job);
            return true;
        }

        /// <summary>Make the yard look like these jobs are done (a save, or another player did them).</summary>
        public static void Set(Job done)
        {
            Done = done;
            if (Instance != null) Instance.Show();
        }

        void Show()
        {
            Grinder.Old = !Has(Job.Grinder);
            foreach (var kv in boards) if (kv.Value != null) kv.Value.SetActive(!Has(kv.Key) && (kv.Key != Job.Hoist || Has(Job.Roof)));
            Built(Job.Roof, SandboxYard.RoofMended);
            Built(Job.SecondBay, SandboxYard.SecondBayUp);
        }

        void Built(Job j, Func<Transform, GameObject> make)
        {
            if (Has(j) && !built.ContainsKey(j)) built[j] = make(transform);
            else if (!Has(j) && built.TryGetValue(j, out var g)) { Destroy(g); built.Remove(j); }
        }

        /// <summary>Until the wiring is done, one lamp is out and the other can't make up its mind.</summary>
        void Update()
        {
            if (lamps == null) return;
            bool good = Has(Job.Roof);
            flicker -= Time.deltaTime;
            if (good) { for (int i = 0; i < lamps.Length; i++) { lamps[i].enabled = true; lamps[i].intensity = full[i] * 1.5f; } return; }
            lamps[1].enabled = false;
            if (flicker > 0f) return;
            bool on = !lamps[0].enabled || UnityEngine.Random.value < 0.3f;
            lamps[0].enabled = on;
            lamps[0].intensity = full[0] * UnityEngine.Random.Range(0.5f, 0.9f);
            flicker = on ? UnityEngine.Random.value < 0.3f ? UnityEngine.Random.Range(2f, 9f) : UnityEngine.Random.Range(0.05f, 0.5f) : UnityEngine.Random.Range(0.04f, 0.3f);
        }
    }
}
