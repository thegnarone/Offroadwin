using UnityEngine;

namespace Offroad.UI
{
    /// <summary>
    /// Makes the on-screen text the same readable size on every screen. Everything is laid out as if the screen
    /// were about 1080 lines tall, then scaled up on bigger ones. Call Begin() first in OnGUI and use W and H
    /// in place of Screen.width and Screen.height.
    /// </summary>
    public static class Ui
    {
        public static float Scale => Mathf.Clamp(Mathf.Min(Screen.height / 1080f, Screen.width / 1600f), 1f, 2.5f);
        public static float W => Screen.width / Scale;
        public static float H => Screen.height / Scale;

        public static void Begin() => GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));

        /// <summary>Where a point from Camera.WorldToScreenPoint lands on the scaled layout.</summary>
        public static Vector2 At(Vector3 screen) => new Vector2(screen.x / Scale, (Screen.height - screen.y) / Scale);
    }
}
