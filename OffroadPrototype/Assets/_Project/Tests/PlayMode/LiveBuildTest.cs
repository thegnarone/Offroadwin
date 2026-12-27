using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Building;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Terrain;
using Offroad.Tools;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using Offroad.Yard;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// Building a buggy in the junkyard garage with your hands and no menu: a length off the rack, rails and a crossbar,
    /// axles, wheels, seat, engine and tank carried over and bolted on, then off down the yard. Then the welder, taking
    /// things apart again, and what a knock does to something only tacked.
    /// </summary>
    public class LiveBuildTest
    {
        static IEnumerator Fixed(float s) { for (float t = 0f; t < s; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate(); }
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        Camera cam; OnFootPlayer me; InputReader input; PickupTruck t; SalvageHands hands;

        /// <summary>Stand on one side of the machine (its own left or right) and look at a spot on it.</summary>
        IEnumerator Face(Vector3 local, float side)
        {
            Vector3 w = t.transform.TransformPoint(local), outward = t.transform.TransformDirection(V(side, 0f, 0f));
            Vector3 feet = t.transform.TransformPoint(V(side * 1.75f, 0f, Mathf.Clamp(local.z, -1.6f, 1.6f)));
            feet.y = SandboxTown.Ground + 0.06f;
            me.Teleport(feet, Quaternion.LookRotation(-outward).eulerAngles.y);
            yield return Fixed(0.15f);
            Vector3 was = w; w = t.transform.TransformPoint(local); outward = t.transform.TransformDirection(V(side, 0f, 0f));
            if ((w - was).magnitude > 0.02f) Debug.Log($"[Live] the stand moved {w - was} to {t.transform.position} while you walked up");
            cam.transform.position = feet + outward * 1.3f + Vector3.up * 2.1f;
            cam.transform.LookAt(w);
            yield return null; yield return null;
        }

        IEnumerator Click() { input.ScriptPrimary = true; yield return null; yield return null; input.ScriptPrimary = false; yield return null; yield return null; }
        IEnumerator Hold(float s) { input.ScriptPrimary = true; for (float u = 0f; u < s; u += 0.25f) { yield return new WaitForSeconds(0.25f); Debug.Log($"[Hold] {u:0.00}: stand {t.transform.position:0.000} moving {t.Body.linearVelocity:0.00}, snapped {hands.BuildSnapped}, me {VehicleSwitcher.Instance?.player?.transform.position:0.00}"); } input.ScriptPrimary = false; yield return null; yield return null; }
        Blueprint Bp => t.GetComponent<VehicleAssembly>().Blueprint;
        int Tubes => Bp.parts.Count(p => p.IsTube);

        IEnumerator Beam(Vector3 a, Vector3 b, float side)
        {
            int before = Tubes;
            if (!hands.BeamStart.HasValue || (hands.BeamStart.Value - a).magnitude > 0.01f)
            {
                if (hands.BeamStart.HasValue) { input.ScriptSecondary = true; yield return null; yield return null; input.ScriptSecondary = false; yield return null; }
                yield return Face(a, side);
                Assert.That(hands.BeamSeen, Is.True, $"a beam can start at {a}");
                Assert.That((hands.BeamAt - a).magnitude, Is.LessThan(0.02f), $"aimed at {a}, got {hands.BeamAt}");
                yield return Click();
            }
            yield return Face(b, side);
            Assert.That(hands.BeamSeen, Is.True, $"a beam can end at {b}");
            Assert.That((hands.BeamAt - b).magnitude, Is.LessThan(0.02f), $"from {a} aimed at {b}, got {hands.BeamAt}");
            yield return Click();
            Assert.That(Tubes, Is.GreaterThan(before), $"beam {a} to {b} is on");
        }

        IEnumerator Bolt(string id, Vector3 at, float side, Vector3? look = null)
        {
            yield return Face(look ?? at, side);
            Debug.Log($"[Live] carrying {id} up; the stand is at {t.transform.position}");
            var lp = hands.Receive(id, 0.8f, default);
            yield return Fixed(0.2f);
            Assert.That(hands.Carrying, Is.EqualTo(lp));
            Assert.That(hands.BuildSnapped, Is.True, $"{id} shows where it goes");
            Assert.That(hands.SpotsShown, Is.GreaterThan(0), $"every place {id} can go lights up");
            Assert.That(hands.BuildWhy, Is.Null);
            int before = Bp.parts.Count(p => p.part == id);
            Debug.Log($"[Live] {id}: start bolting; the stand is at {t.transform.position}");
            yield return Hold(1.7f);
            if (Bp.parts.Count(p => p.part == id) == before) Debug.Log($"[Live] {id} not on: snapped {hands.BuildSnapped}, why {hands.BuildWhy}, carrying {hands.Carrying?.partId}, stand {t.transform.position}");
            Assert.That(Bp.parts.Count(p => p.part == id), Is.EqualTo(before + 1), $"{id} is bolted on");
            Assert.That(hands.Carrying, Is.Null, "and out of your hands");
            Debug.Log($"[Live] {id} on; the stand is at {t.transform.position}");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator BuildABuggyByHand()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true; VehicleSwitcher.ScratchStart = true;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null; yield return null;
            cam = Camera.main;
            if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
            input = InputReader.Instance; input.Scripted = true;
            me = VehicleSwitcher.Instance.player; hands = SalvageHands.Instance;
            try
            {
                yield return Fixed(1f);
                t = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
                for (int i = 0; i < 12; i++) { Debug.Log($"[Live] stand at {t.transform.position}, moving {t.Body.linearVelocity}"); yield return Fixed(0.25f); }
                Hotbar.Give(Tool.Wrench, true);
                MaterialStock.Add(MatKind.Steel, 80f - MaterialStock.Kg(MatKind.Steel));
                float steel = MaterialStock.Kg(MatKind.Steel);

                // ---- a length off the rack ----
                me.Teleport(LiveBuild.Rack + V(-1.4f, 0.06f, 0f), 90f);
                yield return Fixed(0.2f);
                cam.transform.position = LiveBuild.Rack + V(-3.2f, 2f, 0f); cam.transform.LookAt(LiveBuild.Rack + Vector3.up * 1.1f);
                yield return null; yield return null;
                yield return ScrapBuildShot.Take(cam, "live_1_rack");
                // The rack is a drop-off now (beams are drawn at the build stand); the by-hand beam still works from code.
                hands.TakeBeam();
                for (int i = 0; i < 10 && !hands.Beaming; i++) yield return null;
                Assert.That(hands.Beaming, Is.True, "a length in hand");
                hands.PickBeam(1, true);

                // ---- two rails at once (both sides is on), then two crossbars ----
                yield return Beam(V(-0.5f, 0.5f, -1.25f), V(-0.5f, 0.5f, 1.25f), -1f);
                Assert.That(Tubes, Is.EqualTo(2), "one each side");
                hands.PickBeam(1, false);
                yield return Beam(V(-0.5f, 0.5f, 1.25f), V(0.5f, 0.5f, 1.25f), -1f);
                yield return Beam(V(-0.5f, 0.5f, -1.25f), V(0.5f, 0.5f, -1.25f), -1f);
                yield return Beam(V(-0.5f, 0.5f, 0f), V(0.5f, 0.5f, 0f), -1f);
                yield return Face(V(0.25f, 0.5f, -0.5f), -1f);
                yield return ScrapBuildShot.Take(cam, "live_2_beam_ghost");
                float used = Bp.parts.Where(p => p.IsTube).Sum(p => p.TubeKg);
                Debug.Log($"[Live] {Tubes} beams, {used:0.00} kg; stock {steel:0.00} to {MaterialStock.Kg(MatKind.Steel):0.00}");
                Assert.That(steel - MaterialStock.Kg(MatKind.Steel), Is.EqualTo(used).Within(0.05f), "steel is paid for exactly");
                input.ScriptPressInteract(); yield return null; yield return null; yield return null;
                Assert.That(hands.Beaming, Is.False, "E puts it away");

                // ---- running gear ----
                yield return Face(V(-0.5f, 0.5f, 0.9f), -1f);
                var shown = hands.Receive(PartIds.MicroFrontAxle, 0.8f, default);
                yield return Fixed(0.2f);
                yield return ScrapBuildShot.Take(cam, "live_3_axle_ghost");
                shown.Consume(); yield return null; yield return null;
                yield return Bolt(PartIds.MicroFrontAxle, V(-0.5f, 0.5f, 0.9f), -1f);
                yield return Bolt(PartIds.MicroRearAxle, V(-0.5f, 0.5f, -0.9f), -1f);
                foreach (var hub in BuildRules.FreeHubs(Bp).ToList()) yield return Bolt(PartIds.MicroWheel, hub, Mathf.Sign(hub.x), hub + Vector3.up * 0.3f);
                Assert.That(VehicleFactory.RunsOnDolly(Bp), Is.False, "on its own wheels");
                yield return Fixed(1f);
                foreach (var l in LoosePart.All.ToList()) if ((l.Centre - t.transform.position).magnitude < 3f) Debug.Log($"[Live] loose by the stand: {l.name} at {l.Centre}");
                for (int i = 0; i < 12; i++) { Debug.Log($"[Live] on its wheels at {t.transform.position:0.000}, moving {t.Body.linearVelocity}, {t.mass:0} kg, loads {t.frontLeft.Load:0} {t.frontRight.Load:0} {t.rearLeft.Load:0} {t.rearRight.Load:0}, out {t.frontLeft.Extension:0.000}"); yield return Fixed(0.05f); }
                Assert.That(t.transform.up.y, Is.GreaterThan(0.98f)); Assert.That(t.Body.linearVelocity.magnitude, Is.LessThan(0.4f));

                // ---- and the rest ----
                yield return Bolt(PartIds.MicroEngine, V(0f, 0.5f, -1.25f), -1f);
                yield return Bolt(PartIds.BucketSeat, V(0f, 0.5f, 0f), -1f);
                yield return Bolt(PartIds.TankSmall, V(-0.5f, 0.5f, -0.5f), -1f);
                Assert.That(Bp.parts.Any(p => p.part == PartIds.Driveshaft), Is.True);
                Assert.That(BuildRules.Tacked(Bp), Is.GreaterThan(5));
                cam.transform.position = t.transform.TransformPoint(V(-2.6f, 1.9f, 2.4f)); cam.transform.LookAt(t.transform.position + Vector3.up * 0.5f);
                yield return null;
                yield return ScrapBuildShot.Take(cam, "live_4_built");

                // ---- take a wheel off and it goes back on the dolly; put it back ----
                var wheel = Bp.parts.First(p => p.part == PartIds.MicroWheel);
                yield return Face(wheel.position + Vector3.up * 0.3f, Mathf.Sign(wheel.position.x));
                Assert.That(hands.TakingOff, Is.Not.Null); Assert.That(hands.TakingOff.part, Is.EqualTo(PartIds.MicroWheel));
                yield return Hold(1.7f);
                Assert.That(hands.Carrying, Is.Not.Null, "the wheel is in your hands");
                Assert.That(hands.Carrying.partId, Is.EqualTo(PartIds.MicroWheel));
                Assert.That(hands.Carrying.condition, Is.EqualTo(0.8f).Within(0.02f), "as worn as it was");
                Assert.That(VehicleFactory.RunsOnDolly(Bp), Is.True);
                hands.Carrying.Consume(); yield return null; yield return null;
                yield return Bolt(PartIds.MicroWheel, wheel.position, Mathf.Sign(wheel.position.x), wheel.position + Vector3.up * 0.3f);

                // ---- a hard knock breaks the joint working hardest, but never the running gear or a bolt-on part ----
                var stress = t.GetComponent<TackStress>();
                int beams = Tubes, gear = Bp.parts.Count(p => !p.IsTube && !PartIds.IsDolly(p.part));
                Assert.That((t.transform.position - new Vector3(814.6f, t.transform.position.y, 541f)).magnitude, Is.LessThan(0.12f), "fitting parts doesn't shove it about");
                Assert.That(stress.ShakeOff(20f), Is.False, "a bump does nothing");
                var worst = Joinery.Weakest(Bp, 150f);
                Assert.That(worst, Is.Not.Null, "tacks give in a hard knock");
                Debug.Log($"[Live] weakest at 150 m/s2: {Joinery.Called(worst.Value.joint.kind)} {worst.Value.joint.a}-{worst.Value.joint.b}, {worst.Value.kg:0.0} kg on {worst.Value.strength:0} N, {worst.Value.falls.Count} would fall");
                Assert.That(stress.ShakeOff(150f), Is.True); yield return null;
                Assert.That(Bp.joints.Any(j => j.kind == JointKind.Broken) || Tubes < beams, Is.True, "a joint broke");
                Assert.That(Bp.parts.Count(p => !p.IsTube && !PartIds.IsDolly(p.part)), Is.EqualTo(gear), "running gear and parts stay");
                foreach (var b in LoosePart.All.Where(l => l.IsBundle && (l.Centre - t.transform.position).magnitude < 4f).ToList()) b.Vanish();

                // ---- the welder ----
                me.Teleport(LiveBuild.Welder + V(0f, 0.06f, -1.4f), 0f);
                yield return Fixed(0.2f);
                cam.transform.position = LiveBuild.Welder + V(0f, 2f, -3.2f); cam.transform.LookAt(LiveBuild.Welder + Vector3.up * 0.7f);
                yield return null; yield return null;
                yield return ScrapBuildShot.Take(cam, "live_5_welder");
                yield return Hold(4.6f);
                Assert.That(BuildRules.Tacked(Bp), Is.EqualTo(0), "welded, the broken joint too");
                Assert.That(Bp.joints.Any(j => j.kind == JointKind.Broken), Is.False);
                Assert.That(t.GetComponent<TackStress>().ShakeOff(150f), Is.False, "welded, the same knock breaks nothing");
                yield return Fixed(0.6f);
                Assert.That(Offroad.UI.FirstSteps.Instance.Now, Is.EqualTo(Offroad.UI.FirstSteps.Step.Fuel), "next on the to-do list");

                // ---- cutting a weld gives all the steel back (welding costs rods instead) ----
                MaterialStock.Add(MatKind.Steel, 10f);
                LiveBuild.Ask(t, new BuildOp { kind = BuildOp.Kind.Beam, part = new PartPlacement(PartIds.Tube, V(-0.5f, 0.5f, 1f), 1f) { end = V(0.5f, 0.5f, 1f), size = 0.042f } }, null);
                LiveBuild.Ask(t, new BuildOp { kind = BuildOp.Kind.Weld }, null);
                yield return Fixed(0.3f);
                float had = MaterialStock.Kg(MatKind.Steel), bar = TubeSizes.KgPerMetre(0.042f);
                yield return Face(V(-0.1f, 0.5f, 1f), -1f);
                Assert.That(hands.TakingOff, Is.Not.Null); Assert.That(hands.TakingOff.IsTube && hands.TakingOff.welded, Is.True);
                yield return Hold(3.5f);
                Assert.That(MaterialStock.Kg(MatKind.Steel) - had, Is.EqualTo(bar).Within(0.02f));

                // ---- the hoist ----
                YardJobs.Set(YardJobs.Job.Roof | YardJobs.Job.Hoist);
                yield return null; yield return null;
                Assert.That(LiveBuild.Hoist, Is.True);
                cam.transform.position = SandboxTown.Home(656f, SandboxTown.Ground + 2f, 518f); cam.transform.LookAt(t.transform.position + Vector3.up * 1.4f);
                yield return ScrapBuildShot.Take(cam, "live_6_hoist");

                // ---- and drive it out of the garage ----
                FuelSystem.Needed = false;   // (fuel has its own test)
                Vector3 from = t.transform.position;
                foreach (var l in LoosePart.All.ToList()) if (l.Centre.z > 526f && l.Centre.z < 540f && l.Centre.x > 800f && l.Centre.x < 818f) l.Vanish();
                t.SetDown(V(808f, SandboxTown.Ground, 530f), Quaternion.Euler(0f, 180f, 0f));
                yield return Fixed(0.5f);
                from = t.transform.position;
                VehicleSwitcher.Instance.EnterVehicle(t);
                input.ScriptThrottle = 0.6f; yield return Fixed(4f); input.ScriptThrottle = 0f; input.ScriptBrake = 1f; yield return Fixed(1f);
                Debug.Log($"[Live] drove {Vector3.Distance(from, t.transform.position):0.0} m on {t.mass:0} kg");
                Assert.That(Vector3.Distance(from, t.transform.position), Is.GreaterThan(5f));
            }
            finally
            {
                input.ScriptPrimary = input.ScriptSecondary = false; input.ScriptThrottle = input.ScriptBrake = 0f; input.Scripted = false;
                VehicleSwitcher.ScratchStart = false; VehicleSwitcher.AutoSetup = false; VehicleSwitcher.Busy = false; FuelSystem.Needed = false;
            }
        }
    }
}
