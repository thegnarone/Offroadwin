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
    /// Drives the sandbox's second set of zones (jumps, articulation, dig pit, wet zone, ford, skidpad,
    /// snow and ice) with the stock truck and logs what happened, with screenshots. Asserts only that
    /// the zones exist and that water slows the truck down.
    /// </summary>
    public class SandboxDrop2Test
    {
        PickupTruck truck;
        Rigidbody rb;
        InputReader input;

        [UnityTest, Timeout(3000000)]
        public IEnumerator DriveDrop2Zones()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            Debug.Log($"[Drop2] build took {SandboxWorld.LastBuildSeconds:0.0} s, {MapPoints.Teleports.Count} teleports");
            truck = Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).First();
            rb = truck.GetComponent<Rigidbody>();
            input = InputReader.Instance;
            input.Scripted = true;
            Time.timeScale = 2f;

            Assert.That(GameObject.Find("Kicker 4 m"), Is.Not.Null);
            Assert.That(Water.Depth(new Vector3(740f, 8.8f, 165f)), Is.GreaterThan(0.5f));
            Assert.That(DeformableTerrain.HeightAt(new Vector3(SandboxLayout.PitX, 0f, SandboxLayout.PitZ)), Is.EqualTo(8f).Within(0.1f));

            // ---- Jumps: 4H, holding 50 km/h up the run-up (and the 1 m kicker once flat out) ----
            var jumpRuns = Places("Jump park").Select(t => (t, 50f)).ToList();
            jumpRuns.Add((jumpRuns[0].Item1, 200f));
            foreach (var (p, hold) in jumpRuns)
            {
                yield return Start(p, DriveMode.FourHigh);
                float y0 = rb.position.y, peak = 0f, air = 0f, landing = 0f, takeoffKmh = 0f;
                bool wasAir = false, shot = false;
                float end = Time.time + 12f;
                while (Time.time < end)
                {
                    input.ScriptThrottle = truck.SpeedKmh < hold ? 1f : 0f;
                    yield return new WaitForFixedUpdate();
                    bool inAir = truck.Wheels.All(w => !w.Grounded);
                    if (inAir && Vector3.Angle(truck.transform.up, Vector3.up) > 100f) break; // upside down
                    if (inAir)
                    {
                        if (!wasAir && air == 0f) takeoffKmh = truck.SpeedKmh;
                        air += Time.fixedDeltaTime;
                        peak = Mathf.Max(peak, rb.position.y - y0);
                        landing = Mathf.Max(landing, -rb.linearVelocity.y);
                        if (!shot && air > 0.4f && p.name.StartsWith("Kicker 4")) { Shot("20_jump_big_kicker"); shot = true; }
                        if (!shot && air > 0.3f && p.name.StartsWith("Tabletop")) { Shot("21_jump_tabletop"); shot = true; }
                    }
                    wasAir = inAir;
                    if (rb.position.z > SandboxLayout.JumpZ1 - 30f) break;
                }
                input.ScriptThrottle = 0f;
                float tilt = Vector3.Angle(truck.transform.up, Vector3.up);
                Log("jump " + p.name + (hold > 100f ? " (flat out)" : " (50 km/h)"), $"took off at {takeoffKmh:0} km/h, {air:0.0} s in the air, {peak:0.0} m up, landed falling {landing:0.0} m/s, now tilted {tilt:0}°");
            }

            // ---- Articulation: 4L, crawling at about 8 km/h for up to 90 s ----
            foreach (var p in Places("Articulation"))
            {
                yield return Start(p, DriveMode.FourLow);
                float z0 = rb.position.z, lifted = 0f, maxRoll = 0f;
                float end = Time.time + 90f;
                bool shot = false;
                while (Time.time < end && rb.position.z < SandboxLayout.ArtZ1 - 5f)
                {
                    input.ScriptThrottle = truck.SpeedKmh < 8f ? 0.7f : 0f;
                    yield return new WaitForFixedUpdate();
                    if (Vector3.Angle(truck.transform.up, Vector3.up) > 100f) { Log("articulation " + p.name, "ROLLED OVER"); Shot("22b_rolled_" + p.name.Replace(" ", "_")); break; }
                    if (truck.Wheels.Any(w => !w.Grounded)) lifted += Time.fixedDeltaTime;
                    maxRoll = Mathf.Max(maxRoll, Vector3.Angle(truck.transform.up, Vector3.up));
                    if (!shot && rb.position.z > z0 + 40f) { Shot("22_" + p.name.Replace(" ", "_").ToLowerInvariant()); shot = true; }
                }
                input.ScriptThrottle = 0f;
                Log("articulation " + p.name, $"{rb.position.z - z0:0} m of {SandboxLayout.ArtZ1 - z0:0}, a wheel off the ground for {lifted:0.0} s, most tilt {maxRoll:0}°, now {truck.SpeedKmh:0} km/h");
            }

            // ---- Ford: 4H, half pedal (slow and steady) for 25 s ----
            float[] fordSpeeds = new float[3];
            int lane = 0;
            foreach (var p in Places("Water ford"))
            {
                yield return Start(p, DriveMode.FourHigh);
                float z0 = rb.position.z, deepest = 0f, slowest = 999f;
                input.ScriptThrottle = 0.5f;
                float end = Time.time + 25f;
                bool shot = false;
                while (Time.time < end && rb.position.z < SandboxLayout.FordZ1 + 15f)
                {
                    yield return new WaitForFixedUpdate();
                    deepest = Mathf.Max(deepest, truck.InWater);
                    if (truck.InWater > 0.1f) slowest = Mathf.Min(slowest, truck.SpeedKmh);
                    if (!shot && lane == 1 && truck.InWater > 0.5f) { Shot("23_ford_07"); shot = true; }
                }
                input.ScriptThrottle = 0f;
                fordSpeeds[lane++] = slowest;
                bool across = rb.position.z > SandboxLayout.FordZ1;
                Log("ford " + p.name, $"{(across ? "across" : "not across")}: {rb.position.z - z0:0} m, deepest {deepest:0.0} m, slowest in the water {slowest:0} km/h |{Wheels()}");
            }
            Assert.That(fordSpeeds[2], Is.LessThan(fordSpeeds[0]), "deeper water should slow the truck more");

            // ---- Wet zone, dig pit, recovery hole, snow and ice: 4H flat out for 12 s ----
            foreach (var p in Places("Wet zone").Concat(Places("Dig pit")).Concat(Places("Skidpad and cold corner").Where(t => t.name != "Skidpad")))
            {
                yield return Start(p, DriveMode.FourHigh);
                Vector3 start = rb.position;
                float top = 0f, sink = 0f, slowestSoft = 999f;
                input.ScriptThrottle = 1f;
                for (int i = 0; i < 240; i++)
                {
                    yield return Wait(0.05f);
                    top = Mathf.Max(top, truck.SpeedKmh);
                    foreach (var w in truck.Wheels) sink = Mathf.Max(sink, w.Sinkage);
                    if (truck.Wheels.Any(w => w.Surface.Contains("Mud") || w.Surface.Contains("Clay") || w.Surface.Contains("Snow")))
                        slowestSoft = Mathf.Min(slowestSoft, truck.SpeedKmh);
                }
                input.ScriptThrottle = 0f;
                Log("drive " + p.name, $"{Vector3.Distance(start, rb.position):0} m in 12 s, top {top:0} km/h, now {truck.SpeedKmh:0} km/h, deepest sink {sink * 100f:0} cm, slowest on the soft ground {(slowestSoft > 900f ? "-" : slowestSoft.ToString("0"))} km/h |{Wheels()}");
                if (p.name == "Mud bog") Shot("24_mud_bog");
                if (p.name == "Snow field") Shot("25_snow");
            }

            // ---- Skidpad: steady circle on the pavement half ----
            {
                var p = Places("Skidpad and cold corner").First(t => t.name == "Skidpad");
                yield return Start(p, DriveMode.TwoHigh);
                input.ScriptSteer = -1f;
                float roll = 0f, top = 0f;
                for (int i = 0; i < 300; i++)
                {
                    input.ScriptThrottle = truck.SpeedKmh < 35f ? 0.6f : 0f;
                    yield return Wait(0.05f);
                    top = Mathf.Max(top, truck.SpeedKmh);
                    roll = Mathf.Max(roll, Vector3.Angle(Vector3.ProjectOnPlane(truck.transform.up, truck.transform.forward), Vector3.up));
                }
                input.ScriptThrottle = 0f; input.ScriptSteer = 0f;
                Log("skidpad", $"top {top:0} km/h, most body roll {roll:0}°, ended at ({rb.position.x:0}, {rb.position.z:0})");
            }

            // ---- Overview shots ----
            var cam = Camera.main;
            cam.GetComponent<ChaseCamera>().enabled = false;
            cam.transform.SetPositionAndRotation(new Vector3(730f, 70f, 560f), Quaternion.Euler(30f, 0f, 0f));
            yield return null; Shot("26_jump_park_from_above");
            cam.transform.SetPositionAndRotation(new Vector3(190f, 60f, 210f), Quaternion.Euler(35f, 20f, 0f));
            yield return null; Shot("27_articulation_and_pit");
            cam.transform.SetPositionAndRotation(new Vector3(680f, 60f, 60f), Quaternion.Euler(30f, 15f, 0f));
            yield return null; Shot("28_ford_and_wet_zone");
            cam.transform.SetPositionAndRotation(new Vector3(260f, 55f, 40f), Quaternion.Euler(30f, 10f, 0f));
            yield return null; Shot("29_cold_corner");
            cam.transform.SetPositionAndRotation(new Vector3(500f, 650f, -150f), Quaternion.Euler(60f, 0f, 0f));
            yield return null; Shot("30_whole_map");

            Time.timeScale = 1f;
            input.Scripted = false;
        }

        System.Collections.Generic.IEnumerable<MapPoints.Teleport> Places(string groupStart) =>
            MapPoints.Teleports.Where(t => t.group.StartsWith(groupStart)).ToList();

        IEnumerator Start(MapPoints.Teleport p, DriveMode mode)
        {
            truck.tyreTread = TyreCatalog.StockTread;
            truck.tyreSize = TyreCatalog.StockSize;
            truck.tyrePressureKPa = 240f;
            truck.ApplyTyres();
            truck.driveMode = mode;
            truck.rearLocker = false;
            input.ScriptThrottle = 0f; input.ScriptSteer = 0f;
            truck.TeleportTo(new Vector3(p.position.x, DeformableTerrain.HeightAt(p.position, 10f), p.position.z), p.yaw);
            yield return Wait(1.5f);
        }

        string Wheels()
        {
            string s = "";
            foreach (var w in truck.Wheels)
                s += $" {w.name.Substring(5)}:{w.Surface} sink {w.Sinkage * 100f:0}cm slip {w.SlipRatio * 100f:0}% |";
            return s;
        }

        static void Log(string tag, string msg) => Debug.Log($"[Drop2] {tag}: {msg}");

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
