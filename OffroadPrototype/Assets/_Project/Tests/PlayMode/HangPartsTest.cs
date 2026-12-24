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
    /// In the drawing screen, G stands the part in hand upright, hung under its beam, or on its side facing out. A tank
    /// hung under a cross beam ends up below it, upside down; one on the side of a rail faces outwards.
    /// </summary>
    public class HangPartsTest
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator PartsHangUnderOrSitOnTheSide()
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
            float y = GarageBuilder.RailY, r = 0.021f;
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f)), Is.True);
            foreach (float z in new[] { -1.25f, -0.25f, 1.25f }) Assert.That(gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)), Is.True);
            PartsBin.Put(PartIds.TankSmall, 1f); PartsBin.Put(PartIds.TankSmall, 1f);

            // Hung under the middle cross beam.
            gb.dStand = 1;
            Assert.That(gb.AddPart(PartIds.TankSmall, new Vector3(0.1f, y - r, -0.25f)), Is.True, "a tank hangs under a beam: " + Notice.Text);
            var under = gb.CurrentBlueprint.parts.Last();
            Debug.Log($"[Hang] under: at {under.position}, turn {under.turn}");
            Assert.That(Vector3.Dot(Quaternion.Euler(under.turn) * Vector3.up, Vector3.down), Is.GreaterThan(0.99f), "upside down");

            // On the outside of the left rail.
            gb.dStand = 2;
            Assert.That(gb.AddPart(PartIds.TankSmall, new Vector3(-0.5f - r, y, 0.4f)), Is.True, "a tank bolts on the side of a rail: " + Notice.Text);
            var side = gb.CurrentBlueprint.parts.Last();
            Debug.Log($"[Hang] side: at {side.position}, turn {side.turn}");
            Assert.That(Vector3.Dot(Quaternion.Euler(side.turn) * Vector3.up, Vector3.left), Is.GreaterThan(0.99f), "facing out to the left");
            gb.dStand = 0;
            yield return null; yield return null;

            // Built, the hung tank really is below the beam.
            var look = stand.GetComponentsInChildren<VehiclePart>().Where(p => p.partId == PartIds.TankSmall).ToList();
            Assert.That(look.Count, Is.EqualTo(2));
            var low = look.OrderBy(p => p.transform.localPosition.y).First();
            var b = new Bounds(); bool first = true;
            foreach (var rr in low.GetComponentsInChildren<Renderer>()) { if (first) { b = rr.bounds; first = false; } else b.Encapsulate(rr.bounds); }
            float beamY = stand.transform.TransformPoint(new Vector3(0f, y, -0.25f)).y;
            Debug.Log($"[Hang] hung tank spans {b.min.y - beamY:0.00} to {b.max.y - beamY:0.00} m about the beam");
            Assert.That(b.max.y, Is.LessThan(beamY + 0.05f), "it hangs below the beam, not through it");
            var cam = Camera.main;
            cam.transform.position = stand.transform.TransformPoint(new Vector3(-2.4f, 0.2f, 1.8f));
            cam.transform.LookAt(stand.transform.TransformPoint(new Vector3(0f, y - 0.1f, -0.1f)));
            yield return ScrapBuildShot.Take(cam, "hang_parts");
        }
    }
}
