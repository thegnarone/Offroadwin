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
    /// <summary>Frame times in the sandbox: standing still at spawn, then driving. Logs only.</summary>
    public class PerfTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator SandboxFrameTimes()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            for (int i = 0; i < 30; i++) yield return null;
            yield return Measure("idle at spawn", 8f);
            var input = InputReader.Instance;
            input.Scripted = true;
            input.ScriptThrottle = 1f;
            yield return Measure("driving onto the strips", 8f);
            input.ScriptThrottle = 0f;
            input.Scripted = false;
        }

        static IEnumerator Measure(string label, float seconds)
        {
            DeformableTerrain.FlushMs = DeformableTerrain.SyncMs = DeformableTerrain.HeightPushMs = DeformableTerrain.PaintPushMs = 0; DeformableTerrain.HeightCells = DeformableTerrain.PaintCells = 0; DeformableTerrain.SyncCount = DeformableTerrain.FlushCount = 0;
            float end = Time.realtimeSinceStartup + seconds;
            var frames = new System.Collections.Generic.List<float>();
            float last = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                float now = Time.realtimeSinceStartup;
                frames.Add((now - last) * 1000f);
                last = now;
            }
            frames.Sort();
            float avg = frames.Average(), p95 = frames[(int)(frames.Count * 0.95f)], max = frames[frames.Count - 1];
            Debug.Log($"[Perf] {label}: {frames.Count} frames, avg {avg:0.0} ms ({1000f / avg:0} fps), 95% {p95:0.0} ms, worst {max:0.0} ms | " +
                      $"ground pushes {DeformableTerrain.FlushCount} ({DeformableTerrain.FlushMs:0} ms), full refreshes {DeformableTerrain.SyncCount} ({DeformableTerrain.SyncMs:0} ms) | heights {DeformableTerrain.HeightPushMs:0} ms for {DeformableTerrain.HeightCells} cells, paint {DeformableTerrain.PaintPushMs:0} ms for {DeformableTerrain.PaintCells} texels | " +
                      $"physics steps/s {1f / Time.fixedDeltaTime:0}");
        }
    }
}
