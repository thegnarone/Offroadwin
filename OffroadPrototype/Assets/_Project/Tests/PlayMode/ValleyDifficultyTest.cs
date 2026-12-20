using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Offroad.Player;
using Offroad.Terrain;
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
    /// How far the land lets each truck go. A simple driver (aims east, floors it, drops to low range when it
    /// slows) takes a stock micro, a kitted micro and a kitted pickup along stretches of every leg, on the faint
    /// track and off it, with no winching, digging or picking a better line. Logs a table of how much of the
    /// stretches each one covers.
    /// </summary>
    public class ValleyDifficultyTest
    {
        const float Stretch = 170f;
        PickupTruck truck;
        InputReader input;
        float got;

        [UnityTest, Timeout(3600000)]
        public IEnumerator LandStopsTrucksMoreTheFurtherUpYouGo()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null;
            input = InputReader.Instance;
            input.Scripted = true;
            var pickup = GameObject.Find("Pickup").GetComponent<PickupTruck>();
            var far = new Vector3(500f, 11f, 480f);
            var micro = VehicleFactory.Build(Blueprints.MicroTruck("Micro A", "Stock micro"), far, Quaternion.identity, seed: 1);
            var bp = Blueprints.MicroTruck("Micro B", "Kitted micro");
            foreach (var p in bp.parts)
            {
                if (p.part == PartIds.MicroWheel) p.part = PartIds.WheelMud;
                if (p.part == PartIds.SpringsStock) p.part = PartIds.SpringsLift;
                if (p.part == PartIds.MicroEngine) p.part = PartIds.EnginePickup;
            }
            var kitted = VehicleFactory.Build(bp, far + Vector3.right * 8f, Quaternion.identity, seed: 2);
            pickup.tyreTread = 4; pickup.tyreSize = 4; pickup.tyrePressureKPa = 120f; pickup.ApplyTyres(); pickup.rearLocker = true;
            var trucks = new[] { (micro, "stock micro"), (kitted, "kitted micro"), (pickup, "kitted pickup") };
            foreach (var (t, _) in trucks) t.hasDriver = false;

            var sb = new StringBuilder("[Difficulty] share of each stretch covered (track | off it)\n");
            var score = new float[trucks.Length, 8];
            foreach (var c in Camera.allCameras) c.enabled = false;   // nothing to look at: run faster
            Time.timeScale = 12f;
            for (int k = 0; k < trucks.Length; k++)
            {
                truck = trucks[k].Item1;
                truck.hasDriver = true;
                for (int leg = 0; leg < 8; leg++)
                {
                    float on = 0f, off = 0f; int nOn = 0, nOff = 0;
                    foreach (var (x, z, track) in Starts(leg))
                    {
                        yield return Run(x, z, track);
                        if (track) { on += got; nOn++; } else { off += got; nOff++; }
                        Debug.Log($"[Difficulty] {trucks[k].Item2} leg {leg + 1} {(track ? "track" : "off")} ({x:0}, {z:0}): {got * 100f:0}% on {truck.Wheels[2].Surface}, pitch {Vector3.SignedAngle(Vector3.ProjectOnPlane(truck.transform.forward, Vector3.up), truck.transform.forward, -truck.transform.right):0}");
                    }
                    score[k, leg] = (on + off) / (nOn + nOff);
                    sb.Append($"  {trucks[k].Item2} leg {leg + 1}: {100f * on / Mathf.Max(1, nOn):0}% | {100f * off / Mathf.Max(1, nOff):0}%\n");
                }
                truck.hasDriver = false;
                truck.TeleportTo(far + Vector3.right * (20f + 8f * k), 0f);
            }
            Time.timeScale = 1f;
            input.ScriptThrottle = 0f; input.ScriptSteer = 0f; input.Scripted = false;
            Debug.Log(sb.ToString());
            Check(score);
        }

        static void Check(float[,] s)
        {
            float Avg(int truck, int a, int b) { float t = 0f; for (int i = a; i <= b; i++) t += s[truck, i]; return t / (b - a + 1); }
            Assert.That(s[0, 0], Is.GreaterThan(0.7f), "a stock micro gets about near town");
            Assert.That(Avg(0, 5, 7), Is.LessThan(Avg(0, 0, 1) - 0.15f), "and is stopped far more at the top of the valley");
            Assert.That(s[0, 7], Is.LessThan(0.45f), "the pass stops a stock micro");
            Assert.That(Avg(2, 0, 7), Is.GreaterThan(Avg(0, 0, 7) + 0.1f), "a proper build gets further");
            for (int leg = 0; leg < 8; leg++) Assert.That(s[2, leg], Is.GreaterThan(0.3f), $"a proper build gets somewhere in leg {leg + 1}");
        }

        /// <summary>Nothing is a locked door: a stock micro winches itself from stump to stump up the hardest climb of all.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator StockMicroWinchesUpTheLastClimb()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null;
            input = InputReader.Instance;
            input.Scripted = true;
            GameObject.Find("Pickup").GetComponent<PickupTruck>().hasDriver = false;
            var b = ValleyLayout.Barriers.Last(x => x.kind == ValleyLayout.BarrierKind.Climb);
            bool north = true;
            float z = ValleyLayout.TrackZ(b.x, north), foot = ValleyLayout.BarrierX(b, z), top = foot + ValleyLayout.FaceLength(b, z, 0f);
            var at = new Vector3(foot - 4f, 0f, ValleyLayout.TrackZ(foot - 4f, north));
            at.y = DeformableTerrain.HeightAt(at) + 0.5f;
            truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro W", "Stock micro"), at, Quaternion.Euler(0f, 90f, 0f), seed: 1);
            truck.hasDriver = true;
            truck.driveMode = DriveMode.FourLow;
            var winch = truck.GetComponent<Winch>();
            foreach (var c in Camera.allCameras) c.enabled = false;
            Time.timeScale = 4f;
            yield return Wait(1.5f);
            float y0 = truck.Body.position.y, t = 0f;
            int hooks = 0;
            for (; t < 240f && truck.Body.position.x < top - 3f; t += 0.2f)
            {
                if (!winch.Hooked || winch.Distance < winch.minLength + 0.6f)
                {
                    if (winch.Hooked) winch.Release();
                    if (winch.HookNearest()) hooks++;
                    else { input.ScriptReel = 0; input.ScriptThrottle = 0.4f; }
                }
                input.ScriptReel = winch.Hooked ? 1 : 0;
                input.ScriptThrottle = winch.Hooked ? 0.3f : 0.6f;
                yield return Wait(0.2f);
            }
            input.ScriptReel = 0; input.ScriptThrottle = 0f;
            Time.timeScale = 1f;
            input.Scripted = false;
            Debug.Log($"[Difficulty] winched up the last climb: {truck.Body.position.y - y0:0} m up in {t:0} s with {hooks} hooks; x {truck.Body.position.x:0} of {top:0}, tilt {Vector3.Angle(truck.transform.up, Vector3.up):0}");
            Assert.That(truck.Body.position.x, Is.GreaterThan(top - 4f), "a winch gets you up");
        }

        /// <summary>Two plain stretches off the track per leg, and every barrier twice: on the track and off it.</summary>
        static List<(float x, float z, bool track)> Starts(int leg)
        {
            var list = new List<(float, float, bool)>();
            float x0 = Mathf.Max(1120f, leg * 1500f + 60f), x1 = (leg + 1) * 1500f - 60f - Stretch;
            float Off(float x, bool north) { float rz = ValleyLayout.RiverZ(x); return Mathf.Lerp(rz + (north ? 130f : -130f), north ? ValleyLayout.NorthEdge(x) : ValleyLayout.SouthEdge(x), 0.45f); }
            for (int i = 0; i < 2; i++)
            {
                float x = Mathf.Lerp(x0, x1, 0.3f + 0.4f * i);
                list.Add((x, Off(x, i == 1), false));
                if (leg == 0) list.Add((x, Off(x, i == 0), false));
            }
            int k = 0;
            foreach (var b in ValleyLayout.Barriers)
            {
                k++;
                if (ValleyLayout.LegAt(b.x) != leg) continue;
                float tx = ValleyLayout.BarrierX(b, ValleyLayout.TrackZ(b.x, k % 2 == 0)) - 22f - (b.kind == ValleyLayout.BarrierKind.Climb ? 0f : b.size);
                list.Add((tx, ValleyLayout.TrackZ(tx, k % 2 == 0), true));
                float oz = Off(b.x, k % 2 == 1), ox = ValleyLayout.BarrierX(b, oz) - 22f - (b.kind == ValleyLayout.BarrierKind.Climb ? 0f : b.size * 1.4f);
                list.Add((ox, oz, false));
            }
            return list;
        }

        static float TrackZ(float x, float near)
        {
            float best = float.MaxValue, bz = near;
            for (float d = 0f; d < 900f; d += 3f)
                foreach (float z in new[] { near - d, near + d })
                {
                    float t = ValleyLayout.TrackDistance(x, z, 30f) + d * 0.01f;
                    if (t < best) { best = t; bz = z; }
                }
            return bz;
        }

        /// <summary>A rock or tree where the truck was put down: it would be standing on it, which says nothing about the land.</summary>
        string InTheWay()
        {
            foreach (var c in Physics.OverlapBox(truck.transform.position + Vector3.up * 0.9f, new Vector3(1.1f, 0.6f, 2.2f), truck.transform.rotation, ~0, QueryTriggerInteraction.Ignore))
                if (!(c is TerrainCollider) && !c.transform.IsChildOf(truck.transform)) return $"{c.name} ({c.bounds.size.x:0.0} x {c.bounds.size.y:0.0} x {c.bounds.size.z:0.0} m)";
            return null;
        }

        IEnumerator Run(float x, float z, bool track)
        {
            truck.driveMode = DriveMode.FourHigh;
            float yaw = 90f;
            input.ScriptThrottle = 0f; input.ScriptSteer = 0f; input.ScriptBrake = 0f;
            for (int back = 0; ; back++)
            {
                truck.TeleportTo(new Vector3(x, DeformableTerrain.HeightAt(new Vector3(x, 0f, z), 0f) + 0.6f, z), yaw);
                yield return Wait(0.05f);
                string on = InTheWay();
                if (on == null) break;
                Debug.Log($"[Difficulty] start ({x:0}, {z:0}) is on top of {on}" + (back < 6 ? ": starting 3 m further back" : ": giving up looking"));
                if (back == 6) break;
                x -= 3f;
            }
            yield return Wait(1.5f);
            var rb = truck.Body;
            float far = 0f, still = 0f, slow = 0f;
            for (float t = 0f; t < 70f && far < Stretch && still < 9f; t += 0.1f)
            {
                Vector3 p = rb.position;
                float aimX = p.x + 14f, aimZ = track ? TrackZ(aimX, p.z) : z;
                float want = Mathf.Atan2(aimX - p.x, aimZ - p.z) * Mathf.Rad2Deg;
                input.ScriptSteer = Mathf.Clamp(Mathf.DeltaAngle(truck.transform.eulerAngles.y, want) / 25f, -1f, 1f);
                input.ScriptThrottle = truck.SpeedKmh > 35f ? 0.2f : 0.95f;
                slow = truck.SpeedKmh < 9f ? slow + 0.1f : truck.SpeedKmh > 22f ? 0f : slow;
                truck.driveMode = slow > 1.5f ? DriveMode.FourLow : DriveMode.FourHigh;
                float d = p.x - x;
                if (d > far + 0.4f) { far = d; still = 0f; } else still += 0.1f;
                if (Vector3.Dot(truck.transform.up, Vector3.up) < 0.25f) break;   // on its side
                yield return Wait(0.1f);
            }
            got = Mathf.Clamp01(far / Stretch);
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return new WaitForFixedUpdate();
        }
    }
}
