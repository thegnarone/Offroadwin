using System.Collections;
using System.IO;
using NUnit.Framework;
using Offroad.Player;
using Offroad.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>The placeholder person in each pose: standing, walking, running, carrying, working. Saves a picture.</summary>
    public class MannequinTest
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator PosesLookRight() => Poses(false);

        [UnityTest, Timeout(300000)]
        public IEnumerator WorkerPosesLookRight() => Poses(true);

        IEnumerator Poses(bool UseWorker)
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            const float y = 10f, z = 503f;
            Color[] colours = { new Color(0.9f, 0.45f, 0.08f), new Color(0.2f, 0.55f, 0.95f), new Color(0.35f, 0.8f, 0.3f), new Color(0.9f, 0.25f, 0.6f), new Color(0.9f, 0.8f, 0.2f) };
            var roots = new Transform[5];
            var people = new PlayerLook[5];
            for (int i = 0; i < 5; i++)
            {
                roots[i] = new GameObject("Person " + i).transform;
                roots[i].position = new Vector3(690f + i * 1.6f, y, z);
                roots[i].rotation = Quaternion.Euler(0f, 165f, 0f);
                people[i] = UseWorker ? PlayerLook.Build(roots[i], colours[i]) : Mannequin.Build(roots[i], colours[i]);
            }
            if (UseWorker) { Debug.Log("[Worker] clips: " + string.Join(", ", WorkerLook.ClipNames)); foreach (var r in people[0].GetComponentsInChildren<Renderer>()) Debug.Log($"[Worker] renderer {r.name} {r.GetType().Name} mats {r.sharedMaterials.Length} bounds {r.bounds.size}"); Debug.Log("[Worker] look is " + people[0].GetType().Name); }
            people[3].action = PlayerLook.Action.Carry;
            people[4].action = PlayerLook.Action.Work;
            // 1 walks, 2 runs: move them on the spot (back to the start each frame so they stay in shot).
            float t0 = Time.time;
            while (Time.time - t0 < 1.3f)
            {
                roots[1].position += roots[1].forward * 1.6f * Time.deltaTime;
                roots[2].position += roots[2].forward * 6.5f * Time.deltaTime;
                if (Time.time - t0 > 0.6f && Time.time - t0 < 0.62f) roots[2].position = new Vector3(691.6f, y, z + 1f);
                roots[3].position += roots[3].forward * 1.2f * Time.deltaTime;
                yield return null;
            }
            Vector3 mid = new Vector3(693.2f, y + 0.9f, z);
            cam.transform.SetPositionAndRotation(mid + new Vector3(-1.5f, 0.6f, -5.5f), Quaternion.LookRotation(mid - (mid + new Vector3(-1.5f, 0.6f, -5.5f))));
            // Keep animating while the picture is taken.
            yield return null;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/shots"));
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, UseWorker ? "worker_poses.png" : "mannequin_poses.png"), tex.EncodeToPNG());
            Object.Destroy(tex); rt.Release();
            Assert.Pass();
        }
    }
}
