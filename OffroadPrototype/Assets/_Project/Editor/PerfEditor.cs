using UnityEditor;
using UnityEditor.SceneManagement;

namespace Offroad.EditorTools
{
    /// <summary>Opens the sandbox and enters Play mode, for measuring frame times inside the editor (with -perfprobe).</summary>
    public static class PerfEditor
    {
        public static void PlaySandbox()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Sandbox.unity");
            EditorApplication.EnterPlaymode();
        }
    }
}
