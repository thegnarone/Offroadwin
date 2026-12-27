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
    /// The build screen's parts drawer: presses on tabs and tiles pick exactly what was pressed, what you pick stays
    /// in your hand when the build moves on, and until you pick it hands you the right part for the next step.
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
        public IEnumerator TheDrawerPicksWhatYouPressAndKeepsIt()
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
            Assert.That(gb.OpenTabName, Is.EqualTo("Frame"), "an empty stand starts on the frame");
            Assert.That(gb.PartInHand, Is.Null, "beams in hand");

            // Draw a frame: the drawer moves on to axles and hands you a steering axle for the front.
            float y = GarageBuilder.RailY;
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f)), Is.True);
            foreach (float z in new[] { -1.25f, -0.25f, 1.25f }) Assert.That(gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)), Is.True);
            for (int i = 0; i < 3; i++) yield return null;
            Debug.Log($"[Menu] after the frame: tab {gb.OpenTabName}, in hand {gb.PartInHand}");
            Assert.That(gb.OpenTabName, Is.EqualTo("Axles"));
            var front = PartCatalog.Get(gb.PartInHand)?.axle;
            Assert.That(front != null && front.steering && !front.single, Is.True, "a steering axle for the front");

            // Every tab can be pressed, and shows itself.
            foreach (var t in GarageBuilder.AllTabs)
            {
                yield return Press("tab:" + t.name);
                Assert.That(gb.OpenTabName, Is.EqualTo(t.name), $"pressing {t.name} opens it");
            }
            Assert.That(PartCatalog.Get(gb.PartInHand)?.axle?.steering, Is.True, "looking through tabs changes nothing in your hand");

            // Pick the fork yourself, from its tile.
            yield return Press("tab:Axles");
            yield return Press("part:" + PartIds.Fork);
            Assert.That(gb.PartInHand, Is.EqualTo(PartIds.Fork), "the tile you press is the part you get");

            // A seat, picked by hand: it stays in your hand while the build moves on without it.
            yield return Press("tab:Seats");
            string seat = PartsBin.Ids().First(i => PartCatalog.Get(i)?.kind == PartKind.Seat);
            yield return Press("part:" + seat);
            Assert.That(gb.PartInHand, Is.EqualTo(seat));
            Assert.That(gb.AddPart(PartIds.RodFrontAxle, new Vector3(0f, 0f, 0.85f)), Is.True);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(gb.PartInHand, Is.EqualTo(seat), "the screen never swaps what you picked");
            Assert.That(gb.OpenTabName, Is.EqualTo("Seats"));

            // Run out of what you picked and your hand is empty: it never picks something else for you.
            while (PartsBin.Count(seat) > 0) PartsBin.Take(seat);
            for (int i = 0; i < 3; i++) yield return null;
            Debug.Log($"[Menu] after running out: tab {gb.OpenTabName}, in hand {gb.PartInHand}");
            Assert.That(gb.PartInHand, Is.Null, "nothing you didn't click turns up in your hand");
            Assert.That(gb.OpenTabName, Is.EqualTo("Seats"), "and the drawer stays where you were");
            string rearId = PartsBin.Ids().First(i => PartCatalog.Get(i)?.axle?.driven == true);
            yield return Press("tab:Axles");
            yield return Press("part:" + rearId);
            Assert.That(gb.PartInHand, Is.EqualTo(rearId), "the next click picks exactly that");

            // Beams from the frame tab, by pressing.
            yield return Press("tab:Frame");
            yield return Press("beam:" + GarageBuilder.SteelSize);
            Assert.That(gb.PartInHand, Is.Null, "beams in hand again");
            gb.Done();
        }
    }
}
