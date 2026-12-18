using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Offroad.Player;
using Offroad.Terrain;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// Suspension bounce: how much a truck bobs after the things that annoyed Kyle (a reset, a teleport, being put
    /// down from the garage, a hard stop) against the bounce we want to keep (a bump at speed).
    /// A bob counts when the body passes back through its resting height more than 1 cm away.
    /// </summary>
    public class BounceTest
    {
        struct Bob { public int bobs; public float peakCm, settleS; public override string ToString() => $"{bobs} bobs, peak {peakCm:0.0} cm, settled in {settleS:0.00} s"; }

        [UnityTest, Timeout(600000)]
        public IEnumerator BounceAfterResetsAndBumps()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.gameObject.SetActive(false);
            var input = InputReader.Instance;
            input.Scripted = true;
            var results = new List<string>();
            var worst = new Dictionary<string, Bob>();

            foreach (float cond in new[] { 1f, 0.3f })
            {
                var bp = Blueprints.MicroTruck("Micro B", "Bounce test");
                foreach (var p in bp.parts) p.condition = cond;
                Vector3 spot = new Vector3(250f, 0f, 696f);
                spot.y = DeformableTerrain.HeightAt(spot) + 0.4f;
                var truck = VehicleFactory.Build(bp, spot, Quaternion.identity, seed: 3);
                truck.hasDriver = true;
                string tag = cond >= 1f ? "new" : "worn";

                Bob b = default;
                yield return Watch(truck, 4f, r => b = r);
                Log(results, worst, $"{tag} spawn", b);

                truck.Recover();
                yield return Watch(truck, 4f, r => b = r);
                Log(results, worst, $"{tag} reset", b);

                truck.TeleportTo(truck.transform.position + truck.transform.forward * 6f, 0f);
                yield return Watch(truck, 4f, r => b = r);
                Log(results, worst, $"{tag} teleport", b);

                // Get up to ~30 km/h and stomp the brakes.
                input.ScriptThrottle = 1f;
                for (float t = 0f; t < 6f && truck.SpeedKmh < 30f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                input.ScriptThrottle = 0f; input.ScriptBrake = 1f;
                for (float t = 0f; t < 4f && truck.SpeedKmh > 1f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                yield return Watch(truck, 3f, r => b = r);
                input.ScriptBrake = 0f;
                Log(results, worst, $"{tag} hard stop", b);

                // A bump at speed: the bounce we want to keep.
                Vector3 ahead = truck.transform.position + truck.transform.forward * 25f;
                DeformableTerrain.ApplyStampAll(new TerrainStamp { Kind = StampKind.Fill, Center = ahead, Width = 1.6f, Amount = 0.18f, SoilLayer = -1 });
                yield return new WaitForFixedUpdate();
                input.ScriptThrottle = 0.7f;
                float minDist = 99f, peakUp = 0f, restY = truck.transform.position.y - DeformableTerrain.HeightAt(truck.transform.position);
                for (float t = 0f; t < 8f; t += Time.fixedDeltaTime)
                {
                    float d = Vector3.Distance(truck.transform.position, ahead);
                    minDist = Mathf.Min(minDist, d);
                    if (d < 3f) peakUp = Mathf.Max(peakUp, Mathf.Abs(truck.Body.linearVelocity.y));
                    if (minDist < 1.5f && d > 4f) break;
                    yield return new WaitForFixedUpdate();
                }
                input.ScriptThrottle = 0f;
                yield return Watch(truck, 3f, r => b = r, againstGround: true);
                results.Add($"{tag} bump at {truck.SpeedKmh:0} km/h: body kicked {peakUp:0.00} m/s; after it: {b}");
                worst[$"{tag} bump"] = b;
                Object.Destroy(truck.gameObject);
                yield return null;
            }
            input.Scripted = false;
            Debug.Log("[Bounce]\n" + string.Join("\n", results));
            foreach (var kv in worst.Where(k => !k.Key.EndsWith("bump")))
                Assert.That(kv.Value.bobs, Is.LessThanOrEqualTo(MaxBobs), $"{kv.Key}: {kv.Value}");
        }

        /// <summary>Bobs allowed after a reset-type event.</summary>
        public static int MaxBobs = 1;

        static void Log(List<string> results, Dictionary<string, Bob> worst, string what, Bob b) { results.Add($"{what}: {b}"); worst[what] = b; }

        /// <summary>Records the body's height over the ground and counts how often it swings through its rest.</summary>
        static IEnumerator Watch(PickupTruck truck, float seconds, System.Action<Bob> done, bool againstGround = true)
        {
            var hs = new List<float>();
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime)
            {
                Vector3 p = truck.transform.position;
                hs.Add(p.y - DeformableTerrain.HeightAt(p));
                yield return new WaitForFixedUpdate();
            }
            int tail = Mathf.Max(1, hs.Count / 8);
            float rest = hs.Skip(hs.Count - tail).Average();
            int bobs = 0; float peak = 0f; int lastBig = 0; int side = 0;
            for (int i = 0; i < hs.Count; i++)
            {
                float d = hs[i] - rest;
                peak = Mathf.Max(peak, Mathf.Abs(d));
                if (Mathf.Abs(d) > 0.01f)
                {
                    lastBig = i;
                    int s = d > 0f ? 1 : -1;
                    if (side != 0 && s != side) bobs++;
                    side = s;
                }
            }
            done(new Bob { bobs = bobs, peakCm = peak * 100f, settleS = lastBig * Time.fixedDeltaTime });
        }
    }
}
