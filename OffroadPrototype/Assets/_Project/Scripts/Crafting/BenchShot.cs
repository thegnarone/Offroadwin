using System.Collections;
using System.IO;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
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
            foreach (var l in FindObjectsByType<Light>()) if (l.type == LightType.Point) Debug.Log($"[BenchShot] lamp {l.name} at {l.transform.position}: {l.intensity:0}");
            Debug.Log("[BenchShot] done");
            Application.Quit();
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            yield return null; yield return null;
        }
    }
}
