using System.Collections;
using System.IO;
using Offroad.Player;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// Development check (-buildshot): opens the build stand and plays through a build, pretending the mouse is
    /// where a player would point, and saves a picture of the whole screen (panels included) at each step into
    /// Builds/Sandbox/shots. Then quits.
    /// </summary>
    public class BuildShot : MonoBehaviour
    {
        public static bool Requested;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested) return;
            new GameObject("BuildShot").AddComponent<BuildShot>();
        }

        GarageBuilder gb;
        string dir;

        IEnumerator Start()
        {
            dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../shots"));
            Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(4f);
            PartsBin.ResetToStarter();
            if (MaterialStock.Kg(MatKind.Steel) < 30f) MaterialStock.Add(MatKind.Steel, 60f);
            var stand = GameObject.Find("Stand 1")?.GetComponent<PickupTruck>();
            var sw = VehicleSwitcher.Instance;
            if (stand == null || sw == null) { Debug.LogError("[BuildShot] no stand"); Application.Quit(); yield break; }
            if (sw.Current != null) sw.GetOut();
            GarageBuilder.EnsureExists();
            gb = GarageBuilder.Instance;
            gb.OpenOn(null, stand);
            float y = GarageBuilder.RailY;
            yield return Pose(new Vector3(0.5f, y, -1.25f), null, "build_1_empty");
            yield return Pose(new Vector3(0.5f, y, 0.9f), new Vector3(0.5f, y, -1.25f), "build_2_drawing_rail");
            gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f));
            yield return Pose(new Vector3(-0.5f, y, 1.25f), new Vector3(0.5f, y, 1.25f), "build_3_crossmember");
            foreach (float z in new[] { -1.25f, -0.25f, 1.25f }) gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z));
            for (float t = 0f; t < 1.3f; t += Time.deltaTime) { gb.ShotStretch(new Vector3(0.5f, y, 1.25f), new Vector3(0.5f, y, 1.75f)); yield return null; }
            yield return Shot("build_3b_stretch");
            gb.SetDrawTool(GarageBuilder.DrawTool.Tube);

            // The parts drawer, pressed through the real screen: a tab, then a tile.
            yield return PressKey("tab:Power");
            Debug.Log($"[BuildShot] pressed Power: tab {gb.OpenTabName} " + (gb.OpenTabName == "Power" ? "OK" : "WRONG"));
            yield return PressKey("part:" + PartIds.MicroEngine);
            Debug.Log($"[BuildShot] pressed the engine tile: in hand {gb.PartInHand} " + (gb.PartInHand == PartIds.MicroEngine ? "OK" : "WRONG"));
            yield return Shot("build_3c_drawer_power");
            yield return PressKey("tab:Axles");
            yield return Shot("build_3d_drawer_axles");

            gb.SetDrawTool(GarageBuilder.DrawTool.Axle, PartIds.MicroFrontAxle);
            gb.SetView(GarageBuilder.DrawView.Free);
            yield return Pose(new Vector3(0f, y, 0.85f), null, "build_4_axle");
            gb.AddPart(PartIds.MicroFrontAxle, new Vector3(0f, 0f, 0.85f));
            gb.AddPart(PartIds.MicroRearAxle, new Vector3(0f, 0f, -0.85f));
            gb.SetDrawTool(GarageBuilder.DrawTool.Wheel, PartIds.MicroWheel);
            float half = PartCatalog.Get(PartIds.MicroFrontAxle).axle.track * 0.5f;
            yield return Pose(new Vector3(-half, 0.3f, 0.85f), null, "build_5_wheels");
            gb.AddPart(PartIds.MicroWheel, new Vector3(half, 0f, 0.85f));
            gb.AddPart(PartIds.MicroWheel, new Vector3(half, 0f, -0.85f));
            gb.AddPart(PartIds.BucketSeat, new Vector3(0f, y + 0.021f, -0.25f));
            gb.SetDrawTool(GarageBuilder.DrawTool.Engine, PartIds.MicroEngine);
            yield return Pose(new Vector3(0f, y, -1.25f), null, "build_6_engine");
            gb.AddPart(PartIds.MicroEngine, new Vector3(0f, y + 0.021f, -1.25f));

            gb.SetDrawTool(GarageBuilder.DrawTool.Tube);
            gb.SetView(GarageBuilder.DrawView.Side);
            yield return Pose(new Vector3(0.5f, 1.5f, -0.75f), new Vector3(0.5f, y, -0.5f), "build_7_hoop_side");
            gb.DrawTube(new Vector3(0.5f, y, -0.5f), new Vector3(0.5f, 1.5f, -0.75f));
            gb.DrawTube(new Vector3(-0.5f, 1.5f, -0.75f), new Vector3(0.5f, 1.5f, -0.75f));
            gb.SetView(GarageBuilder.DrawView.Free);
            yield return Pose(new Vector3(2f, 0f, 3f), null, "build_8_done");
            gb.StressView = true;
            yield return Pose(new Vector3(2f, 0f, 3f), null, "build_8b_stress");
            gb.StressView = false;
            GarageBuilder.FakeMouse = null;
            gb.TestDrive();
            yield return new WaitForSeconds(2.5f);
            yield return Shot("build_9_test_drive");
            Debug.Log("[BuildShot] done");
            Application.Quit();
        }

        IEnumerator PressKey(string key)
        {
            for (int i = 0; i < 10 && gb.DrawerRect(key) == null; i++) yield return null;
            var r = gb.DrawerRect(key);
            if (r == null) { Debug.Log($"[BuildShot] {key} not on screen WRONG"); yield break; }
            GarageBuilder.TestPresses.Enqueue(r.Value.center);
            for (int i = 0; i < 10 && GarageBuilder.TestPresses.Count > 0; i++) yield return null;
            yield return null;
        }

        IEnumerator Pose(Vector3 mouse, Vector3? start, string name)
        {
            for (float t = 0f; t < 1.3f; t += Time.deltaTime) { gb.ShotPose(mouse, start); yield return null; }
            yield return Shot(name);
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            yield return null;
            yield return null;
        }
    }
}
