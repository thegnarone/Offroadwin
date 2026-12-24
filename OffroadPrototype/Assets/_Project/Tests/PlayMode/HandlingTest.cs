using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Building;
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
    /// How the first makeshift buggy handles on the flat skid pad: full-lock turns both ways, a weave at its top speed,
    /// and a hard stop. Logs turning circle, lean, wheels in the air and sideways slide, so the feel can be tuned with
    /// numbers; asserts only that it never tips, spins out or launches.
    /// </summary>
    public class HandlingTest
    {
        PickupTruck car;
        InputReader input;

        [UnityTest, Timeout(600000)]
        public IEnumerator MakeshiftBuggyHandles()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter();
            MaterialStock.Reset();
            MaterialStock.Add(MatKind.Steel, 60f);
            FuelSystem.Needed = false; VehicleSwitcher.ScratchStart = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            StarterTrucks.EnsureTrailers();
            car = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
            GarageBuilder.EnsureExists();
            var gb = GarageBuilder.Instance;
            gb.OpenOn(null, car);
            yield return null;
            float y = GarageBuilder.RailY;
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f)), Is.True);
            foreach (float z in new[] { -1.25f, -0.25f, 1.25f }) Assert.That(gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)), Is.True);
            PartsBin.Put(PartIds.RodFrontAxle, 1f); PartsBin.Put(PartIds.RodRearAxle, 1f);
            for (int i = 0; i < 4; i++) PartsBin.Put(PartIds.WheelWood, 1f);
            PartsBin.Put(PartIds.PlankSeat, 1f); PartsBin.Put(PartIds.PumpEngine, 0.9f);
            Assert.That(gb.AddPart(PartIds.RodFrontAxle, new Vector3(0f, 0f, 0.85f)), Is.True);
            Assert.That(gb.AddPart(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.85f)), Is.True);
            float half = PartCatalog.Get(PartIds.RodFrontAxle).axle.track * 0.5f;
            Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(half, 0f, 0.85f)), Is.True);
            Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(half, 0f, -0.85f)), Is.True);
            Assert.That(gb.AddPart(PartIds.PlankSeat, new Vector3(0f, y + 0.021f, -0.25f)), Is.True);
            Assert.That(gb.AddPart(PartIds.PumpEngine, new Vector3(0f, y + 0.021f, -1.25f)), Is.True);
            Assert.That(gb.TestDrive(), Is.True);
            yield return null;
            var cam = Camera.main;
            if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
            input = InputReader.Instance;
            input.Scripted = true;
            car.hasDriver = true;
            Vector3 pad = new Vector3(SandboxLayout.SkidX, 0f, SandboxLayout.SkidZ);
            try
            {
                foreach (float side in new[] { 1f, -1f })
                {
                    car.SetDown(pad + new Vector3(0f, SandboxLayout.Base, -20f), Quaternion.identity);
                    yield return Fixed(1f);
                    yield return Run($"full lock {(side > 0 ? "right" : "left")}", 10f, t => side, 9f);
                }
                car.SetDown(pad + new Vector3(0f, SandboxLayout.Base, -40f), Quaternion.identity);
                yield return Fixed(1f);
                yield return Run("weave at top speed", 99f, t => t < 3f ? 0f : Mathf.Sin((t - 3f) * 2.4f) * 0.8f, 11f);
                // A hard stop from top speed.
                float v0 = car.SpeedKmh; Vector3 at = car.transform.position; float stopT = 0f; float pitch = 0f;
                input.ScriptThrottle = 0f; input.ScriptBrake = 1f; input.ScriptSteer = 0f;
                while (car.SpeedKmh > 0.5f && stopT < 8f) { yield return new WaitForFixedUpdate(); stopT += Time.fixedDeltaTime; pitch = Mathf.Max(pitch, Mathf.Abs(Mathf.DeltaAngle(0f, car.transform.eulerAngles.x))); }
                input.ScriptBrake = 0f;
                Debug.Log($"[Handling] hard stop from {v0:0} km/h: {Vector3.Distance(at, car.transform.position):0.0} m in {stopT:0.0} s, nose dip {pitch:0} deg");
            }
            finally { input.ScriptThrottle = 0f; input.ScriptSteer = 0f; input.ScriptBrake = 0f; input.Scripted = false; }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator MicroTruckHandlesForComparison()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            FuelSystem.Needed = false; VehicleSwitcher.ScratchStart = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            Vector3 pad = new Vector3(SandboxLayout.SkidX, SandboxLayout.Base, SandboxLayout.SkidZ);
            car = VehicleFactory.Build(Blueprints.MicroTruck("Stand 9", "Test micro"), pad + new Vector3(0f, 0.5f, -20f), Quaternion.identity, seed: 4);
            yield return null;
            input = InputReader.Instance; input.Scripted = true; car.hasDriver = true;
            try
            {
                car.SetDown(pad + new Vector3(0f, 0f, -20f), Quaternion.identity);
                yield return Fixed(1f);
                yield return Run("micro full lock right", 10f, t => 1f, 9f);
            }
            finally { input.ScriptThrottle = 0f; input.ScriptSteer = 0f; input.Scripted = false; }
        }

        /// <summary>Drive with this steering for this long, holding near a speed, and log how it went.</summary>
        IEnumerator Run(string label, float kmh, System.Func<float, float> steer, float seconds)
        {
            var rb = car.Body;
            var air = new float[car.Wheels.Length];
            bool loggedAir = false;
            float maxRoll = 0f, airTime = 0f, maxSlide = 0f, maxUp = 0f, top = 0f, yawRate = 0f; int n = 0;
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime)
            {
                input.ScriptSteer = steer(t);
                input.ScriptThrottle = car.SpeedKmh < kmh ? 1f : 0.1f;
                yield return new WaitForFixedUpdate();
                if (t < 2f) continue;   // getting going
                float roll = Mathf.Abs(Mathf.DeltaAngle(0f, car.transform.eulerAngles.z));
                maxRoll = Mathf.Max(maxRoll, roll);
                if (car.Wheels.Any(w => !w.Grounded)) airTime += Time.fixedDeltaTime;
                for (int i = 0; i < air.Length; i++) if (!car.Wheels[i].Grounded) air[i] += Time.fixedDeltaTime;
                if (!car.Wheels[0].Grounded && !loggedAir) { loggedAir = true; var w0 = car.Wheels[0]; Debug.Log($"[Handling] {label}: {w0.name} left the ground at t {t:0.00}: pitch {Mathf.DeltaAngle(0f, car.transform.eulerAngles.x):0.0}, roll {Mathf.DeltaAngle(0f, car.transform.eulerAngles.z):0.0}, throttle {input.ScriptThrottle}, wheel height over ground {w0.transform.position.y - car.transform.position.y:0.000}, loads " + string.Join("/", car.Wheels.Select(w => w.Load.ToString("0"))) + ", sink " + string.Join("/", car.Wheels.Select(w => (w.Sinkage * 100f).ToString("0.0"))) + " cm, surface " + car.Wheels[1].Surface); }
                Vector3 v = rb.linearVelocity;
                float fwd = Vector3.Dot(v, car.transform.forward), sideV = Vector3.Dot(v, car.transform.right);
                if (Mathf.Abs(fwd) > 1f) maxSlide = Mathf.Max(maxSlide, Mathf.Abs(Mathf.Atan2(sideV, Mathf.Abs(fwd)) * Mathf.Rad2Deg));
                maxUp = Mathf.Max(maxUp, v.y);
                top = Mathf.Max(top, car.SpeedKmh);
                yawRate += Mathf.Abs(rb.angularVelocity.y) * Mathf.Rad2Deg; n++;
                min = Vector3.Min(min, car.transform.position); max = Vector3.Max(max, car.transform.position);
            }
            float across = Mathf.Max(max.x - min.x, max.z - min.z);
            Debug.Log($"[Handling] {label}: top {top:0} km/h, circle about {across:0.0} m across, turning {yawRate / Mathf.Max(1, n):0} deg/s, lean up to {maxRoll:0} deg, slide up to {maxSlide:0} deg, a wheel off the ground {airTime:0.0} s, up to {maxUp:0.0} m/s upward");
            Debug.Log($"[Handling] {label}: each wheel in the air: " + string.Join(", ", car.Wheels.Select((w, i) => $"{w.name} {air[i]:0.00} s (travel {w.travel:0.000}, rate {w.springRate:0}, rebound {w.reboundDamping:0})")));
            Assert.That(maxRoll, Is.LessThan(35f), label + ": it doesn't tip over");
            Assert.That(maxSlide, Is.LessThan(60f), label + ": it doesn't spin out");
            Assert.That(maxUp, Is.LessThan(2f), label + ": it doesn't launch itself");
            Assert.That(airTime, Is.LessThan(0.4f), label + ": its wheels stay on flat ground");
        }

        static IEnumerator Fixed(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }
    }
}
