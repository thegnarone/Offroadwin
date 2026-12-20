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
                people[i] = UseWorker ? PlayerLook.Build(roots[i], i) : Mannequin.Build(roots[i], colours[i]);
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
        /// <summary>Everyone you can pick, standing in a row facing you, then each one close up from the front and side.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator CrewLineup()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            const float y = 10f, z = 503f;
            int n = Outfits.All.Length;
            var roots = new Transform[n];
            for (int i = 0; i < n; i++)
            {
                roots[i] = new GameObject("Crew " + i).transform;
                roots[i].position = new Vector3(690f + i * 1.1f, y, z);
                roots[i].rotation = Quaternion.Euler(0f, 180f, 0f);
                var look = PlayerLook.Build(roots[i], i);
                Assert.That(look, Is.InstanceOf<WorkerLook>(), Outfits.All[i].name + " is a real person, not the mannequin");
                float h = 0f;
                foreach (var r in look.GetComponentsInChildren<Renderer>()) h = Mathf.Max(h, r.bounds.max.y - y);
                Debug.Log($"[Crew] {Outfits.All[i].name}: {h:0.00} m to the top (asked for {Outfits.All[i].height:0.00})");
            }
            for (int f = 0; f < 40; f++) yield return null;
            Vector3 mid = new Vector3(690f + (n - 1) * 0.55f, y + 0.95f, z);
            Shot(cam, mid + new Vector3(0f, 0.25f, -6.2f), mid, "crew_lineup");
            for (int i = 0; i < n; i++)
            {
                Vector3 c = roots[i].position + Vector3.up * 1.0f;
                Shot(cam, c + new Vector3(0.35f, 0.25f, -2.6f), c, $"crew_{i}_{Outfits.All[i].name}_front");
                Shot(cam, c + new Vector3(2.6f, 0.2f, -0.4f), c, $"crew_{i}_{Outfits.All[i].name}_side");
                Vector3 head = roots[i].position + Vector3.up * (Outfits.All[i].height - 0.12f);
                Shot(cam, head + new Vector3(0.15f, 0.05f, -0.9f), head, $"crew_{i}_{Outfits.All[i].name}_face");
            }
            // Walking and running, from the side, so the stride can be judged.
            for (int i = 0; i < n; i++) roots[i].gameObject.SetActive(i == 0 || i == 2);
            roots[0].rotation = roots[2].rotation = Quaternion.Euler(0f, 90f, 0f);
            roots[2].position = roots[0].position + new Vector3(0f, 0f, 1.6f);
            Vector3 s0 = roots[0].position, s2 = roots[2].position;
            for (int k = 0; k < 2; k++)
            {
                float speed = k == 0 ? 2.8f : 5.6f;
                for (int f = 0; f < 6; f++)
                {
                    float t0 = Time.time;
                    while (Time.time - t0 < 0.13f)
                    {
                        roots[0].position += Vector3.right * speed * Time.deltaTime;
                        roots[2].position += Vector3.right * speed * Time.deltaTime;
                        yield return null;
                    }
                    Vector3 m = (roots[0].position + roots[2].position) * 0.5f + Vector3.up * 0.9f;
                    Shot(cam, m + new Vector3(0f, 0.2f, -4.5f), m, $"crew_{(k == 0 ? "walk" : "run")}_{f}");
                }
                roots[0].position = s0; roots[2].position = s2;
            }
            Assert.Pass();
        }

        static void Shot(Camera cam, Vector3 from, Vector3 at, string name)
        {
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/shots"));
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1200, 900, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1200, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1200, 900), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex); rt.Release();
        }
    }
}
