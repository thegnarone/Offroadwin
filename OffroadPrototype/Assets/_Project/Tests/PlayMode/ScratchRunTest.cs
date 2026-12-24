using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Offroad.Building;
using Offroad.Crafting;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Tools;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Offroad.Tests
{
    /// <summary>
    /// The scratch start played through the way a player does it, following the to-do card: toolbox, planks to the rack,
    /// junk through the grinder, a frame on the stand, makeshift parts off the bench, weld, petrol, and out of the gate.
    /// Only what a player can do (walking is a teleport, counted as walking time). It logs how long each step would
    /// take a person and how much carrying it took, so the start can be tuned, and fails where the card leads nowhere.
    /// </summary>
    public class ScratchRunTest
    {
        const float WalkSpeed = 4.5f;
        float clock;          // seconds a player would have spent
        int trips;
        Transform me;
        InputReader input;
        SalvageHands hands;
        Camera cam;
        readonly List<string> report = new List<string>();
        readonly HashSet<LoosePart> skip = new HashSet<LoosePart>();

        [UnityEngine.TestTools.UnityTest, Timeout(1800000)]
        public IEnumerator ScratchStartToTheValley()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true; VehicleSwitcher.ScratchStart = true;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null; yield return null;
            cam = Camera.main;
            if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
            input = InputReader.Instance; input.Scripted = true;
            me = VehicleSwitcher.Instance.player.transform;
            hands = SalvageHands.Instance;
            wheelsPlaced = 0;
            var todo = FirstSteps.Instance;
            try
            {
                yield return Fixed(1f);
                Assert.That(todo, Is.Not.Null, "the to-do card is up");
                Step(todo, "start");

                // ---- the toolbox ----
                yield return Go(SandboxTown.Home(655f, SandboxTown.Ground + 0.1f, 528.5f), 0f);
                input.ScriptPressInteract();
                for (int i = 0; i < 10 && !Hotbar.Has(Tool.Wrench); i++) yield return null;
                Assert.That(Hotbar.Has(Tool.Wrench), Is.True, "E at the bench takes the wrench");
                if (Workbench.IsOpen) Workbench.Instance.Close();
                yield return Fixed(0.6f);
                Step(todo, "toolbox");
                Assert.That(todo.Now, Is.EqualTo(FirstSteps.Step.Steel));

                // ---- material for a frame ----
                while (todo.Now == FirstSteps.Step.Steel)
                {
                    var planks = Nearest(l => l.partId == Junk.Planks);
                    if (planks != null) yield return Haul(planks, grind: false);
                    else { var j = Nearest(l => Made(l, MatKind.Steel) > 0.5f); Assert.That(j, Is.Not.Null, "something to grind for steel"); yield return Haul(j, grind: true); }
                    yield return Fixed(0.5f);
                    Assert.That(trips, Is.LessThan(40), "material for a frame shouldn't take forty trips");
                }
                Step(todo, "frame material");

                // ---- the frame, drawn on the stand ----
                var stand = Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).Where(t => t.name.StartsWith("Stand ")).OrderBy(t => t.name).First();
                GarageBuilder.EnsureExists();
                var gb = GarageBuilder.Instance;
                yield return Go(stand.transform.position + Vector3.left * 1.6f, 90f);
                gb.OpenOn(null, stand);
                yield return null;
                float y = GarageBuilder.RailY;
                var beams = new List<(Vector3, Vector3)> { (new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f)) };
                foreach (float z in new[] { -1.25f, -0.25f, 1.25f }) beams.Add((new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)));
                foreach (var (a, b) in beams)
                {
                    int tries = 0;
                    while (!gb.DrawTube(a, b))
                    {
                        Assert.That(++tries, Is.LessThan(8), $"can't draw a beam: {Notice.Text}");
                        gb.Done();
                        yield return GatherFor(new[] { (MatKind.Timber, 8f), (MatKind.Steel, 8f) }, any: true);
                        yield return Go(stand.transform.position + Vector3.left * 1.6f, 90f);
                        gb.OpenOn(null, stand);
                        yield return null;
                    }
                    clock += 6f;
                }
                yield return Fixed(0.6f);
                Step(todo, "frame drawn");

                // ---- parts off the bench, one need at a time ----
                int guard = 0;
                while (BuildGuide.Next(gb.CurrentBlueprint) is var need && need != null && !(need.kind == PartKind.Tank && !FuelSystem.Needed))
                {
                    Assert.That(++guard, Is.LessThan(12), "the parts list never empties: " + BuildGuide.StillNeeds(gb.CurrentBlueprint));
                    var bp = gb.CurrentBlueprint;
                    string id = PartSources.Makeshift(need, bp);
                    if (id == null || PartsBin.Count(id) == 0)
                    {
                        var r = PartSources.RecipeFor(id);
                        Assert.That(r, Is.Not.Null, $"the bench makes something for '{need.id}' (wants {id})");
                        if (Workbench.Short(r) != null)
                        {
                            gb.Done();
                            yield return GatherFor(r.cost, any: false);
                        }
                        yield return Go(new Vector3(Workbench.Bench.center.x, SandboxTown.Ground + 0.1f, Workbench.Bench.yMin - 0.8f), 0f);
                        Assert.That(Workbench.Make(r), Is.True, $"make {r.name}: short {Workbench.Short(r)}");
                        clock += r.seconds + 4f;
                        report.Add($"made {r.name} ({string.Join(", ", r.cost.Select(c => $"{c.Item2:0} kg {c.Item1}"))})");
                        yield return Go(stand.transform.position + Vector3.left * 1.6f, 90f);
                        gb.OpenOn(null, stand); yield return null;
                    }
                    Assert.That(gb.AddPart(id, PlaceFor(need.kind ?? PartKind.Frame, id, y)), Is.True, $"bolt on {id}: {Notice.Text}");
                    clock += 8f;
                    yield return null;
                }
                Debug.Log("[Scratch] parts: " + string.Join(", ", gb.CurrentBlueprint.parts.Where(p => !PartIds.IsDolly(p.part)).Select(p => p.part)) + "; " + BuildGuide.StillNeeds(gb.CurrentBlueprint));
                Assert.That(gb.Done(), Is.True, "close the drawing screen");
                yield return Fixed(2f);
                Step(todo, "parts on");

                // ---- weld ----
                if (todo.Now == FirstSteps.Step.Weld)
                {
                    yield return Go(LiveBuild.Welder + new Vector3(0f, 0.1f, -1.3f), 0f);
                    cam.transform.position = me.position + Vector3.up * 1.7f; cam.transform.LookAt(LiveBuild.Welder + Vector3.up * 0.7f);
                    input.ScriptPrimary = true; yield return Fixed(6f); input.ScriptPrimary = false;
                    yield return Fixed(0.8f);
                    Step(todo, "welded");
                }
                Assert.That(todo.Now, Is.EqualTo(FuelSystem.Needed ? FirstSteps.Step.Fuel : FirstSteps.Step.Drive).Or.EqualTo(FirstSteps.Step.Drive), $"after welding: {todo.Title} / {todo.How}");

                // ---- petrol ----
                if (todo.Now == FirstSteps.Step.Fuel)
                {
                    var can = Nearest(l => l.partId == Crafted.Can && l.amount > 0.5f, anywhere: true);
                    Assert.That(can, Is.Not.Null, "a jerry can with petrol in it");
                    yield return Go(can.Centre + Vector3.back * 1f, 0f);
                    hands.PickUp(can);
                    yield return Fixed(0.5f);
                    Assert.That(hands.Carrying, Is.EqualTo(can), "picked up the can");
                    { Vector3 fs = stand.transform.position + stand.transform.right * 1.3f; fs.y = SandboxTown.Ground + 0.1f; clock += Vector3.Distance(fs, me.position) / WalkSpeed; VehicleSwitcher.Instance.player.Teleport(fs, Quaternion.LookRotation(-stand.transform.right).eulerAngles.y); can.Body.position = fs + Vector3.up * 0.9f - stand.transform.right * 0.5f; }
                    yield return Fixed(0.5f);
                    Debug.Log($"[Scratch] at the tank: carrying {hands.Carrying?.name}, build at {stand.transform.position}, me at {me.position}");
                    cam.transform.position = me.position + Vector3.up * 1.7f; cam.transform.LookAt(stand.transform.position + Vector3.up * 0.6f);
                    input.ScriptPrimary = true; yield return Fixed(8f); input.ScriptPrimary = false;
                    yield return Fixed(0.8f);
                    Step(todo, "fuelled");
                }
                Assert.That(todo.Now, Is.EqualTo(FirstSteps.Step.Drive), $"ready to drive: {todo.Title} / {todo.How}");

                // ---- out of the gate ----
                if (hands.Carrying != null) { input.ScriptPressInteract(); yield return Fixed(0.5f); }
                yield return Go(stand.transform.position - stand.transform.right * 1.4f, 0f);   // round the other side from where the can went down
                cam.transform.position = me.position + Vector3.up * 1.7f; cam.transform.LookAt(stand.transform.position + Vector3.up * 0.6f);
                yield return Fixed(0.3f);
                input.ScriptPressInteract();
                yield return Fixed(0.5f);
                Assert.That(VehicleSwitcher.Instance.Current, Is.EqualTo(stand), "E gets you in");
                var path = new[] { new Vector3(809f, 0f, 537f), new Vector3(808.5f, 0f, 529f), new Vector3(808f, 0f, 520f), new Vector3(808f, 0f, 506f), new Vector3(808f, 0f, 485f) };
                int wp = 0; float driving = 0f, topKmh = 0f; int recovered = 0; float recoveredAt = -10f;
                while (wp < path.Length && driving < 90f)
                {
                    Vector3 to = path[wp] - stand.transform.position; to.y = 0f;
                    if (to.magnitude < 1.5f) { wp++; continue; }
                    float ang = Vector3.SignedAngle(Vector3.ProjectOnPlane(stand.transform.forward, Vector3.up), to, Vector3.up);
                    input.ScriptSteer = Mathf.Clamp(ang / 20f, -1f, 1f);
                    input.ScriptThrottle = stand.SpeedKmh < (wp < 3 ? 7f : 14f) ? 0.7f : 0f;   // easy through the garage door, as a person would
                    topKmh = Mathf.Max(topKmh, stand.SpeedKmh);
                    driving += Time.fixedDeltaTime;
                    if (Notice.Text != null && Notice.Text.StartsWith("Beached") && Notice.Visible && recovered < 3 && driving - recoveredAt > PickupTruck.BeachedHintAfter + 1f) { recovered++; recoveredAt = driving; report.Add($"beached at {stand.transform.position} after {driving:0} s; read the hint and pressed Backspace"); Debug.Log($"[Scratch] {report[report.Count - 1]}"); stand.Recover(); }
                    if (Mathf.Repeat(driving, 3f) < Time.fixedDeltaTime) Debug.Log($"[Scratch] driving {driving:0}s: at {stand.transform.position}, heading {stand.transform.eulerAngles.y:0}, to wp {wp} angle {ang:0}, steer {input.ScriptSteer:0.00}, {stand.SpeedKmh:0} km/h, in {VehicleSwitcher.Instance.Current?.name}");
                    yield return new WaitForFixedUpdate();
                }
                foreach (var hit in Physics.OverlapSphere(stand.transform.TransformPoint(new Vector3(0f, 0.3f, 1.3f)), 0.9f)) if (!hit.transform.IsChildOf(stand.transform)) Debug.Log($"[Scratch] in front of it: {hit.name} under {(hit.transform.parent != null ? hit.transform.parent.name : "-")} at {hit.bounds.center}, size {hit.bounds.size}");
                foreach (var w in stand.Wheels) Debug.Log($"[Scratch] wheel {w.name}: grounded {w.Grounded}, {w.Surface}, omega {w.Omega:0.0}, slip {w.SlipRatio:0.00}, push {w.Traction:0}, drag {w.Resistance:0}, driven {w.driven}");
                input.ScriptThrottle = 0f; input.ScriptSteer = 0f;
                clock += driving;
                report.Add($"drove out in {driving:0} s, top {topKmh:0} km/h, reached waypoint {wp} of {path.Length}");
                yield return Fixed(1f);
                Step(todo, "out of the yard");
                Vector3 c = stand.transform.TransformPoint(new Vector3(-3f, 1.8f, -4f));
                cam.transform.SetPositionAndRotation(c, Quaternion.LookRotation(stand.transform.position + Vector3.up * 0.5f - c));
                yield return ScrapBuildShot.Take(cam, "scratch_run_out");
                Assert.That(wp, Is.EqualTo(path.Length), "it drove out of the gate");
                Assert.That(todo.Now, Is.EqualTo(FirstSteps.Step.Done), "and the card says the valley is yours");
            }
            finally
            {
                Time.timeScale = 1f;
                foreach (var line in report) Debug.Log("[Scratch] " + line);
                Debug.Log($"[Scratch] total: about {clock / 60f:0} minutes for a player, {trips} trips carrying things");
                input.ScriptPrimary = false; input.ScriptThrottle = 0f; input.ScriptSteer = 0f; input.ScriptMove = Vector2.zero; input.Scripted = false;
                VehicleSwitcher.ScratchStart = false; VehicleSwitcher.AutoSetup = false; VehicleSwitcher.Busy = false;
            }
        }

        // ------------------------------------------------------------ what a player does

        void Step(FirstSteps todo, string what)
        {
            string line = $"{clock / 60f:0.0} min, {trips} trips: {what} -> card says \"{todo.Title}\" ({todo.Now}): {todo.How}";
            report.Add(line);
            Debug.Log("[Scratch] " + line);
        }

        IEnumerator Go(Vector3 spot, float yaw)
        {
            Vector3 d = spot - me.position; d.y = 0f;
            clock += d.magnitude / WalkSpeed;
            spot.y = Mathf.Max(spot.y, SandboxTown.Ground + 0.1f);
            VehicleSwitcher.Instance.player.Teleport(spot, yaw);
            if (cam.TryGetComponent<ChaseCamera>(out var cc) && cc.enabled) cc.enabled = false;
            yield return Fixed(0.3f);
        }

        static float Made(LoosePart l, MatKind m)
        {
            var s = l.Spec;
            if (s == null || s.made == null || !Junk.Is(l.partId)) return 0f;
            foreach (var (k, f) in s.made) if (k == m) return f * s.massKg;
            return 0f;
        }

        LoosePart Nearest(System.Func<LoosePart, bool> ok, bool anywhere = false)
        {
            LoosePart best = null; float bd = float.MaxValue;
            foreach (var l in LoosePart.All)
            {
                if (l == null || skip.Contains(l) || !ok(l)) continue;
                if (!anywhere && (!SandboxLayout.InYard(l.Centre.x, l.Centre.z) || l.Kg > 40f)) continue;
                float d = (l.Centre - me.position).sqrMagnitude;
                if (d < bd) { bd = d; best = l; }
            }
            return best;
        }

        /// <summary>Carry it to the rack (planks) or throw it in the grinder, and wait for the grinder.</summary>
        IEnumerator Haul(LoosePart l, bool grind)
        {
            yield return Go(new Vector3(l.Centre.x, SandboxTown.Ground + 0.1f, l.Centre.z - 1f), 0f);
            hands.PickUp(l);
            var right = hands.Carrying; string said = Notice.Text;
            yield return Fixed(0.5f);
            if (hands.Carrying != l) Debug.Log($"[Scratch] right after pick up: carrying {right?.name}, notice {said}; now carrying {hands.Carrying?.name}, held by {l.HeldBy}, me at {me.position}, it at {l.Centre}, hands {hands.isActiveAndEnabled}");
            if (hands.Carrying != l) { skip.Add(l); Debug.Log($"[Scratch] couldn't pick up {l.Spec?.name} ({l.Kg:0} kg): on foot {VehicleSwitcher.Instance.OnFoot}, in {VehicleSwitcher.Instance.Current?.name}, garage open {GarageBuilder.Open}, bench open {Workbench.IsOpen}, muted {Offroad.Audio.Sfx.Muted}, busy {VehicleSwitcher.Busy}"); yield break; }
            trips++;
            Vector3 spot = grind ? SandboxYard.GrinderAt + new Vector3(0f, 0.1f, -1.9f) : new Vector3(LiveBuild.Rack.x - 1.6f, SandboxTown.Ground + 0.1f, LiveBuild.Rack.z);
            { Vector3 d = spot - me.position; d.y = 0f; clock += d.magnitude / WalkSpeed; }
            VehicleSwitcher.Instance.player.Teleport(spot, grind ? 0f : 90f);
            if (cam.TryGetComponent<ChaseCamera>(out var cc2) && cc2.enabled) cc2.enabled = false;
            cam.transform.position = spot + (grind ? new Vector3(0.3f, 2.4f, -2f) : new Vector3(-2f, 2.2f, 0.3f)); cam.transform.LookAt(grind ? Grinder.Instance.Hopper : LiveBuild.Rack + Vector3.up * 1.1f);
            l.Body.position = spot + new Vector3(grind ? 0f : 0.8f, 0.9f, grind ? 1f : 0f);
            yield return Fixed(1f);
            string what = l.Spec?.name;
            Debug.Log($"[Scratch] at the {(grind ? "grinder" : "rack")}: carrying {hands.Carrying?.name}, at stow {hands.AtStow}, at grinder {hands.AtGrinder}, beaming {hands.Beaming}");
            input.ScriptPressInteract();
            for (float w = 0f; w < 3f && hands.Carrying == l && l != null; w += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
            if (l != null && hands.Carrying == l) { skip.Add(l); Debug.Log($"[Scratch] {(grind ? "the grinder" : "the rack")} wouldn't take {what}"); input.ScriptPressInteract(); yield return Fixed(0.5f); yield break; }
            if (grind)
            {
                float t0 = Time.time;
                Time.timeScale = 4f;
                while (Grinder.Instance != null && Grinder.Instance.Grinding != null && Time.time - t0 < 120f) yield return null;
                Time.timeScale = 1f;
                clock += Time.time - t0;
            }
            else clock += 2f;
        }

        /// <summary>Haul until the stock covers these (or, with any, one of them).</summary>
        IEnumerator GatherFor((MatKind, float)[] cost, bool any)
        {
            for (int n = 0; n < 60; n++)
            {
                var shortOf = cost.Where(c => MaterialStock.Kg(c.Item1) + 0.01f < c.Item2).ToList();
                if (shortOf.Count == 0 || (any && shortOf.Count < cost.Length)) yield break;
                var (m, kg) = shortOf[0];
                LoosePart l = m == MatKind.Timber ? Nearest(x => x.partId == Junk.Planks) : null;
                if (l != null) { yield return Haul(l, grind: false); continue; }
                foreach (var (mm, _) in shortOf) { l = Nearest(x => Made(x, mm) > 0.2f); if (l != null) { m = mm; break; } }
                Assert.That(l, Is.Not.Null, $"nothing left in the yard to get {string.Join(", ", shortOf.Select(s => $"{s.Item2 - MaterialStock.Kg(s.Item1):0} kg more {s.Item1}"))}");
                yield return Haul(l, grind: true);
            }
            Assert.Fail("sixty trips and still short of " + string.Join(", ", cost.Select(c => c.Item1)));
        }

        static Vector3 PlaceFor(PartKind kind, string id, float y)
        {
            switch (kind)
            {
                case PartKind.Axle: return new Vector3(0f, 0f, PartCatalog.Get(id)?.axle?.steering == true ? 0.85f : -0.85f);
                case PartKind.Wheel:
                {
                    float half = PartCatalog.Get(PartIds.RodFrontAxle).axle.track * 0.5f;
                    return new Vector3(half, 0f, WheelsOnFront ? -0.85f : 0.85f);
                }
                case PartKind.Seat: return new Vector3(0f, y + 0.021f, -0.25f);
                case PartKind.Engine: return new Vector3(0f, y + 0.021f, -1.25f);
                case PartKind.Tank: return new Vector3(0.25f, y + 0.021f, 1.25f);
                default: return new Vector3(0f, y + 0.021f, 1.25f);
            }
        }
        static bool WheelsOnFront => wheelsPlaced++ > 0;
        static int wheelsPlaced;

        static IEnumerator Fixed(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }
    }
}
