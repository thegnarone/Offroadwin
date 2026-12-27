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
            // The stand as you walk up to it: always there, even empty.
            var fix = Object.FindFirstObjectByType<Offroad.Building.StandFixture>();
            var walker = Object.FindFirstObjectByType<Offroad.Player.OnFootPlayer>();
            if (fix != null && walker != null)
            {
                yield return new WaitForSeconds(0.5f);
                Vector3 eye = fix.transform.TransformPoint(new Vector3(3.2f, 0f, 6.5f));
                Vector3 to = fix.transform.position - eye;
                walker.Teleport(eye, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                yield return new WaitForSeconds(1.5f);
                Debug.Log($"[BuildShot] stand at {fix.transform.position}, {fix.transform.childCount} pieces, player at {walker.transform.position}, sign {Offroad.Building.StandFixture.SignAt}");
                yield return Shot("build_0_stand_on_foot");
            }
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
            yield return Pose(new Vector3(2.5f, 0f, 3f), null, "build_3c_frame_checklist");

            // The parts list, pressed through the real screen: tabs, search, then a tile.
            yield return PressKey("tab:Trailer");
            Debug.Log($"[BuildShot] pressed Trailer: tab {gb.OpenTabName} " + (gb.OpenTabName == "Trailer" ? "OK" : "WRONG"));
            yield return Shot("build_3d_trailer_tab");
            yield return PressKey("tab:All");
            yield return Shot("build_3e_all_tab");
            gb.Search("fork");
            yield return Shot("build_3f_search");
            yield return PressKey("part:" + PartIds.Fork);
            Debug.Log($"[BuildShot] pressed the fork tile: in hand {gb.PartInHand} " + (gb.PartInHand == PartIds.Fork ? "OK" : "WRONG"));
            gb.Search("");
            yield return PressKey("tab:Vehicle");

            // A trike from the suggestions.
            yield return Pose(new Vector3(-1.2f, y, 0f), null, "build_4_fork_suggested");
            if (gb.Suggested.HasValue) gb.AddPart(PartIds.Fork, gb.Suggested.Value);
            gb.SetDrawTool(GarageBuilder.DrawTool.Axle, PartIds.MicroRearAxle);
            if (gb.Suggested.HasValue) gb.AddPart(PartIds.MicroRearAxle, gb.Suggested.Value);
            gb.SetDrawTool(GarageBuilder.DrawTool.Wheel, PartIds.MicroWheel);
            yield return Pose(new Vector3(-1.2f, y, 0f), null, "build_5_wheels");
            for (int n = 0; n < 4 && gb.Suggested.HasValue; n++) gb.AddPart(PartIds.MicroWheel, gb.Suggested.Value);
            gb.SetDrawTool(GarageBuilder.DrawTool.Seat, PartIds.BucketSeat);
            if (gb.Suggested.HasValue) gb.AddPart(PartIds.BucketSeat, gb.Suggested.Value);
            gb.SetDrawTool(GarageBuilder.DrawTool.Engine, PartIds.MicroEngine);
            yield return Pose(new Vector3(-1.2f, y, 0f), null, "build_6_engine_suggested");
            if (gb.Suggested.HasValue) gb.AddPart(PartIds.MicroEngine, gb.Suggested.Value);

            // Going up: pull a joint's arrow.
            gb.SetDrawTool(GarageBuilder.DrawTool.Tube);
            var foot = new Vector3(0.5f, y, -0.25f);
            yield return Pose(foot + Vector3.up * 0.4f, null, "build_7_up_arrow");
            for (float t = 0f; t < 1.3f; t += Time.deltaTime) { gb.ShotUp(foot, foot + new Vector3(0f, 0.9f, 0f)); yield return null; }
            yield return Shot("build_7b_going_up");
            gb.DrawTube(foot, foot + Vector3.up * 0.75f);
            gb.DrawTube(new Vector3(-0.5f, y + 0.75f, -0.25f), new Vector3(0.5f, y + 0.75f, -0.25f));
            yield return Pose(new Vector3(2f, 0f, 3f), null, "build_8_done");
            var seatOn = gb.CurrentBlueprint.parts.Find(p => p.part == PartIds.BucketSeat);
            gb.ChoosePlaced(seatOn);
            yield return Pose(new Vector3(2f, 0f, 3f), null, "build_8c_part_card");
            gb.ChoosePlaced(null);
            gb.ConnectionsView = true;
            yield return Pose(new Vector3(2f, 0f, 3f), null, "build_8d_connections");
            gb.ConnectionsView = false; gb.BalanceView = true;
            yield return Pose(new Vector3(2f, 0f, 3f), null, "build_8e_balance");
            gb.BalanceView = false;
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
