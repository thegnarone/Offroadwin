using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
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
    /// The micro truck built from its parts: it adds up to a sensible weight, sits level on its
    /// springs, drives, and its visible suspension follows the wheels. Saves pictures to logs/shots.
    /// </summary>
    public class MicroTruckTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator MicroTruckFromParts()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;

            // The blueprint survives a trip through JSON (how it will be saved and sent to other players).
            var bp = Blueprints.MicroTruck();
            var again = Blueprint.FromJson(bp.ToJson());
            Assert.That(again.parts.Count, Is.EqualTo(bp.parts.Count));
            Assert.That(again.parts[7].part, Is.EqualTo(bp.parts[7].part));
            Debug.Log($"[Micro] blueprint is {bp.ToJson().Length} bytes of JSON");

            var spot = MapPoints.Teleports.First(p => p.name == "Pavement");
            var truck = VehicleFactory.Build(bp, spot.position + Vector3.up * 0.4f, Quaternion.Euler(0f, spot.yaw, 0f), seed: 1);
            Assert.That(truck, Is.Not.Null);
            truck.TeleportTo(spot.position, spot.yaw);
            truck.hasDriver = true;
            var rig = truck.GetComponent<SuspensionRig>();
            var asm = truck.GetComponent<VehicleAssembly>();
            Assert.That(asm.parts.Count, Is.EqualTo(bp.parts.Count));
            Assert.That(truck.mass, Is.InRange(650f, 900f), "a micro truck with its driver weighs 650 to 900 kg");
            foreach (var p in asm.parts) Assert.That(p.condition, Is.InRange(0f, 1f));
            Debug.Log($"[Micro] {truck.mass:0} kg, balance at {truck.centerOfMass}, inertia {truck.inertia}, parts: " +
                      string.Join(", ", asm.parts.Select(p => $"{p.Spec.name} {p.condition * 100f:0}%")));

            yield return Fixed(3f);
            var w = truck.Wheels;
            string Corners() => string.Join("  ", w.Select(x => $"{x.name} load {x.Load:0} N ext {x.Extension * 100f:0} cm"));
            Debug.Log($"[Micro] parked: {Corners()}, pitch {Pitch(truck):0.0}°, roll {Roll(truck):0.0}°");
            Assert.That(w.All(x => x.Grounded), Is.True, "all four wheels on the ground");
            Assert.That(Mathf.Abs(Pitch(truck)), Is.LessThan(3f), "sits level front to back");
            Assert.That(Mathf.Abs(Roll(truck)), Is.LessThan(2f), "sits level side to side");
            foreach (var x in w)
                Assert.That(x.Extension, Is.InRange(0.02f, x.travel - 0.02f), $"{x.name} rests on its spring, not on a stop");

            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            Shot(cam, truck, new Vector3(-3.6f, 0.7f, 0.2f), "micro_side");
            Shot(cam, truck, new Vector3(-3.2f, 1.9f, 4.2f), "micro_front_quarter");
            Shot(cam, truck, new Vector3(2.6f, 1.6f, -4.6f), "micro_rear_quarter");
            Shot(cam, truck, new Vector3(-1.7f, 0.3f, 2.3f), "micro_front_suspension", new Vector3(-0.4f, 0.35f, 0.95f));
            Shot(cam, truck, new Vector3(-1.2f, 0.3f, -3.2f), "micro_rear_suspension", new Vector3(0f, 0.35f, -0.95f));

            // Push one corner down and let go: the spring you can see must squash and stretch.
            float minLen = float.MaxValue, maxLen = 0f;
            for (int i = 0; i < 60; i++)
            {
                if (i < 15) truck.Body.AddForceAtPosition(-truck.transform.up * 9000f, truck.frontLeft.transform.position);
                yield return new WaitForFixedUpdate();
                yield return null;
                minLen = Mathf.Min(minLen, rig.FrontSpringLength);
                maxLen = Mathf.Max(maxLen, rig.FrontSpringLength);
            }
            Debug.Log($"[Micro] front-left spring moved between {minLen * 100f:0.0} and {maxLen * 100f:0.0} cm");
            Assert.That(maxLen - minLen, Is.GreaterThan(0.03f), "the visible spring follows the wheel");

            // Drive: 4H, flat out for 12 s.
            yield return Fixed(2f);
            var input = InputReader.Instance;
            input.Scripted = true;
            truck.driveMode = DriveMode.FourHigh;
            float top = 0f, t50 = -1f;
            Vector3 start = truck.transform.position;
            float nextLog = 2f;
            for (float t = 0f; t < 20f; t += Time.fixedDeltaTime)
            {
                input.ScriptThrottle = 1f;
                input.ScriptSteer = 0f;
                yield return new WaitForFixedUpdate();
                if (t >= nextLog) { nextLog += 2f; Debug.Log($"[Micro] t={t:0} s {truck.SpeedKmh:0} km/h gear {truck.Gear} {truck.EngineRpm:0} rpm engine {truck.EngineTorqueOut:0} Nm wheels {truck.WheelTorqueOut:0} Nm slope {Vector3.SignedAngle(Vector3.ProjectOnPlane(truck.transform.forward, Vector3.up), truck.transform.forward, truck.transform.right):0.0}"); }
                top = Mathf.Max(top, truck.SpeedKmh);
                if (t50 < 0f && truck.SpeedKmh >= 50f) t50 = t;
            }
            input.ScriptThrottle = 0f;
            Shot(cam, truck, new Vector3(-4.5f, 1.2f, 1.5f), "micro_driving");
            Debug.Log($"[Micro] flat out: {top:0} km/h after 20 s, 0-50 in {(t50 < 0 ? "never" : t50.ToString("0.0") + " s")}, " +
                      $"went {Vector3.Distance(start, truck.transform.position):0} m, gear {truck.Gear}, {truck.EngineRpm:0} rpm, rear axle roll {rig.RearAxleRollDeg:0.0}°");
            Assert.That(top, Is.GreaterThan(35f), "it gets going");
            Assert.That(Vector3.Angle(truck.transform.up, Vector3.up), Is.LessThan(30f), "still on its wheels");
            input.ScriptBrake = 1f;
            yield return Fixed(3f);
            input.ScriptBrake = 0f;
            input.Scripted = false;
        }

        static float Pitch(PickupTruck t) => Vector3.SignedAngle(Vector3.ProjectOnPlane(t.transform.forward, Vector3.up), t.transform.forward, t.transform.right);
        static float Roll(PickupTruck t) => Vector3.SignedAngle(Vector3.ProjectOnPlane(t.transform.right, Vector3.up), t.transform.right, t.transform.forward);

        static IEnumerator Fixed(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }

        static void Shot(Camera cam, PickupTruck truck, Vector3 offset, string name, Vector3? look = null)
        {
            Transform t = truck.transform;
            cam.transform.position = t.TransformPoint(offset);
            cam.transform.LookAt(t.TransformPoint(look ?? new Vector3(0f, 0.6f, 0f)));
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
