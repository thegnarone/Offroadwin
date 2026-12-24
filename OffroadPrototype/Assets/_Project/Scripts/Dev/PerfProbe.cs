using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Offroad.Terrain;
using UnityEngine;

namespace Offroad.Dev
{
    /// <summary>
    /// Started with "-perfprobe" on the command line of a built game: measures frame times standing
    /// still with different render settings switched off one at a time, writes the results to the
    /// log, then quits. Does nothing in a normal run.
    /// </summary>
    public class PerfProbe : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!System.Environment.GetCommandLineArgs().Contains("-perfprobe")) return;
            DontDestroyOnLoad(new GameObject("PerfProbe").AddComponent<PerfProbe>().gameObject);
        }

        readonly StringBuilder report = new StringBuilder();

        IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            report.AppendLine($"[PerfProbe] GPU {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsMemorySize} MB, CPU {SystemInfo.processorType}, screen {Screen.width}x{Screen.height}");
            yield return new WaitForSeconds(4f);
            yield return Measure("everything on");

            var terrains = Object.FindObjectsByType<UnityEngine.Terrain>();
            foreach (var t in terrains) t.heightmapPixelError = 8f;
            yield return Measure("terrain detail 8 (was 5)");
            foreach (var t in terrains) t.heightmapPixelError = 5f;

            var trees = GameObject.Find("Trees");
            if (trees != null) { trees.SetActive(false); yield return Measure("no trees"); trees.SetActive(true); }

            var lights = Object.FindObjectsByType<Light>().Where(l => l.shadows != LightShadows.None).ToList();
            foreach (var l in lights) l.shadows = LightShadows.None;
            yield return Measure("no shadows");
            foreach (var l in lights) l.shadows = LightShadows.Soft;

            foreach (var t in terrains) t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            yield return Measure("terrain casts no shadow");
            foreach (var t in terrains) t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;

            foreach (var t in terrains) t.drawHeightmap = false;
            yield return Measure("no terrain drawn");
            foreach (var t in terrains) t.drawHeightmap = true;

            foreach (var t in terrains) t.basemapDistance = 60f;
            yield return Measure("basemap from 60 m (was 250)");
            foreach (var t in terrains) t.basemapDistance = 250f;

            var input = Offroad.Player.InputReader.Instance;
            if (input != null)
            {
                input.Scripted = true;
                input.ScriptThrottle = 1f;
                yield return Measure("driving flat out from spawn");
                input.ScriptThrottle = 0f;
                input.Scripted = false;
            }

            yield return Measure("everything on again, at the end");
            for (int i = 0; i < 3; i++)
            {
                var gw = System.Diagnostics.Stopwatch.StartNew();
                System.GC.Collect();
                report.AppendLine($"[PerfProbe] a full garbage collection took {gw.Elapsed.TotalMilliseconds:0} ms");
                yield return null;
            }
            report.AppendLine($"[PerfProbe] managed heap {UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() / (1024 * 1024)} MB, in use {UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / (1024 * 1024)} MB");
            {
                long grids = 0; int n = 0, res = 0, alpha = 0, layers = 0;
                foreach (var t in Offroad.Terrain.DeformableTerrain.All)
                {
                    var g = t != null ? t.Grid : null; if (g == null) continue;
                    n++; res = g.Res; alpha = g.AlphaRes; layers = g.Layers;
                    grids += (long)g.Height.Length * 12 + g.Alpha.Length + g.Soil.Length;
                }
                report.AppendLine($"[PerfProbe] ground grids: {n} tiles, heights {res}², paint {alpha}² x {layers} layers, {grids / (1024 * 1024)} MB of it");
                long texMem = 0; int texN = 0;
                foreach (var tx in Resources.FindObjectsOfTypeAll<Texture2D>()) { texMem += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(tx); texN++; }
                long meshMem = 0; int meshN = 0;
                foreach (var me in Resources.FindObjectsOfTypeAll<Mesh>()) { meshMem += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(me); meshN++; }
                int mats = Resources.FindObjectsOfTypeAll<Material>().Length, gos = Resources.FindObjectsOfTypeAll<GameObject>().Length;
                report.AppendLine($"[PerfProbe] {texN} textures {texMem / (1024 * 1024)} MB, {meshN} meshes {meshMem / (1024 * 1024)} MB, {mats} materials, {gos} game objects, total Unity memory {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024)} MB");
            }
            Debug.Log(report.ToString());
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(0);
#else
            Application.Quit();
#endif
        }

        IEnumerator Measure(string label)
        {
            yield return new WaitForSeconds(1f);
            int gc0 = System.GC.CollectionCount(0);
            var frames = new List<float>();
            float end = Time.realtimeSinceStartup + 5f, last = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                float now = Time.realtimeSinceStartup;
                frames.Add((now - last) * 1000f);
                last = now;
            }
            int gcs = System.GC.CollectionCount(0) - gc0;
            frames.Sort();
            float avg = frames.Average();
            report.AppendLine($"[PerfProbe] {label}: avg {avg:0.0} ms ({1000f / avg:0} fps), 95% {frames[(int)(frames.Count * 0.95f)]:0.0} ms, worst {frames[frames.Count - 1]:0.0} ms, {frames.Count(f => f > 25f)} frames over 25 ms, {gcs} garbage collections");
        }
    }
}
