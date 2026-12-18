using System.Collections;
using System.IO;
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
    /// The soil sheet, measured on the micro truck: drives every soil test strip (flat run-up, then the 5 degree
    /// climb) in 2H and 4H, sand aired down too, every hill ramp from a standstill and with a run-up, and the
    /// washboard slow and fast. Writes Docs/soil-sheet-micro.md, so the numbers in the sheet are always the
    /// game's real ones. Also records what the ground edits cost. Asserts only the rules the design fixes.
    /// </summary>
    public class SoilSheetTest
    {
        PickupTruck truck;
        Rigidbody rb;
        InputReader input;
        readonly StringBuilder sheet = new StringBuilder();

        IEnumerator Fresh(Vector3 at, float yaw)
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            float y = DeformableTerrain.HeightAt(at, SandboxLayout.Base);
            truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro S", "Sheet micro"), new Vector3(at.x, y + 0.6f, at.z), Quaternion.Euler(0f, yaw, 0f), seed: 5);
            truck.hasDriver = true;
            rb = truck.Body;
            input = InputReader.Instance;
            input.Scripted = true;
            input.ScriptThrottle = 0f; input.ScriptBrake = 0f; input.ScriptSteer = 0f;
            yield return Wait(1.2f);
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return new WaitForFixedUpdate();
        }

        struct Run { public float top, dist, climb, sink, slip; public bool stuck; }

        /// <summary>Flat out for `secs`, steering to hold `yaw`; reports top speed, distance, height gained, average sinkage and slip.</summary>
        IEnumerator Drive(float secs, float yaw, System.Action<Run> done, float throttle = 1f, string probe = null)
        {
            var r = new Run();
            Vector3 p0 = rb.position;
            float y0 = p0.y, sinkSum = 0f, slipSum = 0f; int n = 0;
            float stillSince = -1f;
            input.ScriptThrottle = throttle;
            float probeAt = Time.time + 2.5f;
            float end = Time.time + secs;
            while (Time.time < end)
            {
                float err = Mathf.DeltaAngle(rb.rotation.eulerAngles.y, yaw);
                input.ScriptSteer = Mathf.Clamp(err / 20f, -1f, 1f);
                yield return new WaitForFixedUpdate();
                r.top = Mathf.Max(r.top, truck.SpeedKmh);
                r.climb = Mathf.Max(r.climb, rb.position.y - y0);
                if (probe != null && Time.time >= probeAt) { probeAt = float.MaxValue; Probe(probe); }
                foreach (var w in truck.Wheels) { sinkSum += w.Sinkage; slipSum += Mathf.Abs(w.SlipRatio); n++; }
                if (Time.time > end - secs + 2f && rb.linearVelocity.magnitude < 0.3f) { if (stillSince < 0f) stillSince = Time.time; }
                else stillSince = -1f;
                if (stillSince > 0f && Time.time - stillSince > 2f) { r.stuck = true; break; }
            }
            input.ScriptThrottle = 0f; input.ScriptSteer = 0f;
            Vector3 d = rb.position - p0; d.y = 0f;
            r.dist = d.magnitude;
            r.sink = n > 0 ? sinkSum / n : 0f;
            r.slip = n > 0 ? slipSum / n : 0f;
            done(r);
        }

        void Probe(string label)
        {
            string s = $"[Probe] {label}: {truck.SpeedKmh:0} km/h";
            foreach (var w in truck.Wheels)
                s += $" | {w.name} {w.Surface}: load {w.Load / 1000f:0.00}k sink {w.Sinkage * 100f:0.0}cm slip {w.SlipRatio * 100f:0}% grip {w.GripLimit / 1000f:0.00}k push {w.Traction / 1000f:0.00}k drag {w.Resistance / 1000f:0.00}k {w.DebugGrip} omega {w.Omega:0.0}";
            s += $" | body v {rb.linearVelocity}";
            Debug.Log(s);
        }

        /// <summary>Gentle stops: roll at 15 km/h, then brake. Grass must stop about as well as dirt, not slide like ice.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator BrakingAtLowSpeed()
        {
            var results = new System.Collections.Generic.Dictionary<SandboxLayout.S, float>();
            foreach (var soil in new[] { SandboxLayout.S.Pavement, SandboxLayout.S.Hardpack, SandboxLayout.S.Grass, SandboxLayout.S.LooseDirt, SandboxLayout.S.Snow, SandboxLayout.S.Ice })
            {
                int i = System.Array.IndexOf(SandboxLayout.Strips, soil);
                yield return Fresh(new Vector3(SandboxLayout.StripEast - 3f, 0f, SandboxLayout.StripCentre(i)), 270f);
                truck.driveMode = DriveMode.FourHigh;
                input.ScriptThrottle = 0.6f;
                float t0 = Time.time;
                while (truck.SpeedKmh < 15f && Time.time - t0 < 8f) yield return new WaitForFixedUpdate();
                input.ScriptThrottle = 0f; input.ScriptBrake = 1f;
                Vector3 p0 = rb.position; float b0 = Time.time;
                while (rb.linearVelocity.magnitude > 0.1f && Time.time - b0 < 10f) yield return new WaitForFixedUpdate();
                float d = Vector3.Distance(p0, rb.position);
                results[soil] = d;
                Debug.Log($"[Brake] {soil}: from 15 km/h stopped in {d:0.0} m, {Time.time - b0:0.0} s | FL {truck.Wheels[0].DebugGrip}");
                input.ScriptBrake = 0f;
            }
            Assert.Less(results[SandboxLayout.S.Grass], results[SandboxLayout.S.Ice] * 0.5f, "grass stops like ice");
            Assert.Less(results[SandboxLayout.S.Grass], results[SandboxLayout.S.Hardpack] * 2f, "grass stops much worse than dirt");
        }

        /// <summary>A quick tuning pass: the soft soils and the ramps that matter most, with a force breakdown per wheel.</summary>
        [UnityTest, Timeout(1800000)]
        public IEnumerator QuickSoftSoils()
        {
            int Strip(SandboxLayout.S s) => System.Array.IndexOf(SandboxLayout.Strips, s);
            var cases = new (SandboxLayout.S soil, DriveMode mode, float kpa, float throttle, bool locker)[]
            {
                (SandboxLayout.S.Sand, DriveMode.FourHigh, 240f, 1f, false),
                (SandboxLayout.S.Sand, DriveMode.FourHigh, 100f, 1f, false),
                (SandboxLayout.S.Mud, DriveMode.FourHigh, 240f, 1f, false),
                (SandboxLayout.S.Mud, DriveMode.FourLow, 240f, 0.45f, true),
                (SandboxLayout.S.Clay, DriveMode.FourHigh, 240f, 1f, false),
                (SandboxLayout.S.Clay, DriveMode.FourLow, 140f, 0.45f, true),
                (SandboxLayout.S.Snow, DriveMode.FourHigh, 240f, 1f, false),
                (SandboxLayout.S.LooseDirt, DriveMode.TwoHigh, 240f, 1f, false),
            };
            string Only = System.Environment.GetEnvironmentVariable("SOIL_ONLY");
            foreach (var c in cases)
            {
                yield return Fresh(new Vector3(SandboxLayout.StripEast - 3f, 0f, SandboxLayout.StripCentre(Strip(c.soil))), 270f);
                truck.driveMode = c.mode;
                truck.rearLocker = c.locker;
                foreach (var w in truck.Wheels) w.tyrePressureKPa = c.kpa;
                string label = $"{c.soil} {c.mode} {c.kpa:0} kPa throttle {c.throttle:0.00}{(c.locker ? " locker" : "")}";
                if (Only != null && !label.Contains(Only)) continue;
                Run r = default;
                yield return Drive(12f, 270f, x => r = x, c.throttle, label);
                Debug.Log($"[Quick] {label}: top {r.top:0} km/h, {r.dist:0} m, +{r.climb:0.0} m, sink {r.sink * 100f:0.0} cm, slip {r.slip * 100f:0}%{(r.stuck ? ", STUCK" : "")}");
            }
            if (Only == null || Only == "ramp") foreach (var (k, rock, mode, locker) in new[] { (1, false, DriveMode.FourHigh, false), (1, false, DriveMode.FourHigh, true), (2, false, DriveMode.FourLow, true), (2, true, DriveMode.FourLow, true) })
            {
                float len = SandboxLayout.RampLength(k);
                Vector3 start = rock ? new Vector3(SandboxLayout.HillX1 + len + 3f, 0f, SandboxLayout.EastRampZ(k)) : new Vector3(SandboxLayout.SouthRampX(k), 0f, SandboxLayout.HillZ0 - len - 3f);
                float yaw = rock ? 270f : 0f;
                yield return Fresh(start, yaw);
                truck.driveMode = mode; truck.rearLocker = locker;
                string label = $"ramp {(rock ? "rock" : "dirt")} {SandboxLayout.RampAngles[k]:0} {mode}{(locker ? " locker" : "")}";
                Run r = default;
                yield return Drive(25f, yaw, x => r = x, 1f, label);
                Debug.Log($"[Quick] {label}: climbed {r.climb:0.0} of 20 m{(r.stuck ? ", STOPPED" : "")}");
            }
            input.Scripted = false;
        }

        [UnityTest, Timeout(3600000)]
        public IEnumerator MeasureTheMicroOnEverySoil()
        {
            double flush0 = DeformableTerrain.FlushMs, push0 = DeformableTerrain.HeightPushMs, paint0 = DeformableTerrain.PaintPushMs, sync0 = DeformableTerrain.SyncMs;
            int flushN0 = DeformableTerrain.FlushCount, syncN0 = DeformableTerrain.SyncCount;
            float simTime = 0f;

            sheet.AppendLine("# Soil sheet: the micro truck");
            sheet.AppendLine();
            sheet.AppendLine("Measured by `SoilSheetTest` on the stock micro truck (740 kg, stock tyres, 35 psi unless noted), flat out with no driver skill. Rerun the test after tuning to refresh this sheet.");
            sheet.AppendLine();
            sheet.AppendLine("## Test strips (35 m flat, then a 5 degree climb), 12 s flat out from a standstill");
            sheet.AppendLine();
            sheet.AppendLine("| Soil | Mode | Top speed | Distance | Height gained | Avg sinkage | Avg slip | Result |");
            sheet.AppendLine("|---|---|---|---|---|---|---|---|");
            var strip = new System.Collections.Generic.Dictionary<string, Run>();
            for (int i = 0; i < SandboxLayout.Strips.Length; i++)
            {
                var soil = SandboxLayout.Strips[i];
                foreach (var mode in new[] { DriveMode.TwoHigh, DriveMode.FourHigh })
                foreach (float kpa in soil == SandboxLayout.S.Sand && mode == DriveMode.FourHigh ? new[] { 240f, 100f } : new[] { 240f })
                {
                    yield return Fresh(new Vector3(SandboxLayout.StripEast - 3f, 0f, SandboxLayout.StripCentre(i)), 270f);
                    truck.driveMode = mode;
                    foreach (var w in truck.Wheels) w.tyrePressureKPa = kpa;
                    Run r = default;
                    yield return Drive(12f, 270f, x => r = x);
                    simTime += 12f;
                    string modeName = (mode == DriveMode.TwoHigh ? "2H" : "4H") + (kpa < 200f ? ", aired down to 15 psi" : "");
                    strip[$"{soil} {modeName}"] = r;
                    string result = r.stuck ? "stuck" : r.climb > 3f ? "climbs well" : r.climb > 1f ? "climbs slowly" : "struggles";
                    sheet.AppendLine($"| {soil} | {modeName} | {r.top:0} km/h | {r.dist:0} m | {r.climb:0.0} m | {r.sink * 100f:0.0} cm | {r.slip * 100f:0}% | {result} |");
                    Debug.Log($"[Sheet] strip {soil} {modeName}: top {r.top:0} km/h, {r.dist:0} m, +{r.climb:0.0} m, sink {r.sink * 100f:0.0} cm, slip {r.slip * 100f:0}%, {result}");
                }
            }

            sheet.AppendLine();
            sheet.AppendLine("## Hill ramps, 4H flat out");
            sheet.AppendLine();
            sheet.AppendLine("Dirt ramps (hardpack) on the south face, rock on the east face. Height of the hill top: 20 m. A slope needs grip of at least tan(angle) to hold: 15° 0.27, 25° 0.47, 35° 0.70, 45° 1.00.");
            sheet.AppendLine();
            sheet.AppendLine("| Ramp | From a standstill | With a 25 m run-up |");
            sheet.AppendLine("|---|---|---|");
            var ramps = new System.Collections.Generic.Dictionary<string, float>();
            for (int k = 0; k < SandboxLayout.RampAngles.Length; k++)
            {
                float len = SandboxLayout.RampLength(k);
                foreach (bool rock in new[] { false, true })
                {
                    string row = $"{(rock ? "Rock" : "Dirt")} {SandboxLayout.RampAngles[k]:0}°";
                    string cells = "";
                    foreach (float runUp in new[] { 3f, 25f })
                    {
                        Vector3 start = rock
                            ? new Vector3(SandboxLayout.HillX1 + len + runUp, 0f, SandboxLayout.EastRampZ(k))
                            : new Vector3(SandboxLayout.SouthRampX(k), 0f, SandboxLayout.HillZ0 - len - runUp);
                        float yaw = rock ? 270f : 0f;
                        yield return Fresh(start, yaw);
                        truck.driveMode = DriveMode.FourHigh;
                        Run r = default;
                        yield return Drive(16f, yaw, x => r = x);
                        simTime += 16f;
                        float top = SandboxLayout.HillTop - SandboxLayout.Base;
                        string c = r.climb > top - 1.5f ? "makes it" : $"stops at {r.climb:0.0} m";
                        cells += $" {c} |";
                        ramps[$"{row} {runUp:0}"] = r.climb;
                        Debug.Log($"[Sheet] ramp {row}, run-up {runUp:0} m: climbed {r.climb:0.0} m of {top:0} ({(r.stuck ? "stopped" : "moving")})");
                    }
                    sheet.AppendLine($"| {row} |{cells}");
                }
            }

            sheet.AppendLine();
            sheet.AppendLine("## Washboard (east side of the loop)");
            sheet.AppendLine();
            sheet.AppendLine("| Speed | Body bounce (vertical speed, RMS) | Wheels in the air | Grip lost |");
            sheet.AppendLine("|---|---|---|---|");
            foreach (float kmh in new[] { 15f, 35f })
            {
                yield return Fresh(new Vector3(940f, 0f, 560f), 0f);
                truck.driveMode = DriveMode.FourHigh;
                // Hold a speed with the throttle.
                float bounce = 0f, air = 0f, gripLoss = 0f; int n = 0;
                float end = Time.time + 14f;
                while (Time.time < end)
                {
                    input.ScriptThrottle = truck.SpeedKmh < kmh ? 1f : 0f;
                    input.ScriptBrake = truck.SpeedKmh > kmh + 4f ? 0.3f : 0f;
                    input.ScriptSteer = Mathf.Clamp(Mathf.DeltaAngle(rb.rotation.eulerAngles.y, 0f) / 20f, -1f, 1f);
                    yield return new WaitForFixedUpdate();
                    if (Time.time > end - 8f && truck.SpeedKmh > kmh - 6f)
                    {
                        bounce += rb.linearVelocity.y * rb.linearVelocity.y;
                        foreach (var w in truck.Wheels)
                        {
                            if (!w.Grounded) air += 1f;
                            else if (Mathf.Abs(w.Traction) >= w.GripLimit * 0.99f && w.GripLimit > 0f) gripLoss += 1f;
                        }
                        n++;
                    }
                }
                simTime += 14f;
                input.ScriptThrottle = 0f; input.ScriptBrake = 0f;
                float rms = n > 0 ? Mathf.Sqrt(bounce / n) : 0f;
                float wheelsN = Mathf.Max(1, n * truck.Wheels.Count());
                sheet.AppendLine($"| {kmh:0} km/h | {rms:0.00} m/s | {air / wheelsN * 100f:0}% | {gripLoss / wheelsN * 100f:0}% |");
                Debug.Log($"[Sheet] washboard {kmh:0} km/h: bounce {rms:0.00} m/s, in the air {air / wheelsN * 100f:0}%, at the grip limit {gripLoss / wheelsN * 100f:0}% ({n} samples)");
            }

            // What the ground edits cost.
            int flushes = DeformableTerrain.FlushCount - flushN0, syncs = DeformableTerrain.SyncCount - syncN0;
            sheet.AppendLine();
            sheet.AppendLine("## Cost of changing the ground");
            sheet.AppendLine();
            sheet.AppendLine($"Over {simTime:0} s of driving: {flushes} ground updates, {(DeformableTerrain.FlushMs - flush0) / Mathf.Max(1, flushes):0.00} ms each on average " +
                             $"(heights and collider {(DeformableTerrain.HeightPushMs - push0) / Mathf.Max(1, flushes):0.00} ms, paint {(DeformableTerrain.PaintPushMs - paint0) / Mathf.Max(1, flushes):0.00} ms); " +
                             $"{syncs} full terrain tidy-ups, {(DeformableTerrain.SyncMs - sync0) / Mathf.Max(1, syncs):0.0} ms each. Measured in the editor in batch mode, so a built game is faster.");
            Debug.Log("[Sheet] " + sheet.ToString().Split('\n').Last(l => l.Length > 0));

            input.Scripted = false;
            string docs = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Docs"));
            Directory.CreateDirectory(docs);
            File.WriteAllText(Path.Combine(docs, "soil-sheet-micro.md"), sheet.ToString());
            Debug.Log("[Sheet] written to " + Path.Combine(docs, "soil-sheet-micro.md"));

            Assert.That(strip["Pavement 2H"].climb, Is.GreaterThan(3f), "pavement climbs");
        }
    }
}
