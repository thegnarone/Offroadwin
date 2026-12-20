using System.Collections;
using System.IO;
using Offroad.Building;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Crafting
{
    /// <summary>
    /// Development check (-benchshot, with -onfoot): walks up to the workbench with a little stock, makes a handcart,
    /// loads it and pushes it, saving whole-screen pictures into Builds/Sandbox/shots. Then quits.
    /// </summary>
    public class BenchShot : MonoBehaviour
    {
        public static bool Requested;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (Requested) new GameObject("BenchShot").AddComponent<BenchShot>(); }

        string dir;

        IEnumerator Start()
        {
            dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../shots"));
            Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(4f);
            var sw = VehicleSwitcher.Instance;
            if (sw == null || sw.player == null || Workbench.Instance == null) { Debug.LogError("[BenchShot] no bench"); Application.Quit(); yield break; }
            var input = InputReader.Instance;
            input.Scripted = true;
            if (SandboxTown.AtYard)
            {
                yield return Shot("first_1_gate");
                sw.player.Teleport(new Vector3(808f, SandboxTown.Ground + 0.1f, 520f), 0f);
                yield return new WaitForSeconds(1.5f);
                yield return Shot("first_2_front");
            }
            MaterialStock.Add(MatKind.Steel, 34f); MaterialStock.Add(MatKind.Logs, 70f); MaterialStock.Add(MatKind.Rubber, 7f); MaterialStock.Add(MatKind.Copper, 2f);
            sw.player.Teleport(SandboxTown.Home(655f, SandboxTown.Ground + 0.1f, 528.5f), 0f);
            yield return new WaitForSeconds(1.5f);
            yield return Shot("bench_1_walk_up");
            input.ScriptPressInteract();   // the wrench lying on it
            yield return new WaitForSeconds(1f);
            input.ScriptPressInteract();
            yield return new WaitForSeconds(1.5f);
            Debug.Log($"[BenchShot] open: {Workbench.IsOpen}");
            yield return Shot("bench_2_open");
            foreach (var r in Workbench.AllRecipes) if (r.id == Crafted.Cart) Workbench.Instance.Begin(r);
            yield return new WaitForSeconds(1.8f);
            yield return Shot("bench_3_making");
            yield return new WaitForSeconds(3f);
            yield return Shot("bench_4_made");
            Workbench.Instance.Close();
            var cart = Handcart.All.Count > 0 ? Handcart.All[0] : null;
            if (cart == null) { Debug.LogError("[BenchShot] no cart"); Application.Quit(); yield break; }
            cart.Put(LoosePart.Spawn(PartIds.MicroEngine, 0.6f, PartLooks.Make(PartIds.MicroEngine, 0.6f), cart.transform.position + Vector3.up * 2f, Quaternion.identity));
            cart.Put(LoosePart.Spawn(PartIds.MicroWheel, 0.6f, PartLooks.Make(PartIds.MicroWheel, 0.6f), cart.transform.position + Vector3.up * 2f, Quaternion.identity));
            sw.player.Teleport(cart.HandlePoint - cart.transform.forward * 0.5f - Vector3.up * 0.7f, cart.transform.eulerAngles.y);
            yield return new WaitForSeconds(1.5f);
            yield return Shot("bench_5_cart");
            SalvageHands.Instance.PickUp(cart.Part);
            input.ScriptMove = new Vector2(0f, 1f);
            yield return new WaitForSeconds(2f);
            yield return Shot("bench_6_pushing");
            input.ScriptMove = Vector2.zero;
            if (SalvageHands.Instance.Carrying != null) SalvageHands.Instance.PutDown();
            if (SandboxTown.AtYard)
            {
                sw.player.Teleport(new Vector3(838.4f, SandboxTown.Ground + 0.45f, 547.6f), -25f);
                yield return new WaitForSeconds(1.5f);
                yield return Shot("yard_house");
                sw.player.Teleport(new Vector3(809f, SandboxTown.Ground + 0.1f, 527f), 0f);
                yield return new WaitForSeconds(1.5f);
                yield return Shot("yard_garage");
            }
            yield return Building(sw, input);
            yield return Land(sw);
            foreach (var l in FindObjectsByType<Light>()) if (l.type == LightType.Point) Debug.Log($"[BenchShot] lamp {l.name} at {l.transform.position}: {l.intensity:0}");
            Debug.Log("[BenchShot] done");
            Application.Quit();
        }

        /// <summary>A build coming together by hand, as the person doing it sees it.</summary>
        IEnumerator Building(VehicleSwitcher sw, InputReader input)
        {
            PickupTruck stand = null;
            foreach (var t in LiveBuild.Builds) if (t.name == "Stand 1") stand = t;
            var hands = SalvageHands.Instance; var chase = FindAnyObjectByType<ChaseCamera>();
            if (stand == null || chase == null) yield break;
            Vector3 P(float x, float y, float z) => stand.transform.TransformPoint(new Vector3(x, y, z));
            IEnumerator Stand(float x, float z, float pitch)
            {
                Vector3 at = P(x, 0f, z); at.y = SandboxTown.Ground + 0.1f;
                float yaw = Quaternion.LookRotation(P(0f, 0f, z) - P(x, 0f, z)).eulerAngles.y;
                sw.player.Teleport(at, yaw); chase.Face(yaw, pitch);
                yield return new WaitForSeconds(1.2f);
            }
            void Beam(Vector3 a, Vector3 b, bool twin) => LiveBuild.Ask(stand, new BuildOp { kind = BuildOp.Kind.Beam, mirrored = twin, part = new PartPlacement(PartIds.Tube, a, 1f) { end = b, size = 0.042f } }, null);
            MaterialStock.Add(MatKind.Steel, 60f);
            foreach (var c in Handcart.All) c.transform.position += new Vector3(0f, 0f, -14f);   // out of the pictures
            sw.player.Teleport(LiveBuild.Rack + new Vector3(-1.5f, 0.1f, 0f), 90f); chase.Face(90f, 12f);
            yield return new WaitForSeconds(1.5f);
            yield return Shot("build_1_rack");
            hands.TakeBeam();
            yield return Stand(-1.7f, 0.3f, 28f);
            yield return Shot("build_2_start");
            input.ScriptPrimary = true; yield return null; yield return null; input.ScriptPrimary = false;
            chase.Face(sw.player.transform.eulerAngles.y + 24f, 24f);
            yield return new WaitForSeconds(1f);
            yield return Shot("build_3_beam");
            hands.PutBeamAway();
            Beam(new Vector3(-0.5f, 0.5f, -1.25f), new Vector3(-0.5f, 0.5f, 1.25f), true);
            foreach (float z in new[] { -1.25f, 0f, 1.25f }) Beam(new Vector3(-0.5f, 0.5f, z), new Vector3(0.5f, 0.5f, z), false);
            hands.Receive(PartIds.MicroRearAxle, 0.7f, Vector3.zero);
            yield return Stand(-1.7f, -0.9f, 26f);
            yield return Shot("build_4_axle");
            if (hands.Carrying != null) hands.Carrying.Consume();
            foreach (float z in new[] { -0.9f, 0.9f })
                LiveBuild.Ask(stand, new BuildOp { kind = BuildOp.Kind.Add, part = new PartPlacement(z < 0f ? PartIds.MicroRearAxle : PartIds.MicroFrontAxle, new Vector3(0f, 0f, z), 0.7f) }, null);
            yield return null;
            hands.Receive(PartIds.MicroWheel, 0.7f, Vector3.zero);
            yield return Stand(-1.9f, -0.7f, 24f);
            yield return Shot("build_5_wheel");
            input.ScriptPrimary = true; yield return new WaitForSeconds(0.8f);
            yield return Shot("build_6_bolting");
            yield return new WaitForSeconds(1.2f); input.ScriptPrimary = false;
            yield return new WaitForSeconds(0.5f);
            yield return Shot("build_7_take_off");
            sw.player.Teleport(LiveBuild.Welder + new Vector3(0.3f, 0.1f, -1.5f), 0f); chase.Face(0f, 15f);
            yield return new WaitForSeconds(1.5f);
            yield return Shot("build_8_welder");
            sw.player.Teleport(new Vector3(LiveBuild.Shelf.x - 1.5f, SandboxTown.Ground + 0.1f, LiveBuild.Shelf.z), 90f); chase.Face(90f, 8f);
            PartsBin.Put(PartIds.BucketSeat, 0.6f); PartsBin.Put(PartIds.MicroWheel, 0.5f, 3);
            yield return new WaitForSeconds(1.5f);
            yield return Shot("build_9_shelf");
        }

        /// <summary>A walk round the land near town: a picture and the frame time at each stop.</summary>
        IEnumerator Land(VehicleSwitcher sw)
        {
            var chase = FindAnyObjectByType<ChaseCamera>();
            if (!SandboxWorld.ValleyLoaded || chase == null) yield break;
            int sync = QualitySettings.vSyncCount, cap = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            foreach (var (name, x, z, yaw) in new[] { ("yard", 800f, 490f, 90f), ("swamp_road", 1060f, 541f, 72f), ("thicket", 1262f, 520f, 180f), ("woods", 1230f, 900f, 60f), ("timber_break", 1150f, 415f, 135f), ("wetlands", 1700f, 640f, 70f) })
            {
                var p = new Vector3(x, 0f, z);
                p.y = Offroad.Terrain.DeformableTerrain.HeightAt(p, 10f) + 0.1f;
                sw.player.Teleport(p, yaw); chase.Face(yaw, 8f);
                yield return new WaitForSeconds(1.5f);
                int n = 0; float t0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t0 < 2f) { n++; yield return null; }
                Debug.Log($"[BenchShot] {name}: {2000f / n:0.0} ms a frame ({n / 2f:0} fps) at {Screen.width}x{Screen.height}");
                yield return Shot("land_" + name);
            }
            QualitySettings.vSyncCount = sync; Application.targetFrameRate = cap;
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            yield return null; yield return null;
        }
    }
}
