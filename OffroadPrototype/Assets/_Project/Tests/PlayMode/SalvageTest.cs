using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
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
    /// Field salvage: the wreck by the east road gives up its wheels and engine, a wheel rides home strapped
    /// in a micro truck's bed (an unstrapped one slides about), the engine can be dragged, and parts left on
    /// the PARTS IN pad land in the parts bin. Saves pictures to logs/shots.
    /// </summary>
    public class SalvageTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator StripTheWreckAndHaulItHome()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter();
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            Wreck.EnsureAll();
            Assert.That(Wreck.Pickup, Is.Not.Null, "the pickup wreck by the road");
            Assert.That(LoosePart.All.Count(l => l.id / 1000 == ScrapPiles.PileIdBase / 1000 && !SandboxLayout.InYard(l.Centre.x, l.Centre.z)), Is.EqualTo(ScrapPiles.Piles.Sum(p => p.parts.Length)), "and loose parts round the scrap piles");
            var wreck = Wreck.Pickup;
            Assert.That(wreck.GetComponentsInChildren<PickupTruck>(true).Length, Is.EqualTo(0), "the wreck doesn't drive");
            Assert.That(wreck.GetComponentsInChildren<Rigidbody>(true).Length, Is.EqualTo(0));
            Assert.That(wreck.points.Take(4).All(p => p.partId == PartIds.WheelPickup), Is.True, "four wheels to take");
            Assert.That(wreck.points[4].partId, Is.EqualTo(PartIds.EnginePickup), "and an engine");
            Assert.That(wreck.points.Count, Is.GreaterThan(5), "and its hood and doors");
            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            yield return ShotFrom(cam, "salvage_wreck", wreck.transform.TransformPoint(new Vector3(-5f, 2.2f, 5f)), wreck.transform.position + Vector3.up * 0.8f);

            // Unbolting takes about 3 s a part with the wrench; letting go keeps the progress.
            float perPart = BoltTuning.NutsPerPart * BoltTuning.SecondsPerNut;
            Assert.That(wreck.Work(0, -1, perPart * 0.5f, 1f), Is.Null);
            Assert.That(wreck.points[0].progress, Is.EqualTo(0.5f).Within(0.01f));
            var wheels = new System.Collections.Generic.List<LoosePart>();
            for (int i = 0; i < 4; i++)
            {
                var lp = wreck.Work(i, -1, perPart + 0.1f, 1f);
                Assert.That(lp, Is.Not.Null, $"wheel {i} comes off");
                wheels.Add(lp);
            }
            var engine = wreck.Work(4, -1, perPart + 0.1f, 1f);
            Assert.That(engine, Is.Not.Null, "the engine comes out");
            Assert.That(engine.Body.mass, Is.EqualTo(165f).Within(0.1f));
            yield return Fixed(2.5f);
            foreach (var lp in wheels.Concat(new[] { engine }))
            {
                float ground = Offroad.Terrain.DeformableTerrain.HeightAt(lp.Centre);
                Debug.Log($"[Salvage] {lp.Spec.name} ({lp.condition:0.00}) rests at {lp.Centre.y - ground:0.00} m over the ground, speed {lp.Body.linearVelocity.magnitude:0.00}");
                Assert.That(lp.Centre.y - ground, Is.GreaterThan(-0.3f).And.LessThan(2.5f), "lying on the ground, not through it");
            }
            yield return ShotFrom(cam, "salvage_stripped", wreck.transform.TransformPoint(new Vector3(-5f, 2.2f, 5f)), wreck.transform.position + Vector3.up * 0.5f);

            // Drag the engine 3 m (as a player would, with E): it follows.
            Vector3 e0 = engine.Centre;
            Vector3 dragTo = e0 + wreck.transform.right * 3f + Vector3.up * 0.5f;
            engine.PickUp(0);
            for (float t = 0f; t < 2.5f; t += Time.fixedDeltaTime)
            {
                engine.Carry(dragTo, Quaternion.identity, Time.fixedDeltaTime);
                yield return new WaitForFixedUpdate();
            }
            engine.Drop();
            Debug.Log($"[Salvage] engine dragged {Vector3.Distance(e0, engine.Centre):0.0} m");
            Assert.That(Vector3.Distance(engine.Centre, dragTo), Is.LessThan(1f), "carried where you take it");

            // A micro truck backs up; one wheel goes in the bed strapped, one unstrapped.
            Vector3 park = wreck.transform.position + new Vector3(0f, 0f, -9f);
            park.y = Offroad.Terrain.DeformableTerrain.HeightAt(park) + 0.4f;
            var truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro 9", "Test micro"), park, Quaternion.Euler(0f, 270f, 0f), seed: 4);
            yield return Fixed(1.5f);
            LoosePart strapped = wheels[0], loose = wheels[1];
            void IntoBed(LoosePart lp, float z)
            {
                Vector3 at = truck.transform.TransformPoint(new Vector3(0f, MicroDims.BedY + 0.5f, z));
                lp.Body.position = at; lp.transform.position = at;
                var r = truck.transform.rotation * Quaternion.Euler(0f, 0f, 90f);   // lying flat
                lp.Body.rotation = r; lp.transform.rotation = r;
                lp.Body.linearVelocity = Vector3.zero; lp.Body.angularVelocity = Vector3.zero;
            }
            IntoBed(strapped, -0.6f);
            IntoBed(loose, -1.45f);
            yield return Fixed(2f);
            Assert.That(strapped.VehicleUnder(), Is.SameAs(truck), "the wheel sits in the bed");
            strapped.Strap(truck);
            yield return ShotFrom(cam, "salvage_in_bed", truck.transform.TransformPoint(new Vector3(-3.2f, 2.4f, -3.2f)), truck.transform.TransformPoint(new Vector3(0f, 0.7f, -1f)));

            // Drive off hard, then stop hard.
            Vector3 sLocal = truck.transform.InverseTransformPoint(strapped.Centre);
            Vector3 lLocal = truck.transform.InverseTransformPoint(loose.Centre);
            truck.hasDriver = true;
            var input = InputReader.Instance;
            input.Scripted = true;
            input.ScriptSteer = 0.2f;
            input.ScriptThrottle = 1f;
            Vector3 start = truck.transform.position;
            yield return Fixed(5f);
            input.ScriptThrottle = 0f; input.ScriptBrake = 1f; input.ScriptSteer = 0f;
            yield return Fixed(2f);
            input.ScriptBrake = 0f; input.Scripted = false;
            truck.hasDriver = false;
            float drove = Vector3.Distance(start, truck.transform.position);
            float sMoved = Vector3.Distance(sLocal, truck.transform.InverseTransformPoint(strapped.Centre));
            float lMoved = Vector3.Distance(lLocal, truck.transform.InverseTransformPoint(loose.Centre));
            Debug.Log($"[Salvage] drove {drove:0.0} m: strapped wheel shifted {sMoved:0.00} m, loose one {lMoved:0.00} m");
            Assert.That(drove, Is.GreaterThan(8f), "the truck drove off with its load");
            Assert.That(sMoved, Is.LessThan(0.1f), "the strapped wheel stays put");
            yield return ShotFrom(cam, "salvage_after_drive", truck.transform.TransformPoint(new Vector3(-3.2f, 2.4f, -3.2f)), truck.transform.TransformPoint(new Vector3(0f, 0.7f, -1f)));

            // Unstrap it and leave it on the PARTS IN pad: into the bin.
            strapped.Unstrap();
            int before = PartsBin.Count(PartIds.WheelPickup);
            Vector3 pad = new Vector3(SandboxTown.PartsPad.center.x, SandboxTown.Ground + 0.6f, SandboxTown.PartsPad.center.y);
            strapped.Body.position = pad; strapped.transform.position = pad;
            strapped.Body.linearVelocity = Vector3.zero;
            yield return Fixed(3f);
            Assert.That(strapped == null, Is.True, "delivered parts leave the world");
            Assert.That(PartsBin.Count(PartIds.WheelPickup), Is.EqualTo(before + 1), "and land in the parts bin");
            Debug.Log($"[Salvage] parts bin now has {PartsBin.Count(PartIds.WheelPickup)} pickup wheel(s)");
        }

        static IEnumerator Fixed(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }

        static IEnumerator ShotFrom(Camera cam, string name, Vector3 pos, Vector3 look)
        {
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
            for (int i = 0; i < 20; i++) yield return null;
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
