using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Offroad.Player;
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
    /// The crossroads town: it is there, paved and flat, its places are listed, and a micro truck can
    /// drive into the garage's open bay. Saves pictures of each building to logs/shots.
    /// </summary>
    public class TownTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator TownStandsAndGarageTakesATruck()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;

            Assert.That(GameObject.Find("Town"), Is.Not.Null, "the town is built");
            foreach (var n in new[] { "Garage", "Parts shop", "Fuel station", "Diner" })
                Assert.That(GameObject.Find("Town/" + n), Is.Not.Null, n + " is there");
            SandboxLayout.Sample(SandboxLayout.TownX, SandboxLayout.TownZ, out float hc, out var sc);
            Assert.That(sc, Is.EqualTo(SandboxLayout.S.Pavement), "the crossing is paved");
            Assert.That(hc, Is.EqualTo(SandboxLayout.Base).Within(0.01f), "the town is flat");
            Assert.That(MapPoints.Teleports.Any(p => p.name == "Garage (drive in)"), Is.True);

            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            float g = SandboxLayout.Base;
            yield return ShotFrom(cam, "town_overview", new Vector3(640f, g + 22f, 440f), new Vector3(705f, g, 505f));
            yield return ShotFrom(cam, "town_garage", new Vector3(660f, g + 3f, 496f), new Vector3(664f, g + 3f, 520f));
            yield return ShotFrom(cam, "town_parts_shop", new Vector3(716f, g + 2.5f, 500f), new Vector3(720f, g + 2.5f, 515f));
            yield return ShotFrom(cam, "town_fuel", new Vector3(684f, g + 3f, 503f), new Vector3(670f, g + 2f, 480f));
            yield return ShotFrom(cam, "town_diner", new Vector3(722f, g + 2.5f, 497f), new Vector3(729f, g + 3f, 481f));

            // A micro truck drives into the open bay.
            var spot = MapPoints.Teleports.First(p => p.name == "Garage (drive in)");
            var truck = VehicleFactory.Build(Blueprints.MicroTruck(), spot.position + Vector3.up * 0.4f, Quaternion.Euler(0f, spot.yaw, 0f), seed: 1);
            truck.TeleportTo(spot.position, spot.yaw);
            truck.hasDriver = true;
            yield return Fixed(2f);
            yield return ShotFrom(cam, "town_micro_closeup", truck.transform.TransformPoint(new Vector3(-2.6f, 1.4f, 3.2f)), truck.transform.TransformPoint(new Vector3(0f, 0.7f, 0f)));
            var input = InputReader.Instance;
            input.Scripted = true;
            for (float t = 0f; t < 6f; t += Time.fixedDeltaTime)
            {
                input.ScriptThrottle = truck.transform.position.z < 524f ? 0.5f : 0f;
                input.ScriptBrake = truck.transform.position.z < 524f ? 0f : 1f;
                input.ScriptSteer = 0f;
                yield return new WaitForFixedUpdate();
            }
            input.ScriptThrottle = 0f; input.ScriptBrake = 0f; input.Scripted = false;
            Debug.Log($"[Town] truck ended at {truck.transform.position}, {truck.SpeedKmh:0} km/h");
            Assert.That(truck.transform.position.z, Is.GreaterThan(518f), "the truck got into the garage");
            Assert.That(Vector3.Angle(truck.transform.up, Vector3.up), Is.LessThan(10f), "and stayed on its wheels");
            yield return ShotFrom(cam, "town_in_garage", new Vector3(658f, g + 2.2f, 508f), truck.transform.position + Vector3.up * 0.8f);
        }

        static IEnumerator Fixed(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }

        static IEnumerator ShotFrom(Camera cam, string name, Vector3 pos, Vector3 look)
        {
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
            for (int i = 0; i < 20; i++) yield return null; // let exposure settle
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
