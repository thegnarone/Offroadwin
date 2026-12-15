using UnityEditor;
using UnityEngine;

namespace Offroad.EditorTools
{
    /// <summary>Prints facts about the test map's terrain to the console/log (used from the command line).</summary>
    public static class MapDiagnostics
    {
        [MenuItem("Offroad/Debug/Print Terrain Info")]
        public static void Print()
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>("Assets/_Project/Map/TestMap_Terrain.asset");
            Debug.Log($"[Diag] size {data.size} res {data.heightmapResolution} alpha {data.alphamapResolution} layers {data.alphamapLayers}");
            foreach (var p in new[] { new Vector2(421, 262), new Vector2(395, 236), new Vector2(256, 256), new Vector2(380, 410), new Vector2(76, 256), new Vector2(10, 10), new Vector2(421, 245) })
            {
                float h = data.GetInterpolatedHeight(p.x / data.size.x, p.y / data.size.z);
                var a = data.GetAlphamaps((int)(p.x / data.size.x * data.alphamapResolution), (int)(p.y / data.size.z * data.alphamapResolution), 1, 1);
                Debug.Log($"[Diag] at {p}: height {h:0.00}  grass {a[0, 0, 0]:0.00} dirt {a[0, 0, 1]:0.00} mud {a[0, 0, 2]:0.00}");
            }
        }
    }
}
