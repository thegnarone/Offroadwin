using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Crafting;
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
    /// The junkyard start: bare hands at the gate, a toolbox in the garage, junk you can carry, a house you can walk into,
    /// a bay you can drive into, and jobs paid for in hauled material that put the place right.
    /// </summary>
    public class YardTest
    {
        static IEnumerator Fixed(float s) { for (float t = 0f; t < s; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate(); }
        static Vector3 At(float x, float up, float z) { var p = new Vector3(x, 0f, z); p.y = DeformableTerrain.HeightAt(p) + up; return p; }

        static Camera cam;
        static IEnumerator Shot(string name, Vector3 from, Vector3 to)
        {
            cam.transform.position = from; cam.transform.LookAt(to);
            yield return null;
            if (NatureView.Instance != null) NatureView.Instance.DrawFor(from);
            if (GroundCover.Instance != null) GroundCover.Instance.DrawFor(from, 400);
            yield return ScrapBuildShot.Take(cam, name);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator RunDownYardToWorkingYard()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true; VehicleSwitcher.ScratchStart = true;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null; yield return null;
            cam = Camera.main;
            if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
            var input = InputReader.Instance; input.Scripted = true;
            var me = VehicleSwitcher.Instance.player;
            try
            {
                yield return Fixed(1f);
                Vector3 p = me.transform.position;
                Assert.That(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(808f, 503.5f)), Is.LessThan(1.5f), "you start at the gate");
                Assert.That(Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).All(t => t.name.StartsWith("Stand ")), Is.True, "nothing to drive");
                Assert.That(Wreck.All.Any(w => w.name.Contains("micro")), Is.False, "and no dead micro trucks either");
                Assert.That(Hotbar.Has(Tool.Wrench) || Hotbar.Has(Tool.Shovel) || Hotbar.Has(Tool.Axe), Is.False, "bare hands");
                var junk = LoosePart.All.Where(l => SandboxLayout.InYard(l.Centre.x, l.Centre.z)).ToList();
                Debug.Log($"[Yard] {junk.Count} loose things in the yard, {LoosePart.All.Count} on the map; {junk.Count(l => l.Body.mass <= 40f)} light enough for one hand");
                Assert.That(junk.Count, Is.GreaterThan(280));
                Assert.That(junk.Any(l => l.partId == PartIds.TankSmall), Is.True, "a tank in the yard");
                foreach (var real in new[] { PartIds.MicroFrontAxle, PartIds.MicroRearAxle, PartIds.MicroEngine }) Assert.That(junk.Any(l => l.partId == real), Is.False, "makeshift first: no " + real + " lying in the yard");
                Assert.That(junk.Count(l => l.partId == PartIds.MicroWheel), Is.EqualTo(2));
                foreach (var l in junk) Assert.That(l.Centre.y, Is.InRange(SandboxTown.Ground - 0.3f, SandboxTown.Ground + 4f), l.name);

                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    Debug.Log($"[Yard] light {l.name} under {(l.transform.parent != null ? l.transform.parent.name : "-")} at {l.transform.position}: {l.type}, on {l.isActiveAndEnabled}, {l.intensity:0} {l.lightUnit}, range {l.range}");

                // ---- what it looks like ----
                yield return Shot("yard_1_gate", At(808f, 1.7f, 497f), At(808f, 2.2f, 530f));
                yield return Shot("yard_2_front", At(795f, 4.5f, 495f), At(818f, 1.5f, 528f));
                yield return Shot("yard_3_garage", At(801f, 1.8f, 519.5f), At(810f, 2.8f, 534f));
                yield return Shot("yard_4_garage_close", At(814.5f, 1.8f, 526f), At(808f, 3.2f, 532f));
                yield return Shot("yard_5_inside", At(809.5f, 1.8f, 533.5f), At(808f, 1.9f, 545f));
                yield return Shot("yard_6_inside_back", At(804f, 1.8f, 544f), At(814f, 2.4f, 535f));
                yield return Shot("yard_7_house", At(832f, 1.9f, 535.5f), At(839f, 2f, 547f));
                yield return Shot("yard_8_house_close", At(845.5f, 1.8f, 541f), At(838.5f, 1.8f, 546.5f));
                yield return Shot("yard_9_house_in", At(840.4f, 2f, 547.2f), At(835.2f, 1.1f, 551.6f));
                yield return Shot("yard_10_house_in2", At(835.2f, 2f, 549.8f), At(842f, 1.1f, 548f));
                yield return Shot("yard_11_above", At(836f, 34f, 492f), At(836f, 0f, 540f));
                yield return Shot("yard_12_back", At(881f, 2.2f, 549f), At(850f, 1f, 545f));
                yield return Shot("yard_13_bench", At(805f, 1.75f, 543.6f), At(804.9f, 1.15f, 546.8f));
                yield return Shot("yard_14_woodpile", At(831f, 1.7f, 546.4f), At(827.8f, 0.5f, 551f));

                // ---- on foot: in at the gate, over the junk at the door, into the garage ----
                foreach (var l in LoosePart.All.ToList()) if (l.Centre.z > 527.5f && l.Centre.z < 531.5f && l.Centre.x > 804.5f && l.Centre.x < 811.5f) { Assert.That(l.Body.mass, Is.LessThan(60f), l.name + " can be moved by hand"); l.Vanish(); }
                me.Teleport(At(808f, 0.1f, 505f), 0f);
                cam.transform.SetPositionAndRotation(At(808f, 2f, 500f), Quaternion.identity);
                input.ScriptMove = new Vector2(0f, 1f);
                yield return Fixed(14f);
                input.ScriptMove = Vector2.zero;
                Debug.Log($"[Yard] walked from the gate to {me.transform.position}");
                Assert.That(me.transform.position.z, Is.GreaterThan(534f), "you can walk in through the gate and the garage door");

                // ---- up the steps and into the house ----
                me.Teleport(At(838.4f, 0.1f, 541.5f), 0f);
                cam.transform.SetPositionAndRotation(At(838.4f, 2f, 537f), Quaternion.identity);
                input.ScriptMove = new Vector2(0f, 1f);
                yield return Fixed(4f);
                input.ScriptMove = Vector2.zero;
                Debug.Log($"[Yard] walked into the house: {me.transform.position}");
                Assert.That(me.transform.position.z, Is.GreaterThan(547f)); Assert.That(me.transform.position.y, Is.GreaterThan(SandboxTown.Ground + 0.2f));

                // ---- the to-do list, planks on the rack, a car hood in the old grinder ----
                var todo = Offroad.UI.FirstSteps.Instance;
                yield return Fixed(0.5f);
                Assert.That(todo.Now, Is.EqualTo(Offroad.UI.FirstSteps.Step.Tools)); Assert.That(todo.Where.HasValue, Is.True);
                var board = LoosePart.All.First(l => l.partId == Junk.Planks && SandboxLayout.InYard(l.Centre.x, l.Centre.z));
                float timber = MaterialStock.Kg(MatKind.Timber);
                Assert.That(GameObject.Find("Sign: PARTS IN"), Is.Null, "the old square is gone");
                var hands = SalvageHands.Instance;
                foreach (bool grind in new[] { false, true })
                {
                    var hood = grind ? LoosePart.All.First(l => l.partId == Junk.Hood && l.Centre.y < SandboxTown.Ground + 0.6f && SandboxLayout.InYard(l.Centre.x, l.Centre.z)) : board;
                    float had = MaterialStock.Kg(MatKind.Steel);
                    me.Teleport(new Vector3(hood.Centre.x, SandboxTown.Ground + 0.1f, hood.Centre.z - 1f), 0f);
                    yield return Fixed(0.3f);
                    hands.PickUp(hood);
                    yield return Fixed(0.5f);
                    Vector3 spot = grind ? SandboxYard.GrinderAt + new Vector3(0f, 0.1f, -1.9f) : new Vector3(Offroad.Building.LiveBuild.Rack.x - 1.6f, SandboxTown.Ground + 0.1f, Offroad.Building.LiveBuild.Rack.z);
                    me.Teleport(spot, grind ? 0f : 90f);
                    cam.transform.position = spot + (grind ? new Vector3(0.3f, 2.4f, -2f) : new Vector3(-2f, 2.2f, 0.3f)); cam.transform.LookAt(grind ? Grinder.Instance.Hopper : Offroad.Building.LiveBuild.Rack + Vector3.up * 1.1f);
                    hood.Body.position = spot + new Vector3(grind ? 0f : 0.8f, 0.9f, grind ? 1f : 0f);
                    yield return Fixed(1f);
                    Assert.That(hands.AtGrinder, Is.EqualTo(grind)); Assert.That(hands.AtStow, Is.EqualTo(!grind));
                    yield return ScrapBuildShot.Take(cam, grind ? "grind_1_throw" : "grind_0_rack");
                    input.ScriptPressInteract();
                    yield return Fixed(1f);
                    Assert.That(hands.Carrying, Is.Null);
                    if (grind) { Assert.That(Grinder.Old, Is.True); Assert.That(Grinder.Instance.Grinding, Is.EqualTo(hood), "the old grinder takes it"); yield return ScrapBuildShot.Take(cam, "grind_2_old");
                        Vector3 gr = SandboxYard.GrinderAt; cam.transform.position = gr + new Vector3(1.5f, 2.3f, -2.2f); cam.transform.LookAt(Grinder.Instance.Hopper);
                        foreach (float f in new[] { 0.3f, 0.5f, 0.7f, 0.9f })
                        {
                            while (Grinder.Instance.Grinding != null && Grinder.Instance.Progress < f) yield return null;
                            yield return ScrapBuildShot.Take(cam, $"grind_3_at_{f * 100f:0}");
                        } }
                    yield return Fixed(grind ? Grinder.Seconds + 4f : 3f);
                    float got = grind ? MaterialStock.Kg(MatKind.Steel) - had : MaterialStock.Kg(MatKind.Timber) - timber;
                    Debug.Log($"[Yard] {(grind ? "a car hood in the old grinder: steel" : "planks on the rack: timber")} {got:0.0} kg in stock");
                    Assert.That(got, Is.GreaterThan(grind ? 6f : 4f));
                }
                MaterialStock.Take(MatKind.Steel, MaterialStock.Kg(MatKind.Steel));

                // ---- the toolbox ----
                me.Teleport(SandboxTown.Home(655f, SandboxTown.Ground + 0.1f, 528.5f), 0f);
                cam.transform.position = me.transform.position + new Vector3(0f, 1.7f, -2f); cam.transform.LookAt(me.transform.position + new Vector3(0f, 0.9f, 2f));
                yield return Fixed(0.3f);
                input.ScriptPressInteract();
                for (int i = 0; i < 10 && !Hotbar.Has(Tool.Wrench); i++) yield return null;
                Assert.That(Hotbar.Has(Tool.Wrench), Is.True, "E at the bench takes the wrench first");
                Assert.That(Workbench.IsOpen, Is.False);
                yield return Fixed(0.2f);
                input.ScriptPressInteract();
                for (int i = 0; i < 10 && !Workbench.IsOpen; i++) yield return null;
                Assert.That(Workbench.IsOpen, Is.True, "and then it's a workbench");
                Workbench.Instance.Close();

                yield return Fixed(0.6f);
                Assert.That(todo.Now, Is.EqualTo(Offroad.UI.FirstSteps.Step.Steel)); Assert.That(todo.Where.HasValue, Is.True, "it points at some junk");
                Debug.Log($"[Yard] to do: {todo.Title} / {todo.How}");

                // ---- the jobs ----
                var jobs = YardJobs.Instance;
                Assert.That(Grinder.Old, Is.True); Assert.That(YardJobs.Done, Is.EqualTo(YardJobs.Job.None));
                var grinder = YardJobs.Plans[0]; var roof = YardJobs.Plans[1]; var bay = YardJobs.Plans[2];
                Assert.That(jobs.Finish(grinder), Is.False, "not without steel");
                MaterialStock.Add(MatKind.Steel, 40f);
                me.Teleport(grinder.at + new Vector3(0f, -1f, -1.1f), 0f);
                cam.transform.position = grinder.at + new Vector3(0f, 0.8f, -3f); cam.transform.LookAt(grinder.at);
                yield return Fixed(0.3f);
                input.ScriptPrimary = true; yield return new WaitForSeconds(grinder.seconds + 1f); input.ScriptPrimary = false;
                Assert.That(Grinder.Old, Is.False, "holding the button fixes the grinder");
                Assert.That(MaterialStock.Kg(MatKind.Steel), Is.LessThan(0.1f));
                yield return Fixed(0.6f);
                Assert.That(todo.Now, Is.EqualTo(Offroad.UI.FirstSteps.Step.Steel));
                MaterialStock.Add(MatKind.Steel, 300f); MaterialStock.Add(MatKind.Timber, 300f);
                Assert.That(jobs.Finish(bay), Is.False, "the roof comes first");
                Assert.That(jobs.Finish(roof), Is.True);
                int inWay = YardJobs.InTheWay();
                Debug.Log($"[Yard] {inWay} things on the second bay's ground");
                Assert.That(inWay, Is.GreaterThan(5)); Assert.That(jobs.Finish(bay), Is.False, "it has to be cleared");
                foreach (var l in LoosePart.All.ToList()) if (SandboxYard.SecondBay.Contains(new Vector2(l.Centre.x, l.Centre.z))) l.Vanish();
                yield return null;
                Assert.That(jobs.Finish(bay), Is.True);
                yield return Fixed(4f);
                Assert.That(GameObject.Find("Stand 2"), Is.Not.Null, "a second stand in the second bay");
                yield return Shot("yard_20_mended", At(805f, 1.8f, 517f), At(817f, 2.6f, 534f));
                yield return Shot("yard_21_mended_in", At(809.5f, 1.8f, 533.5f), At(810f, 1.9f, 545f));
                yield return Shot("yard_22_second_bay", At(829f, 1.8f, 523.5f), At(821f, 1.8f, 538f));
                int saved = (int)YardJobs.Done;
                YardJobs.Set(YardJobs.Job.None); Assert.That(Grinder.Old, Is.True);
                YardJobs.Set((YardJobs.Job)saved); Assert.That(Grinder.Old, Is.False);

                // ---- a truck fits: in at the gate, across the yard, onto the lift ----
                var truck = VehicleFactory.Build(Blueprints.MicroTruck("Stand 9", "Yard truck"), At(808f, 0.3f, 503f), Quaternion.identity, seed: 4);
                FuelSystem.On(truck).Pour(20f);
                me.Teleport(At(790f, 0.1f, 500f), 0f);
                yield return Fixed(1.5f);
                truck.hasDriver = true;
                for (float s = 0f; s < 25f && truck.transform.position.z < 538f; s += Time.fixedDeltaTime)
                {
                    input.ScriptThrottle = truck.SpeedKmh < 10f ? 0.5f : 0f;
                    yield return new WaitForFixedUpdate();
                }
                input.ScriptThrottle = 0f; truck.hasDriver = false;
                Debug.Log($"[Yard] drove to {truck.transform.position}");
                Assert.That(GarageBuilder.InBay(truck), Is.True, "it drove from the road onto the lift");
            }
            finally
            {
                input.ScriptPrimary = false; input.ScriptThrottle = 0f; input.ScriptMove = Vector2.zero; input.Scripted = false;
                VehicleSwitcher.ScratchStart = false; VehicleSwitcher.AutoSetup = false; VehicleSwitcher.Busy = false; FuelSystem.Needed = false;
            }
        }
    }
}
