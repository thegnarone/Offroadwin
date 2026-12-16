using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Offroad.Player;
using Offroad.Terrain;
using Offroad.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// Drives the truck around the test map by script, logs what the tyres feel and saves screenshots.
    /// Not a pass/fail feel test (Kyle judges feel); it checks the basics work and gives numbers to look at.
    /// Screenshots go to the repo's logs/shots folder.
    /// </summary>
    public class DriveTest
    {
        PickupTruck truck;
        Rigidbody rb;
        InputReader input;
        Camera cam;
        string shotDir;

        [UnitySetUp]
        public IEnumerator Load()
        {
            Offroad.UI.DevMenu.LoadSavedOnStart = false;
            Offroad.Player.VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("TestMap");
            yield return null;
            truck = Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).First();
            rb = truck.GetComponent<Rigidbody>();
            input = InputReader.Instance;
            input.Scripted = true;
            cam = Camera.main;
            shotDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/shots"));
            Directory.CreateDirectory(shotDir);
        }

        [UnityTest]
        public IEnumerator DriveTrackThenBog()
        {
            // ---- Settle on the spawn ----
            yield return Wait(2f);
            float load = truck.Wheels.Sum(w => w.Load);
            Log("settled", $"total wheel load {load / 1000f:0.0} kN (weight {rb.mass * 9.81f / 1000f:0.0} kN)");
            Assert.That(load, Is.EqualTo(rb.mass * 9.81f).Within(rb.mass * 9.81f * 0.15f), "wheels should carry the truck's weight");
            yield return Shot("01_spawn", 60);

            // ---- Full throttle along the track ----
            input.ScriptThrottle = 1f;
            for (int i = 0; i < 12; i++) { yield return Wait(0.5f); Log($"accel t={(i + 1) * 0.5f:0.0}s", Telemetry()); }
            Log("accel result", $"{truck.SpeedKmh:0} km/h after 6 s at full throttle in 2H");
            yield return Shot("02_track_speed", 2);
            input.ScriptThrottle = 0f; input.ScriptBrake = 1f;
            yield return Wait(3f);
            Log("braked", Telemetry());
            input.ScriptBrake = 0f;

            // ---- Into the bog in 2H ----
            Place(new Vector3(395f, 0f, 262f), 180f);
            truck.driveMode = DriveMode.TwoHigh; truck.rearLocker = false;
            yield return Wait(1.5f);
            input.ScriptThrottle = 0.7f;
            for (int i = 0; i < 16; i++) { yield return Wait(0.5f); Log($"bog 2H t={(i + 1) * 0.5f:0.0}s", Telemetry()); }
            yield return Shot("03_bog_2H", 2);
            float zBog2H = rb.position.z;

            // ---- Same again in 4L with the locker ----
            truck.driveMode = DriveMode.FourLow; truck.rearLocker = true;
            input.ScriptThrottle = 0.35f; // feather it, like a driver would
            for (int i = 0; i < 16; i++) { yield return Wait(0.5f); Log($"bog 4L t={(i + 1) * 0.5f:0.0}s", Telemetry()); }
            input.ScriptThrottle = 0f;
            yield return Wait(1f);
            Log("bog result", $"moved {zBog2H - rb.position.z:0.0} m further in 4L+locker after getting stuck in 2H");
            yield return ShotFrom("04_bog_ruts_above", rb.position + new Vector3(6f, 9f, 14f), rb.position + new Vector3(0, 0, 4f));

            // ---- Fresh lane, 4L + locker from the start, steady throttle ----
            Place(new Vector3(389f, 0f, 262f), 180f);
            truck.driveMode = DriveMode.FourLow; truck.rearLocker = true;
            yield return Wait(1.5f);
            float zStart = rb.position.z;
            input.ScriptThrottle = 0.5f;
            for (int i = 0; i < 24; i++) { yield return Wait(0.5f); if (i % 2 == 1) Log($"bog fresh 4L t={(i + 1) * 0.5f:0.0}s", Telemetry()); }
            input.ScriptThrottle = 0f;
            Log("bog fresh result", $"4L+locker covered {zStart - rb.position.z:0.0} m in 12 s (bog runs z 219-253)");
            yield return Shot("04b_bog_fresh_4L", 2);

            // ---- Dig a hole and fill a mound with the tool's stamps ----
            var ground = DeformableTerrain.Instance;
            Vector3 hole = new Vector3(421f, 0f, 245f);
            hole.y = ground.SampleHeight(hole);
            float before = hole.y;
            for (int i = 0; i < 60; i++)
            {
                ground.ApplyStamp(new TerrainStamp { Kind = StampKind.Dig, Center = hole, Width = 2.5f, Amount = 0.02f, SoilLayer = -1 });
                ground.ApplyStamp(new TerrainStamp { Kind = StampKind.Fill, Center = hole + new Vector3(6f, 0, 0), Width = 2.5f, Amount = 0.02f, SoilLayer = 1, PaintStrength = 0.1f });
                yield return new WaitForFixedUpdate();
            }
            float after = ground.SampleHeight(hole);
            Log("dig", $"ground at hole went from {before:0.00} to {after:0.00} m");
            Assert.That(before - after, Is.GreaterThan(1f));
            yield return ShotFrom("05_dig_fill", hole + new Vector3(-6f, 6f, -10f), hole + new Vector3(3f, 0, 0));

            input.Scripted = false;
        }

        // ---------------- helpers ----------------

        void Place(Vector3 xz, float yaw)
        {
            float y = DeformableTerrain.Instance.SampleHeight(xz);
            rb.position = new Vector3(xz.x, y + 0.6f, xz.z);
            rb.rotation = Quaternion.Euler(0, yaw, 0);
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            foreach (var w in truck.Wheels) w.Omega = 0f;
            truck.transform.SetPositionAndRotation(rb.position, rb.rotation);
        }

        string Telemetry()
        {
            string gear = truck.Gear < 0 ? "R" : truck.Gear.ToString();
            string s = $"{truck.SpeedKmh,5:0.0} km/h g{gear} {truck.EngineRpm,5:0}rpm {truck.driveMode} thr {truck.ThrottleOut:0.0}{(truck.Shifting ? " SHIFT" : "")} eng {truck.EngineTorqueOut:0}Nm axle {truck.WheelTorqueOut:0}Nm |";
            foreach (var w in truck.Wheels)
                s += $" {w.name.Substring(5)}:{w.Surface} sink {w.Sinkage * 100f:0.0}cm slip {w.SlipRatio * 100f:0}% load {w.Load / 1000f:0.0}k cap {w.GripLimit / 1000f:0.0}k push {w.Traction / 1000f:0.0}k drag {w.Resistance / 1000f:0.0}k |";
            return s;
        }

        static void Log(string tag, string msg) => Debug.Log($"[Drive] {tag}: {msg}");

        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return new WaitForFixedUpdate();
        }

        IEnumerator Shot(string name, int settleFrames)
        {
            for (int i = 0; i < settleFrames; i++) yield return null;
            Save(name);
        }

        IEnumerator ShotFrom(string name, Vector3 pos, Vector3 lookAt)
        {
            var chase = cam.GetComponent<ChaseCamera>();
            chase.enabled = false;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookAt - pos));
            for (int i = 0; i < 30; i++) yield return null; // let exposure settle
            Save(name);
            chase.enabled = true;
        }

        void Save(string name)
        {
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = old;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(shotDir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
        }
    }
}
