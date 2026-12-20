using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Terrain;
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
    /// The scrap loop: scrap piles around the map give up axles, wheels, an engine, driveshafts, a seat and a
    /// buggy frame; buried scrap won't come out of the ground until a winch pulls hard enough (digging round
    /// it makes that easier); and the parts build a buggy on the garage dolly stand, which then drives.
    /// </summary>
    public class ScrapBuildTest
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator StripPilesPullBuriedBuildABuggy()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.Restore(new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<float>>());
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            StarterTrucks.EnsureTrailers();
            Wreck.EnsureAll();
            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;

            // ---- Scrap piles ----
            Assert.That(ScrapPiles.Piles.All(p => GameObject.Find(p.name) != null), "every scrap pile is on the map");
            var p0 = GameObject.Find(ScrapPiles.Piles[0].name);
            yield return Shot(cam, p0.transform.TransformPoint(new Vector3(3.5f, 2.6f, -4.5f)), p0.transform.position + Vector3.up * 0.4f, "scrap_pile");
            // Parts lie loose round the first three: pick each up, carry it clear and put it down.
            var taken = LoosePart.All.Where(l => l.id >= ScrapPiles.PileIdBase && l.id < ScrapPiles.PileIdBase + 30).ToList();
            Assert.That(taken.Count, Is.EqualTo(ScrapPiles.Piles.Take(3).Sum(p => p.parts.Length)));
            foreach (var lp in taken)
            {
                Assert.That(lp.Untouched && !lp.Stuck, Is.True, "lies where the map put it");
                lp.PickUp(0);
                Vector3 to = lp.Centre + Vector3.up * 0.8f + Vector3.right;
                for (float t = 0f; t < 0.6f; t += Time.fixedDeltaTime) { lp.Carry(to, Quaternion.identity, Time.fixedDeltaTime); yield return new WaitForFixedUpdate(); }
                lp.Drop();
                Assert.That(lp.Untouched, Is.False);
            }
            yield return Fixed(1.5f);
            yield return Shot(cam, p0.transform.TransformPoint(new Vector3(3.5f, 2.6f, -4.5f)), p0.transform.position + Vector3.up * 0.4f, "scrap_pile_stripped");
            var loose = taken;
            Debug.Log($"[Scrap] took {taken.Count} parts: " + string.Join(", ", loose.Select(l => l.Spec.name)));
            Assert.That(loose.All(l => l.transform.position.y > ScrapPiles.HeightAt(l.transform.position) - 0.5f), "nothing fell through the ground");
            foreach (var l in loose) l.Deliver();

            Assert.That(PartsBin.Count(PartIds.MicroWheel), Is.EqualTo(4));
            Assert.That(PartsBin.Count(PartIds.MicroFrontAxle) + PartsBin.Count(PartIds.MicroRearAxle), Is.EqualTo(3));

            // ---- Buried scrap: a micro truck winches at it ----
            var buried = LoosePart.All.First(l => l.id == ScrapPiles.BuriedIdBase).GetComponent<BuriedScrap>();
            Assert.That(buried.Stuck, Is.True);
            float before = buried.Breakout;
            Debug.Log($"[Scrap] buried frame: {buried.Burial * 100f:0}% under, needs {before / 1000f:0.0} kN");
            yield return Shot(cam, buried.transform.position + new Vector3(-3f, 2f, -3.5f), buried.transform.position, "scrap_buried");
            Vector3 bp = buried.transform.position;
            Vector3 away = new Vector3(-1f, 0f, -0.6f).normalized;
            Vector3 tpos = bp + away * 11f;
            tpos.y = ScrapPiles.HeightAt(tpos) + 0.4f;
            var truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro 9", "Test micro"), tpos, Quaternion.LookRotation(-away), seed: 9);
            var input = InputReader.Instance;
            input.Scripted = true;
            truck.hasDriver = true;
            yield return Fixed(1.5f);
            var winch = truck.GetComponent<Winch>();
            input.ScriptWinch = true;
            yield return Fixed(0.3f);
            Assert.That(winch.Hooked && winch.TargetAnchor != null && winch.TargetAnchor.transform.IsChildOf(buried.transform), Is.True, "the winch hooks the buried frame");
            input.ScriptBrake = 1f;
            input.ScriptReel = 1;
            float maxPull = 0f;
            for (float t = 0f; t < 5f && buried.Stuck; t += Time.fixedDeltaTime) { maxPull = Mathf.Max(maxPull, winch.Tension); yield return new WaitForFixedUpdate(); }
            Debug.Log($"[Scrap] first pull: best {maxPull / 1000f:0.0} kN, needs {buried.Breakout / 1000f:0.0}: {(buried.Stuck ? "still stuck" : "came free")}; truck slid {Vector3.Distance(truck.transform.position, tpos):0.0} m; hud: {BuriedScrap.HudLine(winch)}");
            input.ScriptReel = 0;
            if (buried.Stuck)
            {
                // Dig round it and try again.
                Vector3 fwd = buried.transform.forward; fwd.y = 0f; fwd.Normalize();
                for (int k = 0; k < 3; k++)
                    foreach (float s in new[] { -1.1f, 0f, 1.1f })
                        DeformableTerrain.ApplyStampAll(new TerrainStamp { Kind = StampKind.Dig, Center = bp + fwd * s, Width = 1.3f, Amount = 0.2f, SoilLayer = -1 });
                yield return Fixed(0.5f);
                float after = buried.Breakout;
                Debug.Log($"[Scrap] dug round it: {buried.Burial * 100f:0}% under, needs {after / 1000f:0.0} kN");
                Assert.That(after, Is.LessThan(before * 0.8f), "digging makes it easier");
                input.ScriptReel = 1;
                for (float t = 0f; t < 8f && buried.Stuck; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                input.ScriptReel = 0;
            }
            Assert.That(buried.Stuck, Is.False, "it comes free");
            for (float t = 0f; t < 2f; t += Time.fixedDeltaTime) { input.ScriptReel = 1; yield return new WaitForFixedUpdate(); }
            input.ScriptReel = 0;
            float dragged = Vector3.Distance(bp, buried.transform.position);
            Debug.Log($"[Scrap] freed frame dragged {dragged:0.0} m, now {buried.Burial * 100f:0}% under");
            Assert.That(buried.transform.position.y, Is.GreaterThan(ScrapPiles.HeightAt(buried.transform.position) - 0.4f), "on the ground, not in it");
            yield return Shot(cam, buried.transform.position + new Vector3(-3f, 2f, -3.5f), buried.transform.position, "scrap_buried_free");
            input.ScriptWinch = true; yield return Fixed(0.2f);
            input.ScriptBrake = 0f;
            truck.hasDriver = false;

            // ---- Build the buggy on the stand, on foot (no truck of yours in the garage) ----
            PartsBin.Put(PartIds.MicroEngine, 0.7f);   // the engine pile is further out: pretend it was carried in
            var stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
            Assert.That(stand, Is.Not.Null, "the build stand is in the garage");
            GarageBuilder.EnsureExists();
            var gb = GarageBuilder.Instance;
            gb.OpenOn(null, stand);
            Assert.That(gb.OnLift, Is.EqualTo(stand));
            yield return Shot(cam, null, Vector3.zero, "scrap_stand");
            MaterialStock.Add(MatKind.Steel, 40f);   // steel from the grinder
            float ry = GarageBuilder.RailY;
            Assert.That(gb.DrawTube(new Vector3(0.5f, ry, -1.25f), new Vector3(0.5f, ry, 1.25f)), Is.True);
            foreach (float z in new[] { -1.25f, -0.25f, 1.25f }) Assert.That(gb.DrawTube(new Vector3(-0.5f, ry, z), new Vector3(0.5f, ry, z)), Is.True);
            float half = PartCatalog.Get(PartIds.MicroFrontAxle).axle.track * 0.5f;
            Assert.That(gb.AddPart(PartIds.MicroFrontAxle, new Vector3(0f, 0f, 0.85f)), Is.True);
            Assert.That(gb.AddPart(PartIds.MicroRearAxle, new Vector3(0f, 0f, -0.85f)), Is.True);
            Assert.That(gb.AddPart(PartIds.MicroWheel, new Vector3(half, 0f, 0.85f)), Is.True);
            Assert.That(gb.AddPart(PartIds.MicroWheel, new Vector3(half, 0f, -0.85f)), Is.True);
            Assert.That(gb.AddPart(PartIds.BucketSeat, new Vector3(0f, ry + 0.021f, -0.25f)), Is.True);
            Assert.That(gb.AddPart(PartIds.MicroEngine, new Vector3(0f, ry + 0.021f, -1.25f)), Is.True);
            PartsBin.Put(PartIds.TankSmall, 0.8f);
            Assert.That(gb.AddPart(PartIds.TankSmall, new Vector3(0f, ry + 0.021f, 1.25f)), Is.True);
            Assert.That(stand.displayName, Is.EqualTo("Buggy"));
            Assert.That(gb.LooseCount(), Is.EqualTo(0));
            Debug.Log("[Scrap] buggy parts: " + string.Join(", ", gb.CurrentBlueprint.parts.Select(p => p.part)));
            Assert.That(gb.CurrentBlueprint.parts.Any(p => PartIds.IsDolly(p.part)), Is.False, "no dolly bits left");
            Assert.That(PartsBin.Ids().Any(PartIds.IsDolly), Is.False, "dolly bits don't go in the bin");
            yield return null;
            yield return Shot(cam, null, Vector3.zero, "scrap_buggy_lift");

            // ---- Drive it ----
            Assert.That(gb.TestDrive(), Is.True);
            if (chase != null) chase.enabled = false;
            yield return Fixed(1f);
            FuelSystem.On(stand).Pour(10f);
            stand.hasDriver = true;
            Vector3 start = stand.transform.position;
            input.ScriptThrottle = 0.8f;
            for (float t = 0f; t < 5f; t += Time.fixedDeltaTime) { input.ScriptSteer = t > 2.5f ? 0.3f : 0f; yield return new WaitForFixedUpdate(); }
            input.ScriptThrottle = 0f; input.ScriptSteer = 0f;
            float driven = Vector3.Distance(start, stand.transform.position);
            Debug.Log($"[Scrap] buggy: {stand.mass:0} kg, drove {driven:0.0} m, {stand.SpeedKmh:0} km/h, tilt {Vector3.Angle(stand.transform.up, Vector3.up):0}");
            Assert.That(driven, Is.GreaterThan(8f), "the buggy drives");
            Assert.That(Vector3.Angle(stand.transform.up, Vector3.up), Is.LessThan(30f), "on its wheels");
            yield return Shot(cam, stand.transform.TransformPoint(new Vector3(-3.5f, 2f, 3.5f)), stand.transform.position + Vector3.up * 0.6f, "scrap_buggy");
            input.Scripted = false;
        }

        /// <summary>The game loop start: on foot in town, no truck, an empty bin, and B inside the garage opens the stand.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator ScratchStartOnFoot()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true;
            VehicleSwitcher.ScratchStart = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("Sandbox");
                yield return null;
                yield return null;
                var sw = VehicleSwitcher.Instance;
                Assert.That(sw, Is.Not.Null);
                Assert.That(sw.OnFoot, Is.True, "you start on foot");
                Assert.That(GameObject.Find("Micro 1 (white)"), Is.Null, "no starter truck");
                Assert.That(PartsBin.Ids().Any(), Is.False, "nothing in the bin");
                Vector3 p = sw.player.transform.position;
                Assert.That(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(VehicleSwitcher.ScratchSpot.x, VehicleSwitcher.ScratchSpot.z)), Is.LessThan(2f), "at the yard gate");
                Assert.That(Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).All(t => t.name.StartsWith("Stand ")), Is.True, "no trucks or trailers but the stand");
                var stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
                Assert.That(VehicleSwitcher.MayDrive(stand), Is.True);
                // Walk into the garage and press B: the stand goes up on the lift.
                sw.player.Teleport(SandboxTown.Home(663f, SandboxTown.Ground + 0.1f, 520f), 0f);
                yield return new WaitForFixedUpdate();
                var input = InputReader.Instance;
                input.Scripted = true;
                input.ScriptBuild = true;
                for (int i = 0; i < 5; i++) yield return null;
                Assert.That(GarageBuilder.Open, Is.False, "not with bare hands");
                Offroad.Tools.Hotbar.Give(Offroad.Tools.Tool.Wrench);
                input.ScriptBuild = true;
                for (int i = 0; i < 5; i++) yield return null;
                var gb = GarageBuilder.Instance;
                Assert.That(GarageBuilder.Open, Is.True, "B on foot in the garage opens the build screen");
                Assert.That(gb.OnLift, Is.EqualTo(stand), "with the stand on the lift");
                Assert.That(gb.Done(), Is.True);
                yield return null;
                Assert.That(sw.player.gameObject.activeSelf, Is.True, "you're back on your feet");
                input.Scripted = false;
            }
            finally { VehicleSwitcher.ScratchStart = false; }
        }

        /// <summary>Unbolt what's in a swap-only slot, drop the new part in, bolt it all down.</summary>
        static void Swap(GarageBuilder gb, string slot, string partId)
        {
            foreach (var p in InSlot(gb, slot)) gb.Work(p, -1, 20f);
            Fit(gb, slot, partId);
        }

        static void Fit(GarageBuilder gb, string slot, string partId)
        {
            var s = gb.Slots.First(x => x.name == slot);
            Assert.That(gb.CanDrop(partId, s, out string why), Is.True, $"{slot}: {why}");
            Assert.That(gb.Drop(partId, s), Is.True, $"{partId} goes in {slot}");
            foreach (var p in InSlot(gb, slot)) gb.Work(p, 1, 20f);
        }

        static System.Collections.Generic.List<PartPlacement> InSlot(GarageBuilder gb, string slot)
        {
            var s = gb.Slots.First(x => x.name == slot);
            return gb.CurrentBlueprint.parts.FindAll(s.Holds);
        }

        static IEnumerator Fixed(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }

        /// <summary>A picture; `pos` null keeps the camera where it is (the garage camera).</summary>
        static IEnumerator Shot(Camera cam, Vector3? pos, Vector3 look, string name)
        {
            for (int i = 0; i < 10; i++)
            {
                if (pos.HasValue) cam.transform.SetPositionAndRotation(pos.Value, Quaternion.LookRotation(look - pos.Value));
                yield return null;
            }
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
