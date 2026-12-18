using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Offroad.Garage;
using Offroad.Player;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// Garage build mode: a micro truck goes up on the lift, takes mud tyres, the bigger engine, lift
    /// springs and a counterweight, and still drives; a trailer gets an earth anchor, is towed out
    /// behind the truck, then planted so it won't budge. Saves pictures to logs/shots.
    /// </summary>
    public class GarageTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator BuildOnTheLiftThenTowATrailer()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter();
            int wheelsAtStart = PartsBin.Count(PartIds.MicroWheel), enginesAtStart = PartsBin.Count(PartIds.MicroEngine);   // the starter bin has a buggy kit in it
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            StarterTrucks.EnsureTrailers();
            var trailer = GameObject.Find("Trailer 1").GetComponent<PickupTruck>();
            Assert.That(trailer.isTrailer, Is.True, "Trailer 1 is a trailer");
            yield return Fixed(1.5f);
            Assert.That(Vector3.Angle(trailer.transform.up, Vector3.up), Is.LessThan(8f), "the parked trailer stands on its wheels");

            var truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro 9", "Test micro"), new Vector3(SandboxTown.LiftX, SandboxTown.Ground + 0.4f, 521f), Quaternion.identity, seed: 3);
            yield return Fixed(1f);
            float stockMass = truck.mass;
            GarageBuilder.EnsureExists();
            var gb = GarageBuilder.Instance;
            Assert.That(GarageBuilder.InBay(truck), Is.True, "the truck is in the bay");
            gb.OpenOn(truck, truck);
            Assert.That(GarageBuilder.Open, Is.True);
            Assert.That(truck.Body.isKinematic, Is.True, "up on the lift");
            Assert.That(truck.transform.position.y, Is.GreaterThan(SandboxTown.Ground + 1f), "lifted");

            var slots = gb.Slots;
            BuildSlot S(string n) => gb.Slots.First(s => s.name == n);
            Assert.That(gb.Drop(PartIds.WheelMud, S("Wheels (set of 4)")), Is.False, "the old wheels have to come off first");
            // Unbolt the four wheels: hold left click on each for about 3 s with the wrench.
            float perPart = BoltTuning.NutsPerPart * BoltTuning.SecondsPerNut;
            foreach (var p in InSlot(gb, "Wheels (set of 4)"))
            {
                Assert.That(gb.Work(p, -1, perPart * 0.5f), Is.True);
                Assert.That(gb.Progress(p), Is.EqualTo(0.5f).Within(0.01f), "letting go halfway keeps the progress");
                gb.Work(p, -1, perPart);
            }
            Assert.That(gb.TestDrive(), Is.False, "can't drive off with the wheels off");
            Assert.That(gb.Drop(PartIds.WheelMud, S("Wheels (set of 4)")), Is.True, "mud tyres go on");
            Assert.That(gb.LooseCount(), Is.EqualTo(4), "on, but loose");
            gb.Tool = HandTool.ImpactGun;
            foreach (var p in InSlot(gb, "Wheels (set of 4)")) gb.Work(p, 1, perPart / BoltTuning.ImpactSpeed + 0.01f);
            Assert.That(gb.LooseCount(), Is.EqualTo(0), "the impact gun bolts each wheel on in a fraction of the time");
            Assert.That(truck.tyreSize, Is.EqualTo(TyreCatalog.MicroStockSize + 2), "the truck has the mud tyres' size");
            Assert.That(PartsBin.Count(PartIds.MicroWheel), Is.EqualTo(wheelsAtStart + 4), "the stock wheels went into the bin");
            Assert.That(PartsBin.Count(PartIds.WheelMud), Is.EqualTo(0));
            float hpBefore = truck.torqueNm.Max();
            gb.Work(InSlot(gb, "Engine")[0], -1, 10f);
            Assert.That(PartsBin.Count(PartIds.MicroEngine), Is.EqualTo(enginesAtStart + 1), "the 660 dropped free into the bin");
            Assert.That(gb.Drop(PartIds.EngineRattler, S("Engine")), Is.True, "the bigger engine goes in");
            gb.Work(InSlot(gb, "Engine")[0], 1, 10f);
            Assert.That(truck.torqueNm.Max(), Is.GreaterThan(hpBefore), "and pulls harder");
            foreach (var n in new[] { "Front springs", "Rear springs" })
            {
                gb.Work(InSlot(gb, n)[0], -1, 10f);
                Assert.That(gb.Drop(PartIds.SpringsLift, S(n)), Is.True);
                gb.Work(InSlot(gb, n)[0], 1, 10f);
            }
            Assert.That(gb.Drop(PartIds.Counterweight, S("Bed")), Is.True);
            gb.Work(InSlot(gb, "Bed")[0], 1, 10f);
            Assert.That(gb.LooseCount(), Is.EqualTo(0));
            Assert.That(truck.mass, Is.GreaterThan(stockMass + 150f), "the counterweight and the heavier parts count");
            Debug.Log("[Garage] stats:\n" + GarageBuilder.StatsText(truck, gb.CurrentBlueprint));

            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            yield return null;   // the garage camera places itself
            yield return Shot(cam, "garage_lift");

            // Test drive: out front, it drives.
            Assert.That(gb.TestDrive(), Is.True);
            Assert.That(GarageBuilder.Open, Is.False);
            Assert.That(truck.Body.isKinematic, Is.False, "off the lift");
            truck.hasDriver = true;
            if (chase != null) chase.enabled = false;
            yield return Fixed(1.5f);
            Vector3 start = truck.transform.position;
            var input = InputReader.Instance;
            input.Scripted = true;
            input.ScriptThrottle = 0.6f;
            yield return Fixed(4f);
            input.ScriptThrottle = 0f; input.ScriptBrake = 1f;
            yield return Fixed(1.5f);
            input.ScriptBrake = 0f;
            float moved = Vector3.Distance(start, truck.transform.position);
            Debug.Log($"[Garage] built truck drove {moved:0.0} m, {truck.mass:0} kg");
            Assert.That(moved, Is.GreaterThan(6f), "the rebuilt truck drives");
            Assert.That(Vector3.Angle(truck.transform.up, Vector3.up), Is.LessThan(12f), "on its wheels");
            yield return ShotFrom(cam, "garage_test_drive", truck.transform.TransformPoint(new Vector3(-3f, 1.6f, 3.5f)), truck.transform.position + Vector3.up * 0.6f);

            // The trailer: up on the lift with your truck waiting, an anchor post on the deck, then towed out.
            gb.OpenOn(truck, trailer);
            Assert.That(gb.OnLift, Is.EqualTo(trailer));
            Assert.That(gb.Drop(PartIds.AnchorPost, gb.Slots.First(s => s.name == "Deck, rear")), Is.True, "the anchor post goes on");
            gb.Work(InSlot(gb, "Deck, rear")[0], 1, 10f);
            Assert.That(trailer.GetComponent<EarthAnchor>(), Is.Not.Null);
            yield return null;
            yield return Shot(cam, "garage_trailer_lift");
            Assert.That(gb.TestDrive(), Is.True);
            var hitch = trailer.GetComponent<TrailerHitch>();
            Assert.That(hitch.TowedBy, Is.EqualTo(truck), "the trailer comes out hitched to your truck");
            if (chase != null) chase.enabled = false;
            truck.hasDriver = true;
            yield return Fixed(1.5f);
            Vector3 trailerStart = trailer.transform.position;
            input.ScriptThrottle = 0.6f;
            for (float t = 0f; t < 5f; t += Time.fixedDeltaTime)
            {
                input.ScriptSteer = t > 2f ? 0.4f : 0f;
                if (Mathf.Repeat(t, 0.5f) < Time.fixedDeltaTime) Debug.Log($"[Garage] t {t:0.0}  truck {truck.SpeedKmh:0} km/h tilt {Vector3.Angle(truck.transform.up, Vector3.up):0}  trailer tilt {Vector3.Angle(trailer.transform.up, Vector3.up):0} roll {Vector3.SignedAngle(Vector3.ProjectOnPlane(trailer.transform.up, trailer.transform.forward), Vector3.up, trailer.transform.forward):0}  grounded {trailer.Wheels.Count(w => w.Grounded)}  towed {trailer.towed}");
                yield return new WaitForFixedUpdate();
            }
            input.ScriptThrottle = 0f; input.ScriptSteer = 0f; input.ScriptBrake = 1f;
            yield return Fixed(2f);
            Debug.Log($"[Garage] after stop: trailer tilt {Vector3.Angle(trailer.transform.up, Vector3.up):0}, grounded {trailer.Wheels.Count(w => w.Grounded)}");
            input.ScriptBrake = 0f;
            float gap = Vector3.Distance(hitch.CouplerWorld, truck.transform.TransformPoint(TrailerHitch.TowPointOf(truck)));
            float towed = Vector3.Distance(trailerStart, trailer.transform.position);
            Debug.Log($"[Garage] trailer towed {towed:0.0} m, coupler gap {gap:0.00} m");
            Assert.That(towed, Is.GreaterThan(5f), "the trailer followed");
            Assert.That(gap, Is.LessThan(0.25f), "and stayed on the hook");
            Assert.That(Vector3.Angle(trailer.transform.up, Vector3.up), Is.LessThan(15f), "upright");
            yield return ShotFrom(cam, "garage_towing", truck.transform.TransformPoint(new Vector3(-4.5f, 2.4f, 1.5f)), trailer.transform.position + Vector3.up * 0.5f);

            // Drop it and plant the anchor: a hard shove doesn't move it.
            hitch.Detach();
            yield return Fixed(1f);
            var anchor = trailer.GetComponent<EarthAnchor>();
            Debug.Log("[Garage] " + anchor.Toggle());
            Assert.That(anchor.Planted, Is.True);
            yield return Fixed(0.5f);
            Vector3 planted = trailer.transform.position;
            for (float t = 0f; t < 1f; t += Time.fixedDeltaTime)
            {
                trailer.Body.AddForce(trailer.transform.forward * 20000f);
                yield return new WaitForFixedUpdate();
            }
            float slid = Vector3.Distance(planted, trailer.transform.position);
            Debug.Log($"[Garage] planted trailer moved {slid:0.00} m under a 20 kN shove");
            Assert.That(slid, Is.LessThan(0.15f), "a planted anchor holds");
            yield return ShotFrom(cam, "garage_anchor_planted", trailer.transform.TransformPoint(new Vector3(3f, 1.6f, -3.5f)), trailer.transform.position + Vector3.up * 0.6f);

            // Hitch it the way a player does: pull the anchor, reverse up near the tongue (not spot on), press X.
            Debug.Log("[Garage] " + anchor.Toggle());
            Assert.That(anchor.Planted, Is.False);
            var sw = VehicleSwitcher.Instance;
            if (sw != null) sw.EnterVehicle(truck);
            Quaternion rot = Quaternion.Euler(0f, trailer.transform.eulerAngles.y, 0f);
            Vector3 hookAt = hitch.CouplerWorld + rot * new Vector3(0.4f, 0f, 1.9f);
            Vector3 tp = hookAt - rot * TrailerHitch.TowPointOf(truck) + Vector3.up * 0.15f;
            truck.Body.position = tp; truck.Body.rotation = rot; truck.transform.SetPositionAndRotation(tp, rot);
            truck.Body.linearVelocity = Vector3.zero; truck.Body.angularVelocity = Vector3.zero;
            yield return Fixed(1.5f);
            var near = TrailerHitch.NearestFree(truck, 10f, out float reach);
            Debug.Log($"[Garage] backed up: tongue {reach:0.00} m from the hook; hint: {VehicleSwitcher.HitchHint}");
            Assert.That(near, Is.EqualTo(hitch), "the trailer is in reach");
            if (sw != null) Assert.That(VehicleSwitcher.HitchHint, Does.Contain("hitch it up"), "the screen says X will hitch it");
            VehicleSwitcher.ToggleHitch(truck);
            Assert.That(hitch.TowedBy, Is.EqualTo(truck), "X hitches it");
            yield return Fixed(1f);
            float snapGap = Vector3.Distance(hitch.CouplerWorld, truck.transform.TransformPoint(TrailerHitch.TowPointOf(truck)));
            Debug.Log($"[Garage] hitched by X: coupler gap {snapGap:0.00} m, trailer tilt {Vector3.Angle(trailer.transform.up, Vector3.up):0}");
            Assert.That(snapGap, Is.LessThan(0.25f), "the tongue sits on the ball");
            Assert.That(Vector3.Angle(trailer.transform.up, Vector3.up), Is.LessThan(15f), "and the trailer didn't flip");
            if (sw != null) Assert.That(VehicleSwitcher.HitchHint, Does.Contain("drop it"));
            input.Scripted = false;
        }

        /// <summary>
        /// The build menu's first piece: a see-through ghost that snaps to a spot and turns green or red with a
        /// reason, a clunk and sparks when a part goes on, undo and redo, and the build card's checklist.
        /// </summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator GhostUndoAndBuildCard()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter();
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            var truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro 9", "Test micro"), new Vector3(SandboxTown.LiftX, SandboxTown.Ground + 0.4f, 521f), Quaternion.identity, seed: 3);
            yield return Fixed(1f);
            GarageBuilder.EnsureExists();
            var gb = GarageBuilder.Instance;
            gb.OpenOn(truck, truck);
            yield return null;
            var cam = Camera.main;
            BuildSlot S(string n) => gb.Slots.First(s => s.name == n);
            var ghostMat = Resources.Load<Material>("GarageGhost");
            Debug.Log("[Build] ghost material " + (ghostMat != null ? $"found, queue {ghostMat.renderQueue}, ztest {(ghostMat.HasProperty("_ZTestTransparent") ? ghostMat.GetFloat("_ZTestTransparent") : -1)}, keywords {string.Join(" ", ghostMat.shaderKeywords)}" : "MISSING"));

            Assert.That(gb.CardChecks.Count(c => c.blocking), Is.EqualTo(0), "the stock truck has nothing stopping it: " + string.Join("; ", gb.CardChecks));

            // Mud tyres over the wheels that are still bolted on: the ghost snaps there and goes red, saying why.
            gb.Pick(PartIds.WheelMud);
            gb.HoverSlot = S("Wheels (set of 4)");
            yield return null; yield return null;
            Assert.That(gb.GhostShown && gb.GhostSnapped, Is.True, "the ghost jumps onto the wheels");
            Assert.That(gb.GhostFits, Is.False, "red: the old wheels are still on");
            StringAssert.StartsWith("Unbolt", gb.GhostReason);
            Debug.Log("[Build] red reason: " + gb.GhostReason);
            yield return Shot(cam, "build_ghost_red");

            // A counterweight over the empty bed spot: green.
            gb.Pick(PartIds.Counterweight);
            gb.HoverSlot = S("Bed");
            yield return null; yield return null;
            Assert.That(gb.GhostFits, Is.True, "green: the bed spot is free and there's one in the bin");
            Debug.Log("[Build] green reason: " + gb.GhostReason);
            yield return Shot(cam, "build_ghost_green");

            // Away from any spot it floats under the pointer.
            gb.HoverSlot = null;
            yield return null; yield return null;
            Assert.That(gb.GhostShown && !gb.GhostSnapped, Is.True, "floating ghost");

            // Fit it: sparks fly, and it can be undone and redone.
            int binBefore = PartsBin.Count(PartIds.Counterweight);
            Assert.That(gb.Drop(PartIds.Counterweight, S("Bed")), Is.True);
            Assert.That(Object.FindObjectsByType<JoinFx>(FindObjectsSortMode.None).Length, Is.GreaterThan(0), "sparks");
            yield return new WaitForSeconds(0.1f);
            var bedAt = truck.transform.TransformPoint(new Vector3(0f, 0.9f, -1.0f));
            cam.transform.SetPositionAndRotation(bedAt + truck.transform.right * 1.6f + Vector3.up * 0.7f, Quaternion.LookRotation(bedAt - (bedAt + truck.transform.right * 1.6f + Vector3.up * 0.7f)));
            yield return Shot(cam, "build_sparks", 0);
            Assert.That(gb.UndoCount, Is.EqualTo(1));
            Assert.That(gb.CardChecks.Any(c => c.blocking && c.text.Contains("bolted")), Is.True, "loose counterweight is on the checklist: " + string.Join("; ", gb.CardChecks));
            Assert.That(gb.Undo(), Is.True);
            Assert.That(InSlot(gb, "Bed").Count, Is.EqualTo(0), "undo takes it off");
            Assert.That(PartsBin.Count(PartIds.Counterweight), Is.EqualTo(binBefore), "and back in the bin");
            Assert.That(gb.Redo(), Is.True);
            Assert.That(InSlot(gb, "Bed").Count, Is.EqualTo(1), "redo puts it back");
            Assert.That(gb.LooseCount(), Is.EqualTo(1), "still loose, as it was");

            // Take the engine off: the card says it won't work. Undo brings it back bolted down.
            float perPart = BoltTuning.NutsPerPart * BoltTuning.SecondsPerNut;
            gb.Work(InSlot(gb, "Bed")[0], 1, perPart * 2f);
            var engine = InSlot(gb, "Engine")[0];
            for (int i = 0; i < 10 && InSlot(gb, "Engine").Count > 0; i++) gb.Work(InSlot(gb, "Engine")[0], -1, perPart);
            Assert.That(InSlot(gb, "Engine").Count, Is.EqualTo(0), "engine off");
            Debug.Log("[Build] card without engine: " + string.Join("; ", gb.CardChecks));
            Assert.That(gb.CardChecks.Any(c => c.blocking && c.text.StartsWith("No engine")), Is.True);
            Assert.That(gb.Undo(), Is.True);
            Assert.That(InSlot(gb, "Engine").Count, Is.EqualTo(1), "undo puts the engine back");
            Assert.That(gb.LooseCount(), Is.EqualTo(0), "bolted, as it was before");
            Assert.That(gb.CardChecks.Count(c => c.blocking), Is.EqualTo(0), string.Join("; ", gb.CardChecks));
            Debug.Log("[Build] stats:\n" + GarageBuilder.StatsText(truck, gb.CurrentBlueprint) + "\nchecks: " + string.Join("; ", gb.CardChecks));
            gb.Pick(null);
            yield return null;
            Assert.That(gb.GhostShown, Is.False, "no ghost once nothing is picked");
            gb.Done();
        }

        static System.Collections.Generic.List<PartPlacement> InSlot(GarageBuilder gb, string slot)
        {
            var s = gb.Slots.First(x => x.name == slot);
            return gb.CurrentBlueprint.parts.FindAll(s.Holds);
        }

        static IEnumerator Fixed(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }

        static IEnumerator ShotFrom(Camera cam, string name, Vector3 pos, Vector3 look)
        {
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
            yield return Shot(cam, name);
        }

        static IEnumerator Shot(Camera cam, string name, int settle = 20)
        {
            for (int i = 0; i < settle; i++) yield return null; // let exposure settle
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/shots"));
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex); rt.Release();
        }
    }
}
