using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Player;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// The winch: a truck pulls itself towards an anchor, and pulls a second truck towards itself,
    /// using the same buttons a player presses. Checks that the rope pulls, never pushes, and never flings.
    /// </summary>
    public class WinchTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator WinchPullsToAnchorAndTruck()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            var truck = Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).First();
            var winch = truck.GetComponent<Winch>();
            Assert.That(winch, Is.Not.Null, "every truck carries a winch");
            Assert.That(WinchAnchor.All.Count, Is.GreaterThanOrEqualTo(11), "posts and recovery-hole anchors are hookable");
            var input = InputReader.Instance;
            input.Scripted = true;
            truck.hasDriver = true;

            // ---- 1. Self-recovery: in the clay hole facing the stump 15 m north. ----
            var hole = new Vector3(SandboxLayout.HoleX, 0f, SandboxLayout.HoleZ);
            truck.TeleportTo(hole, 0f);
            yield return Settle(2f);
            input.ScriptWinch = true;
            yield return null; yield return null;
            Assert.That(winch.Hooked, Is.True, "R hooks the anchor ahead: " + winch.Message);
            Assert.That(winch.TargetAnchor, Is.Not.Null);
            Debug.Log($"[Winch] hooked {winch.TargetAnchor.name} at {winch.Distance:0.0} m");
            float startDist = Vector3.Distance(winch.HookWorld, winch.TargetWorld);
            float peak = 0f, fastest = 0f;
            input.ScriptReel = 1;
            for (float t = 0f; t < 14f; t += Time.fixedDeltaTime)
            {
                yield return new WaitForFixedUpdate();
                peak = Mathf.Max(peak, winch.Tension);
                fastest = Mathf.Max(fastest, truck.Body.linearVelocity.magnitude);
            }
            input.ScriptReel = 0;
            float endDist = Vector3.Distance(winch.HookWorld, winch.TargetWorld);
            Debug.Log($"[Winch] anchor: {startDist:0.0} m -> {endDist:0.0} m, peak pull {peak / 1000f:0} kN, fastest {fastest * 3.6f:0.0} km/h");
            Assert.That(endDist, Is.LessThan(startDist - 5f), "reeling in drags the truck towards the anchor");
            Assert.That(peak, Is.LessThanOrEqualTo(winch.maxPull + 1f));
            Assert.That(fastest, Is.LessThan(6f), "the winch pulls steadily, it doesn't fling the truck");

            input.ScriptWinch = true;
            yield return null; yield return null;
            Assert.That(winch.Hooked, Is.False, "R again lets go");

            // ---- 2. Truck to truck: a second truck 20 m ahead pulls this one in. ----
            var flat = MapPoints.Teleports.First();
            truck.TeleportTo(flat.position, flat.yaw);
            yield return Settle(1.5f);
            Vector3 ahead = truck.transform.position + truck.transform.forward * 20f;
            var other = Object.Instantiate(truck, ahead + Vector3.up, truck.transform.rotation);
            other.name = "Pickup test (other)";
            other.hasDriver = false;
            other.TeleportTo(ahead, flat.yaw);
            yield return Settle(1.5f);
            input.ScriptWinch = true;
            yield return null; yield return null;
            Assert.That(winch.Hooked, Is.True, "hooks the truck ahead: " + winch.Message);
            Assert.That(winch.TargetWinch, Is.EqualTo(other.GetComponent<Winch>()));
            float gap0 = Vector3.Distance(truck.Body.position, other.Body.position);
            input.ScriptReel = 1;
            for (float t = 0f; t < 10f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
            input.ScriptReel = 0;
            float gap1 = Vector3.Distance(truck.Body.position, other.Body.position);
            Debug.Log($"[Winch] truck to truck: gap {gap0:0.0} m -> {gap1:0.0} m, rope {winch.Length:0.0} m");
            Assert.That(gap1, Is.LessThan(gap0 - 4f), "reeling in brings the trucks together");
            Assert.That(gap1, Is.GreaterThan(4f), "they don't get pulled through each other");

            // Teleporting away lets the rope go instead of yanking.
            truck.TeleportTo(flat.position + new Vector3(200f, 0f, 0f), flat.yaw);
            yield return Settle(0.5f);
            Assert.That(winch.Hooked, Is.False);
            input.Scripted = false;
        }

        static IEnumerator Settle(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }
    }
}
