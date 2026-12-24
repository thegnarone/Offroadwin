using System.Collections;
using NUnit.Framework;
using Offroad.Player;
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
    /// A small truck that ends up sat on junk with every wheel in the air (it happened leaving the yard over a car door):
    /// the driver is told how to get it back, and Backspace puts it down beside the junk, on its wheels, not on top again.
    /// </summary>
    public class BeachedTest
    {
        [UnityTest]
        public IEnumerator BeachedOnJunkGetsAHintAndRecoversBesideIt()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            var at = new Vector3(440f, 0f, 545f);
            float y = DeformableTerrain.HeightAt(at, SandboxLayout.Base);
            // A heavy lump of junk, loose, with the truck's belly sat on it.
            var junk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            junk.name = "Beaching junk";
            junk.transform.position = new Vector3(at.x, y + 0.35f, at.z);
            junk.transform.localScale = new Vector3(1.0f, 0.7f, 1.0f);
            var jb = junk.AddComponent<Rigidbody>(); jb.mass = 22f;
            var truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro S", "Beached micro"), new Vector3(at.x, y + 1.3f, at.z), Quaternion.Euler(0f, -90f, 0f), seed: 5);
            truck.hasDriver = true;
            var input = InputReader.Instance;
            input.Scripted = true;
            input.ScriptThrottle = 0f; input.ScriptBrake = 0f; input.ScriptSteer = 0f;
            yield return new WaitForSeconds(1.5f);
            int down = 0; foreach (var w in truck.Wheels) if (w.Grounded) down++;
            Debug.Log($"[Beached] sat on the junk at {truck.transform.position}, junk at {junk.transform.position}, {down} wheels down");
            Assume.That(down, Is.EqualTo(0), "the truck should be sat on the junk with its wheels in the air");
            input.ScriptThrottle = 1f;
            yield return new WaitForSeconds(PickupTruck.BeachedHintAfter + 0.7f);
            Debug.Log($"[Beached] notice: {Notice.Text}");
            StringAssert.Contains("Beached", Notice.Text ?? "", "the driver should be told how to get it back on its wheels");
            input.ScriptThrottle = 0f;
            truck.Recover();
            yield return new WaitForSeconds(1.5f);
            down = 0; foreach (var w in truck.Wheels) if (w.Grounded) down++;
            Vector3 flat = truck.transform.position - junk.transform.position; flat.y = 0f;
            Debug.Log($"[Beached] after Backspace: truck at {truck.transform.position}, junk at {junk.transform.position}, {down} wheels down, {flat.magnitude:0.00} m apart, junk moved {Vector3.Distance(junk.transform.position, new Vector3(at.x, y + 0.35f, at.z)):0.00} m");
            Assert.That(down, Is.EqualTo(truck.Wheels.Length), "every wheel back on the ground");
            Assert.Greater(flat.magnitude, 1.2f, "put down beside the junk, not on it");
            Assert.Less(truck.transform.position.y - y, 1.0f, "on the ground, not perched");
            input.Scripted = false;
        }
    }
}
