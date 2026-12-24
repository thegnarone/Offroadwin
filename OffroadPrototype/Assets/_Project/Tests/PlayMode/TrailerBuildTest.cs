using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Building;
using Offroad.Garage;
using Offroad.Player;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// Nobody picks "trailer": a frame with axles, wheels and a tow tongue (no seat, no engine) reads as one, the
    /// guide calls it ready to tow, and a truck can hitch on and pull it.
    /// </summary>
    public class TrailerBuildTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator FrameWheelsAndTongueMakeATrailerThatTows()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter();
            MaterialStock.Reset();
            MaterialStock.Add(MatKind.Steel, 60f);
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            StarterTrucks.EnsureTrailers();
            var stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
            GarageBuilder.EnsureExists();
            var gb = GarageBuilder.Instance;
            gb.OpenOn(null, stand);
            yield return null;
            var seen = stand.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).Select(r => r.transform.parent?.name + "/" + r.name).ToList();
            Debug.Log("[Trailer] on the empty stand: " + string.Join(", ", seen.Distinct()));

            float y = GarageBuilder.RailY;
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f)), Is.True);
            foreach (float z in new[] { -1.25f, 1.25f }) Assert.That(gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)), Is.True);
            Assert.That(BuildGuide.Purpose(gb.CurrentBlueprint), Is.EqualTo(BuildPurpose.Vehicle), "a bare frame reads as a vehicle to start");

            PartsBin.Put(PartIds.RodFrontAxle, 1f); PartsBin.Put(PartIds.RodRearAxle, 1f);
            for (int i = 0; i < 4; i++) PartsBin.Put(PartIds.WheelWood, 1f);
            PartsBin.Put(PartIds.TowTongue, 1f);
            Assert.That(gb.AddPart(PartIds.RodFrontAxle, new Vector3(0f, 0f, 0.85f)), Is.True);
            Assert.That(gb.AddPart(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.85f)), Is.True);
            float half = PartCatalog.Get(PartIds.RodFrontAxle).axle.track * 0.5f;
            Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(half, 0f, 0.85f)), Is.True);
            Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(half, 0f, -0.85f)), Is.True);
            Assert.That(BuildGuide.Next(gb.CurrentBlueprint)?.id, Is.EqualTo("seat"), "rolling, no tongue: still a vehicle wanting a seat");
            Assert.That(gb.AddPart(PartIds.TowTongue, new Vector3(0f, y + 0.021f, 1.25f)), Is.True, "tongue on the front bar");
            var bp = gb.CurrentBlueprint;
            Debug.Log("[Trailer] parts: " + string.Join(", ", bp.parts.Select(p => p.part)) + "; " + BuildGuide.StillNeeds(bp));
            Assert.That(BuildGuide.Purpose(bp), Is.EqualTo(BuildPurpose.Trailer));
            Assert.That(BuildGuide.Next(bp), Is.Null, "a trailer needs no seat, engine or tank");
            Assert.That(BuildGuide.StillNeeds(bp), Does.StartWith("Ready to tow"));
            Assert.That(BuildGuide.StateOf(bp, BuildCategory.Engine), Is.EqualTo(BuildGuide.State.Optional));

            Assert.That(gb.TestDrive(), Is.True);
            yield return null;
            Assert.That(stand.isTrailer, Is.True, "it is a trailer now");
            var hitch = stand.GetComponent<TrailerHitch>();
            Assert.That(hitch, Is.Not.Null);
            for (float t = 0f; t < 1.5f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();

            // A truck backs up to it: put its hook on the coupler, facing the way the tongue points.
            Quaternion rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(stand.transform.forward, Vector3.up));
            var truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro 8", "Tow truck"), stand.transform.position + rot * Vector3.forward * 5f, rot, seed: 8);
            yield return null;
            Vector3 pos = hitch.CouplerWorld - rot * TrailerHitch.TowPointOf(truck) + Vector3.up * 0.05f;
            var tb = truck.GetComponent<Rigidbody>();
            tb.position = pos; truck.transform.position = pos; tb.linearVelocity = Vector3.zero;
            yield return new WaitForFixedUpdate();
            Assert.That(TrailerHitch.NearestFree(truck), Is.EqualTo(hitch), "the tongue is in reach of the hook");
            hitch.Attach(truck);
            for (float t = 0f; t < 1f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();

            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            var input = InputReader.Instance;
            input.Scripted = true;
            truck.hasDriver = true;
            Vector3 start = stand.transform.position;
            input.ScriptThrottle = 1f;
            for (float t = 0f; t < 6f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
            input.ScriptThrottle = 0f;
            float pulled = Vector3.Distance(start, stand.transform.position);
            Debug.Log($"[Trailer] {stand.mass:0} kg trailer pulled {pulled:0.0} m in 6 s; gap {Vector3.Distance(hitch.CouplerWorld, truck.transform.TransformPoint(TrailerHitch.TowPointOf(truck))):0.00} m");
            Vector3 cp = stand.transform.TransformPoint(new Vector3(-3.5f, 2f, -2.5f));
            cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(stand.transform.position + stand.transform.forward * 1.5f + Vector3.up * 0.4f - cp));
            yield return ScrapBuildShot.Take(cam, "built_trailer");
            Assert.That(pulled, Is.GreaterThan(8f), "the truck pulls it");
            Assert.That(Vector3.Angle(stand.transform.up, Vector3.up), Is.LessThan(30f), "on its wheels");
            input.Scripted = false;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator WinchAndAnchorWithNoWheelsMakeAMachine()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter();
            MaterialStock.Reset();
            MaterialStock.Add(MatKind.Steel, 60f);
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            StarterTrucks.EnsureTrailers();
            var stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
            GarageBuilder.EnsureExists();
            var gb = GarageBuilder.Instance;
            gb.OpenOn(null, stand);
            yield return null;

            float y = GarageBuilder.RailY;
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, -1.0f), new Vector3(0.5f, y, 1.0f)), Is.True);
            foreach (float z in new[] { -1.0f, 0f, 1.0f }) Assert.That(gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)), Is.True);
            PartsBin.Put(PartIds.SmallWinch, 1f); PartsBin.Put(PartIds.AnchorPost, 1f); PartsBin.Put(PartIds.PlankSeat, 1f); PartsBin.Put(PartIds.PumpEngine, 1f);
            Assert.That(gb.AddPart(PartIds.SmallWinch, new Vector3(0f, y + 0.021f, 1.0f)), Is.True, "winch on the front bar");
            var bp = gb.CurrentBlueprint;
            Assert.That(BuildGuide.Purpose(bp), Is.EqualTo(BuildPurpose.Machine), "a winch and no wheels: a machine");
            Assert.That(BuildGuide.Needs(bp).Any(n => n.kind == PartKind.Axle || n.kind == PartKind.Wheel), Is.False, "a machine needs no wheels");
            Assert.That(BuildGuide.Next(bp)?.id, Is.EqualTo("seat"));
            Assert.That(gb.AddPart(PartIds.PlankSeat, new Vector3(0f, y + 0.021f, 0f)), Is.True);
            Assert.That(gb.AddPart(PartIds.PumpEngine, new Vector3(0f, y + 0.021f, -1.0f)), Is.True);
            bp = gb.CurrentBlueprint;
            Assert.That(BuildGuide.Next(bp)?.id, Is.EqualTo(FuelSystem.Needed ? "tank" : "anchor"));
            if (FuelSystem.Needed) { PartsBin.Put(PartIds.TankSmall, 1f); Assert.That(gb.AddPart(PartIds.TankSmall, new Vector3(0.3f, y + 0.021f, -1.0f)), Is.True); }
            Assert.That(gb.AddPart(PartIds.AnchorPost, new Vector3(-0.3f, y + 0.021f, 1.0f)), Is.True, "anchor post on the front bar");
            bp = gb.CurrentBlueprint;
            Debug.Log("[Machine] parts: " + string.Join(", ", bp.parts.Select(p => p.part)) + "; " + BuildGuide.StillNeeds(bp));
            Assert.That(BuildGuide.Next(bp), Is.Null);
            Assert.That(BuildGuide.StillNeeds(bp), Is.EqualTo("Ready to run"));

            Assert.That(gb.TestDrive(), Is.True, "set it to work");
            yield return null;
            for (float t = 0f; t < 2f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
            Assert.That(stand.isTrailer, Is.False);
            Assert.That(stand.GetComponent<Winch>(), Is.Not.Null, "it has a working winch");
            var anchor = stand.GetComponent<EarthAnchor>();
            Assert.That(anchor != null && anchor.Planted, Is.True, "spiked into the ground");
            Vector3 at = stand.transform.position;
            stand.GetComponent<Rigidbody>().AddForce(stand.transform.forward * 20000f, ForceMode.Force);
            for (float t = 0f; t < 1f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
            Debug.Log($"[Machine] {stand.mass:0} kg, moved {Vector3.Distance(at, stand.transform.position):0.00} m under a shove; name {stand.displayName}");
            Assert.That(Vector3.Distance(at, stand.transform.position), Is.LessThan(0.2f), "the anchor holds it");
            Assert.That(stand.Skids && !stand.Locked, Is.True, "a finished machine sits on its frame, not frozen on the stand");
            Assert.That(stand.GetComponent<Offroad.Vehicle.Parts.Jig>(), Is.Null, "no jig under it");
            float groundAt(Vector3 p) => Offroad.Terrain.DeformableTerrain.HeightAt(p, p.y);
            float lowest() { float lo = float.MaxValue; foreach (var c in stand.GetComponentsInChildren<Collider>()) if (!c.isTrigger) lo = Mathf.Min(lo, c.bounds.min.y); return lo; }
            Debug.Log($"[Machine] resting: lowest point {lowest() - groundAt(stand.transform.position):0.00} m above the ground");
            Assert.That(lowest() - groundAt(stand.transform.position), Is.InRange(-0.08f, 0.08f), "it rests on the ground on its frame");
            // Pull its anchor up and drag it: it slides along on its frame.
            Assert.That(anchor.Toggle(), Does.Contain("pulled up"));
            for (float t = 0f; t < 0.3f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
            at = stand.transform.position;
            for (float t = 0f; t < 1.5f; t += Time.fixedDeltaTime) { stand.Body.AddForce(stand.transform.forward * stand.mass * 14f, ForceMode.Force); yield return new WaitForFixedUpdate(); }
            for (float t = 0f; t < 1.5f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
            float moved = Vector3.Distance(at, stand.transform.position);
            Debug.Log($"[Machine] kinematic {stand.Body.isKinematic}, constraints {stand.Body.constraints}, joints {stand.GetComponents<Joint>().Length}, sleeping {stand.Body.IsSleeping()}, mass {stand.Body.mass:0}");
            Debug.Log($"[Machine] dragged {moved:0.00} m; up {Vector3.Dot(stand.transform.up, Vector3.up):0.00}; lowest {lowest() - groundAt(stand.transform.position):0.00} m; speed after {stand.Body.linearVelocity.magnitude:0.00}");
            Assert.That(moved, Is.GreaterThan(0.5f), "with the anchor up, it can be dragged");
            Assert.That(Vector3.Dot(stand.transform.up, Vector3.up), Is.GreaterThan(0.8f), "still upright");
            Assert.That(lowest() - groundAt(stand.transform.position), Is.GreaterThan(-0.12f), "never sinks into the ground");
            Assert.That(stand.Body.linearVelocity.magnitude, Is.LessThan(0.3f), "friction stops it when you stop pulling");
            at = stand.transform.position;
            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            Vector3 cp = stand.transform.TransformPoint(new Vector3(-2.6f, 1.8f, 2.6f));
            cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(stand.transform.position + Vector3.up * 0.4f - cp));
            yield return ScrapBuildShot.Take(cam, "built_machine");
        }
    }
}
