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
    /// Freeform on the new build screen: a six-wheeler, a lopsided buggy with the engine beside the seat, a trailer and
    /// a plain buggy built only from the suggested spots all count as working. A fitted part can be clicked (its card),
    /// swapped for another from the card, and the balance view says where the weight is.
    /// </summary>
    public class BuildShapesTest
    {
        GarageBuilder gb;
        PickupTruck stand;
        float y => GarageBuilder.RailY;

        IEnumerator Fresh()
        {
            if (GarageBuilder.Open) gb.Done();
            yield return null;
            // A clean stand: everything off.
            gb.OpenOn(null, stand);
            for (int i = 0; i < 3; i++) yield return null;
            for (int n = 0; n < 120 && gb.CurrentBlueprint.parts.Any(p => !PartIds.IsDolly(p.part)); n++)
            {
                // Wheels first, then other parts, then beams: whatever will come off.
                var bp = gb.CurrentBlueprint;
                var order = Enumerable.Range(0, bp.parts.Count).Where(i => !PartIds.IsDolly(bp.parts[i].part)).OrderBy(i => bp.parts[i].IsTube ? 2 : PartCatalog.Get(bp.parts[i].part)?.kind == PartKind.Wheel ? 0 : 1).ToList();
                foreach (int i in order) if (gb.RemoveAt(i)) break;
                yield return null;
            }
            if (gb.CurrentBlueprint.parts.Count > 0) Debug.Log("[Shapes] left on: " + string.Join(", ", gb.CurrentBlueprint.parts.Select(p => p.part)));
            Assert.That(gb.CurrentBlueprint.parts.All(p => PartIds.IsDolly(p.part)), Is.True, "the stand is empty but for its dolly");
        }

        void Frame(float halfLong)
        {
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, -halfLong), new Vector3(0.5f, y, halfLong)), Is.True, "rails");
            foreach (float z in new[] { -halfLong, 0f, halfLong }) Assert.That(gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)), Is.True, "bar across");
        }

        IEnumerator Put(string id, Vector3? at = null)
        {
            gb.PressWithoutScreen("part:" + id);
            Assert.That(gb.PartInHand, Is.EqualTo(id), $"{id} in hand");
            var where = at ?? gb.Suggested;
            Debug.Log($"[Shapes] {id} at {where}" + (at.HasValue ? "" : " (suggested)"));
            Assert.That(where.HasValue, Is.True, $"somewhere for {id}");
            Assert.That(gb.AddPart(id, where.Value), Is.True, $"{id} goes on");
            for (int i = 0; i < 3; i++) yield return null;
        }

        IEnumerator Wheels(string id)
        {
            for (int n = 0; n < 8 && FreeHub() != null; n++) yield return Put(id, FreeHub());
        }

        Vector3? FreeHub()
        {
            var hubs = BuildRules.FreeHubs(gb.CurrentBlueprint);
            return hubs.Count > 0 ? hubs[0] : (Vector3?)null;
        }

        void Report(string what, BuildTab tab)
        {
            foreach (var c in BuildChecks.For(gb.CurrentBlueprint, tab)) Debug.Log($"[Shapes] {what} {c.id}: {(c.done ? "done" : "NOT done: " + c.how)}");
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator FreeformShapesAllWork()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter();
            MaterialStock.Reset();
            DevMenu.GiveMaterials();
            DevMenu.GiveParts();
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            StarterTrucks.EnsureTrailers();
            stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
            GarageBuilder.EnsureExists();
            gb = GarageBuilder.Instance;
            string wheel = PartIds.MicroWheel;
            for (int i = 0; i < 12; i++) PartsBin.Put(wheel, 1f);

            // ---- a six-wheeler: steering at the front, two driven axles behind ----
            yield return Fresh();
            Frame(1.5f);
            yield return Put(PartIds.RodFrontAxle, new Vector3(0f, 0f, 1.25f));
            yield return Put(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.5f));
            yield return Put(PartIds.RodRearAxle, new Vector3(0f, 0f, -1.4f));
            yield return Wheels(wheel);
            yield return Put(PartIds.PlankSeat);
            yield return Put(PartIds.PumpEngine);
            if (FuelSystem.Needed) yield return Put(PartIds.TankSmall);
            Report("six", BuildTab.Vehicle);
            Assert.That(BuildRules.Own(gb.CurrentBlueprint, PartKind.Wheel).Count(), Is.EqualTo(6), "six wheels");
            Assert.That(BuildChecks.Works(gb.CurrentBlueprint, BuildTab.Vehicle), Is.True, "a six-wheeler works");

            // ---- a lopsided buggy: the engine off to one side, beside the seat ----
            yield return Fresh();
            Frame(1.25f);
            yield return Put(PartIds.RodFrontAxle, new Vector3(0f, 0f, 1.25f));
            yield return Put(PartIds.RodRearAxle, new Vector3(0f, 0f, -1.25f));
            yield return Wheels(wheel);
            yield return Put(PartIds.PlankSeat, new Vector3(-0.5f, y + 0.021f, 0f));
            yield return Put(PartIds.PumpEngine, new Vector3(0.5f, y + 0.021f, 0f));
            if (FuelSystem.Needed) yield return Put(PartIds.TankSmall);
            Report("lopsided", BuildTab.Vehicle);
            Assert.That(BuildChecks.Works(gb.CurrentBlueprint, BuildTab.Vehicle), Is.True, "a lopsided buggy works");
            gb.BalanceView = true;
            string bal = gb.BalanceText;
            Debug.Log($"[Shapes] balance: {bal}");
            Assert.That(bal, Does.Contain("leans"), "the balance view says it leans");

            // Click the seat: its card. Swap it for a bucket seat from the card.
            var seat = gb.CurrentBlueprint.parts.First(p => p.part == PartIds.PlankSeat);
            gb.ChoosePlaced(seat);
            Assert.That(gb.ChosenPart, Is.SameAs(seat), "the card is for the seat");
            Assert.That(gb.ShiftTo(seat, PartIds.BucketSeat, seat.position, seat.turn), Is.True, "swapped");
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(gb.CurrentBlueprint.parts.Any(p => p.part == PartIds.BucketSeat) && !gb.CurrentBlueprint.parts.Any(p => p.part == PartIds.PlankSeat), Is.True, "the bucket seat is on, the plank seat off");

            // ---- a trailer: one axle, two wheels, a tow tongue ----
            yield return Fresh();
            Frame(1.0f);
            yield return Put(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.25f));
            yield return Wheels(wheel);
            yield return Put(PartIds.TowTongue);
            Report("trailer", BuildTab.Trailer);
            Assert.That(BuildChecks.Works(gb.CurrentBlueprint, BuildTab.Trailer), Is.True, "a trailer works");
            Assert.That(BuildChecks.Guess(gb.CurrentBlueprint), Is.EqualTo(BuildTab.Trailer), "and looks like one");

            // ---- a plain buggy from the suggestions alone ----
            yield return Fresh();
            Frame(1.25f);
            yield return Put(PartIds.RodFrontAxle);
            yield return Put(PartIds.RodRearAxle);
            for (int n = 0; n < 6 && Suggest(wheel); n++) yield return Put(wheel);
            yield return Put(PartIds.PlankSeat);
            yield return Put(PartIds.PumpEngine);
            if (FuelSystem.Needed) yield return Put(PartIds.TankSmall);
            Report("plain", BuildTab.Vehicle);
            Assert.That(BuildRules.Own(gb.CurrentBlueprint, PartKind.Wheel).Count(), Is.EqualTo(4));
            Assert.That(BuildChecks.Works(gb.CurrentBlueprint, BuildTab.Vehicle), Is.True, "a buggy from the suggestions works");
            var axles = BuildRules.Own(gb.CurrentBlueprint, PartKind.Axle).ToList();
            Assert.That(axles.First(a => a.part == PartIds.RodFrontAxle).position.z, Is.GreaterThan(axles.First(a => a.part == PartIds.RodRearAxle).position.z), "steering suggested at the front");
            gb.Done();
        }

        bool Suggest(string id) { gb.PressWithoutScreen("part:" + id); return gb.Suggested.HasValue; }
    }
}
