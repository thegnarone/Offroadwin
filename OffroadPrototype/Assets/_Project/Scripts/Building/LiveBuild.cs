using System;
using System.Collections.Generic;
using System.Linq;
using Offroad.Audio;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using Offroad.Yard;
using UnityEngine;

namespace Offroad.Building
{
    /// <summary>
    /// Building a machine where it stands, with the real parts in your hands: any number of people at once, no menu.
    /// Everybody asks for their change (Ask); the PC in charge of the vehicle makes it and tells the rest. So two people
    /// bolting wheels on at the same moment both get their wheel on, and if they go for the same hub the second is told no.
    ///
    /// Also the garage fixtures it needs: the steel rack beams come from, the shelf your parts are on, and the welder.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public class LiveBuild : MonoBehaviour
    {
        public static LiveBuild Instance { get; private set; }

        /// <summary>Co-op: pass this on to the host with a ticket number. False if it's ours to do right here.</summary>
        public static Func<PickupTruck, BuildOp, int, bool> Send;
        /// <summary>Co-op: in somebody else's game, where the host makes every change.</summary>
        public static Func<bool> Guest = () => false;
        /// <summary>Co-op: how many other people are standing near this spot.</summary>
        public static Func<Vector3, int> FriendsNear = _ => 0;

        public delegate void Reply(bool ok, string why, PartPlacement off);
        static readonly Dictionary<int, Reply> asked = new Dictionary<int, Reply>();
        static int ticket;

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        static float G => SandboxTown.Ground;
        public static Vector3 Rack => SandboxTown.AtYard ? V(817.2f, G, 535.4f) : V(675.2f, G, 521.5f);
        public static Vector3 Shelf => SandboxTown.AtYard ? V(817.1f, G + 1.25f, 545.3f) : V(673.2f, G + 1.25f, 530.5f);
        public static Vector3 Welder => SandboxTown.AtYard ? V(812.2f, G, 546.6f) : V(665.2f, G, 530.6f);

        /// <summary>Something to lift heavy things with. The yard has to earn it; the town garage has one.</summary>
        public static bool Hoist => !SandboxTown.AtYard || YardJobs.Has(YardJobs.Job.Hoist);
        /// <summary>The room a build on the stand has: the hoist's beam makes room for longer ones.</summary>
        public static BuildLimits Limits => BuildLimits.Stand(Hoist);

        static readonly List<PickupTruck> builds = new List<PickupTruck>();
        static float lookedAt = -10f;
        /// <summary>The machines that are built by hand (the stands, and whatever has been made of them).</summary>
        public static List<PickupTruck> Builds
        {
            get
            {
                if (Time.time - lookedAt > 0.5f || Time.time < lookedAt)
                {
                    lookedAt = Time.time;
                    builds.Clear();
                    foreach (var t in FindObjectsByType<PickupTruck>()) if (GarageBuilder.IsDrawn(t)) builds.Add(t);
                }
                builds.RemoveAll(t => t == null);
                return builds;
            }
        }

        public static void EnsureExists()
        {
            if (Instance != null) Destroy(Instance.gameObject);
            lookedAt = -10f;
            asked.Clear();
            Instance = new GameObject("Live build").AddComponent<LiveBuild>();
            Instance.SetUp();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        // ------------------------------------------------------------------ changing a build

        /// <summary>Ask for a change. `then` hears how it went: at once when it's ours to make, or when the host has answered.</summary>
        public static void Ask(PickupTruck t, BuildOp op, Reply then)
        {
            int n = ++ticket;
            // Filed first: an answer can come back before Send has returned.
            asked[n] = then;
            if (Send != null && Send(t, op, n)) return;
            asked.Remove(n);
            bool ok = Apply(t, op, out string why, out var off);
            then?.Invoke(ok, why, off);
        }

        /// <summary>The host's answer.</summary>
        public static void Answer(int n, bool ok, string why, PartPlacement off)
        {
            if (!asked.TryGetValue(n, out var then)) return;
            asked.Remove(n);
            then?.Invoke(ok, why, off);
        }

        /// <summary>The connection went: nobody is going to answer any more.</summary>
        public static void GiveUp()
        {
            var left = new List<Reply>(asked.Values);
            asked.Clear();
            foreach (var r in left) r?.Invoke(false, "Lost the connection", null);
        }

        /// <summary>Make the change here. Only on the PC that simulates the vehicle.</summary>
        public static bool Apply(PickupTruck t, BuildOp op, out string why, out PartPlacement off)
        {
            off = null;
            why = t == null ? "It isn't there any more" : !GarageBuilder.IsDrawn(t) ? "That one wasn't built by hand: it goes on the lift" : Busy(t, op.board);
            if (why != null) return false;
            var bp = GarageBuilder.LoadBlueprint(t);
            bool rolled = VehicleFactory.RunsOnDolly(bp);
            var before = GarageBuilder.LoadBlueprint(t);   // (its own copy: Do changes bp)
            if (!BuildRules.Do(bp, op, Limits, out why, out off)) return false;
            Vector3 pos = t.Body.position; Quaternion rot = t.Body.rotation;
            // Only beams changed: just those are made again, and the rest (a hooked winch rope too) is left alone.
            if (VehicleFactory.Patch(t, before, bp)) { GarageBuilder.TellChanged(t); Debug.Log($"[Build] {t.name}: {op.kind} patched ({bp.parts.Count} parts, {BuildRules.Tacked(bp)} tacked)"); return true; }
            if (!VehicleFactory.Rebuild(t, bp)) { why = "That won't hold together"; off = null; return false; }
            if (!t.Body.isKinematic)
            {
                if (rolled != VehicleFactory.RunsOnDolly(bp) || rolled && op.part != null && PartCatalog.Get(op.part.part)?.kind == PartKind.Wheel)
                {
                    // On or off the dolly: it stands at another height now.
                    float y = Offroad.Terrain.DeformableTerrain.At(pos) != null ? Offroad.Terrain.DeformableTerrain.HeightAt(pos) : G;
                    t.SetDown(new Vector3(pos.x, y, pos.z), Quaternion.Euler(0f, rot.eulerAngles.y, 0f));
                }
                else t.PutExactly(pos, rot);
            }
            GarageBuilder.TellChanged(t);
            Debug.Log($"[Build] {t.name}: {op.kind} {(op.part != null ? op.part.part : "")} ({bp.parts.Count} parts, {BuildRules.Tacked(bp)} tacked)");
            return true;
        }

        /// <summary>Why nobody can work on it right now, or null.</summary>
        /// <param name="board">Asked from the drawing screen: being up on the lift is no trouble then.</param>
        public static string Busy(PickupTruck t, bool board = false) =>
            t.hasDriver || VehicleSwitcher.DrivenByOther != null && VehicleSwitcher.DrivenByOther(t) ? "Somebody's driving it"
            : !board && GarageBuilder.Open && GarageBuilder.Instance.OnLift == t ? "It's up on the lift"
            : !t.Remote && !t.Body.isKinematic && t.Body.linearVelocity.sqrMagnitude > 1f ? "Let it stop rolling first" : null;

        // ------------------------------------------------------------------ the fixtures

        /// <summary>The part the shelf is showing, kept by name so it stays put when the order changes under it.</summary>
        string shelfPick;
        string ShelfPick(List<string> ids) { if (shelfPick == null || !ids.Contains(shelfPick)) shelfPick = ids[0]; return shelfPick; }
        void NextOnShelf() { var ids = ShelfIds(); if (ids.Count == 0) return; shelfPick = ids[(ids.IndexOf(ShelfPick(ids)) + 1) % ids.Count]; }
        float spark;

        static string Use => InputReader.Button("E", "B", "A");
        static string Hold => InputReader.Button("left click", "RB", "R");
        static string Turn => InputReader.Button("R", "Y", "X");

        void SetUp()
        {
            YardSpots.All.Add(new YardSpot
            {
                at = Rack + Vector3.up * 1.1f, reach = 2.6f,
                text = () => $"Steel and timber rack:  steel {MaterialStock.Kg(MatKind.Steel):0} kg,  timber {MaterialStock.Kg(MatKind.Timber):0} kg\n" + (MaterialStock.Kg(MatKind.Steel) < 1f && MaterialStock.Kg(MatKind.Timber) < 1f
                    ? "Empty. Metal junk goes in the grinder, old planks go straight on here" : $"{Use}  take a length to build with"),
                press = () => { if (SalvageHands.Instance != null) SalvageHands.Instance.TakeBeam(); },
            });
            YardSpots.All.Add(new YardSpot
            {
                at = Shelf, reach = 2.6f, text = ShelfText, press = TakeFromShelf,
                turn = NextOnShelf,
            });
            YardSpots.All.Add(new YardSpot
            {
                at = Welder + Vector3.up * 0.7f, reach = 2.6f, seconds = 4f,
                text = () =>
                {
                    var t = ToWeld(out int n);
                    if (t == null) return $"Welder ({WeldRods.Text(WeldRods.Rods)} of welding rod)\nNothing here is only tacked together";
                    int j = JointsToWeld(t);
                    return $"Welder:  {t.displayName}, {n} piece{(n == 1 ? "" : "s")} only tacked on\nHold {Hold}: weld it up for good, stronger ({WeldRods.Text(WeldRods.For(j))} of your {WeldRods.Text(WeldRods.Rods)})"
                        + (WeldRods.Have(j) ? "" : "\nNot enough rods: the parts counter in town sells them");
                },
                may = () =>
                {
                    var t = ToWeld(out _);
                    if (t == null) return false;
                    if (WeldRods.Have(JointsToWeld(t))) return true;
                    Notice.Show($"Out of welding rods ({WeldRods.Text(WeldRods.Rods)} left, this needs {WeldRods.Text(WeldRods.For(JointsToWeld(t)))}). The parts counter in town sells packs of {WeldRods.ShopPack}");
                    return false;
                },
                working = Arc, done = Weld,
            });
            YardSpots.All.Add(new YardSpot
            {
                at = SandboxTown.Counter, reach = 2.8f,
                text = () => $"Parts counter:  welding rods, {WeldRods.ShopPack} for {Wallet.Text(WeldRods.PackPrice)}\nYou have {WeldRods.Text(WeldRods.Rods)} and {Wallet.Text(Wallet.Cash)}.  {Use}  buy a pack",
                press = () => WeldRods.BuyPack(),
            });
            Fixtures();
            StandFixture.Make(transform);
            StandFixture.AddSpot();
        }

        /// <summary>
        /// The shelf's parts in the order it offers them: what the build in the garage needs next first, then by
        /// group (axles, wheels, seat, engine, extras), so the right part is the one you're shown.
        /// </summary>
        static List<string> ShelfIds()
        {
            var ids = PartsBin.Ids();
            PickupTruck best = null; int most = -1;
            foreach (var t in Builds)
            {
                int n = t.TryGetComponent(out VehicleAssembly a) && a.Blueprint != null ? a.Blueprint.parts.Count : -1;
                if (n > most) { most = n; best = t; }
            }
            var bp = best != null && best.TryGetComponent(out VehicleAssembly asm) ? asm.Blueprint : null;
            var want = bp != null ? BuildGuide.Next(bp)?.kind : null;
            int Rank(string id)
            {
                var s = PartCatalog.Get(id);
                if (s == null) return 99;
                return (want.HasValue && s.kind == want.Value ? 0 : 10) + (int)BuildGuide.Of(s.kind);
            }
            return ids.OrderBy(Rank).ToList();
        }

        string ShelfText()
        {
            var ids = ShelfIds();
            if (ids.Count == 0) return "Parts shelf: empty\nCarry a good part here to keep it";
            int i = ids.IndexOf(ShelfPick(ids));
            return $"Parts shelf:  {PartCatalog.Get(ids[i])?.name} ({VehiclePart.Describe(PartsBin.Best(ids[i]))}), {PartsBin.Count(ids[i])} of them\n{Use}  take it down" + (ids.Count > 1 ? $".   {Turn}  next ({i + 1} of {ids.Count})" : "");
        }

        void TakeFromShelf()
        {
            var ids = ShelfIds();
            if (ids.Count == 0 || SalvageHands.Instance == null) return;
            string id = ShelfPick(ids);
            float worn = PartsBin.Take(id);
            SalvageHands.Instance.Receive(id, worn, Shelf);
        }

        /// <summary>The nearest build in the garage with something only tacked.</summary>
        static PickupTruck ToWeld(out int n)
        {
            n = 0;
            PickupTruck best = null; float near = 13f;
            foreach (var t in Builds)
            {
                float d = Vector3.Distance(t.transform.position, Welder);
                if (d >= near || Busy(t) != null) continue;
                int k = TackedOn(t);
                if (k > 0) { near = d; best = t; n = k; }
            }
            return best;
        }

        static readonly Dictionary<string, int> counted = new Dictionary<string, int>();
        static int TackedOn(PickupTruck t)
        {
            var asm = t.GetComponent<VehicleAssembly>();
            if (asm == null || string.IsNullOrEmpty(asm.blueprintJson)) return 0;
            if (counted.TryGetValue(asm.blueprintJson, out int n)) return n;
            if (counted.Count > 40) counted.Clear();
            return counted[asm.blueprintJson] = BuildRules.Tacked(asm.Peek);
        }

        void Arc(float dt)
        {
            if ((spark -= dt) > 0f) return;
            spark = UnityEngine.Random.Range(0.06f, 0.2f);
            var t = ToWeld(out _);
            if (t == null) return;
            var bp = t.GetComponent<VehicleAssembly>().Peek;
            var joins = bp.joints.FindAll(j => Joinery.Weldable(bp, j));
            Vector3 at = V(0f, BuildRules.RailY, 0f);
            if (joins.Count > 0) at = joins[UnityEngine.Random.Range(0, joins.Count)].at;
            at = t.transform.TransformPoint(at);
            JoinFx.Sparks(at, Vector3.up, 9, UnityEngine.Random.Range(1, 99999));
            Sfx.At("clink", at, 0.35f, UnityEngine.Random.Range(1.5f, 2.1f), 4f);
        }

        /// <summary>How many joints on this build welding would do (each uses a share of a rod).</summary>
        static int JointsToWeld(PickupTruck t)
        {
            var bp = t.GetComponent<VehicleAssembly>()?.Peek;
            return bp == null ? 0 : bp.joints.Count(j => Joinery.Weldable(bp, j));
        }

        void Weld()
        {
            var t = ToWeld(out int n);
            if (t == null) return;
            int joints = JointsToWeld(t);
            if (!WeldRods.Use(joints)) { Notice.Show("Out of welding rods: the parts counter in town sells them"); return; }
            Ask(t, new BuildOp { kind = BuildOp.Kind.Weld }, (ok, why, _) =>
            {
                if (!ok) { WeldRods.Give(WeldRods.For(joints)); Notice.Show(why); return; }
                if (t != null) Sfx.At("clunk", t.transform.position, 0.9f, 0.8f, 4f);
                Notice.Show($"Welded up: {n} piece{(n == 1 ? "" : "s")}, {WeldRods.Text(WeldRods.For(joints))} of rod used, {WeldRods.Text(WeldRods.Rods)} left");
            });
        }

        GameObject hoist;
        void Update()
        {
            if (Hoist == (hoist != null)) return;
            if (!Hoist) { Destroy(hoist); hoist = null; return; }
            // A beam on four legs astride the stand, with a chain block hanging off a trolley.
            Vector3 at = StarterTrucks.StandSpot; at.y = G;
            const float wide = 1.95f, high = 3.3f;
            hoist = ItemMesh.Make("Hoist", m =>
            {
                var paint = PartMaterials.Paint(new Color(0.85f, 0.6f, 0.08f));
                for (int s = -1; s <= 1; s += 2)
                {
                    for (int f = -1; f <= 1; f += 2) m.Bar(V(s * wide, high - 0.1f, 0f), V(s * wide, 0.04f, f * 0.6f), 0.07f, paint);
                    m.Bar(V(s * wide, 0.05f, -0.72f), V(s * wide, 0.05f, 0.72f), 0.08f, paint);
                    m.Bar(V(s * wide, 1.2f, -0.39f), V(s * wide, 1.2f, 0.39f), 0.045f, paint);
                    m.Bar(V(s * wide, 2.5f, 0f), V(s * (wide - 0.7f), high - 0.08f, 0f), 0.05f, paint);
                }
                m.Box(V(0f, high + 0.08f, 0f), V(wide * 2f + 0.3f, 0.03f, 0.14f), paint);
                m.Box(V(0f, high - 0.08f, 0f), V(wide * 2f + 0.3f, 0.03f, 0.14f), paint);
                m.Box(V(0f, high, 0f), V(wide * 2f + 0.3f, 0.14f, 0.03f), paint);
                // Pushed over to one side, out of your face.
                const float x = 1.35f;
                m.Box(V(x, high - 0.02f, 0f), V(0.2f, 0.2f, 0.2f), PartMaterials.Black);
                m.Cyl(V(x, high - 0.3f, 0f), 0.13f, 0.17f, PartMaterials.Paint(new Color(0.55f, 0.1f, 0.08f)), V(0f, 0f, 90f));
                for (int i = 0; i < 9; i++) m.Bar(V(x + 0.012f * (i % 2 * 2 - 1), high - 0.42f - i * 0.06f, 0f), V(x - 0.012f * (i % 2 * 2 - 1), high - 0.48f - i * 0.06f, 0f), 0.014f, PartMaterials.Steel);
                m.Bar(V(x, high - 0.95f, 0f), V(x, high - 1.08f, 0f), 0.05f, PartMaterials.Steel);
                m.Bar(V(x, high - 1.08f, 0f), V(x + 0.06f, high - 1.16f, 0f), 0.028f, PartMaterials.Steel);
                m.Bar(V(x + 0.06f, high - 1.16f, 0f), V(x - 0.02f, high - 1.2f, 0f), 0.028f, PartMaterials.Steel);
            });
            hoist.transform.SetParent(transform, false);
            hoist.transform.position = at;
            ItemMesh.HideFarAway(hoist, 0.004f);
            for (int s = -1; s <= 1; s += 2)
            {
                var c = hoist.AddComponent<BoxCollider>();
                c.center = V(s * wide, 0.7f, 0f); c.size = V(0.1f, 1.4f, 0.9f);
            }
        }

        void Fixtures()
        {
            var rack = ItemMesh.Make("Steel rack", m =>
            {
                // Two posts with arms, and lengths lying on them, long side along the wall.
                var post = PartMaterials.Metal;
                for (int s = -1; s <= 1; s += 2)
                {
                    m.Box(V(0.28f, 1f, s * 0.95f), V(0.07f, 2f, 0.07f), post);
                    m.Box(V(0f, 0.03f, s * 0.95f), V(0.62f, 0.05f, 0.07f), post);
                    for (int i = 0; i < 3; i++) m.Box(V(0.02f, 0.5f + i * 0.5f, s * 0.95f), V(0.5f, 0.045f, 0.05f), post);
                }
                for (int i = 0; i < 9; i++)
                    m.Bar(V(-0.17f + (i % 5) * 0.08f, 0.55f + (i / 5) * 0.06f, -1.35f + 0.07f * (i % 3)), V(-0.17f + (i % 5) * 0.08f, 0.55f + (i / 5) * 0.06f, 1.3f + 0.05f * (i % 4)), i % 3 == 0 ? 0.06f : 0.042f, i % 4 == 1 ? PartMaterials.Rust : PartMaterials.Steel);
                for (int i = 0; i < 5; i++)
                    m.Box(V(-0.14f + i * 0.09f, 1.08f, 0.05f * (i % 2)), V(0.08f, 0.08f, 2.6f), PartShapes.Sawn);
                for (int i = 0; i < 3; i++)
                    m.Box(V(-0.1f + i * 0.13f, 1.6f, -0.04f * i), V(0.12f, 0.12f, 2.4f), PartShapes.Sawn);
            });
            Put(rack, Rack, 0f, V(0.6f, 1.9f, 2.4f));
            var welder = ItemMesh.Make("Welder", m =>
            {
                m.Box(V(0f, 0.48f, 0f), V(0.42f, 0.5f, 0.6f), PartMaterials.Paint(new Color(0.16f, 0.3f, 0.52f)));
                m.Box(V(0f, 0.6f, -0.306f), V(0.34f, 0.18f, 0.012f), PartMaterials.Black);
                for (int s = -1; s <= 1; s += 2)
                {
                    m.Cyl(V(s * 0.09f, 0.4f, -0.31f), 0.035f, 0.04f, PartMaterials.Metal, V(90f, 0f, 0f));
                    m.Cyl(V(s * 0.24f, 0.13f, 0.18f), 0.13f, 0.05f, PartMaterials.Rubber, V(0f, 0f, 90f));
                    m.Cyl(V(s * 0.24f, 0.13f, -0.2f), 0.13f, 0.05f, PartMaterials.Rubber, V(0f, 0f, 90f));
                    m.Bar(V(s * 0.17f, 0.72f, 0.28f), V(s * 0.17f, 1.02f, 0.44f), 0.03f, PartMaterials.Metal);
                }
                m.Bar(V(-0.17f, 1.02f, 0.44f), V(0.17f, 1.02f, 0.44f), 0.035f, PartMaterials.Black);
                // The lead, coiled on top, and the torch hung on the handle.
                for (int c = 0; c < 2; c++)
                    for (int i = 0; i < 14; i++)
                    {
                        float a = i / 14f * Mathf.PI * 2f, b = (i + 1) / 14f * Mathf.PI * 2f, r = 0.15f - c * 0.03f, y = 0.75f + c * 0.03f;
                        m.Bar(V(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r), V(Mathf.Cos(b) * r, y, Mathf.Sin(b) * r), 0.03f, PartMaterials.Black);
                    }
                m.Bar(V(0.08f, 1.02f, 0.46f), V(0.1f, 0.8f, 0.5f), 0.03f, PartMaterials.Black);
                m.Bar(V(0.1f, 0.8f, 0.5f), V(0.1f, 0.7f, 0.46f), 0.016f, PartMaterials.Steel);
            });
            Put(welder, Welder, 160f, V(0.5f, 0.8f, 0.7f));
            if (!SandboxTown.AtYard) return;
            // The yard's roof lamps are half dead until you see to the wiring, so there's one good lamp hung over the stand.
            var lamp = SandboxYard.GarageLamp(transform, V(StarterTrucks.StandSpot.x, 3.2f, StarterTrucks.StandSpot.z + 1.1f));
            lamp.intensity = 900000f; lamp.range = 8f; lamp.name = "Lamp over the stand";
            LampWake.On(lamp);
        }

        void Put(GameObject g, Vector3 at, float yaw, Vector3 solid)
        {
            g.transform.SetParent(transform, false);
            g.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            ItemMesh.HideFarAway(g, 0.004f);
            var c = g.AddComponent<BoxCollider>();
            c.center = Vector3.up * solid.y * 0.5f; c.size = solid;
        }
    }
}
