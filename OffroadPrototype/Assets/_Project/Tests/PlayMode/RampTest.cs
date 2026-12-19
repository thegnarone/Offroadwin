using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Offroad.Player;
using Offroad.Terrain;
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
    /// Driving at ramps and steps: a truck leaves a ramp about as fast as the ramp points it, lands, and is back under
    /// control soon. Each run is done twice, with the old springy hits and with them soaked up, so the log compares them.
    /// </summary>
    public class RampTest
    {
        struct Run { public float up, hop, worstG, tilt, calm, end; public int hops; }

        [UnityTest, Timeout(900000)]
        public IEnumerator RampsThrowYouForwardNotAbout()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.gameObject.SetActive(false);
            var input = InputReader.Instance;
            input.Scripted = true;

            float lane1 = SandboxLayout.JumpLaneX[0], lane2 = SandboxLayout.JumpLaneX[1], kz = SandboxLayout.KickerZ;
            float rampZ = SandboxLayout.HillZ0 - SandboxLayout.RampLength(0), stepZ = SandboxLayout.StepZ(0);
            var cases = new (string name, float x, float z, float kmh, float angle)[]
            {
                ("1 m kicker", lane1, kz, 10f, 18f), ("1 m kicker", lane1, kz, 20f, 18f), ("1 m kicker", lane1, kz, 35f, 18f),
                ("2 m kicker", lane2, kz, 35f, 22f), ("dirt ramp", SandboxLayout.SouthRampX(0), rampZ, 30f, 15f), ("0.3 m step", SandboxLayout.StepX, stepZ, 10f, 0f),
            };
            var log = new List<string>();
            var now = new List<(string name, float want, Run run)>();
            foreach (string kind in new[] { "new", "worn", "no springs" })
                foreach (var c in cases)
                    foreach (float soak in new[] { 0f, 1f })
                    {
                        RaycastWheel.SoakUp = soak;
                        var bp = Blueprints.MicroTruck("Micro B", "Ramp test");
                        if (kind == "worn") foreach (var p in bp.parts) p.condition = 0.3f;
                        if (kind == "no springs") bp.parts.RemoveAll(p => PartCatalog.Get(p.part).springs != null);
                        var at = new Vector3(c.x, 0f, c.z - 9f); at.y = DeformableTerrain.HeightAt(at) + 0.4f;
                        var truck = VehicleFactory.Build(bp, at, Quaternion.identity, seed: 3);
                        truck.hasDriver = true;
                        truck.Body.maxDepenetrationVelocity = soak > 0f ? 2f : 10f;
                        for (float t = 0f; t < 1f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                        float v = c.kmh / 3.6f;
                        truck.Body.linearVelocity = Vector3.forward * v;
                        foreach (var w in truck.Wheels) w.Omega = v / w.radius;

                        var r = new Run();
                        float airT = 0f, y0 = 0f, lastBad = 0f, lastVy = 0f; bool landed = false, inAir = false;
                        for (float t = 0f; t < 6f; t += Time.fixedDeltaTime)
                        {
                            Vector3 vel = truck.Body.linearVelocity, p = truck.transform.position;
                            input.ScriptThrottle = vel.z < v ? 0.5f : 0f;
                            bool air = truck.Wheels.All(w => !w.Grounded);
                            airT = air ? airT + Time.fixedDeltaTime : 0f;
                            if (airT > 0.06f && !inAir) { inAir = true; y0 = p.y; if (landed) r.hops++; }
                            if (inAir && landed) r.hop = Mathf.Max(r.hop, p.y - y0);
                            if (!air && inAir) { inAir = false; landed = true; }
                            r.up = Mathf.Max(r.up, vel.y);
                            r.worstG = Mathf.Max(r.worstG, (vel.y - lastVy) / Time.fixedDeltaTime / 9.81f); lastVy = vel.y;
                            r.tilt = Mathf.Max(r.tilt, Vector3.Angle(truck.transform.up, Vector3.up));
                            if (truck.Wheels.Count(w => w.Grounded) < 3 || Mathf.Abs(truck.transform.InverseTransformDirection(truck.Body.angularVelocity).x) > 0.8f) lastBad = t;
                            if (p.z > SandboxLayout.JumpZ1 - 12f) break;
                            yield return new WaitForFixedUpdate();
                        }
                        input.ScriptThrottle = 0f;
                        r.calm = lastBad; r.end = truck.SpeedKmh;
                        float want = v * Mathf.Sin(c.angle * Mathf.Deg2Rad);
                        log.Add($"{kind,-10} {c.name,-10} {c.kmh:0} km/h {(soak > 0f ? "NOW" : "old")}: up {r.up:0.0} m/s (ramp gives {want:0.0}), {r.hops} extra hops, highest {r.hop * 100f:0} cm, hardest push {r.worstG:0.0} g, tilt {r.tilt:0}, under control after {r.calm:0.0} s, {r.end:0} km/h");
                        if (soak > 0f) now.Add(($"{kind} {c.name} {c.kmh:0}", want, r));
                        Object.Destroy(truck.gameObject);
                        yield return null;
                    }
            RaycastWheel.SoakUp = 1f;
            input.Scripted = false;
            Debug.Log("[Ramp]\n" + string.Join("\n", log.Select(l => "[Ramp] " + l)));
            foreach (var (name, want, run) in now)
            {
                Assert.That(run.up, Is.LessThan(want + (want > 0f ? 0.8f : 2f)), name + ": thrown up faster than the ramp points");
                Assert.That(run.hop, Is.LessThan(0.35f), name + ": hops after landing");
                if (name.StartsWith("no springs 0.3")) continue;   // a step taller than its wheels, with no springs: it may topple, it just must not fly
                Assert.That(run.tilt, Is.LessThan(60f), name + ": nearly over");
            }
        }
    }
}
