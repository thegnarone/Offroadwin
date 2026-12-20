using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Crafting;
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
    /// Wooden builds: drawn in the garage from timber, light, fine to drive and over small drops, but a big landing snaps a
    /// beam and the rest drives on. Wooden wheels roll slowly. Ramps and cribbing carry a truck and a sled slides.
    /// </summary>
    public class WoodTest
    {
        static IEnumerator Fixed(float s) { for (float t = 0f; t < s; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate(); }

        static Blueprint Buggy(float rail, float cross, string wheel)
        {
            var b = new Blueprint { name = "Wood buggy", displayName = "Wood buggy" };
            float y = GarageBuilder.RailY, half = PartCatalog.Get(PartIds.MicroFrontAxle).axle.track * 0.5f;
            void T(Vector3 p, Vector3 q, float d) => b.parts.Add(new PartPlacement(PartIds.Tube, p, 1f) { end = q, size = d, welded = true });   // (tacked ones would shake off first)
            foreach (float s in new[] { -0.5f, 0.5f }) T(new Vector3(s, y, -1.25f), new Vector3(s, y, 1.25f), rail);
            foreach (float z in new[] { -1.25f, -0.25f, 1.25f }) T(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z), cross);
            foreach (float z in new[] { 0.85f, -0.85f })
            {
                b.Add(z > 0f ? PartIds.MicroFrontAxle : PartIds.MicroRearAxle, new Vector3(0f, 0f, z), 0.9f);
                foreach (float s in new[] { -half, half }) b.Add(wheel, new Vector3(s, 0f, z), 0.9f);
            }
            b.Add(PartIds.BucketSeat, new Vector3(0f, y + 0.021f, -0.25f), 0.9f);
            b.Add(PartIds.MicroEngine, new Vector3(0f, y + 0.021f, -1.25f), 0.9f);
            return b;
        }

        static Vector3 Flat(float x, float up) { var p = new Vector3(x, 0f, SandboxLayout.KickerZ - 28f); p.y = DeformableTerrain.HeightAt(p) + up; return p; }

        [UnityTest, Timeout(900000)]
        public IEnumerator TimberCarriesUntilItDoesNot()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.gameObject.SetActive(false);
            var input = InputReader.Instance; input.Scripted = true;
            var cam = Camera.main;
            if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
            float lane = SandboxLayout.JumpLaneX[0];
            try
            {
                // ---- weight: timber rails against steel ones ----
                float wood = Buggy(0.08f, 0.08f, PartIds.MicroWheel).parts.Where(p => p.IsTube).Sum(p => p.TubeKg);
                float steel = Buggy(0.06f, 0.042f, PartIds.MicroWheel).parts.Where(p => p.IsTube).Sum(p => p.TubeKg);
                Debug.Log($"[Wood] frame: timber {wood:0.0} kg, steel {steel:0.0} kg");
                Assert.That(Buggy(0.08f, 0.08f, PartIds.MicroWheel).parts.Count(p => p.IsWood), Is.EqualTo(5));
                Assert.That(Scrap.MadeOf(PartCatalog.Get(PartIds.PlankBed))[0].mat, Is.EqualTo(MatKind.Timber));

                // ---- drops from higher and higher ----
                int[] snapped = new int[6]; int n = 0;
                foreach (var (dia, drop) in new[] { (0.08f, 0.3f), (0.08f, 3f), (0.12f, 0.3f), (0.12f, 1.2f), (0.12f, 12f), (0.06f, 5f) })
                {
                    var t = VehicleFactory.Build(Buggy(dia, dia, PartIds.MicroWheel), Flat(lane, 0.3f), Quaternion.identity, seed: 2);
                    yield return Fixed(2f);
                    var ws = t.GetComponent<WoodStress>();
                    Assert.That(ws != null, Is.EqualTo(TubeSizes.IsWood(dia)), "only timber builds have timber to break");
                    float still = ws != null ? ws.Worst : 0f;
                    t.Body.position += Vector3.up * drop;
                    float worst = 0f, g = 0f, lastV = 0f;
                    if (ws != null) { yield return Fixed(0.05f); ws.Listen(); }
                    for (float s = 0f; s < 3f; s += Time.fixedDeltaTime)
                    {
                        yield return new WaitForFixedUpdate();
                        if (ws != null) worst = Mathf.Max(worst, ws.Worst);
                        g = Mathf.Max(g, (t.Body.linearVelocity.y - lastV) / Time.fixedDeltaTime / 9.81f); lastV = t.Body.linearVelocity.y;
                    }
                    int left = t.GetComponent<VehicleAssembly>().Blueprint.parts.Count(p => p.IsTube);
                    snapped[n++] = ws != null ? ws.Snapped : 0;
                    Debug.Log($"[Wood] {dia * 1000f:0} mm, {t.mass:0} kg, dropped {drop:0.0} m: standing still {still * 100f:0}%, worst {worst * 100f:0}%, hardest push {g:0.0} g, snapped {(ws != null ? ws.Snapped : 0)}, {left} of 5 beams left");
                    Assert.That(still, Is.LessThan(0.65f), "just standing there doesn't strain it");
                    Assert.That(left, Is.EqualTo(5 - snapped[n - 1] - (t.TryGetComponent(out TackStress tack) ? tack.Lost : 0)), "what's left is what the blueprint says");
                    Assert.That(t.GetComponent<VehicleAssembly>().parts.All(p => p != null && p.index < t.GetComponent<VehicleAssembly>().Blueprint.parts.Count), Is.True);
                    if (snapped[n - 1] > 0)
                    {
                        // ---- and it still drives ----
                        Vector3 a = t.transform.position;
                        t.hasDriver = true; input.ScriptThrottle = 0.6f;
                        yield return Fixed(3f);
                        input.ScriptThrottle = 0f; t.hasDriver = false;
                        Debug.Log($"[Wood]   drove on {Vector3.Distance(a, t.transform.position):0.0} m after it broke");
                        Assert.That(Vector3.Distance(a, t.transform.position), Is.GreaterThan(3f));
                    }
                    Object.Destroy(t.gameObject);
                    yield return null;
                }
                Assert.That(snapped[0] + snapped[2] + snapped[3] + snapped[5], Is.Zero, "small drops are fine, and steel doesn't snap");
                Assert.That(snapped[1] > 0 && snapped[4] > 0, Is.True, "big ones break timber");

                // ---- wooden wheels against tyres ----
                var speeds = new float[2]; var wobble = new float[2];
                for (int k = 0; k < 2; k++)
                {
                    var t = VehicleFactory.Build(Buggy(0.12f, 0.08f, k == 0 ? PartIds.MicroWheel : PartIds.WheelWood), Flat(lane, 0.3f), Quaternion.Euler(0f, 180f, 0f), seed: 2);
                    Assert.That(t, Is.Not.Null);
                    yield return Fixed(1.5f);
                    if (k == 1)
                    {
                        Vector3 c = t.transform.position;
                        cam.transform.position = c + new Vector3(2.6f, 1.6f, 2.8f); cam.transform.LookAt(c + Vector3.up * 0.4f);
                        yield return ScrapBuildShot.Take(cam, "wood_buggy");
                    }
                    t.hasDriver = true; input.ScriptThrottle = 1f;
                    for (float s = 0f; s < 7f; s += Time.fixedDeltaTime)
                    {
                        yield return new WaitForFixedUpdate();
                        if (s > 3f) wobble[k] = Mathf.Max(wobble[k], Mathf.Abs(t.Body.linearVelocity.y));
                        speeds[k] = Mathf.Max(speeds[k], t.SpeedKmh);
                    }
                    input.ScriptThrottle = 0f;
                    Object.Destroy(t.gameObject);
                    yield return null;
                }
                Debug.Log($"[Wood] flat out for 7 s: tyres {speeds[0]:0} km/h (bobs {wobble[0]:0.00} m/s), wooden wheels {speeds[1]:0} km/h (bobs {wobble[1]:0.00} m/s)");
                Assert.That(speeds[1], Is.LessThan(speeds[0]));
                Assert.That(speeds[1], Is.GreaterThan(8f), "but they do get you there");

                // ---- ramps and cribbing carry a truck ----
                Vector3 at = Flat(lane, 0.02f);
                foreach (float s in new[] { -1f, 1f }) Crafted.Spawn(Crafted.Ramp, at + new Vector3(s * MicroDims.Track * 0.5f, 0f, 4f), Quaternion.identity);
                var cribs = new[] { Crafted.Spawn(Crafted.Crib, at + new Vector3(4f, 0f, 0f), Quaternion.identity), Crafted.Spawn(Crafted.Crib, at + new Vector3(4f, 0.18f, 0f), Quaternion.Euler(0f, 90f, 0f)) };
                var sled = Crafted.Spawn(Crafted.Sled, at + new Vector3(-4f, 0.05f, 0f), Quaternion.identity);
                yield return Fixed(1.5f);
                cam.transform.position = at + new Vector3(1f, 2.6f, -4f); cam.transform.LookAt(at + new Vector3(0f, 0.2f, 2f));
                yield return ScrapBuildShot.Take(cam, "wood_things");
                Assert.That(cribs[1].transform.position.y - cribs[0].transform.position.y, Is.EqualTo(0.16f).Within(0.04f), "cribbing stacks");
                var truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro W", "Ramp user"), at + Vector3.up * 0.3f, Quaternion.identity, seed: 3);
                yield return Fixed(1.5f);
                truck.hasDriver = true;
                float y0 = truck.transform.position.y, top = 0f;
                for (float s = 0f; s < 8f; s += Time.fixedDeltaTime)
                {
                    input.ScriptThrottle = truck.SpeedKmh < 6f ? 0.6f : 0f;
                    yield return new WaitForFixedUpdate();
                    top = Mathf.Max(top, truck.frontLeft.transform.position.y - truck.transform.up.y * 0f - y0);
                    if (truck.frontLeft.transform.position.z > at.z + 4.8f) break;
                }
                input.ScriptThrottle = 0f;
                Debug.Log($"[Wood] on the ramps: front end {top:0.00} m up, {truck.SpeedKmh:0} km/h");
                Assert.That(top, Is.GreaterThan(0.45f), "it climbs the plank ramps");
                Object.Destroy(truck.gameObject);

                // ---- the sled slides with a load ----
                var rb = sled.Body;
                float load = (46f + 150f) * 9.81f; rb.mass = 196f;
                Vector3 from = rb.position;
                for (float s = 0f; s < 3f; s += Time.fixedDeltaTime) { rb.AddForceAtPosition(Vector3.forward * load * 0.45f, sled.transform.TransformPoint(new Vector3(0f, 0.2f, 1.1f))); yield return new WaitForFixedUpdate(); }
                Debug.Log($"[Wood] sled with 150 kg on, pulled at under half its weight: slid {Vector3.Distance(from, rb.position):0.0} m");
                Assert.That(Vector3.Distance(from, rb.position), Is.GreaterThan(3f));
            }
            finally { input.ScriptThrottle = 0f; input.Scripted = false; }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator DrawnAndPaidForInTimber()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true;
            PartsBin.ResetToStarter();
            MaterialStock.Reset();
            yield return SceneManager.LoadSceneAsync("Sandbox");
            for (int i = 0; i < 5; i++) yield return null;
            var sw = VehicleSwitcher.Instance;
            if (sw.Current != null) sw.GetOut();
            var stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
            GarageBuilder.EnsureExists();
            var gb = GarageBuilder.Instance;
            gb.OpenOn(null, stand);
            yield return null;
            float y = GarageBuilder.RailY;
            MaterialStock.Add(MatKind.Logs, 40f);
            var saw = Workbench.SawRecipes.First(r => r.id == "saw.timber");
            float logs = MaterialStock.Kg(MatKind.Logs), had = MaterialStock.Kg(MatKind.Timber), steel0 = MaterialStock.Kg(MatKind.Steel);
            saw.make();
            Assert.That(MaterialStock.Kg(MatKind.Timber), Is.EqualTo(had + Workbench.SawTimber).Within(0.01f));
            gb.PickTube(3);
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f)), Is.True);
            float used = had + Workbench.SawTimber - MaterialStock.Kg(MatKind.Timber);
            Debug.Log($"[Wood] two 2.5 m timbers cost {used:0.0} kg of timber and {steel0 - MaterialStock.Kg(MatKind.Steel):0.0} kg of steel");
            Assert.That(used, Is.EqualTo(5f * TubeSizes.KgPerMetre(0.08f)).Within(0.05f));
            Assert.That(MaterialStock.Kg(MatKind.Steel), Is.EqualTo(steel0).Within(0.01f), "no steel used");
            gb.PickTube(4);
            Assert.That(gb.DrawTube(new Vector3(0.5f, y, 0f), new Vector3(0.5f, y + 0.7f, 0f)), Is.True);
            Assert.That(gb.DrawTube(new Vector3(0.3f, y, -1f), new Vector3(0.3f, y, 1f)), Is.False, "out of timber");
            yield return null;
            VehicleSwitcher.AutoSetup = false;
        }
    }
}
