using System.Collections;
using System.IO;
using Offroad.Player;
using Offroad.World;
using UnityEngine;

namespace Offroad.Dev
{
    /// <summary>
    /// Start the game with -shots and it drives the truck to every teleport, saving a picture at each
    /// (next to the game, in "shots"), then quits. Used to check the built game looks right all over the map.
    /// </summary>
    public class ShotTour : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartIfAsked()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-shots") < 0) return;
            new GameObject("Shot tour").AddComponent<ShotTour>();
        }

        IEnumerator Start()
        {
            yield return new WaitForSeconds(4f);
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "shots");
            Directory.CreateDirectory(dir);
            int i = 0;
            var spots = new System.Collections.Generic.List<MapPoints.Teleport>(MapPoints.Teleports);
            bool edgesOnly = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-edges") >= 0;
            if (edgesOnly) spots.Clear();
            // -valley: only the valley's places, for a quick look.
            bool valleyOnly = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-valley") >= 0;
            if (valleyOnly) spots.RemoveAll(s => !s.group.StartsWith("Valley"));
            // Spots near the map edges, which the teleports don't cover.
            if (!valleyOnly) foreach (var e in new[] { (60f, 500f, 270f), (500f, 940f, 0f), (940f, 500f, 90f), (500f, 60f, 180f), (80f, 80f, 225f), (920f, 920f, 45f), (80f, 920f, 315f), (920f, 80f, 135f), (150f, 500f, 270f), (500f, 850f, 0f) })
                spots.Add(new MapPoints.Teleport { group = "Edge", name = $"{e.Item1:0}_{e.Item2:0}", position = new Vector3(e.Item1, Offroad.Terrain.DeformableTerrain.HeightAt(new Vector3(e.Item1, 0f, e.Item2)), e.Item2), yaw = e.Item3 });
            foreach (var p in spots)
            {
                var truck = VehicleSwitcher.Instance != null ? VehicleSwitcher.Instance.Current : null;
                if (truck == null) break;
                truck.TeleportTo(p.position, p.yaw);
                yield return new WaitForSeconds(2.5f);
                string name = $"{i++:00}_{p.group}_{p.name}";
                foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name.Replace(' ', '_') + ".png"));
                yield return null;
            }
            Debug.Log($"[Shots] saved {i} pictures to {dir}");
            yield return new WaitForSeconds(1f);
            Application.Quit();
        }
    }
}
