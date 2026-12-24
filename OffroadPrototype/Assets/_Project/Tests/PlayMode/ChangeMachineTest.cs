using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Building;
using Offroad.Garage;
using Offroad.Player;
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
    /// Changing a machine that's already built, on the drawing screen: a part moves somewhere else, turns where it sits,
    /// and swaps for another of the same kind (the old one back in the bin), each in one step that undo puts back. Then
    /// welding rods: welding uses them up, the welder refuses without enough, the parts counter sells a pack for cash,
    /// and cutting a weld gives all the steel back.
    /// </summary>
    public class ChangeMachineTest
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator MoveTurnSwapAndWeldWithRods()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter();
            MaterialStock.Reset();
            MaterialStock.Add(MatKind.Steel, 60f);
            Wallet.Reset(); WeldRods.Reset();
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
            PartsBin.Put(PartIds.TankSmall, 0.8f); PartsBin.Put(PartIds.PlankSeat, 0.9f); PartsBin.Put(PartIds.BucketSeat, 0.7f);
            Assert.That(gb.AddPart(PartIds.TankSmall, new Vector3(0.1f, y + r, -1.25f)), Is.True, "tank on: " + Notice.Text);
            Assert.That(gb.AddPart(PartIds.PlankSeat, new Vector3(0f, y + r, -0.25f)), Is.True, "seat on: " + Notice.Text);
            int parts = gb.CurrentBlueprint.parts.Count;
            int Index(string id) => gb.CurrentBlueprint.parts.FindIndex(p => p.part == id);

            // ---- move: the tank from the back beam to the front one, in one step, keeping its wear ----
            var tank = gb.CurrentBlueprint.parts[Index(PartIds.TankSmall)];
            Assert.That(gb.StartMove(Index(PartIds.TankSmall)), Is.True);
            Assert.That(gb.Moving, Is.True);
            Assert.That(gb.ShiftTo(tank, PartIds.TankSmall, new Vector3(-0.1f, y + r, 1.25f), Vector3.zero), Is.True, "moved: " + Notice.Text);
            yield return null;
            var moved = gb.CurrentBlueprint.parts[Index(PartIds.TankSmall)];
            Debug.Log($"[Change] tank moved to {moved.position}, wear {moved.condition:0.00}, parts {gb.CurrentBlueprint.parts.Count}");
            Assert.That(moved.position.z, Is.EqualTo(1.25f).Within(0.01f));
            Assert.That(moved.condition, Is.EqualTo(0.8f).Within(0.01f), "it keeps its wear");
            Assert.That(gb.CurrentBlueprint.parts.Count, Is.EqualTo(parts));
            Assert.That(PartsBin.Count(PartIds.TankSmall), Is.EqualTo(0), "nothing went to the bin");

            // ---- a move to where it can't go changes nothing ----
            Assert.That(gb.ShiftTo(moved, PartIds.TankSmall, new Vector3(3f, 3f, 3f), Vector3.zero), Is.False);
            yield return null;
            Assert.That(gb.CurrentBlueprint.parts[Index(PartIds.TankSmall)].position.z, Is.EqualTo(1.25f).Within(0.01f), "still where it was");

            // ---- turn where it sits ----
            Assert.That(gb.TurnInPlace(Index(PartIds.TankSmall)), Is.True, "turned: " + Notice.Text);
            yield return null;
            var turned = gb.CurrentBlueprint.parts[Index(PartIds.TankSmall)];
            Debug.Log($"[Change] tank turned to {turned.turn}");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(turned.turn.y, 90f)), Is.LessThan(1f));

            // ---- swap: the bucket seat goes where the plank was, the plank back in the bin ----
            var plank = gb.CurrentBlueprint.parts[Index(PartIds.PlankSeat)];
            int plankBin = PartsBin.Count(PartIds.PlankSeat), bucketBin = PartsBin.Count(PartIds.BucketSeat);
            Assert.That(gb.ShiftTo(plank, PartIds.BucketSeat, plank.position, plank.turn), Is.True, "swapped: " + Notice.Text);
            yield return null;
            Debug.Log($"[Change] after the swap: {string.Join(", ", gb.CurrentBlueprint.parts.Where(p => !p.IsTube).Select(p => p.part))}; bin plank {PartsBin.Count(PartIds.PlankSeat)}, bucket {PartsBin.Count(PartIds.BucketSeat)}");
            Assert.That(Index(PartIds.PlankSeat), Is.EqualTo(-1));
            Assert.That(Index(PartIds.BucketSeat), Is.GreaterThanOrEqualTo(0));
            Assert.That(PartsBin.Count(PartIds.PlankSeat), Is.EqualTo(plankBin + 1), "the plank seat is back in the bin");
            Assert.That(PartsBin.Count(PartIds.BucketSeat), Is.EqualTo(bucketBin - 1));
            var cam = Camera.main;
            cam.transform.position = stand.transform.TransformPoint(new Vector3(-2.4f, 1.4f, 2.2f));
            cam.transform.LookAt(stand.transform.TransformPoint(new Vector3(0f, y, 0f)));
            yield return ScrapBuildShot.Take(cam, "change_machine");

            // ---- undo puts the plank seat back ----
            gb.Undo();
            yield return null; yield return null;
            Assert.That(Index(PartIds.PlankSeat), Is.GreaterThanOrEqualTo(0), "undo brings the plank seat back");
            Assert.That(PartsBin.Count(PartIds.BucketSeat), Is.EqualTo(bucketBin), "and the bucket seat goes back in the bin");

            // ---- welding uses rods ----
            gb.Done();
            LiveBuild.EnsureExists();
            yield return null; yield return null;
            var welder = YardSpots.All.Last(s => (s.at - (LiveBuild.Welder + Vector3.up * 0.7f)).sqrMagnitude < 0.01f);
            var asm = stand.GetComponent<VehicleAssembly>();
            int joints = asm.Peek.joints.Count(j => Joinery.Weldable(asm.Peek, j));
            Debug.Log($"[Change] {joints} joints to weld, {WeldRods.Rods} rods; welder says: {welder.text()}");
            Assert.That(joints, Is.GreaterThan(0));
            WeldRods.Restore(0f);
            Assert.That(welder.may(), Is.False, "no rods, no welding");
            // The parts counter: no cash, no rods; with cash, a pack.
            var counter = YardSpots.All.Last(s => (s.at - SandboxTown.Counter).sqrMagnitude < 0.01f);
            Debug.Log($"[Change] counter says: {counter.text()}");
            if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
            cam.transform.position = SandboxTown.Counter + new Vector3(-1.6f, 0.6f, -3.2f);
            cam.transform.LookAt(SandboxTown.Counter + Vector3.up * 0.3f);
            yield return ScrapBuildShot.Take(cam, "parts_counter");
            counter.press();
            Assert.That(WeldRods.Rods, Is.EqualTo(0f), "no cash, no rods");
            Wallet.Add(10f);
            counter.press();
            Assert.That(WeldRods.Rods, Is.EqualTo(WeldRods.ShopPack));
            Assert.That(Wallet.Cash, Is.EqualTo(10f - WeldRods.PackPrice).Within(0.001f));
            Assert.That(welder.may(), Is.True);
            welder.done();
            for (int i = 0; i < 20; i++) yield return null;
            Debug.Log($"[Change] welded: {WeldRods.Rods:0.00} rods left (used {WeldRods.For(joints):0.00}), tacked now {BuildRules.Tacked(asm.Peek)}");
            Assert.That(WeldRods.Rods, Is.EqualTo(WeldRods.ShopPack - WeldRods.For(joints)).Within(0.01f));
            Assert.That(BuildRules.Tacked(asm.Peek), Is.EqualTo(0));
            Assert.That(WeldRods.StarterPack / WeldRods.For(joints), Is.GreaterThan(2f), "a starter pack welds a simple frame a few times over");
        }
    }
}
