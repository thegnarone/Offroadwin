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
    /// Kyle's playtest build: a wide timber U frame, rod axles, wooden and rubber wheels, a seat and the pump engine,
    /// put on by hand at the yard stand. It must stay above ground and drive.
    /// </summary>
    public class FreeformBuildTest
    {
        static IEnumerator Fixed(float s) { for (float t = 0f; t < s; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate(); }
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        [UnityTest, Timeout(600000)]
        public IEnumerator TimberBuggyByHandStaysUpAndDrives()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true; VehicleSwitcher.ScratchStart = true;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null; yield return null;
            var input = InputReader.Instance; input.Scripted = true;
            try
            {
                yield return Fixed(1f);
                var t = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
                MaterialStock.Add(MatKind.Timber, 60f); MaterialStock.Add(MatKind.Steel, 60f);
                float y = GarageBuilder.RailY;
                void Beam(Vector3 a, Vector3 b) => LiveBuild.Ask(t, new BuildOp { kind = BuildOp.Kind.Beam, part = new PartPlacement(PartIds.Tube, a, 1f) { end = b, size = 0.08f, material = TubeSizes.Timber } }, null);
                void Add(string id, Vector3 at) => LiveBuild.Ask(t, new BuildOp { kind = BuildOp.Kind.Add, part = new PartPlacement(id, at, 0.8f) }, null);
                Bp(t, "start");
                Beam(V(-0.6f, y, -1.3f), V(-0.6f, y, 1.3f)); yield return null;
                Beam(V(0.6f, y, -1.3f), V(0.6f, y, 1.3f)); yield return null;
                Beam(V(-0.6f, y, -1.3f), V(0.6f, y, -1.3f)); yield return null;
                Assert.That(BuildGuide.Advice(t.GetComponent<VehicleAssembly>().Blueprint), Does.Contain("open"), "a U frame gets a tip");
                Beam(V(-0.6f, y, 1.3f), V(0.6f, y, 1.3f)); yield return null;
                Assert.That(BuildGuide.Advice(t.GetComponent<VehicleAssembly>().Blueprint), Is.Null, "closed: no tip");
                Bp(t, "frame");
                Add(PartIds.RodFrontAxle, V(0f, 0f, 0.9f)); yield return null;
                Add(PartIds.RodRearAxle, V(0f, 0f, -0.9f)); yield return null;
                float half = PartCatalog.Get(PartIds.RodFrontAxle).axle.track * 0.5f;
                Add(PartIds.WheelWood, V(-half, 0f, -0.9f)); yield return null; Add(PartIds.MicroWheel, V(-half, 0f, 0.9f)); yield return null;
                Add(PartIds.WheelWood, V(half, 0f, -0.9f)); yield return null;
                yield return Fixed(1.5f);
                Assert.That(VehicleFactory.RunsOnDolly(Bp(t, "three wheels")), Is.True, "three wheels: still held up");
                float g3 = Offroad.Terrain.DeformableTerrain.HeightAt(t.transform.position);
                float low = t.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.GetComponentInParent<VehiclePart>() != null && r.GetComponentInParent<VehiclePart>().partId == PartIds.WheelWood).Min(r => r.bounds.min.y);
                Debug.Log($"[Free] three wheels on: lowest wooden wheel {low - g3:+0.00;-0.00} m from the ground");
                Assert.That(low, Is.GreaterThan(g3 - 0.03f), "the wheels it carries don't sink into the ground");
                Assert.That(low, Is.LessThan(g3 + 0.15f), "nor hang high, to drop when the last one goes on");
                Add(PartIds.MicroWheel, V(half, 0f, 0.9f)); yield return null;
                Bp(t, "wheels");
                Add(PartIds.PlankSeat, V(0f, y + 0.041f, -1.3f)); yield return null;
                Add(PartIds.PumpEngine, V(0f, y + 0.041f, 1.3f)); yield return null;
                yield return Fixed(1f);
                var bp = Bp(t, "done");
                Debug.Log($"[Free] still needs: {BuildGuide.StillNeeds(bp)}; loose {string.Join(", ", Joinery.Loose(bp).Select(p => p.part))}; dolly {VehicleFactory.HasDolly(bp)}");
                FuelSystem.Needed = false;
                var cam = Camera.main;
                if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
                Vector3 cp = t.transform.TransformPoint(new Vector3(-2.4f, 1.5f, 2.2f));
                cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(t.transform.position + Vector3.up * 0.35f - cp));
                yield return ScrapBuildShot.Take(cam, "free_timber_buggy");
                yield return Fixed(1f);
                Vector3 from = t.transform.position;
                Quaternion fromRot = t.transform.rotation;
                VehicleSwitcher.Instance.EnterVehicle(t);
                input.ScriptThrottle = 1f;
                for (int i = 0; i < 8; i++)
                {
                    yield return Fixed(0.5f);
                    float ground = Offroad.Terrain.DeformableTerrain.At(t.transform.position) != null ? Offroad.Terrain.DeformableTerrain.HeightAt(t.transform.position) : float.NaN;
                    var ws = t.GetComponentsInChildren<RaycastWheel>();
                    if (i < 2) foreach (var w in ws) { bool hit = Physics.Raycast(w.transform.position + Vector3.up * 0.01f, -w.transform.up, out var rh, w.travel + w.radius + 0.5f); Debug.Log($"[Free]   wheel {w.name} at {w.transform.position} r {w.radius:0.00} travel {w.travel:0.00} spring {w.springRate:0} grounded {w.Grounded} ext {w.Extension:0.00} first hit {(hit ? rh.collider.name + " " + rh.distance.ToString("0.00") + " body " + (rh.rigidbody == t.Body) : "none")}"); }
                    Debug.Log($"[Free] {i * 0.5f + 0.5f:0.0}s at {t.transform.position} ground {ground:0.00} speed {t.SpeedKmh:0} grounded {ws.Count(w => w.Grounded)}/{ws.Length}");
                }
                input.ScriptThrottle = 0f;
                float groundEnd = Offroad.Terrain.DeformableTerrain.HeightAt(t.transform.position);
                Debug.Log($"[Free] drove {Vector3.Distance(from, t.transform.position):0.0} m, {t.mass:0} kg");
                Assert.That(t.transform.position.y, Is.GreaterThan(groundEnd - 0.1f), "stays above ground");
                Assert.That(Vector3.Distance(from, t.transform.position), Is.GreaterThan(5f), "drives");
                // Weave left and right: it turns, keeps its wheels on the ground and never kicks or nose-dives.
                // (Steering a rod-axle build once measured its wheelbase as 0 by 0, steered NaN, and bounced about.)
                input.ScriptBrake = 1f; yield return Fixed(1f); input.ScriptBrake = 0f;
                t.Body.position = from + Vector3.up * 0.05f; t.Body.rotation = fromRot; t.transform.SetPositionAndRotation(from + Vector3.up * 0.05f, fromRot);   // back to open ground, away from the wall
                t.Body.linearVelocity = t.Body.angularVelocity = Vector3.zero;
                yield return Fixed(1f);
                int kicks = 0;
                void Kick(string msg, string st, LogType ty) { if (msg.Contains("physics kick")) kicks++; }
                Application.logMessageReceived += Kick;
                try
                {
                    float yaw0 = t.transform.eulerAngles.y, turned = 0f, lowest = float.MaxValue, worstSpin = 0f, worstUp = 0f; int leastGrounded = 4; bool nan = false;
                    var wheels = t.GetComponentsInChildren<RaycastWheel>();
                    input.ScriptThrottle = 0.6f;
                    for (float s = 0f; s < 6f; s += Time.fixedDeltaTime)
                    {
                        input.ScriptSteer = Mathf.Repeat(s, 2f) < 1f ? 1f : -1f;
                        yield return new WaitForFixedUpdate();
                        if (s < 0.5f) continue;
                        turned = Mathf.Max(turned, Mathf.Abs(Mathf.DeltaAngle(yaw0, t.transform.eulerAngles.y)));
                        lowest = Mathf.Min(lowest, t.transform.position.y - Offroad.Terrain.DeformableTerrain.HeightAt(t.transform.position));
                        worstSpin = Mathf.Max(worstSpin, new Vector2(t.Body.angularVelocity.x, t.Body.angularVelocity.z).magnitude);
                        worstUp = Mathf.Max(worstUp, Mathf.Abs(t.Body.linearVelocity.y));
                        leastGrounded = Mathf.Min(leastGrounded, wheels.Count(w => w.Grounded));
                        nan |= wheels.Any(w => !float.IsFinite(w.SteerAngle));
                    }
                    input.ScriptThrottle = 0f; input.ScriptSteer = 0f;
                    Debug.Log($"[Free] weave: turned up to {turned:0} degrees, lowest {lowest:+0.00;-0.00} m over the ground, worst roll/pitch spin {worstSpin:0.0} rad/s, worst up/down {worstUp:0.0} m/s, fewest wheels down {leastGrounded}, kicks {kicks}, NaN {nan}");
                    Assert.That(nan, Is.False, "steering angles stay real numbers");
                    Assert.That(kicks, Is.EqualTo(0), "no physics kicks while steering");
                    Assert.That(turned, Is.GreaterThan(15f), "steering turns it");
                    Assert.That(worstUp, Is.LessThan(2.5f), "no bouncing");
                    Assert.That(lowest, Is.GreaterThan(-0.1f), "it doesn't sink while steering");
                }
                finally { Application.logMessageReceived -= Kick; }
                // A stray beam that touches nothing: it glows red and says so.
                input.ScriptBrake = 1f; yield return Fixed(1.5f); input.ScriptBrake = 0f;
                VehicleSwitcher.Instance.GetOut();
                yield return Fixed(0.5f);
                VehicleSwitcher.Instance.player.Teleport(t.transform.TransformPoint(new Vector3(-2.5f, 0f, 0f)), 90f);
                Beam(V(-0.3f, y + 0.5f, -0.4f), V(0.3f, y + 0.5f, -0.4f));
                yield return Fixed(0.8f);
                Debug.Log($"[Free] loose now: {string.Join(", ", LooseShow.Showing.Select(p => p.partId))}");
                Assert.That(LooseShow.Showing.Count, Is.EqualTo(1), "the stray beam shows as loose");
                cp = t.transform.TransformPoint(new Vector3(-2.4f, 1.6f, 1.6f));
                cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(t.transform.position + Vector3.up * 0.6f - cp));
                yield return ScrapBuildShot.Take(cam, "free_loose_beam");
            }
            finally
            {
                input.ScriptThrottle = input.ScriptBrake = 0f; input.Scripted = false;
                VehicleSwitcher.ScratchStart = false; VehicleSwitcher.AutoSetup = false; VehicleSwitcher.Busy = false; FuelSystem.Needed = false;
            }
        }

        static Blueprint Bp(PickupTruck t, string when)
        {
            var bp = t.GetComponent<VehicleAssembly>().Blueprint;
            Debug.Log($"[Free] {when}: " + string.Join(", ", bp.parts.Select(p => p.part)));
            return bp;
        }
    }
}
