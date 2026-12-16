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
    /// Runs each tyre through the same mud bog and the same dirt sprint on a fresh map, and logs how
    /// far and fast it got. Checks only the big picture: mud tyres beat sport tyres in mud, and sport
    /// tyres beat mud tyres on dirt. Kyle judges the feel.
    /// </summary>
    public class TyreTest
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
        public IEnumerator EachTyreInMudAndOnDirt()
        {
            int sport = 0, mud = 4;
            var mudDistance = new float[5];
            var dirtSpeed = new float[5];

            for (int t = 0; t < 5; t++)
            {
                // ---- Mud: 4H, steady half throttle from a standstill 9 m before the bog ----
                yield return Fresh();
                Fit(t, TyreCatalog.StockSize, 35f);
                truck.driveMode = DriveMode.FourHigh;
                Place(new Vector3(395f, 0f, 262f), 180f);
                yield return Wait(1.5f);
                float z0 = rb.position.z;
                input.ScriptThrottle = 0.5f;
                yield return Wait(14f);
                mudDistance[t] = z0 - rb.position.z;
                Log(truck.CurrentTread.name, "stuck state: " + Wheels());
                Log(truck.CurrentTread.name, $"mud: {mudDistance[t]:0.0} m in 14 s ({(rb.position.z < 219f ? "made it through" : "stuck")}), now {truck.SpeedKmh:0} km/h");
                input.ScriptThrottle = 0f;

                // ---- Dirt: 2H full throttle for 5 s on the track ----
                yield return Fresh();
                Fit(t, TyreCatalog.StockSize, 35f);
                yield return Wait(1.5f);
                input.ScriptThrottle = 1f;
                yield return Wait(5f);
                dirtSpeed[t] = truck.SpeedKmh;
                Log(truck.CurrentTread.name, $"dirt: {dirtSpeed[t]:0} km/h after 5 s");
            }

            // ---- Size: 37" mud tyres aired down vs 31" mud tyres at road pressure ----
            yield return Fresh();
            Fit(mud, 4, 15f);
            truck.driveMode = DriveMode.FourHigh;
            Place(new Vector3(395f, 0f, 262f), 180f);
            yield return Wait(1.5f);
            float zs = rb.position.z;
            input.ScriptThrottle = 0.5f;
            yield return Wait(14f);
            Log("37in mud-terrain at 15 psi", $"mud: {zs - rb.position.z:0.0} m in 14 s");

            yield return Fresh();
            Fit(mud, 0, 35f);
            truck.driveMode = DriveMode.FourHigh;
            Place(new Vector3(395f, 0f, 262f), 180f);
            yield return Wait(1.5f);
            zs = rb.position.z;
            input.ScriptThrottle = 0.5f;
            yield return Wait(14f);
            Log("31in mud-terrain at 35 psi", $"mud: {zs - rb.position.z:0.0} m in 14 s");

            input.Scripted = false;
            Assert.That(mudDistance[mud], Is.GreaterThan(mudDistance[sport]), "mud tyres should get further in mud than sport tyres");
            Assert.That(dirtSpeed[sport], Is.GreaterThan(dirtSpeed[mud]), "sport tyres should be quicker on dirt than mud tyres");
        }

        string Wheels()
        {
            string s = $"body y {rb.position.y - DeformableTerrain.Instance.SampleHeight(rb.position):0.00} above ground |";
            foreach (var w in truck.Wheels)
                s += $" {w.name.Substring(5)}:{w.Surface} sink {w.Sinkage * 100f:0}cm slip {w.SlipRatio * 100f:0}% load {w.Load / 1000f:0.0}k cap {w.GripLimit / 1000f:0.0}k push {w.Traction / 1000f:0.0}k drag {w.Resistance / 1000f:0.0}k ext {w.Extension:0.00} |";
            return s;
        }

        void Fit(int tread, int size, float psi)
        {
            truck.tyreTread = tread;
            truck.tyreSize = size;
            truck.tyrePressureKPa = psi * 6.895f;
            truck.ApplyTyres();
        }

        void Place(Vector3 xz, float yaw)
        {
            float y = DeformableTerrain.Instance.SampleHeight(xz);
            rb.position = new Vector3(xz.x, y + 0.8f, xz.z);
            rb.rotation = Quaternion.Euler(0, yaw, 0);
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            foreach (var w in truck.Wheels) w.Omega = 0f;
            truck.transform.SetPositionAndRotation(rb.position, rb.rotation);
        }

        static void Log(string tag, string msg) => Debug.Log($"[Tyre] {tag}: {msg}");

        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return new WaitForFixedUpdate();
        }
    }
}
