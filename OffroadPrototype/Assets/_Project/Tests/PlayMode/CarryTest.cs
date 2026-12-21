using System.Collections;
using System.IO;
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
    /// Aimed placing: carrying a wheel, look at the micro truck's bed and the wheel swings over it with a green
    /// spot under it; E sets it down in the bed (no jumping). R turns it. Looking at the sky just holds it.
    /// </summary>
    public class CarryTest
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator LookAtTheBedAndSetItDown()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true;
            PartsBin.ResetToStarter();
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            yield return null;
            var sw = VehicleSwitcher.Instance;
            var input = InputReader.Instance;
            Assert.That(sw, Is.Not.Null);
            var truck = sw.Current;
            Assert.That(truck, Is.Not.Null);
            input.Scripted = true;
            yield return Fixed(1.5f);
            input.ScriptPressInteract();
            yield return Fixed(0.5f);
            Assert.That(sw.OnFoot, Is.True);

            // Find the bed floor: straight down onto the back of the truck.
            Vector3 bedProbe = truck.transform.TransformPoint(new Vector3(0f, 3f, -1.0f));
            Assert.That(Physics.Raycast(bedProbe, Vector3.down, out var bedHit, 5f, ~0, QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(bedHit.collider.attachedRigidbody != null && bedHit.collider.attachedRigidbody.GetComponent<PickupTruck>() == truck, Is.True, "the probe hits the truck's bed");
            Vector3 bedSpot = bedHit.point;
            Vector3 bedLocal = truck.transform.InverseTransformPoint(bedHit.point);
            Debug.Log($"[Carry] bed floor {bedSpot.y - truck.transform.position.y:0.00} m above the truck's origin");

            // Stand beside the bed holding a wheel.
            Vector3 side = truck.transform.TransformPoint(new Vector3(-1.6f, 0f, -1.0f));
            side.y = bedSpot.y - 0.8f;
            if (Physics.Raycast(side + Vector3.up * 3f, Vector3.down, out var g, 6f, ~0, QueryTriggerInteraction.Ignore)) side.y = g.point.y + 0.05f;
            float yaw = truck.transform.eulerAngles.y + 90f;
            sw.player.Teleport(side, yaw);
            yield return Fixed(0.3f);
            var hands = SalvageHands.Instance;
            Wreck.EnsureAll();
            var wheel = Wreck.Pickup.Work(0, -1, BoltTuning.NutsPerPart * BoltTuning.SecondsPerNut + 0.1f, 1f);
            Assert.That(wheel, Is.Not.Null);
            Vector3 hand = sw.player.transform.position - sw.player.transform.forward * 0.9f + Vector3.up * 1.2f;
            wheel.Body.position = hand; wheel.transform.position = hand;
            yield return Fixed(0.2f);
            hands.PickUp(wheel);

            // Look at the sky: just carried, no spot.
            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            Vector3 eye = sw.player.transform.position + Vector3.up * 1.65f - sw.player.transform.forward * 0.3f;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(sw.player.transform.forward + Vector3.up * 2f));
            yield return Fixed(0.5f);
            Assert.That(hands.HasSpot, Is.False, "looking at the sky gives no spot");
            { var hp = sw.player.Look.HoldPoint; Vector3 rel = sw.player.transform.InverseTransformPoint(wheel.Centre); Debug.Log($"[Carry] held at {rel} (body space); hands at {(hp.HasValue ? sw.player.transform.InverseTransformPoint(hp.Value).ToString() : "none")}; gap {(hp.HasValue ? Vector3.Distance(hp.Value, wheel.Centre) : -1f):0.00} m"); }
            { var p = sw.player.transform; Vector3 sideEye = p.position + p.right * 2.0f + p.forward * 1.2f + Vector3.up * 1.4f; cam.transform.SetPositionAndRotation(sideEye, Quaternion.LookRotation(p.position + Vector3.up - sideEye)); yield return Fixed(1.2f); yield return Shot(cam, sideEye, p.position + Vector3.up * 1.0f, "carry_side"); cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(sw.player.transform.forward + Vector3.up * 2f)); }

            // Look at the bed floor: the wheel swings over it.
            for (float t = 0f; t < 2f; t += Time.fixedDeltaTime)
            {
                bedSpot = truck.transform.TransformPoint(bedLocal);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(bedSpot - eye));
                yield return new WaitForFixedUpdate();
            }
            foreach (var h in Physics.RaycastAll(eye, (bedSpot - eye).normalized, 12f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                Debug.Log($"[Carry]   ray hits {h.collider.name} ({h.collider.transform.root.name}) at {h.distance:0.00} m, normal y {h.normal.y:0.00}");
            Debug.Log($"[Carry] truck moved {Vector3.Distance(truck.transform.TransformPoint(bedLocal), bedHit.point):0.00} m; carrying {(hands.Carrying != null ? hands.Carrying.name : "nothing")}, on foot {sw.OnFoot}, player {sw.player.transform.position}");
            Debug.Log($"[Carry] aiming at the bed: spot {hands.HasSpot} at {hands.Spot}, wheel at {wheel.Centre}, too high {hands.TooHigh}");
            Assert.That(hands.HasSpot, Is.True, "looking at the bed gives a spot");
            Vector3 flatGap = wheel.Centre - hands.Spot; flatGap.y = 0f;
            Assert.That(flatGap.magnitude, Is.LessThan(0.3f), "the wheel hangs over the spot");
            Assert.That(wheel.Centre.y, Is.GreaterThan(hands.Spot.y), "above it, not in the floor");
            yield return Shot(cam, eye, bedSpot, "carry_aim_bed");

            // R turns it a quarter turn.
            hands.Turns = 1;
            yield return Fixed(1f);
            hands.Turns = 0;
            yield return Fixed(1f);

            // E sets it down: it lands in the bed and stays there.
            input.ScriptPressInteract();
            yield return Fixed(2.5f);
            Assert.That(hands.Carrying, Is.Null);
            Debug.Log($"[Carry] set down: wheel at {wheel.Centre}, under it {(wheel.VehicleUnder() != null ? wheel.VehicleUnder().displayName : "nothing")}");
            Assert.That(wheel.VehicleUnder(), Is.EqualTo(truck), "the wheel is in the bed");
            yield return Shot(cam, truck.transform.TransformPoint(new Vector3(-3f, 2.6f, -4f)), wheel.Centre, "carry_in_bed");
            input.Scripted = false;
        }

        static IEnumerator Fixed(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }

        static IEnumerator Shot(Camera cam, Vector3 pos, Vector3 look, string name)
        {
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
            yield return null;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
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
