using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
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
    /// The scrap dealer in town: junk and bundles left on his scale are bought and the cash is yours; your tools are
    /// not; and a truck parked on the scale sells what's in its bed.
    /// </summary>
    public class SellScrapTest
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator LeftOnTheScaleIsSold()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            VehicleSwitcher.ScratchStart = false;
            FuelSystem.Needed = false;
            Wallet.Reset();
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            Assert.That(GameObject.Find("Scrap dealer"), Is.Not.Null, "the weighbridge is in town");
            Vector3 c = ScrapDealer.ScaleCentre;

            // Junk, a bundle of steel and a motor (copper) dropped on the plate.
            var tyre = Drop(Junk.Tyre, c + new Vector3(-2.5f, 0f, -2f), 11);
            var motor = Drop(Junk.Motor, c + new Vector3(2.5f, 0f, -2f), 12);
            var steel = Bundles.Spawn(MatKind.Steel, 20f, c + new Vector3(0f, 0.6f, -2.5f), Quaternion.identity);
            float tyreP = ScrapDealer.Price(tyre), motorP = ScrapDealer.Price(motor), steelP = ScrapDealer.Price(steel);
            Debug.Log($"[Scrap] prices: tyre {tyreP:0.00}, motor {motorP:0.00}, 20 kg steel {steelP:0.00}");
            Assert.That(tyreP, Is.GreaterThan(0f)); Assert.That(steelP, Is.EqualTo(5f).Within(0.01f));
            Assert.That(motorP, Is.GreaterThan(steelP), "copper pays better than plain steel");
            for (float t = 0f; t < 4f && (tyre != null || motor != null || steel != null); t += Time.deltaTime) yield return null;
            Assert.That(tyre == null && motor == null && steel == null, Is.True, "all three were bought");
            Assert.That(Wallet.Cash, Is.EqualTo(tyreP + motorP + steelP).Within(0.01f));
            Assert.That(Wallet.Earned, Is.True);

            // Off the scale, nothing happens.
            var kept = Bundles.Spawn(MatKind.Steel, 20f, c + new Vector3(0f, 0.6f, -7f), Quaternion.identity);
            float before = Wallet.Cash;
            yield return new WaitForSeconds(2.5f);
            Assert.That(kept != null && Wallet.Cash == before, Is.True, "a bundle in the street isn't sold");
            Object.Destroy(kept.gameObject);

            // A truck parked on the scale sells the load in its bed.
            var truck = VehicleFactory.Build(Blueprints.MicroTruck("Stand 9", "Seller"), c + Vector3.up * 0.6f, Quaternion.identity, seed: 3);
            yield return new WaitForSeconds(1.5f);
            var bed = truck.transform.TransformPoint(new Vector3(0f, 1.3f, -0.9f));
            var load = Bundles.Spawn(MatKind.Copper, 4f, bed, truck.transform.rotation);
            before = Wallet.Cash;
            for (float t = 0f; t < 5f && load != null; t += Time.deltaTime) yield return null;
            Assert.That(load == null, Is.True, "what's in the bed of a truck parked on the scale is bought");
            Assert.That(Wallet.Cash - before, Is.EqualTo(20f).Within(0.01f), "4 kg of copper at $5");
            Debug.Log($"[Scrap] cash at the end: {Wallet.Text(Wallet.Cash)}");
            var cam = Camera.main;
            if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
            cam.transform.position = c + new Vector3(-9f, 4.5f, -13f);
            cam.transform.LookAt(c + new Vector3(1f, 1.2f, 1f));
            yield return ScrapBuildShot.Take(cam, "scrap_dealer");
        }

        static LoosePart Drop(string id, Vector3 at, int seed)
        {
            var lp = ScrapPiles.LayDown(id, at, 0f, 0.4f, 900000 + seed);
            lp.Settle(lp.transform.position + Vector3.up * 0.3f, lp.transform.rotation);
            lp.Body.WakeUp();
            return lp;
        }
    }
}
