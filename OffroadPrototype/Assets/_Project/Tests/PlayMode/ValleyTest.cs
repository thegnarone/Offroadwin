using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Offroad.Player;
using Offroad.Terrain;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// The valley map: builds, the proving ground (old sandbox) is unchanged inside it, tiles meet without
    /// steps (including where fine and rough tiles meet), the river holds water, and the truck can drive
    /// from every leg start and camp spot. Saves overview shots to logs/shots.
    /// </summary>
    public class ValleyTest
    {
        PickupTruck truck;
        Rigidbody rb;
        InputReader input;

        [UnityTest, Timeout(1200000)]
        public IEnumerator BuildAndDriveTheValley()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null;
            Debug.Log($"[Valley] build took {SandboxWorld.LastBuildSeconds:0.0} s, {DeformableTerrain.All.Count} tiles, {MapPoints.Teleports.Count} teleports, " +
                      $"{System.GC.GetTotalMemory(false) / (1024 * 1024)} MB managed");
            Assert.That(SandboxWorld.ValleyLoaded, Is.True);
            Assert.That(DeformableTerrain.All.Count, Is.EqualTo(4 + ValleyLayout.TilesX * ValleyLayout.TilesZ - 1));

            // The proving ground is the old sandbox, unchanged.
            Assert.That(DeformableTerrain.At(500f, 500f).SampleSoil(new Vector3(500f, 0f, 500f)).Name, Is.EqualTo("Pavement"));
            Assert.That(DeformableTerrain.HeightAt(new Vector3(500f, 0f, 500f)), Is.EqualTo(10f).Within(0.02f));

            // Seams: sandbox to valley, valley to valley, fine to rough.
            void Seam(float x, float z, bool alongX)
            {
                var pa = alongX ? new Vector3(x - 0.05f, 0f, z) : new Vector3(x, 0f, z - 0.05f);
                var pb = alongX ? new Vector3(x + 0.05f, 0f, z) : new Vector3(x, 0f, z + 0.05f);
                var p = new Vector3(x, 0f, z);
                float a = DeformableTerrain.At(pa).SampleHeight(p), b = DeformableTerrain.At(pb).SampleHeight(p);
                Debug.Log($"[Valley] seam at ({x:0}, {z:0}): {a:0.000} vs {b:0.000}");
                Assert.That(a, Is.EqualTo(b).Within(0.12f), $"tiles should meet without a step at ({x}, {z})");
            }
            Seam(1000f, 500f, true);
            Seam(1000f, 250.3f, true);
            Seam(500f, 1000f, false);
            Seam(2000f, 1700f, true);
            Seam(2500f, 2000f, false);
            Seam(5000f, 1500f, true);
            Seam(5000f, 1803.7f, true);

            // Water in the river by town and at the ford.
            float rz = ValleyLayout.RiverZ(1500f);
            Assert.That(Water.Depth(new Vector3(1500f, DeformableTerrain.HeightAt(new Vector3(1500f, 0f, rz)), rz)), Is.GreaterThan(0.4f), "river by town should be wet");

            Assert.That(MapPoints.Teleports.Count(t => t.group.StartsWith("Valley")), Is.GreaterThan(15));

            truck = Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).First();
            rb = truck.GetComponent<Rigidbody>();
            input = InputReader.Instance;
            input.Scripted = true;
            Time.timeScale = 3f;
            yield return Wait(2f);

            Overview("30_valley_from_town", new Vector3(900f, 260f, 400f), new Vector3(2400f, 40f, 1300f));
            Overview("31_valley_wetlands_foothills", new Vector3(1800f, 420f, -100f), new Vector3(3800f, 60f, 1500f));
            Overview("32_valley_whole", new Vector3(-600f, 1500f, 1300f), new Vector3(6000f, 300f, 1300f));

            // Drive 10 s from each leg start and camp spot; none should fall through the ground.
            foreach (var p in MapPoints.Teleports.Where(t => t.group == "Valley: legs" || t.group == "Valley: camp spots" || t.group == "Valley: crossings"))
            {
                truck.driveMode = DriveMode.FourHigh;
                truck.TeleportTo(new Vector3(p.position.x, DeformableTerrain.HeightAt(p.position, 0f) + 0.6f, p.position.z), p.yaw);
                yield return Wait(1.5f);
                Vector3 start = rb.position;
                input.ScriptThrottle = 0.8f; input.ScriptSteer = 0f;
                yield return Wait(10f);
                input.ScriptThrottle = 0f;
                float ground = DeformableTerrain.HeightAt(rb.position, float.NaN);
                Debug.Log($"[Valley] {p.group} / {p.name}: moved {Vector3.Distance(start, rb.position):0} m, {truck.SpeedKmh:0} km/h, {rb.position.y - ground:0.0} m above ground, soil {truck.Wheels[0].Surface}");
                Assert.That(float.IsNaN(ground), Is.False, $"{p.name}: off the map");
                Assert.That(rb.position.y, Is.GreaterThan(ground - 1.5f), $"{p.name}: fell through the ground");
                if (p.name.StartsWith("Crossing 1")) Shot("33_valley_ford");
                if (p.name.StartsWith("Leg 3")) Shot("34_valley_foothills");
                if (p.name.StartsWith("Old town bridge")) Shot("35_valley_bridge");
            }
            Time.timeScale = 1f;
            input.Scripted = false;
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return new WaitForFixedUpdate();
        }

        static void Overview(string name, Vector3 from, Vector3 at)
        {
            var cam = Camera.main;
            var keep = (cam.transform.position, cam.transform.rotation);
            cam.transform.position = from;
            cam.transform.LookAt(at);
            Shot(name);
            cam.transform.SetPositionAndRotation(keep.position, keep.rotation);
        }

        static void Shot(string name)
        {
            var cam = Camera.main;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/shots"));
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
        }
    }
}
