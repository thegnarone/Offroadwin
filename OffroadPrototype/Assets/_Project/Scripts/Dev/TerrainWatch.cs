using System.Text;
using Offroad.Terrain;
using UnityEngine;

namespace Offroad.Dev
{
    /// <summary>
    /// Writes the state of each ground tile to the log every 20 seconds (and on F9), so a report like
    /// "the ground went brown" can be matched to what the tiles were doing at the time.
    /// </summary>
    public class TerrainWatch : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (Application.isEditor) return;
            var go = new GameObject("Terrain watch");
            DontDestroyOnLoad(go);
            go.AddComponent<TerrainWatch>();
        }

        float timer = 5f;

        void Update()
        {
            timer -= Time.unscaledDeltaTime;
            bool asked = UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.f9Key.wasPressedThisFrame;
            if (timer > 0f && !asked) return;
            timer = 20f;
            var sb = new StringBuilder();
            var cam = Camera.main;
            sb.Append($"[Watch] t={Time.realtimeSinceStartup:0}s cam={(cam != null ? cam.transform.position.ToString("0") : "none")}{(asked ? " (F9)" : "")}");
            foreach (var d in DeformableTerrain.All)
            {
                if (d == null) continue;
                var t = d.GetComponent<UnityEngine.Terrain>();
                var data = t.terrainData;
                var b = data != null ? data.bounds : default;
                bool nan = float.IsNaN(b.center.y) || float.IsNaN(b.size.y) || float.IsInfinity(b.size.y);
                sb.Append($"\n  {d.name}: active={d.gameObject.activeInHierarchy} enabled={t.enabled} heightmap={t.drawHeightmap} instanced={t.drawInstanced}");
                sb.Append($" bounds y {b.min.y:0.0}..{b.max.y:0.0}{(nan ? " NaN!" : "")} layers={(data != null ? data.terrainLayers.Length : -1)} mat={(t.materialTemplate != null ? t.materialTemplate.shader.name : "none")}");
                sb.Append($" basemapDist={t.basemapDistance:0} pixelError={t.heightmapPixelError:0.0}");
            }
            Debug.Log(sb.ToString());
        }
    }
}
