using System.Collections;
using System.Linq;
using NUnit.Framework;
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
    /// Draw-to-build: on the empty garage stand, draw two rails and crossmembers with steel tube (mirrored), clamp
    /// two axles to the rails, put wheels on the axle ends, bolt on a seat and an engine, then drive it off.
    /// </summary>
    public class DrawBuildTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator DrawAFrameAndDriveItOff()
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
            Assert.That(gb.DrawMode, Is.True, "the stand opens the draw builder");

            // Rails (mirrored: one drawn, two made), then crossmembers.
            float y = GarageBuilder.RailY;
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f)), Is.True);
            Assert.That(gb.CurrentBlueprint.parts.Count(p => p.IsTube), Is.EqualTo(2), "mirror made the other rail");
            foreach (float z in new[] { -1.25f, -0.25f, 1.25f })
                Assert.That(gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)), Is.True);
            // Stretch: drag the front corner joint forward. Both rails lengthen (mirror), the front crossmember follows.
            float steelBefore = MaterialStock.Kg(MatKind.Steel);
            Assert.That(gb.MoveJoint(new Vector3(0.5f, y, 1.25f), new Vector3(0.5f, y, 1.5f)), Is.True);
            var bpx = gb.CurrentBlueprint;
            Assert.That(bpx.parts.Count(p => p.IsTube && Mathf.Abs(p.Length - 2.75f) < 0.01f), Is.EqualTo(2), "both rails are 2.75 m now");
            Assert.That(bpx.parts.Any(p => p.IsTube && Mathf.Abs(p.position.z - 1.5f) < 0.01f && Mathf.Abs(p.end.z - 1.5f) < 0.01f && Mathf.Abs(p.Length - 1f) < 0.01f), Is.True, "the front crossmember moved with the joint");
            Assert.That(steelBefore - MaterialStock.Kg(MatKind.Steel), Is.EqualTo(0.5f * PartCatalog.TubeKgPerMetre).Within(0.05f), "paid for 2 x 25 cm");
            Assert.That(gb.MoveJoint(new Vector3(0.5f, y, 1.5f), new Vector3(0.5f, y, 1.25f)), Is.True, "and back");
            Assert.That(MaterialStock.Kg(MatKind.Steel), Is.EqualTo(steelBefore).Within(0.01f), "steel refunded");
            Assert.That(gb.MoveJoint(new Vector3(0.5f, y, 1.25f), new Vector3(0.5f, y, -1.25f)), Is.False, "can't squash a rail to nothing");
            Assert.That(gb.CurrentBlueprint.parts.Count(p => p.IsTube), Is.EqualTo(5));

            // A roll hoop up from the rails (side view).
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, -0.5f), new Vector3(0.4f, 1.6f, -0.6f)), Is.True);
            Assert.That(gb.DrawTube(new Vector3(-0.4f, 1.6f, -0.6f), new Vector3(0.4f, 1.6f, -0.6f)), Is.True);
            int tubes = gb.CurrentBlueprint.parts.Count(p => p.IsTube);
            Assert.That(tubes, Is.EqualTo(8));
            float steelLeft = MaterialStock.Kg(MatKind.Steel);
            Debug.Log($"[Draw] {tubes} tubes, steel left {steelLeft:0.0} kg, stand {stand.mass:0} kg");
            Assert.That(steelLeft, Is.LessThan(60f).And.GreaterThan(20f));
            Assert.That(VehicleFactory.RunsOnDolly(gb.CurrentBlueprint), Is.True, "still on its castors");
            Assert.That(gb.TestDrive(), Is.False, "can't drive off the dolly");

            // Too short or too costly tubes are refused.
            Assert.That(gb.DrawTube(new Vector3(0f, y, 0f), new Vector3(0.05f, y, 0f)), Is.False);

            // Running gear.
            Assert.That(gb.AddPart(PartIds.MicroFrontAxle, new Vector3(0f, 0f, 0.85f)), Is.True);
            Assert.That(gb.AddPart(PartIds.MicroRearAxle, new Vector3(0f, 0f, -0.85f)), Is.True);
            float half = PartCatalog.Get(PartIds.MicroFrontAxle).axle.track * 0.5f;
            Assert.That(gb.AddPart(PartIds.MicroWheel, new Vector3(half, 0f, 0.85f)), Is.True);
            Assert.That(gb.CurrentBlueprint.parts.Count(p => p.part == PartIds.MicroWheel), Is.EqualTo(2), "mirror put the other wheel on");
            Assert.That(gb.AddPart(PartIds.MicroWheel, new Vector3(half, 0f, -0.85f)), Is.True);
            Assert.That(VehicleFactory.RunsOnDolly(gb.CurrentBlueprint), Is.False, "off the dolly once its own wheels are on");
            Assert.That(gb.CurrentBlueprint.parts.Any(p => PartIds.IsDolly(p.part)), Is.False);
            Assert.That(gb.AddPart(PartIds.BucketSeat, new Vector3(0f, y + 0.021f, -0.25f)), Is.True);
            Assert.That(gb.AddPart(PartIds.MicroEngine, new Vector3(0f, y + 0.021f, -1.25f)), Is.True);
            Assert.That(gb.CurrentBlueprint.parts.Any(p => p.part == PartIds.Driveshaft), Is.True, "the driveshaft routes itself");
            Debug.Log("[Draw] parts: " + string.Join(", ", gb.CurrentBlueprint.parts.Select(p => p.part)));
            Debug.Log($"[Draw] built: {stand.mass:0} kg, displayed as {stand.displayName}");

            // Undo takes the engine off and puts it back in the bin; redo puts it back on.
            int engines = PartsBin.Count(PartIds.MicroEngine);
            gb.Undo();
            Assert.That(PartsBin.Count(PartIds.MicroEngine), Is.EqualTo(engines + 1));
            gb.Redo();
            Assert.That(PartsBin.Count(PartIds.MicroEngine), Is.EqualTo(engines));

            // Taking a tube off gives its steel back.
            float before = MaterialStock.Kg(MatKind.Steel);
            int hoop = gb.CurrentBlueprint.parts.FindLastIndex(p => p.IsTube);
            Assert.That(gb.RemoveAt(hoop), Is.True);
            Assert.That(MaterialStock.Kg(MatKind.Steel), Is.GreaterThan(before));

            // Drive it off the stand.
            Assert.That(gb.TestDrive(), Is.True);
            yield return null;
            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            for (float t = 0f; t < 1f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
            var input = InputReader.Instance;
            input.Scripted = true;
            stand.hasDriver = true;
            Vector3 start = stand.transform.position;
            input.ScriptThrottle = 0.8f;
            for (float t = 0f; t < 5f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
            input.ScriptThrottle = 0f;
            float driven = Vector3.Distance(start, stand.transform.position);
            Debug.Log($"[Draw] drove {driven:0.0} m, {stand.SpeedKmh:0} km/h, tilt {Vector3.Angle(stand.transform.up, Vector3.up):0}");
            Assert.That(driven, Is.GreaterThan(8f), "it drives");
            Assert.That(Vector3.Angle(stand.transform.up, Vector3.up), Is.LessThan(30f), "on its wheels");
            Vector3 cp = stand.transform.TransformPoint(new Vector3(-3.2f, 1.8f, 3.2f));
            cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(stand.transform.position + Vector3.up * 0.6f - cp));
            yield return ScrapBuildShot.Take(cam, "draw_buggy");

            // Hop out while it's still rolling, then again once it's parked: it must stay put, not fly off.
            var rb = stand.GetComponent<Rigidbody>();
            for (int pass = 0; pass < 2; pass++)
            {
                stand.hasDriver = true;
                input.ScriptThrottle = 0.6f;
                for (float t = 0f; t < 2f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                input.ScriptThrottle = 0f;
                if (pass == 1)
                {
                    input.ScriptBrake = 1f;   // not too long: held brake when stopped means reverse
                    for (float t = 0f; t < 1.2f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                    input.ScriptBrake = 0f;
                    for (float t = 0f; t < 1.5f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                }
                float speedAtExit = rb.linearVelocity.magnitude;
                stand.hasDriver = false;
                float maxV = 0f, maxW = 0f, maxUp = 0f;
                Vector3 at = stand.transform.position;
                for (float t = 0f; t < 5f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    if (t > 0.5f || pass == 1) maxV = Mathf.Max(maxV, rb.linearVelocity.magnitude);
                    maxW = Mathf.Max(maxW, rb.angularVelocity.magnitude);
                    maxUp = Mathf.Max(maxUp, rb.linearVelocity.y);
                }
                float moved = Vector3.Distance(at, stand.transform.position);
                Debug.Log($"[Draw] got out {(pass == 0 ? "rolling" : "parked")} at {speedAtExit:0.0} m/s: max speed after {maxV:0.00} m/s, max spin {maxW:0.00} rad/s, max rise {maxUp:0.00} m/s, moved {moved:0.0} m, tilt {Vector3.Angle(stand.transform.up, Vector3.up):0}");
                Assert.That(maxUp, Is.LessThan(1.5f), "nothing throws it upward");
                Assert.That(maxW, Is.LessThan(3f), "it doesn't spin");
                if (pass == 1) Assert.That(moved, Is.LessThan(0.5f), "parked, it stays put");
                Assert.That(Vector3.Angle(stand.transform.up, Vector3.up), Is.LessThan(30f), "still on its wheels");
            }
            input.Scripted = false;
        }
    }

    public class DrawBuildExitTest
    {
        /// <summary>
        /// Kyle's bug: a drawn buggy drove fine, then got flung off when he hopped out. Get out of a built buggy right
        /// where the test drive starts (beside the lift posts and walls) and after a drive: it must stay put, and you
        /// must land clear of it.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator HopOutOfADrawnBuggy()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true;
            PartsBin.ResetToStarter();
            MaterialStock.Reset();
            MaterialStock.Add(MatKind.Steel, 60f);
            yield return SceneManager.LoadSceneAsync("Sandbox");
            for (int i = 0; i < 5; i++) yield return null;
            var sw = VehicleSwitcher.Instance;
            Assert.That(sw, Is.Not.Null);
            if (sw.Current != null) sw.GetOut();
            yield return null;
            var stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
            GarageBuilder.EnsureExists();
            var gb = GarageBuilder.Instance;
            gb.OpenOn(null, stand);
            yield return null;
            float y = GarageBuilder.RailY;
            gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f));
            foreach (float z in new[] { -1.25f, -0.25f, 1.25f }) gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z));
            gb.DrawTube(new Vector3(0.5f, y, -0.5f), new Vector3(0.4f, 1.6f, -0.6f));
            gb.DrawTube(new Vector3(-0.4f, 1.6f, -0.6f), new Vector3(0.4f, 1.6f, -0.6f));
            gb.AddPart(PartIds.MicroFrontAxle, new Vector3(0f, 0f, 0.85f));
            gb.AddPart(PartIds.MicroRearAxle, new Vector3(0f, 0f, -0.85f));
            float half = PartCatalog.Get(PartIds.MicroFrontAxle).axle.track * 0.5f;
            gb.AddPart(PartIds.MicroWheel, new Vector3(half, 0f, 0.85f));
            gb.AddPart(PartIds.MicroWheel, new Vector3(half, 0f, -0.85f));
            gb.AddPart(PartIds.BucketSeat, new Vector3(0f, y + 0.021f, -0.25f));
            gb.AddPart(PartIds.MicroEngine, new Vector3(0f, y + 0.021f, -1.25f));
            Assert.That(gb.TestDrive(), Is.True);
            for (float t = 0f; t < 1.5f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
            Assert.That(sw.Current, Is.EqualTo(stand), "you're driving it");
            var rb = stand.GetComponent<Rigidbody>();
            var input = InputReader.Instance;
            input.Scripted = true;

            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    // Drive out of the bay, stop, and hop out in the open.
                    sw.EnterVehicle(stand);
                    input.ScriptThrottle = 0.5f;
                    for (float t = 0f; t < 3f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                    input.ScriptThrottle = 0f; input.ScriptBrake = 1f;
                    for (float t = 0f; t < 1.5f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                    input.ScriptBrake = 0f;
                    for (float t = 0f; t < 1f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                }
                Vector3 at = stand.transform.position;
                sw.GetOut();
                Bounds vb = VehicleSwitcher.VehicleBounds(stand);
                var pc = sw.player.GetComponent<Collider>();
                Physics.SyncTransforms();
                bool inside = vb.Intersects(pc.bounds);
                float maxV = 0f, maxW = 0f;
                for (float t = 0f; t < 4f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    maxV = Mathf.Max(maxV, rb.linearVelocity.magnitude);
                    maxW = Mathf.Max(maxW, rb.angularVelocity.magnitude);
                }
                float moved = Vector3.Distance(at, stand.transform.position);
                Debug.Log($"[Exit] {(pass == 0 ? "in the bay" : "in the open")}: player at {sw.player.transform.position}, overlapping the buggy {inside}; buggy max speed {maxV:0.00} m/s, spin {maxW:0.00}, moved {moved:0.00} m");
                Assert.That(inside, Is.False, "you land clear of the buggy");
                Assert.That(maxV, Is.LessThan(1.5f), "it doesn't get shoved");
                Assert.That(maxW, Is.LessThan(1.5f), "it doesn't get spun");
                Assert.That(moved, Is.LessThan(0.5f), "it stays where you left it");
            }
            input.Scripted = false;
            VehicleSwitcher.AutoSetup = false;
        }
    }

    public static class ScrapBuildShot
    {
        public static IEnumerator Take(Camera cam, string name)
        {
            for (int i = 0; i < 6; i++) yield return null;
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../../logs/shots"));
            System.IO.Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex); rt.Release();
        }
    }
}
