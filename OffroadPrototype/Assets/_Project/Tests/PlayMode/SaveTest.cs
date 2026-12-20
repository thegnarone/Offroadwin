using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Offroad.Crafting;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Saving;
using Offroad.Terrain;
using Offroad.Tools;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.Wilderness;
using Offroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// Change a bit of everything in the scratch game, save, load the map again from nothing and carry on:
    /// it all has to be where it was. Then the same save on a "changed map", and starting over.
    /// Saves into a folder of its own, never the player's.
    /// </summary>
    public class SaveTest
    {
        static IEnumerator Fixed(float s) { for (float t = 0f; t < s; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate(); }
        static LoosePart Thing(string id, Vector3 at) => LoosePart.Spawn(id, 0.6f, PartLooks.Make(id, 0.6f), at, Quaternion.identity);
        static LoosePart ById(int id) => LoosePart.All.Find(p => p != null && p.id == id && !p.Delivered);
        static Vector3 Ground(float x, float z) { var p = new Vector3(x, 0f, z); p.y = ScrapPiles.HeightAt(p); return p; }

        static IEnumerator Fresh()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true;
            VehicleSwitcher.ScratchStart = true;
            VehicleSwitcher.Busy = false;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null; yield return null;
            var chase = Camera.main.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator EverythingIsWhereYouLeftIt()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/savetest"));
            if (File.Exists(Path.Combine(dir, "scratch.save"))) File.Delete(Path.Combine(dir, "scratch.save"));
            SaveGame.Folder = dir;
            int world = SaveGame.World;
            try
            {
                yield return Fresh();
                Assert.That(SaveGame.Instance, Is.Not.Null);
                Assert.That(SaveGame.Asking, Is.False, "nothing saved yet: you just start");
                var cam = Camera.main;

                // ---- the garage ----
                MaterialStock.Add(MatKind.Steel, 123.5f); MaterialStock.Add(MatKind.Logs, 60f); MaterialStock.Add(MatKind.Rubber, 40f);
                PartsBin.Put(PartIds.MicroWheel, 0.7f); PartsBin.Put(PartIds.MicroWheel, 0.4f);
                Hotbar.Give(Tool.Axe, quiet: true);
                var axe = ToolPickup.All.Find(t => t.tool == Tool.Axe);
                if (axe != null) Object.Destroy(axe.gameObject);
                Workbench.HandBits = 1;
                Offroad.Yard.YardJobs.Set(Offroad.Yard.YardJobs.Job.Grinder | Offroad.Yard.YardJobs.Job.Roof);

                // ---- a vehicle of your own, out in the yard, with something strapped on ----
                foreach (var id in new[] { PartIds.MicroFrontAxle, PartIds.MicroRearAxle, PartIds.MicroWheel, PartIds.MicroWheel, PartIds.MicroWheel, PartIds.MicroWheel, PartIds.BucketSeat, PartIds.MicroEngine, PartIds.LogBed }) PartsBin.Put(id, 0.8f);
                MaterialStock.Add(MatKind.Steel, 60f);
                var stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
                var gb = GarageBuilder.Instance;
                gb.OpenOn(null, stand);
                yield return null;
                float y = GarageBuilder.RailY, half = PartCatalog.Get(PartIds.MicroFrontAxle).axle.track * 0.5f;
                gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f));
                foreach (float z in new[] { -1.25f, -0.25f, 0.4f, 1.25f }) gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z));
                gb.AddPart(PartIds.MicroFrontAxle, new Vector3(0f, 0f, 0.85f)); gb.AddPart(PartIds.MicroRearAxle, new Vector3(0f, 0f, -0.85f));
                gb.AddPart(PartIds.MicroWheel, new Vector3(half, 0f, 0.85f)); gb.AddPart(PartIds.MicroWheel, new Vector3(half, 0f, -0.85f));
                gb.AddPart(PartIds.BucketSeat, new Vector3(0f, y + 0.021f, 0.4f)); gb.AddPart(PartIds.MicroEngine, new Vector3(0f, y + 0.021f, 1.0f));
                gb.AddPart(PartIds.LogBed, new Vector3(0f, y + 0.021f, -0.8f));
                Assert.That(gb.TestDrive(), Is.True);
                yield return Fixed(1f);
                if (!VehicleSwitcher.Instance.OnFoot) VehicleSwitcher.Instance.GetOut();
                stand.hasDriver = false;
                stand.TeleportTo(Ground(690f, 505f), 40f);
                yield return Fixed(5f);
                Assert.That(GameObject.Find("Stand 2"), Is.Not.Null, "an empty stand waits in the garage once the first build has left");
                var strapped = Thing(PartIds.MicroWheel, stand.transform.TransformPoint(new Vector3(0f, y + 0.5f, -0.8f)));
                yield return Fixed(2f);
                strapped.Strap(stand);

                // ---- a cart with things on it ----
                MaterialStock.Add(MatKind.Logs, 30f);
                Assert.That(Workbench.Make(Workbench.FieldRecipes.First(r => r.id == Crafted.Cart)), Is.True);
                var cart = Handcart.All[0];
                cart.Part.Settle(Ground(640f, 480f) + Vector3.up * 0.1f, Quaternion.identity);
                yield return Fixed(1f);
                var onCart = Thing(PartIds.MicroEngine, cart.transform.position + Vector3.up * 3f);
                Assert.That(cart.Put(onCart), Is.True);

                // ---- the ground ----
                Vector3 hole = Ground(600f, 470f), heap = Ground(606f, 470f);
                for (int i = 0; i < 6; i++) DeformableTerrain.ApplyStampAll(new TerrainStamp { Kind = StampKind.Dig, Center = hole, Width = 1.5f, Amount = 0.15f, SoilLayer = 1, PaintStrength = 1f });
                for (int i = 0; i < 4; i++) DeformableTerrain.ApplyStampAll(new TerrainStamp { Kind = StampKind.Fill, Center = heap, Width = 1.5f, Amount = 0.15f, SoilLayer = 1, PaintStrength = 1f, NewSoil = 1 });
                float holeY = ScrapPiles.HeightAt(hole), heapY = ScrapPiles.HeightAt(heap);
                string heapSoil = DeformableTerrain.At(heap).SampleSoil(heap).Name;
                Assert.That(hole.y - holeY, Is.GreaterThan(0.5f));

                // ---- a wreck, a tree, a boulder ----
                var wreck = Wreck.Pickup;
                var off = wreck.Work(0, -1, BoltTuning.NutsPerPart * BoltTuning.SecondsPerNut + 0.1f, 1f);
                var wild = Wild.Instance;
                var wood = new Vector3(SandboxWorld.WoodX, 0f, SandboxWorld.WoodZ);
                var trees = wild.Things.Where(t => t.kind == WildKind.Tree && !t.dead && t.size > 8f).OrderBy(t => Vector3.Distance(t.pos, wood)).Take(2).ToList();
                wild.Do(new WildEvent { Number = trees[0].number, What = (byte)Act.Fell, V = Vector3.right });
                wild.Do(new WildEvent { Number = trees[1].number, What = (byte)Act.Fell, V = Vector3.back });
                yield return Fixed(12f);
                var trunk = ById(Wild.Id(trees[0], Wild.MainId));
                var lying = ById(Wild.Id(trees[1], Wild.MainId));
                wild.Do(new WildEvent { Number = trees[0].number, What = (byte)Act.Cut, Pos = trunk.transform.position, Rot = trunk.transform.rotation });
                var rock = wild.Things.Where(t => t.kind == WildKind.Rock && t.size > 0.7f).OrderBy(t => Vector3.Distance(t.pos, wood)).First();
                wild.TearOut(rock, Vector3.forward, 0.2f);

                // ---- something delivered, and something from a heap carried off ----
                var heapThings = LoosePart.All.Where(l => l.Untouched && !l.Stuck && l.GetComponent<BuriedScrap>() == null).OrderBy(l => Vector3.Distance(l.transform.position, new Vector3(640f, 0f, 472f))).Take(2).ToList();
                int delivered = heapThings[0].id, moved = heapThings[1].id;
                heapThings[0].Deliver();
                heapThings[1].PickUp(0); heapThings[1].Drop();
                heapThings[1].Body.position = heapThings[1].transform.position = Ground(632f, 476f) + Vector3.up;
                yield return Fixed(6f);

                Vector3 you = Ground(645f, 468f);
                VehicleSwitcher.Instance.player.Teleport(you + Vector3.up * 0.05f, 77f);
                yield return Fixed(0.5f);

                // Write down where everything is.
                float steel = MaterialStock.Kg(MatKind.Steel);
                int wheels = PartsBin.Count(PartIds.MicroWheel), nextId = LoosePart.NextId;
                Vector3 car = stand.transform.position; float carMass = stand.mass; int carParts = stand.GetComponent<VehicleAssembly>().parts.Count;
                var before = LoosePart.All.Where(l => !l.Delivered && !l.Untouched).ToDictionary(l => l.id, l => (l.Spec.name, l.transform.position, l.Spec.massKg));
                var alive = new HashSet<int>(LoosePart.All.Where(l => !l.Delivered).Select(l => l.id));
                int strapId = strapped.id, cargoId = onCart.id, cartId = cart.Part.id, offId = off.id, lyingId = lying.id;
                yield return Pic(cam, new Vector3(632f, 0f, 462f), new Vector3(604f, 0f, 471f), "save_before");
                SaveGame.Instance.Save(wait: true);
                Assert.That(File.Exists(SaveGame.FilePath), Is.True);
                Debug.Log($"[SaveTest] {before.Count} loose things moved or made, file {new FileInfo(SaveGame.FilePath).Length / 1024} KB");

                // ---- the whole map again from nothing ----
                yield return Fresh();
                Assert.That(SaveGame.Asking, Is.True, "it asks: carry on or start over");
                Assert.That(VehicleSwitcher.Busy, Is.True);
                Assert.That(MaterialStock.Kg(MatKind.Steel), Is.Zero);
                Assert.That(ScrapPiles.HeightAt(hole), Is.EqualTo(hole.y).Within(0.02f), "the map itself is untouched");
                SaveGame.Instance.CarryOn();
                Assert.That(SaveGame.Asking || VehicleSwitcher.Busy, Is.False);
                yield return Fixed(3f);

                Assert.That(MaterialStock.Kg(MatKind.Steel), Is.EqualTo(steel).Within(0.05f));
                Assert.That(PartsBin.Count(PartIds.MicroWheel), Is.EqualTo(wheels));
                Assert.That(Hotbar.Has(Tool.Axe), Is.True); Assert.That(Hotbar.Has(Tool.Shovel), Is.False);
                Assert.That(Offroad.Yard.YardJobs.Done, Is.EqualTo(Offroad.Yard.YardJobs.Job.Grinder | Offroad.Yard.YardJobs.Job.Roof), "the yard is as mended as you left it");
                Assert.That(Grinder.Seized, Is.False); Assert.That(GameObject.Find("Yard: roof mended"), Is.Not.Null);
                Assert.That(ToolPickup.All.Any(t => t.tool == Tool.Axe), Is.False); Assert.That(ToolPickup.All.Any(t => t.tool == Tool.Shovel), Is.True);
                Assert.That(Workbench.BestTool, Is.EqualTo(HandTool.Ratchet));
                Assert.That(ScrapPiles.HeightAt(hole), Is.EqualTo(holeY).Within(0.01f), "the hole");
                Assert.That(ScrapPiles.HeightAt(heap), Is.EqualTo(heapY).Within(0.01f), "the heap");
                Assert.That(DeformableTerrain.At(heap).SampleSoil(heap).Name, Is.EqualTo(heapSoil));
                Assert.That(Physics.Raycast(hole + Vector3.up * 5f, Vector3.down, out var hit, 10f) ? hit.point.y : 0f, Is.EqualTo(holeY).Within(0.05f), "you can stand in it");
                Assert.That(Vector3.Distance(VehicleSwitcher.Instance.player.transform.position, you), Is.LessThan(0.5f));

                stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
                Debug.Log($"[SaveTest] vehicle {Vector3.Distance(stand.transform.position, car):0.00} m from where it was, {stand.mass:0} of {carMass:0} kg, {stand.GetComponent<VehicleAssembly>().parts.Count} of {carParts} parts");
                Assert.That(Vector3.Distance(stand.transform.position, car), Is.LessThan(0.3f));
                Assert.That(stand.mass, Is.EqualTo(carMass).Within(0.5f));
                Assert.That(stand.GetComponent<VehicleAssembly>().parts.Count, Is.EqualTo(carParts));
                Assert.That(GameObject.Find("Stand 2"), Is.Not.Null);
                Assert.That(ById(strapId).StrappedTo, Is.SameAs(stand), "still strapped down");
                Assert.That(ById(cartId).GetComponent<Handcart>().Cargo.Count, Is.EqualTo(1));
                Assert.That(ById(cargoId).Cart, Is.SameAs(ById(cartId).GetComponent<Handcart>()), "still on the cart");

                Assert.That(Wreck.Pickup.points[0].Removed, Is.True); Assert.That(ById(offId), Is.Not.Null, "the wheel off the wreck");
                wild = Wild.Instance;
                Assert.That(wild.Get(trees[0].number).felled && wild.Get(trees[0].number).cut && wild.Get(trees[1].number).felled && wild.Get(rock.number).gone, Is.True);
                Assert.That(Vector3.Angle(ById(lyingId).transform.up, Vector3.up), Is.GreaterThan(60f), "the felled tree is still lying down");
                Assert.That(ById(delivered), Is.Null, "what you delivered doesn't come back"); Assert.That(ById(moved), Is.Not.Null);

                // Every single loose thing.
                var now = new HashSet<int>(LoosePart.All.Where(l => !l.Delivered).Select(l => l.id));
                var missing = alive.Except(now).ToList(); var extra = now.Except(alive).ToList();
                float worst = 0f; string who = "";
                foreach (var kv in before)
                {
                    var l = ById(kv.Key);
                    if (l == null) continue;
                    Assert.That(l.Spec.name, Is.EqualTo(kv.Value.name)); Assert.That(l.Spec.massKg, Is.EqualTo(kv.Value.massKg).Within(0.1f));
                    float d = Vector3.Distance(l.transform.position, kv.Value.position);
                    if (d > worst) { worst = d; who = l.name; }
                }
                Debug.Log($"[SaveTest] {now.Count} things, {missing.Count} missing, {extra.Count} extra; the furthest out of place is {who}, {worst:0.00} m");
                Assert.That(missing, Is.Empty); Assert.That(extra, Is.Empty);
                Assert.That(worst, Is.LessThan(0.5f));
                var fresh = Thing(PartIds.MicroWheel, Ground(650f, 470f) + Vector3.up);
                Assert.That(fresh.id, Is.GreaterThanOrEqualTo(100000 + nextId), "new things get new numbers");
                yield return Pic(Camera.main, new Vector3(632f, 0f, 462f), new Vector3(604f, 0f, 471f), "save_after");

                // A second save and load of the loaded game changes nothing.
                fresh.Consume();
                SaveGame.Instance.Save();
                while (!SaveGame.Instance.Written) yield return null;

                // ---- the map has changed since: you keep the garage and the vehicles ----
                SaveGame.World = world + 1;
                yield return Fresh();
                SaveGame.Instance.CarryOn();
                yield return Fixed(2f);
                Assert.That(MaterialStock.Kg(MatKind.Steel), Is.EqualTo(steel).Within(0.05f));
                Assert.That(ScrapPiles.HeightAt(hole), Is.EqualTo(hole.y).Within(0.02f));
                Assert.That(GameObject.Find("Stand 1").GetComponent<VehicleAssembly>().parts.Count, Is.EqualTo(carParts));
                Assert.That(Handcart.All.Count, Is.EqualTo(1));
                Assert.That(Wild.Instance.History, Is.Empty);
                SaveGame.World = world;

                // ---- start over: asks twice, keeps the old one ----
                yield return Fresh();
                SaveGame.Instance.StartOver();
                Assert.That(SaveGame.Asking, Is.True, "it asks again first");
                SaveGame.Instance.StartOver();
                Assert.That(SaveGame.Asking || VehicleSwitcher.Busy, Is.False);
                Assert.That(MaterialStock.Kg(MatKind.Steel), Is.Zero);
                Assert.That(File.Exists(SaveGame.FilePath), Is.False);
                Assert.That(File.Exists(Path.Combine(dir, "scratch.old.save")), Is.True);
            }
            finally
            {
                SaveGame.World = world; SaveGame.Folder = null;
                VehicleSwitcher.ScratchStart = false; VehicleSwitcher.Busy = false;
                if (SaveGame.Instance != null) Object.Destroy(SaveGame.Instance.gameObject);
            }
        }

        static IEnumerator Pic(Camera cam, Vector3 from, Vector3 at, string name)
        {
            from = Ground(from.x, from.z) + Vector3.up * 4f; at = Ground(at.x, at.z);
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            if (GroundCover.Instance != null) GroundCover.Instance.DrawFor(from, 400);
            yield return ScrapBuildShot.Take(cam, name);
        }
    }
}
