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
    /// Drives the dev sandbox: every soil strip, every hill ramp and every loop section with the stock
    /// truck, logging how far and fast it got and how deep it sank. Saves screenshots. Asserts only that
    /// the map builds, that the hub is flat pavement, and that the ground is continuous across tiles.
    /// </summary>
    public class SandboxTest
    {
        PickupTruck truck;
        Rigidbody rb;
        InputReader input;

        [UnityTest, Timeout(3000000)]
        public IEnumerator DriveEveryZone()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            Debug.Log($"[Sandbox] build took {SandboxWorld.LastBuildSeconds:0.0} s, {DeformableTerrain.All.Count} tiles, {MapPoints.Teleports.Count} teleports");
            Assert.That(DeformableTerrain.All.Count, Is.EqualTo(4));
            truck = Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).First();
            rb = truck.GetComponent<Rigidbody>();
            input = InputReader.Instance;
            input.Scripted = true;
            Time.timeScale = 3f;

            // Ground checks.
            var hub = DeformableTerrain.At(500f, 500f).SampleSoil(new Vector3(500f, 0f, 500f));
            Assert.That(hub.Name, Is.EqualTo("Pavement"));
            Assert.That(DeformableTerrain.HeightAt(new Vector3(500f, 0f, 500f)), Is.EqualTo(10f).Within(0.02f));
            float a = DeformableTerrain.At(499.9f, 300f).SampleHeight(new Vector3(500f, 0f, 300f));
            float b = DeformableTerrain.At(500.1f, 300f).SampleHeight(new Vector3(500f, 0f, 300f));
            Assert.That(a, Is.EqualTo(b).Within(0.01f), "tiles should meet without a step");
            yield return Wait(2f);
            Shot("10_sandbox_spawn");

            // ---- Soil strips: 15 s flat out in 4H on stock all-terrains ----
            foreach (var p in MapPoints.Teleports.Where(t => t.group.StartsWith("Soil test strips")))
            {
                Fit(DriveMode.FourHigh);
                truck.TeleportTo(p.position, p.yaw);
                yield return Wait(1.5f);
                Vector3 start = rb.position;
                float top = 0f, sinkMax = 0f;
                input.ScriptThrottle = 1f; input.ScriptSteer = 0f;
                for (int i = 0; i < 30; i++)
                {
                    yield return Wait(0.5f);
                    top = Mathf.Max(top, truck.SpeedKmh);
                    foreach (var w in truck.Wheels) sinkMax = Mathf.Max(sinkMax, w.Sinkage);
                    if (rb.position.x < SandboxLayout.StripWest + 8f) break;
                }
                input.ScriptThrottle = 0f;
                Log("strip " + p.name, $"{start.x - rb.position.x:0} m west, climbed {rb.position.y - start.y:0.0} m, top {top:0} km/h, now {truck.SpeedKmh:0} km/h, deepest sink {sinkMax * 100f:0} cm |{Wheels()}");
                if (p.name == "Mud") Shot("11_strip_mud");
            }

            // ---- Hill ramps: 4L flat out from 25 m back ----
            foreach (var p in MapPoints.Teleports.Where(t => t.group.StartsWith("Hill climb") && t.name.Contains("°")))
            {
                Fit(DriveMode.FourLow);
                truck.TeleportTo(p.position, p.yaw);
                yield return Wait(1.5f);
                float y0 = rb.position.y, best = 0f;
                input.ScriptThrottle = 1f; input.ScriptSteer = 0f;
                for (int i = 0; i < 50; i++)
                {
                    yield return Wait(0.5f);
                    best = Mathf.Max(best, rb.position.y - y0);
                    if (best >= 19.5f) break;
                }
                input.ScriptThrottle = 0f;
                bool topped = best >= 19f;
                Log("ramp " + p.name, $"{(topped ? "made the top" : "did not make it")}: best {best:0.0} m of 20 up |{Wheels()}");
                if (p.name == "Dirt 25°") Shot("12_hill_dirt_25");
            }

            // ---- Loop sections: 8 s flat out in 4H ----
            foreach (var p in MapPoints.Teleports.Where(t => t.group == "Loop track"))
            {
                Fit(DriveMode.FourHigh);
                truck.TeleportTo(p.position, p.yaw);
                yield return Wait(1.5f);
                Vector3 start = rb.position;
                float top = 0f, bounce = 0f;
                input.ScriptThrottle = 1f; input.ScriptSteer = 0f;
                for (int i = 0; i < 16; i++)
                {
                    yield return Wait(0.5f);
                    top = Mathf.Max(top, truck.SpeedKmh);
                    bounce = Mathf.Max(bounce, Mathf.Abs(rb.linearVelocity.y));
                }
                input.ScriptThrottle = 0f;
                Log("loop " + p.name, $"{Vector3.Distance(start, rb.position):0} m in 8 s, top {top:0} km/h, biggest vertical speed {bounce:0.0} m/s |{Wheels()}");
                if (p.name == "Washboard") Shot("13_loop_washboard");
                if (p.name == "Sand dunes") Shot("14_loop_dunes");
            }

            // ---- Overview shots from above ----
            var cam = Camera.main;
            cam.GetComponent<ChaseCamera>().enabled = false;
            cam.transform.SetPositionAndRotation(new Vector3(560f, 95f, 430f), Quaternion.Euler(32f, 290f, 0f));
            yield return null;
            Shot("15_strips_from_above");
            cam.transform.SetPositionAndRotation(new Vector3(420f, 80f, 560f), Quaternion.Euler(25f, 300f, 0f));
            yield return null;
            Shot("16_hill_from_above");
            cam.transform.SetPositionAndRotation(new Vector3(500f, 420f, 150f), Quaternion.Euler(55f, 0f, 0f));
            yield return null;
            Shot("17_whole_map");

            Time.timeScale = 1f;
            input.Scripted = false;
        }

        void Fit(DriveMode mode)
        {
            truck.tyreTread = TyreCatalog.StockTread;
            truck.tyreSize = TyreCatalog.StockSize;
            truck.tyrePressureKPa = 240f;
            truck.ApplyTyres();
            truck.driveMode = mode;
            truck.rearLocker = false;
        }

        string Wheels()
        {
            string s = "";
            foreach (var w in truck.Wheels)
                s += $" {w.name.Substring(5)}:{w.Surface} sink {w.Sinkage * 100f:0}cm slip {w.SlipRatio * 100f:0}% cap {w.GripLimit / 1000f:0.0}k drag {w.Resistance / 1000f:0.0}k |";
            return s;
        }

        static void Log(string tag, string msg) => Debug.Log($"[Sandbox] {tag}: {msg}");

        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return new WaitForFixedUpdate();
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
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex); rt.Release();
        }
    }
}
