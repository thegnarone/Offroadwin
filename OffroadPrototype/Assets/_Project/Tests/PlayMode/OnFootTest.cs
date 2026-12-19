using System.Linq;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Offroad.Player;
using Offroad.UI;
using Offroad.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>Gets out of the truck, walks to the second truck, gets in and drives it.</summary>
    public class OnFootTest
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator GetOutWalkAndSwitchTrucks()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true;
            yield return SceneManager.LoadSceneAsync("TestMap");
            yield return null;
            yield return null;
            var sw = VehicleSwitcher.Instance;
            var input = InputReader.Instance;
            Assert.That(sw, Is.Not.Null, "switcher should set itself up");
            Assert.That(sw.Vehicles.Count, Is.EqualTo(3), "a mud-build pickup and a starter micro truck should be added");
            var first = sw.Current;
            Assert.That(first, Is.Not.Null, "should start in a truck");
            Assert.That(Offroad.Vehicle.Parts.StarterTrucks.IsStarter(first), Is.True, "should start in the micro truck");
            PickupTruck second = sw.Vehicles.First(v => v.name == "Pickup (mud build)");
            input.Scripted = true;
            yield return Wait(2f);

            // Get out.
            input.ScriptPressInteract();
            yield return Wait(0.5f);
            Assert.That(sw.OnFoot, Is.True, "E should get you out");
            Assert.That(first.hasDriver, Is.False);
            Vector3 start = sw.player.transform.position;
            Vector3 parkedAt = first.transform.position;
            for (int i = 0; i < 4; i++)
            {
                yield return Wait(0.5f);
                var w = first.Wheels;
                Debug.Log($"[Foot] parked t={i * 0.5f + 0.5f}: moved {first.transform.position - parkedAt} v {first.GetComponent<Rigidbody>().linearVelocity} gear {first.Gear} rpm {first.EngineRpm:0} wheelTq {first.WheelTorqueOut:0} omega {w[0].Omega:0.00},{w[2].Omega:0.00} push {w[0].Traction:0},{w[2].Traction:0} load {w[0].Load:0},{w[2].Load:0}");
            }
            Debug.Log($"[Foot] got out at {start}, truck at {first.transform.position}");
            Shot("06_on_foot");

            // Walk toward the second truck until it's in reach.
            float timeout = Time.time + 15f;
            while (sw.InReach != second && Time.time < timeout)
            {
                Vector3 to = second.transform.position - sw.player.transform.position; to.y = 0f;
                Transform cam = Camera.main.transform;
                Vector3 f = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized, r = Vector3.Cross(Vector3.up, f);
                Vector3 d = to.normalized;
                input.ScriptMove = new Vector2(Vector3.Dot(d, r), Vector3.Dot(d, f));
                yield return null;
            }
            input.ScriptMove = Vector2.zero;
            Debug.Log($"[Foot] walked {Vector3.Distance(start, sw.player.transform.position):0.0} m, in reach of {(sw.InReach != null ? sw.InReach.displayName : "nothing")}");
            Assert.That(sw.InReach, Is.EqualTo(second), "should be able to walk up to the second truck");

            // Get in and drive it.
            input.ScriptPressInteract();
            yield return Wait(0.5f);
            Assert.That(sw.Current, Is.EqualTo(second));
            Vector3 p0 = second.transform.position;
            input.ScriptThrottle = 1f;
            input.ScriptSteer = -0.5f;   // the micro truck is parked just ahead: go round it
            var srb = second.GetComponent<Rigidbody>();
            float lastV = Vector3.Dot(srb.linearVelocity, second.transform.forward), lastT = Time.time;
            for (int i = 0; i < 6; i++)
            {
                yield return Wait(0.5f);
                var w = second.Wheels;
                float sumPush = 0f, sumDrag = 0f; foreach (var x in w) { sumPush += x.Traction; sumDrag += x.Resistance; }
                float vNow = Vector3.Dot(srb.linearVelocity, second.transform.forward);
                Debug.Log($"[Foot] forces: push {sumPush:0} drag {sumDrag:0} -> expect accel {(sumPush - sumDrag) / srb.mass:0.00}, measured {(vNow - lastV) / (Time.time - lastT):0.00} m/s2, pitch {second.transform.eulerAngles.x:0.0}, normals {w[2].ContactNormal.y:0.000} {w[0].ContactNormal.y:0.000}, contacts RL {second.transform.InverseTransformPoint(w[2].ContactPoint)}");
                lastV = vNow; lastT = Time.time;
                Debug.Log($"[Foot] mud build t={i * 0.5f + 0.5f}: {second.SpeedKmh:0.0} km/h gear {second.Gear} rpm {second.EngineRpm:0} wheelTq {second.WheelTorqueOut:0} RL {w[2].Surface} slip {w[2].SlipRatio * 100f:0}% cap {w[2].GripLimit:0} push {w[2].Traction:0} drag {w[2].Resistance:0} | FL drag {w[0].Resistance:0} slip {w[0].SlipRatio * 100f:0}%");
            }
            input.ScriptThrottle = 0f; input.ScriptSteer = 0f;
            float driven = Vector3.Distance(p0, second.transform.position);
            Debug.Log($"[Foot] drove the {second.displayName} {driven:0.0} m in 3 s; the parked truck moved {Vector3.Distance(parkedAt, first.transform.position):0.00} m, now {first.SpeedKmh:0.0} km/h");
            Assert.That(driven, Is.GreaterThan(3f));
            Assert.That(Vector3.Distance(parkedAt, first.transform.position), Is.LessThan(0.3f), "the empty truck should stay parked");
            input.Scripted = false;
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

        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }
    }
}
