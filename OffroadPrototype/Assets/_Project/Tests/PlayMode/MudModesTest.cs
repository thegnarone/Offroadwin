using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Player;
using Offroad.Terrain;
using Offroad.UI;
using Offroad.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// Drives the bog the way a person does: flat out with a bit of steering, in each drive mode,
    /// on stock all-terrains and on 40" mud tyres. Also starts parked in the middle of the mud to see
    /// whether the truck can pull itself out. Logs distances; asserts only that 4x4 beats 2H.
    /// </summary>
    public class MudModesTest
    {
        PickupTruck truck;
        Rigidbody rb;
        InputReader input;

        IEnumerator Fresh()
        {
            DevMenu.LoadSavedOnStart = false;
            Offroad.Player.VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("TestMap");
            yield return null;
            truck = Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).First();
            rb = truck.GetComponent<Rigidbody>();
            input = InputReader.Instance;
            input.Scripted = true;
        }

        [UnityTest]
        public IEnumerator SpinningInTheBogFlingsMud()
        {
            yield return Fresh();
            var sling = Offroad.Look.MudSling.On(truck);
            Fit(TyreCatalog.StockTread, TyreCatalog.StockSize, DriveMode.TwoHigh);
            Place(new Vector3(395f, 0f, 240f), 180f);
            yield return Wait(1.5f);
            var ps = GameObject.Find($"Mud clods ({truck.name})");
            yield return Wait(1f);
            Assert.That(ps == null ? 0 : ps.GetComponent<ParticleSystem>().particleCount, Is.EqualTo(0), "nothing flung while parked");
            input.ScriptThrottle = 1f;
            int most = 0;
            for (float t = 0f; t < 3f; t += 0.25f)
            {
                yield return Wait(0.25f);
                ps = GameObject.Find($"Mud clods ({truck.name})");
                if (ps != null) most = Mathf.Max(most, ps.GetComponent<ParticleSystem>().particleCount);
            }
            var cam = Camera.main;
            if (cam != null)
            {
                foreach (var b in cam.GetComponents<Behaviour>()) if (b is Offroad.Player.ChaseCamera) b.enabled = false;
                Vector3 cp = truck.transform.TransformPoint(new Vector3(3.2f, 1.4f, -4.5f));
                cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(truck.transform.TransformPoint(new Vector3(0f, 0.4f, -1f)) - cp));
                yield return ScrapBuildShot.Take(cam, "mud_sling");
            }
            input.ScriptThrottle = 0f;
            Log("sling", $"most clods in the air at once: {most} | {Wheels()}");
            input.Scripted = false;
            Assert.That(most, Is.GreaterThan(5), "spinning tyres in the bog fling mud");
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator DriveModesInTheBog()
        {
            var results = new System.Collections.Generic.Dictionary<string, float>();
            foreach (int size in new[] { TyreCatalog.StockSize, 5 })
            foreach (DriveMode mode in new[] { DriveMode.TwoHigh, DriveMode.FourHigh, DriveMode.FourLow })
            {
                int tread = size == 5 ? 4 : TyreCatalog.StockTread;
                string label = $"{(size == 5 ? "40in mud" : "stock AT")} {mode}";

                // Parked in the middle of the bog, floor it.
                yield return Fresh();
                Fit(tread, size, mode);
                Place(new Vector3(395f, 0f, 240f), 180f);
                yield return Wait(1.5f);
                float z0 = rb.position.z;
                input.ScriptThrottle = 1f;
                for (int i = 0; i < 20; i++)
                {
                    input.ScriptSteer = Mathf.Sin(i * 0.9f) * 0.3f;
                    yield return Wait(0.5f);
                }
                float fromStop = z0 - rb.position.z;
                Log(label, $"from a standstill mid-bog, flat out: {fromStop:0.0} m in 10 s, {truck.SpeedKmh:0} km/h at the end | {Wheels()}");
                results[label + " stop"] = fromStop;

                // Run-up from outside, flat out with steering wiggles.
                yield return Fresh();
                Fit(tread, size, mode);
                Place(new Vector3(395f, 0f, 275f), 180f);
                yield return Wait(1.5f);
                z0 = rb.position.z;
                input.ScriptThrottle = 1f;
                for (int i = 0; i < 30; i++)
                {
                    input.ScriptSteer = Mathf.Sin(i * 0.7f) * 0.3f;
                    yield return Wait(0.5f);
                }
                float run = z0 - rb.position.z;
                bool through = rb.position.z < 215f;
                Log(label, $"run-up flat out: {run:0.0} m in 15 s, {(through ? "through" : "stuck in the bog")} | {Wheels()}");
                results[label + " run"] = run;
            }
            // The right technique on stock tyres: 4L, locker, half pedal, from a standstill mid-bog.
            yield return Fresh();
            Fit(TyreCatalog.StockTread, TyreCatalog.StockSize, DriveMode.FourLow);
            truck.rearLocker = true;
            Place(new Vector3(395f, 0f, 240f), 180f);
            yield return Wait(1.5f);
            float zc = rb.position.z;
            input.ScriptThrottle = 0.5f;
            yield return Wait(10f);
            Log("stock AT 4L+locker half pedal", $"from a standstill mid-bog: {zc - rb.position.z:0.0} m in 10 s | {Wheels()}");

            input.Scripted = false;
            Assert.That(results["stock AT FourHigh stop"], Is.GreaterThan(results["stock AT TwoHigh stop"]), "4H should pull out of mud better than 2H");
        }

        void Fit(int tread, int size, DriveMode mode)
        {
            truck.tyreTread = tread;
            truck.tyreSize = size;
            truck.tyrePressureKPa = 240f;
            truck.ApplyTyres();
            truck.driveMode = mode;
        }

        string Wheels()
        {
            string s = "";
            foreach (var w in truck.Wheels)
                s += $" {w.name.Substring(5)}:{w.Surface} sink {w.Sinkage * 100f:0}cm slip {w.SlipRatio * 100f:0}% cap {w.GripLimit / 1000f:0.0}k push {w.Traction / 1000f:0.0}k drag {w.Resistance / 1000f:0.0}k |";
            return s + $" body {rb.position.y - DeformableTerrain.Instance.SampleHeight(rb.position):0.00} m over ground";
        }

        void Place(Vector3 xz, float yaw)
        {
            float y = DeformableTerrain.Instance.SampleHeight(xz);
            rb.position = new Vector3(xz.x, y + 0.9f, xz.z);
            rb.rotation = Quaternion.Euler(0, yaw, 0);
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            foreach (var w in truck.Wheels) w.Omega = 0f;
            truck.transform.SetPositionAndRotation(rb.position, rb.rotation);
        }

        static void Log(string tag, string msg) => Debug.Log($"[Mud] {tag}: {msg}");

        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return new WaitForFixedUpdate();
        }
    }
}
