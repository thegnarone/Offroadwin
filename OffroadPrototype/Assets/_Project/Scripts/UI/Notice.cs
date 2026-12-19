using UnityEngine;

namespace Offroad.UI
{
    /// <summary>One short line at the top of the screen for a few seconds ("Hitched to Trailer 1"). Drawn by DebugHud.</summary>
    public static class Notice
    {
        public static string Text { get; private set; }
        static float shownAt = -100f;

        public static void Show(string text)
        {
            if (Offroad.Audio.Sfx.Muted) return;
            Text = text;
            shownAt = Time.unscaledTime;
            Debug.Log("[Notice] " + text);
        }

        public static bool Visible => Text != null && Time.unscaledTime - shownAt < 3.5f;
    }
}
