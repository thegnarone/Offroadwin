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
    /// A first machine from nothing but makeshift parts off the bench: rod axles, wooden wheels, a plank seat and a
    /// pump engine on a drawn frame. It must be ready to drive, and drive (slowly).
    /// </summary>
    public class MakeshiftBuildTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator BenchPartsMakeAMachineThatDrives()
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
            var stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
            GarageBuilder.EnsureExists();
            var gb = GarageBuilder.Instance;
            gb.OpenOn(null, stand);
            yield return null;

            float y = GarageBuilder.RailY;
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f)), Is.True);
            foreach (float z in new[] { -1.25f, -0.25f, 1.25f }) Assert.That(gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)), Is.True);

            // The guide sends you to the bench for each part, and the bench makes them.
            var bp = gb.CurrentBlueprint;
            var need = BuildGuide.Next(bp);
            Assert.That(need.id, Is.EqualTo("front axle"));
            foreach (var id in new[] { PartIds.RodFrontAxle, PartIds.RodRearAxle, PartIds.WheelWood, PartIds.PlankSeat, PartIds.PumpEngine })
                Assert.That(PartSources.RecipeFor(id), Is.Not.Null, $"the bench makes {id}");
            Assert.That(PartSources.Makeshift(need, bp), Is.EqualTo(PartIds.RodFrontAxle));

            PartsBin.Put(PartIds.RodFrontAxle, 1f); PartsBin.Put(PartIds.RodRearAxle, 1f);
            for (int i = 0; i < 4; i++) PartsBin.Put(PartIds.WheelWood, 1f);
            PartsBin.Put(PartIds.PlankSeat, 1f); PartsBin.Put(PartIds.PumpEngine, 0.9f);

            Assert.That(gb.AddPart(PartIds.RodFrontAxle, new Vector3(0f, 0f, 0.85f)), Is.True, "rod axle at the front");
            Assert.That(PartSources.Makeshift(BuildGuide.Next(gb.CurrentBlueprint), gb.CurrentBlueprint), Is.EqualTo(PartIds.RodRearAxle), "then the driven one");
            Assert.That(gb.AddPart(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.85f)), Is.True, "rod axle at the back");
            float half = PartCatalog.Get(PartIds.RodFrontAxle).axle.track * 0.5f;
            Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(half, 0f, 0.85f)), Is.True);
            Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(half, 0f, -0.85f)), Is.True);
            Assert.That(gb.CurrentBlueprint.parts.Count(p => p.part == PartIds.WheelWood), Is.EqualTo(4), "mirror put the others on");
            Assert.That(gb.AddPart(PartIds.PlankSeat, new Vector3(0f, y + 0.021f, -0.25f)), Is.True);
            Assert.That(gb.AddPart(PartIds.PumpEngine, new Vector3(0f, y + 0.021f, -1.25f)), Is.True);
            bp = gb.CurrentBlueprint;
            Debug.Log("[Makeshift] parts: " + string.Join(", ", bp.parts.Select(p => p.part)) + "; " + BuildGuide.StillNeeds(bp));
            Assert.That(FuelSystem.Needed ? BuildGuide.Next(bp)?.id : null, Is.EqualTo(FuelSystem.Needed ? "tank" : null));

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
            input.ScriptThrottle = 1f;
            float top = 0f;
            for (float t = 0f; t < 10f; t += Time.fixedDeltaTime) { yield return new WaitForFixedUpdate(); top = Mathf.Max(top, stand.SpeedKmh); }
            input.ScriptThrottle = 0f;
            float driven = Vector3.Distance(start, stand.transform.position);
            Debug.Log($"[Makeshift] {stand.mass:0} kg, drove {driven:0.0} m in 10 s, top {top:0} km/h, tilt {Vector3.Angle(stand.transform.up, Vector3.up):0}");
            Vector3 cp = stand.transform.TransformPoint(new Vector3(-2.8f, 1.6f, 2.8f));
            cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(stand.transform.position + Vector3.up * 0.5f - cp));
            yield return ScrapBuildShot.Take(cam, "makeshift_buggy");
            Assert.That(driven, Is.GreaterThan(10f), "it drives");
            Assert.That(Vector3.Angle(stand.transform.up, Vector3.up), Is.LessThan(30f), "on its wheels");
            input.Scripted = false;
        }
    }
}
