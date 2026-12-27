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
    /// The build screen's parts list: tabs and tiles pick exactly what was pressed, what you pick stays in your hand,
    /// the checklists test what a build can do (a trike counts), search finds parts across every tab, a part you don't
    /// have is made on the spot, and the suggested spot comes from the frame you drew.
    /// </summary>
    public class BuildMenuTest
    {
        GarageBuilder gb;

        IEnumerator Press(string key)
        {
            // Batch tests draw no screen: there the press goes straight to what the tile does. The real presses through
            // the screen are checked in the built game (-buildshot), which has one.
            if (gb.DrawerPasses == 0) { gb.PressWithoutScreen(key); yield return null; yield break; }
            Rect? r = null;
            for (int i = 0; i < 30 && r == null; i++) { r = gb.DrawerRect(key); if (r == null) yield return null; }
            Assert.That(r, Is.Not.Null, $"{key} is on the screen");
            GarageBuilder.TestPresses.Enqueue(r.Value.center);
            for (int i = 0; i < 30 && GarageBuilder.TestPresses.Count > 0; i++) yield return null;
            Assert.That(GarageBuilder.TestPresses.Count, Is.EqualTo(0), "the press went through");
            yield return null;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator TheListPicksWhatYouPressAndBuildsATrike()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter();
            MaterialStock.Reset();
            DevMenu.GiveMaterials();
            Assert.That(MaterialStock.Kg(MatKind.Steel), Is.GreaterThanOrEqualTo(1000f), "the dev menu's materials button");
            int kinds = DevMenu.GiveParts();
            Assert.That(kinds, Is.GreaterThan(10), "the dev menu's parts button");
            Assert.That(PartsBin.Count(PartIds.Fork), Is.GreaterThanOrEqualTo(4));
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            StarterTrucks.EnsureTrailers();
            var stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
            GarageBuilder.EnsureExists();
            gb = GarageBuilder.Instance;
            gb.OpenOn(null, stand);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.That(gb.DrawMode, Is.True);
            Debug.Log($"[Menu] drawer drew {gb.DrawerPasses} times");
            Assert.That(gb.OpenTabName, Is.EqualTo("Vehicle"), "an empty stand opens on Vehicle");
            Assert.That(gb.PartInHand, Is.Null, "beams in hand");
            var bp = gb.CurrentBlueprint;
            Assert.That(BuildChecks.For(bp, BuildTab.Vehicle).First().done, Is.False, "the frame isn't ticked yet");

            // Draw a frame: the frame line ticks. Nothing else needs it in any order.
            float y = GarageBuilder.RailY;
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f)), Is.True);
            foreach (float z in new[] { -1.25f, -0.25f, 1.25f }) Assert.That(gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)), Is.True);
            for (int i = 0; i < 3; i++) yield return null;
            bp = gb.CurrentBlueprint;
            Assert.That(BuildChecks.For(bp, BuildTab.Vehicle).First(c => c.id == "frame").done, Is.True, "the frame is ticked");
            Assert.That(gb.PartInHand, Is.Null, "the screen hands you nothing you didn't pick");

            // Every tab can be pressed, and shows itself, and changes nothing in your hand.
            foreach (var t in GarageBuilder.ListTabs)
            {
                yield return Press("tab:" + t);
                Assert.That(gb.OpenTabName, Is.EqualTo(t.ToString()), $"pressing {t} opens it");
            }
            Assert.That(gb.PartInHand, Is.Null);

            // Search finds a part whatever tab it's on.
            yield return Press("tab:Trailer");
            gb.Search("fork");
            for (int i = 0; i < 3; i++) yield return null;
            if (gb.DrawerPasses > 0) Assert.That(gb.DrawerRect("part:" + PartIds.Fork), Is.Not.Null, "search shows the fork");
            yield return Press("part:" + PartIds.Fork);
            Assert.That(gb.PartInHand, Is.EqualTo(PartIds.Fork), "the tile you press is the part you get");
            gb.Search("");
            yield return Press("tab:Vehicle");

            // A trike: a steering fork at the front, a driven axle at the back, three wheels, all from the suggestions.
            var s = gb.Suggested;
            Debug.Log($"[Menu] fork suggested at {s}");
            Assert.That(s.HasValue && s.Value.z > 0.3f, Is.True, "a steering fork is suggested at the front");
            Assert.That(gb.AddPart(PartIds.Fork, s.Value), Is.True);
            for (int i = 0; i < 3; i++) yield return null;
            string rearId = PartsBin.Ids().First(i => PartCatalog.Get(i)?.axle?.driven == true && PartCatalog.Get(i)?.axle?.steering == false && PartCatalog.Get(i)?.axle?.single == false);
            yield return Press("part:" + rearId);
            s = gb.Suggested;
            Debug.Log($"[Menu] driven axle {rearId} suggested at {s}");
            Assert.That(s.HasValue && s.Value.z < -0.3f, Is.True, "a driven axle is suggested at the back");
            Assert.That(gb.AddPart(rearId, s.Value), Is.True);
            for (int i = 0; i < 3; i++) yield return null;
            string wheel = PartsBin.Ids().First(i => PartCatalog.Get(i)?.kind == PartKind.Wheel && PartsBin.Count(i) >= 3);
            yield return Press("part:" + wheel);
            for (int n = 0; n < 4 && gb.Suggested.HasValue; n++) { Assert.That(gb.AddPart(wheel, gb.Suggested.Value), Is.True); for (int i = 0; i < 3; i++) yield return null; }
            bp = gb.CurrentBlueprint;
            Assert.That(BuildRules.Own(bp, PartKind.Wheel).Count(), Is.EqualTo(3), "three wheels: one on the fork, two on the axle");
            foreach (var kind in new[] { PartKind.Seat, PartKind.Engine, PartKind.Tank })
            {
                string id = PartsBin.Ids().First(i => PartCatalog.Get(i)?.kind == kind);
                yield return Press("part:" + id);
                s = gb.Suggested;
                Debug.Log($"[Menu] {kind} {id} suggested at {s}");
                Assert.That(s.HasValue, Is.True, $"somewhere suggested for the {kind}");
                Assert.That(gb.AddPart(id, s.Value), Is.True, $"the {kind} goes on where it was suggested");
                for (int i = 0; i < 3; i++) yield return null;
            }
            bp = gb.CurrentBlueprint;
            foreach (var c in BuildChecks.For(bp, BuildTab.Vehicle)) Debug.Log($"[Menu] check {c.id}: {(c.done ? "done" : "NOT done: " + c.how)}");
            Assert.That(BuildChecks.Works(bp, BuildTab.Vehicle), Is.True, "a trike counts as a vehicle");

            // A part you don't have is made on the spot from materials, straight onto the build.
            while (PartsBin.Count(PartIds.PlankSeat) > 0) PartsBin.Take(PartIds.PlankSeat);
            int before = gb.CurrentBlueprint.parts.Count;
            yield return Press("part:" + PartIds.PlankSeat);
            Assert.That(gb.PartInHand, Is.EqualTo(PartIds.PlankSeat), "a part you can make goes in your hand");
            s = gb.Suggested;
            Debug.Log($"[Menu] second seat suggested at {s}");
            Assert.That(s.HasValue, Is.True);
            Assert.That(gb.AddPart(PartIds.PlankSeat, s.Value), Is.True, "made on the spot");
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(gb.CurrentBlueprint.parts.Count, Is.EqualTo(before + 1));

            // Run out of something that can't be made and your hand is empty: it never picks something else for you.
            yield return Press("tab:All");
            string seat = PartsBin.Ids().FirstOrDefault(i => PartCatalog.Get(i)?.kind == PartKind.Seat && PartSources.RecipeFor(i) == null);
            if (seat != null)
            {
                yield return Press("part:" + seat);
                Assert.That(gb.PartInHand, Is.EqualTo(seat));
                while (PartsBin.Count(seat) > 0) PartsBin.Take(seat);
                for (int i = 0; i < 3; i++) yield return null;
                Debug.Log($"[Menu] after running out: tab {gb.OpenTabName}, in hand {gb.PartInHand}");
                Assert.That(gb.PartInHand, Is.Null, "nothing you didn't click turns up in your hand");
                Assert.That(gb.OpenTabName, Is.EqualTo("All"), "and the list stays where you were");
            }

            // Beams, by pressing.
            yield return Press("beam:" + GarageBuilder.SteelSize);
            Assert.That(gb.PartInHand, Is.Null, "beams in hand again");
            gb.Done();
        }
    }
}
