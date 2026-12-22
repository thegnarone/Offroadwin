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
    /// Shapes that aren't four wheels on two axles: a one-axle trailer that rests on its tongue and tows, and a
    /// six-wheeler on three axles that drives and steers.
    /// </summary>
    public class NewShapesTest
    {
        PickupTruck stand;
        GarageBuilder gb;
        float y;

        IEnumerator Open()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter();
            MaterialStock.Reset();
            MaterialStock.Add(MatKind.Steel, 80f);
            FuelSystem.Needed = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            StarterTrucks.EnsureTrailers();
            stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
            GarageBuilder.EnsureExists();
            gb = GarageBuilder.Instance;
            gb.OpenOn(null, stand);
            yield return null;
            y = GarageBuilder.RailY;
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f)), Is.True);
            foreach (float z in new[] { -1.25f, 1.25f }) Assert.That(gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)), Is.True);
        }

        static IEnumerator Fixed(float s) { for (float t = 0f; t < s; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate(); }

        [UnityTest, Timeout(600000)]
        public IEnumerator OneAxleTrailerTows()
        {
            yield return Open();
            float half = PartCatalog.Get(PartIds.RodRearAxle).axle.track * 0.5f;
            PartsBin.Put(PartIds.RodRearAxle, 1f); PartsBin.Put(PartIds.WheelWood, 1f); PartsBin.Put(PartIds.WheelWood, 1f); PartsBin.Put(PartIds.TowTongue, 1f);
            Assert.That(gb.AddPart(PartIds.TowTongue, new Vector3(0f, y + 0.021f, 1.25f)), Is.True, "tongue on the front bar");
            Assert.That(gb.AddPart(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.3f)), Is.True, "one axle, a little behind the middle");
            Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(-half, 0f, -0.3f)), Is.True);
            if (gb.CurrentBlueprint.parts.Count(p => p.part == PartIds.WheelWood) < 2) Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(half, 0f, -0.3f)), Is.True);   // the build screen may fit both sides at once
            var bp = gb.CurrentBlueprint;
            Debug.Log($"[Shapes] one-axle trailer: {string.Join(", ", bp.parts.Select(p => p.part))}; {BuildGuide.StillNeeds(bp)}");
            Assert.That(BuildGuide.Purpose(bp), Is.EqualTo(BuildPurpose.Trailer));
            Assert.That(VehicleFactory.OwnGearComplete(bp), Is.True, "one axle and a tongue is enough for a trailer");
            Assert.That(BuildGuide.Next(bp), Is.Null, "ready to tow");
            Assert.That(gb.TestDrive(), Is.True);
            yield return null;
            Assert.That(stand.isTrailer, Is.True);
            Assert.That(stand.Wheels.Length, Is.EqualTo(2), "two wheels, not four");
            yield return Fixed(2f);
            Debug.Log($"[Shapes] parked: tilt {Vector3.Angle(stand.transform.up, Vector3.up):0} degrees, at {stand.transform.position}");
            var hitch = stand.GetComponent<TrailerHitch>();
            Assert.That(hitch, Is.Not.Null);

            Quaternion rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(stand.transform.forward, Vector3.up));
            var truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro 8", "Tow truck"), stand.transform.position + rot * Vector3.forward * 5f, rot, seed: 8);
            yield return null;
            Vector3 pos = hitch.CouplerWorld - rot * TrailerHitch.TowPointOf(truck) + Vector3.up * 0.05f;
            var tb = truck.GetComponent<Rigidbody>();
            tb.position = pos; truck.transform.position = pos; tb.linearVelocity = Vector3.zero;
            yield return new WaitForFixedUpdate();
            hitch.Attach(truck);
            yield return Fixed(1f);
            var input = InputReader.Instance;
            input.Scripted = true;
            try
            {
                truck.hasDriver = true;
                Vector3 start = stand.transform.position;
                input.ScriptThrottle = 1f;
                float worstTilt = 0f;
                for (float t = 0f; t < 6f; t += Time.fixedDeltaTime) { yield return new WaitForFixedUpdate(); worstTilt = Mathf.Max(worstTilt, Vector3.Angle(stand.transform.up, Vector3.up)); }
                input.ScriptThrottle = 0f;
                float pulled = Vector3.Distance(start, stand.transform.position);
                Debug.Log($"[Shapes] one-axle trailer, {stand.mass:0} kg, pulled {pulled:0.0} m in 6 s, tilted {worstTilt:0} degrees at most");
                var cam = Camera.main;
                if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
                Vector3 cp = stand.transform.TransformPoint(new Vector3(-3.2f, 1.8f, -2f));
                cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(stand.transform.position + stand.transform.forward * 1.2f + Vector3.up * 0.4f - cp));
                yield return ScrapBuildShot.Take(cam, "one_axle_trailer");
                Assert.That(pulled, Is.GreaterThan(8f), "the truck pulls it");
                Assert.That(worstTilt, Is.LessThan(30f), "it stays on its wheels");
            }
            finally { input.ScriptThrottle = 0f; input.Scripted = false; }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator SixWheelerDrivesAndSteers()
        {
            yield return Open();
            Assert.That(gb.DrawTube(new Vector3(-0.5f, y, 0f), new Vector3(0.5f, y, 0f)), Is.True, "a middle bar");
            float half = PartCatalog.Get(PartIds.RodRearAxle).axle.track * 0.5f;
            PartsBin.Put(PartIds.RodFrontAxle, 1f); PartsBin.Put(PartIds.RodRearAxle, 1f); PartsBin.Put(PartIds.RodRearAxle, 1f);
            for (int i = 0; i < 6; i++) PartsBin.Put(PartIds.WheelWood, 1f);
            PartsBin.Put(PartIds.PlankSeat, 1f); PartsBin.Put(PartIds.PumpEngine, 1f);
            Assert.That(gb.AddPart(PartIds.RodFrontAxle, new Vector3(0f, 0f, 1.0f)), Is.True, "steering axle at the front");
            Assert.That(gb.AddPart(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.2f)), Is.True, "a driven axle in the middle");
            Assert.That(gb.AddPart(PartIds.RodRearAxle, new Vector3(0f, 0f, -1.1f)), Is.True, "and another at the back");
            foreach (float z in new[] { 1.0f, -0.2f, -1.1f }) foreach (float x in new[] { -half, half })
                if (!gb.CurrentBlueprint.parts.Any(p => p.part == PartIds.WheelWood && Mathf.Abs(p.position.x - x) < 0.05f && Mathf.Abs(p.position.z - z) < 0.05f))
                    Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(x, 0f, z)), Is.True, $"wheel at {x}, {z}");
            Assert.That(gb.CurrentBlueprint.parts.Count(p => p.part == PartIds.WheelWood), Is.EqualTo(6));
            Assert.That(gb.AddPart(PartIds.PlankSeat, new Vector3(0f, y + 0.021f, -1.25f)), Is.True);
            Assert.That(gb.AddPart(PartIds.PumpEngine, new Vector3(0f, y + 0.021f, 1.25f)), Is.True);
            var bp = gb.CurrentBlueprint;
            Debug.Log($"[Shapes] six-wheeler: {BuildGuide.StillNeeds(bp)}; loose {string.Join(", ", Joinery.Loose(bp).Select(p => p.part))}");
            Assert.That(VehicleFactory.OwnGearComplete(bp), Is.True);
            Assert.That(gb.TestDrive(), Is.True);
            yield return null;
            Assert.That(stand.Wheels.Length, Is.EqualTo(6), "six wheels");
            Assert.That(stand.Wheels.Count(w => w.steers), Is.EqualTo(2), "the front pair steers");
            Assert.That(stand.Wheels.Count(w => w.driven), Is.EqualTo(4), "both rear axles drive");
            yield return Fixed(1.5f);
            var cam = Camera.main;
            if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
            Vector3 cp = stand.transform.TransformPoint(new Vector3(-2.8f, 1.6f, 2.2f));
            cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(stand.transform.position + Vector3.up * 0.35f - cp));
            yield return ScrapBuildShot.Take(cam, "six_wheeler");

            var input = InputReader.Instance;
            input.Scripted = true;
            try
            {
                VehicleSwitcher.Instance?.EnterVehicle(stand);
                stand.hasDriver = true;
                Vector3 start = stand.transform.position; float yaw0 = stand.transform.eulerAngles.y;
                input.ScriptThrottle = 0.8f; input.ScriptSteer = 0.6f;
                int fewest = 6; float worstUp = 0f;
                for (float t = 0f; t < 5f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    if (t < 0.5f) continue;
                    fewest = Mathf.Min(fewest, stand.Wheels.Count(w => w.Grounded));
                    worstUp = Mathf.Max(worstUp, Mathf.Abs(stand.Body.linearVelocity.y));
                }
                input.ScriptThrottle = 0f; input.ScriptSteer = 0f;
                float went = Vector3.Distance(start, stand.transform.position), turned = Mathf.Abs(Mathf.DeltaAngle(yaw0, stand.transform.eulerAngles.y));
                Debug.Log($"[Shapes] six-wheeler, {stand.mass:0} kg: went {went:0.0} m, turned {turned:0} degrees, fewest wheels down {fewest}, worst up/down {worstUp:0.0} m/s");
                Assert.That(went, Is.GreaterThan(3f), "it drives");
                Assert.That(turned, Is.GreaterThan(10f), "it steers");
                Assert.That(fewest, Is.GreaterThanOrEqualTo(4), "most wheels stay down");
                Assert.That(worstUp, Is.LessThan(2.5f), "no bouncing");
            }
            finally { input.ScriptThrottle = input.ScriptSteer = 0f; input.Scripted = false; }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TrikeDrivesAndSteers()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter();
            MaterialStock.Reset();
            MaterialStock.Add(MatKind.Steel, 80f);
            FuelSystem.Needed = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            StarterTrucks.EnsureTrailers();
            stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
            GarageBuilder.EnsureExists();
            gb = GarageBuilder.Instance;
            gb.OpenOn(null, stand);
            yield return null;
            y = GarageBuilder.RailY;
            // A spine to the front, a narrow rear frame.
            Assert.That(gb.DrawTube(new Vector3(0f, y, 0f), new Vector3(0f, y, 1.25f)), Is.True, "spine");
            Assert.That(gb.DrawTube(new Vector3(0.4f, y, -1.25f), new Vector3(0.4f, y, 0f)), Is.True, "rails (mirrored)");
            Assert.That(gb.DrawTube(new Vector3(-0.4f, y, 0f), new Vector3(0.4f, y, 0f)), Is.True, "middle bar");
            Assert.That(gb.DrawTube(new Vector3(-0.4f, y, -1.25f), new Vector3(0.4f, y, -1.25f)), Is.True, "back bar");
            // Before it has wheels it stands on a jig you can see: stands under the corners of its frame.
            yield return Fixed(0.5f);
            var jig = stand.GetComponent<Jig>();
            Assert.That(jig, Is.Not.Null, "on a jig");
            Assert.That(jig.Stands, Is.EqualTo(3), "a stand under each corner: two at the back, one at the nose");
            PartsBin.Put(PartIds.Fork, 1f); PartsBin.Put(PartIds.RodRearAxle, 1f);
            for (int i = 0; i < 3; i++) PartsBin.Put(PartIds.WheelWood, 1f);
            PartsBin.Put(PartIds.PlankSeat, 1f); PartsBin.Put(PartIds.PumpEngine, 1f);
            Assert.That(gb.AddPart(PartIds.Fork, new Vector3(0f, 0f, 1.05f)), Is.True, "a steering fork on the spine");
            Assert.That(gb.AddPart(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.9f)), Is.True);
            foreach (var h in BuildRules.FreeHubs(gb.CurrentBlueprint).ToList())
                if (BuildRules.FreeHubs(gb.CurrentBlueprint).Any(f => (f - h).sqrMagnitude < 0.01f)) Assert.That(gb.AddPart(PartIds.WheelWood, h), Is.True, $"wheel at {h}");
            Assert.That(gb.AddPart(PartIds.PlankSeat, new Vector3(0f, y + 0.021f, -1.25f)), Is.True);
            Assert.That(gb.AddPart(PartIds.PumpEngine, new Vector3(0f, y + 0.021f, 0f)), Is.True);
            var bp = gb.CurrentBlueprint;
            Debug.Log($"[Shapes] trike: {BuildGuide.StillNeeds(bp)}; rear axle {BuildRules.Track(bp.parts.First(p => p.part == PartIds.RodRearAxle)):0.00} m wide; loose {string.Join(", ", Joinery.Loose(bp).Select(p => p.part))}");
            Assert.That(VehicleFactory.OwnGearComplete(bp), Is.True);
            Assert.That(gb.TestDrive(), Is.True);
            yield return null;
            Assert.That(stand.Wheels.Length, Is.EqualTo(3), "three wheels");
            Assert.That(stand.GetComponent<Jig>(), Is.Null, "off the jig, on its own wheels");
            yield return Fixed(1.5f);
            var cam = Camera.main;
            if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
            Vector3 cp = stand.transform.TransformPoint(new Vector3(-2.6f, 1.6f, 2.0f));
            cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(stand.transform.position + Vector3.up * 0.35f - cp));
            yield return ScrapBuildShot.Take(cam, "trike");
            var input = InputReader.Instance;
            input.Scripted = true;
            try
            {
                VehicleSwitcher.Instance?.EnterVehicle(stand);
                stand.hasDriver = true;
                Vector3 start = stand.transform.position; float yaw0 = stand.transform.eulerAngles.y, worstTilt = 0f;
                input.ScriptThrottle = 0.7f; input.ScriptSteer = 0.5f;
                for (float t = 0f; t < 5f; t += Time.fixedDeltaTime) { yield return new WaitForFixedUpdate(); worstTilt = Mathf.Max(worstTilt, Vector3.Angle(stand.transform.up, Vector3.up)); }
                input.ScriptThrottle = 0f; input.ScriptSteer = 0f;
                float went = Vector3.Distance(start, stand.transform.position), turned = Mathf.Abs(Mathf.DeltaAngle(yaw0, stand.transform.eulerAngles.y));
                Debug.Log($"[Shapes] trike, {stand.mass:0} kg: went {went:0.0} m, turned {turned:0} degrees, leaned {worstTilt:0} at most");
                Assert.That(went, Is.GreaterThan(3f), "it drives");
                Assert.That(turned, Is.GreaterThan(10f), "it steers");
                Assert.That(worstTilt, Is.LessThan(35f), "it doesn't tip over");
            }
            finally { input.ScriptThrottle = input.ScriptSteer = 0f; input.Scripted = false; }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator AFriendRidesAlong()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            for (int i = 0; i < 10; i++) yield return null;
            var sw = VehicleSwitcher.Instance;
            Assert.That(sw, Is.Not.Null);
            var truck = Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).First(t => !t.isTrailer && !GarageBuilder.IsStand(t) && !GarageBuilder.IsDrawn(t));
            if (sw.Current != null) sw.GetOut();
            var was = VehicleSwitcher.DrivenByOther;
            VehicleSwitcher.DrivenByOther = v => v == truck;   // as if a friend were driving it
            try
            {
                Assert.That(VehicleSwitcher.Seats(truck), Is.GreaterThanOrEqualTo(2), "a cab seats two");
                Assert.That(VehicleSwitcher.CanRide(truck), Is.True);
                sw.Ride(truck);
                Assert.That(sw.OnFoot, Is.False, "in it");
                Assert.That(sw.Current, Is.Null, "but not driving");
                Assert.That(sw.Riding, Is.EqualTo(truck));
                truck.Body.position += truck.transform.forward * 20f;   // it goes somewhere
                for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
                yield return null;
                Assert.That(Vector3.Distance(sw.player.transform.position, truck.transform.position), Is.LessThan(1f), "you go with it");
                sw.GetOut();
                Assert.That(sw.OnFoot, Is.True);
                Assert.That(sw.player.gameObject.activeSelf, Is.True);
                Assert.That(Vector3.Distance(sw.player.transform.position, truck.transform.position), Is.LessThan(5f), "out beside it");
                Debug.Log($"[Shapes] rode along in the {truck.displayName}, got out {Vector3.Distance(sw.player.transform.position, truck.transform.position):0.0} m from it");
            }
            finally { VehicleSwitcher.DrivenByOther = was; }
        }
    }
}
