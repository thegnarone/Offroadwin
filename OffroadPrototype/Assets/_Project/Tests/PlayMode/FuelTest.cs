using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Crafting;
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
    /// Petrol: tanks hold what their size says, driving burns it, a hole squirts as physics says and stops at its own height,
    /// dry means coasting to a stop, and a can fills at the pump, pours, siphons, and its fuel survives saving and rebuilding.
    /// </summary>
    public class FuelTest
    {
        static IEnumerator Fixed(float s) { for (float t = 0f; t < s; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate(); }

        [UnityTest, Timeout(900000)]
        public IEnumerator BurnsLeaksAndRunsDry()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.gameObject.SetActive(false);
            var input = InputReader.Instance; input.Scripted = true;
            var cam = Camera.main;
            if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
            FuelSystem.Needed = true; FuelSystem.Thirst = 5f;
            try
            {
                foreach (var id in new[] { PartIds.TankSmall, PartIds.TankFlat, PartIds.TankDrum }) Debug.Log($"[Fuel] {PartCatalog.Get(id).name}: {PartCatalog.Get(id).tank.Litres:0.0} litres");
                Assert.That(PartCatalog.Get(PartIds.TankDrum).tank.Litres, Is.InRange(195f, 225f), "an oil drum holds about 210 litres");

                var at = new Vector3(SandboxLayout.JumpLaneX[0], 0f, SandboxLayout.KickerZ - 28f); at.y = DeformableTerrain.HeightAt(at) + 0.3f;
                var truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro F", "Fuel test"), at, Quaternion.Euler(0f, 180f, 0f), seed: 3);
                var f = FuelSystem.On(truck);
                Assert.That(f.Tanks.Count, Is.EqualTo(1));
                yield return Fixed(1.5f);
                float dryKg = truck.Body.mass;

                // ---- empty: it won't go ----
                truck.hasDriver = true; input.ScriptThrottle = 1f;
                yield return Fixed(2f);
                Assert.That(truck.SpeedKmh, Is.LessThan(2f), "an empty tank goes nowhere");
                Assert.That(truck.engineDead, Is.True);

                // ---- fuel in: it goes, and drinks ----
                Assert.That(f.Pour(1000f), Is.EqualTo(f.Capacity).Within(0.01f), "it takes what fits");
                yield return Fixed(0.1f);
                Debug.Log($"[Fuel] full tank {f.Litres:0.0} L, truck {dryKg:0} kg dry, {truck.Body.mass:0} kg full");
                Assert.That(truck.Body.mass - dryKg, Is.EqualTo(f.Litres * FuelSystem.KgPerLitre).Within(0.6f));
                float had = f.Litres;
                yield return Fixed(6f);
                float hard = had - f.Litres;
                Assert.That(truck.SpeedKmh, Is.GreaterThan(15f));
                input.ScriptThrottle = 0f; input.ScriptBrake = 0.4f; yield return Fixed(3f); input.ScriptBrake = 0f;
                had = f.Litres; yield return Fixed(6f);
                float idle = had - f.Litres;
                Debug.Log($"[Fuel] flat out {hard * 10f:0.00} L/min, ticking over {idle * 10f:0.000} L/min: {f.Capacity / Mathf.Max(hard * 10f, 1e-4f):0} minutes flat out on a tank");
                Assert.That(hard, Is.GreaterThan(idle * 3f));
                Assert.That(f.Capacity / (hard * 10f), Is.GreaterThan(12f), "generous");

                // ---- running dry: coast, nothing breaks ----
                Debug.Log($"[Fuel] before the dry run: at {truck.transform.position}, gear {truck.Gear}, {truck.SpeedKmh:0} km/h, tilt {Vector3.Angle(truck.transform.up, Vector3.up):0}");
                truck.Body.position = at; truck.Body.rotation = Quaternion.Euler(0f, 180f, 0f); truck.Body.linearVelocity = Vector3.zero; truck.Body.angularVelocity = Vector3.zero;
                yield return Fixed(1f);
                input.ScriptThrottle = 1f; yield return Fixed(4f);
                f.Draw(1000f); f.Pour(0.02f);
                float fast = truck.SpeedKmh;
                Assert.That(fast, Is.GreaterThan(10f), "rolling before it runs dry");
                yield return Fixed(12f);
                Debug.Log($"[Fuel] ran dry at {fast:0} km/h, 12 s later {truck.SpeedKmh:0} km/h");
                Assert.That(f.Dry && truck.engineDead, Is.True);
                Assert.That(truck.SpeedKmh, Is.LessThan(fast * 0.75f));
                input.ScriptThrottle = 0f; truck.hasDriver = false;
                yield return Fixed(2f);

                // ---- a hole half way up ----
                f.Pour(1000f);
                var tank = f.Tanks[0];
                f.Puncture(tank, tank.middle + new Vector3(0f, 0f, -0.3f), 78.5f);   // 10 mm across, in the back, at half height
                float head = FuelSystem.HeadAbove(tank, tank.holes[0]);
                Assert.That(head, Is.EqualTo(0.1f).Within(0.02f));
                had = f.Litres; yield return Fixed(5f);
                float want = 0.62f * 78.5e-6f * Mathf.Sqrt(2f * 9.81f * head) * 1000f * 5f;
                Debug.Log($"[Fuel] a 10 mm hole with {head * 100f:0} cm over it: lost {had - f.Litres:0.00} L in 5 s (sums say {want:0.00})");
                Assert.That(had - f.Litres, Is.EqualTo(want).Within(want * 0.15f));
                Vector3 hole = tank.World(tank.holes[0].at), back = -truck.transform.forward;
                cam.transform.position = hole + back * 1.3f - truck.transform.right * 0.55f + Vector3.up * 0.1f; cam.transform.LookAt(hole + back * 0.15f + Vector3.down * 0.15f);
                yield return ScrapBuildShot.Take(cam, "fuel_leak");
                Assert.That(f.Leaking, Is.True);
                Time.timeScale = 4f;
                for (float t = 0f; t < 900f && FuelSystem.HeadAbove(tank, tank.holes[0]) > 0.0015f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                Time.timeScale = 1f;
                Debug.Log($"[Fuel] it stopped at {f.Litres:0.0} of {f.Capacity:0.0} L");
                Assert.That(f.Litres / f.Capacity, Is.EqualTo(0.5f).Within(0.06f), "it stops when the level reaches the hole");
                tank.holes[0].plugged = true;

                // ---- rebuilt: the fuel stays ----
                float before = f.Litres;
                Assert.That(VehicleFactory.Rebuild(truck, truck.GetComponent<VehicleAssembly>().Blueprint), Is.True);
                yield return Fixed(0.2f);
                Assert.That(f.Litres, Is.EqualTo(before).Within(0.01f));
                Assert.That(f.Tanks[0].holes.Count == 1 && f.Tanks[0].holes[0].plugged, Is.True);
            }
            finally { FuelSystem.Needed = false; Time.timeScale = 1f; input.ScriptThrottle = 0f; input.ScriptBrake = 0f; input.Scripted = false; }
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator FilledAndPouredByHand()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true; VehicleSwitcher.ScratchStart = true;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null; yield return null;
            var cam = Camera.main;
            if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
            var input = InputReader.Instance; input.Scripted = true;
            var me = VehicleSwitcher.Instance.player; var hands = SalvageHands.Instance;
            try
            {
                Assert.That(FuelSystem.Needed, Is.True, "the scratch game needs petrol");
                Assert.That(FuelSystem.Needed && LoosePart.All.Any(p => p.partId == PartIds.TankSmall), Is.True, "and there is a tank lying in the yard");
                var can = LoosePart.All.First(p => p.id == Crafted.FirstCan);
                Assert.That(can.amount, Is.EqualTo(10f).Within(0.01f));
                float light = can.Body.mass;
                hands.PickUp(can);

                // ---- the pump ----
                Vector3 pump = SandboxTown.Pumps[0];
                me.Teleport(new Vector3(pump.x - 1.3f, SandboxTown.Ground + 0.1f, pump.z), 90f);
                can.Settle(me.transform.position + me.transform.forward * 0.6f + Vector3.up * 0.6f, Quaternion.identity);
                hands.PickUp(can);
                yield return Fixed(0.3f);
                input.ScriptPrimary = true;
                yield return Fixed(6f);
                input.ScriptPrimary = false;
                Debug.Log($"[Fuel] at the pump: can holds {can.amount:0.0} L, weighs {can.Body.mass:0.0} kg (was {light:0.0})");
                Assert.That(can.amount, Is.EqualTo(Crafted.CanLitres).Within(0.05f));
                Assert.That(can.Body.mass, Is.GreaterThan(light + 6f));

                // ---- a vehicle ----
                var at = new Vector3(684f, SandboxTown.Ground + 0.3f, 500f);
                var truck = VehicleFactory.Build(Blueprints.MicroTruck("Stand 9", "Fuel test"), at, Quaternion.identity, seed: 3);
                VehicleSwitcher.Instance.Register(truck);
                yield return Fixed(1f);
                me.Teleport(at + new Vector3(-1.9f, 0f, 0f), 90f);
                can.Settle(me.transform.position + me.transform.forward * 0.4f + Vector3.up * 0.6f, Quaternion.identity);
                hands.PickUp(can);
                yield return Fixed(0.3f);
                input.ScriptPrimary = true;
                yield return Fixed(5f);
                input.ScriptPrimary = false;
                var f = FuelSystem.On(truck);
                Debug.Log($"[Fuel] poured: truck has {f.Litres:0.0} L, can {can.amount:0.0} L");
                Assert.That(f.Litres, Is.GreaterThan(3f));
                Assert.That(f.Litres + can.amount, Is.EqualTo(Crafted.CanLitres).Within(0.1f), "none lost");

                // ---- siphoning a wreck ----
                int cars = Wreck.All.Count(w => SalvageHands.LeftIn(w) > 0f);
                Debug.Log($"[Fuel] {cars} of {Wreck.All.Count} wrecks have petrol, {Wreck.All.Sum(w => SalvageHands.LeftIn(w)):0} L in all");
                Assert.That(cars, Is.GreaterThan(3));
            }
            finally { input.ScriptPrimary = false; input.Scripted = false; VehicleSwitcher.AutoSetup = false; VehicleSwitcher.ScratchStart = false; FuelSystem.Needed = false; }
        }
    }
}
