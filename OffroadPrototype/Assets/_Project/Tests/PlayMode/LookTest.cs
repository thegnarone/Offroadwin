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
    /// <summary>Just loads the sandbox and takes a picture of the spawn, to check how the ground looks.</summary>
    public class LookTest
    {
        [UnityTest]
        public IEnumerator SpawnPicture()
        {
            DevMenu.LoadSavedOnStart = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return new WaitForSeconds(3f);
            var cam = Camera.main;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/shots"));
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, "look_spawn.png"), tex.EncodeToPNG());
            Assert.Pass();
        }
    }
}
