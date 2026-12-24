using System.Collections.Generic;
using UnityEngine;

namespace Offroad.UI
{
    /// <summary>
    /// A small list of controls in the bottom-right corner. It shows only what works right now (driving,
    /// on foot, winch hooked, dig tool on) and names the buttons of whatever the player is using:
    /// keyboard and mouse, an Xbox-style controller, or a plain controller such as the 8BitDo Lite 2.
    /// </summary>
    public static class ControlsPanel
    {
        public enum Device { Keyboard, Xbox, EightBitDo }
        public enum Mode { Driving, OnFoot }

        static GUIStyle box, key, act, title, hint;
        static readonly List<(string key, string action)> rows = new List<(string, string)>();

        static string K(Device d, string keyboard, string xbox, string eightBitDo) =>
            d == Device.Keyboard ? keyboard : d == Device.Xbox ? xbox : eightBitDo;

        public static void Draw(Mode mode, Device d, bool winchHooked, bool toolOn)
        {
            if (Offroad.Crafting.Workbench.IsOpen) return;   // the bench has its own buttons
            rows.Clear();
            if (mode == Mode.Driving)
            {
                Row(K(d, "W / S", "RT / LT", "ZR / ZL"), "gas / brake (hold brake to reverse)");
                Row(K(d, "A / D", "Left stick", "Left stick"), "steer");
                Row(K(d, "Space", "A", "B"), "handbrake");
                Row(K(d, "Q", "Y", "X"), "2H > 4H > 4L");
                Row(K(d, "L", "X", "Y"), "rear locker");
                Row(K(d, "E", "B", "A"), "get out");
                Row(K(d, "R", "Left stick click", "Left stick click"), winchHooked ? "let the winch rope go" : "hook the winch to what's ahead");
                if (winchHooked) Row(K(d, "F / V", "RB / LB", "R / L"), "reel in / let out");
                Row(K(d, "X", "D-pad right", "D-pad right"), "hitch / drop a trailer (reverse up to it)");
                Row(K(d, "Backspace", "View", "-"), "put the truck back on its wheels");
            }
            else
            {
                Row(K(d, "WASD", "Left stick", "Left stick"), "walk");
                Row(K(d, "Shift", "Left stick click", "Left stick click"), "run");
                Row(K(d, "Space", "A", "B"), "jump");
                Row(K(d, "E", "B", "A"), "get in a truck / pick up, put down");
                Row(K(d, "1 to 7", "Y", "X"), "pick a tool (the right one comes out by itself)");
                Row(K(d, "Hold left mouse", "Hold RB", "Hold R"), "do the job: unbolt, chop, split, dig, grab, crank the come-along");
                Row(K(d, "Look + E or click", "Look + B or RB", "Look + A or R"), "set a carried part down where you look");
                Row(K(d, "R", "Y", "X"), "turn what you carry");
                Row(K(d, "Carry it there", "Carry it there", "Carry it there"), "build: hold a part up to the stand, hold to bolt it on");
            }
            Row(K(d, "Mouse", "Right stick", "Right stick"), "look around");
            Row(K(d, "Scroll", "D-pad up / down", "D-pad up / down"), "zoom (hold)");
            if (Offroad.Player.VehicleSwitcher.ScratchStart) { if (mode == Mode.OnFoot) Row(K(d, "E at the bench", "B at the bench", "A at the bench"), "make things (in the garage)"); if (mode == Mode.OnFoot) Row(K(d, "T", "Right stick click", "Right stick click"), "shovel"); }
            else Row(K(d, "T", "Right stick click", "Right stick click"), toolOn ? "put the dig tool away" : "dig / fill tool");
            if (toolOn)
            {
                Row(K(d, "Left / right mouse", "RB / LB", "R / L"), "dig / fill");
                Row(K(d, "G", "D-pad right", "D-pad right"), "fill with gravel or dirt");
            }
            Row(K(d, "F1", "D-pad left", "D-pad left"), "tyre and parts readout");
            Row(K(d, "F2", "Menu", "+"), "dev menu (Places: teleports)");
            if (d == Device.Keyboard) Row("H", "hide this list");

            if (box == null)
            {
                box = new GUIStyle(GUI.skin.box);
                key = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
                act = new GUIStyle(GUI.skin.label) { fontSize = 12, clipping = TextClipping.Overflow, wordWrap = false };
                title = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, clipping = TextClipping.Overflow };
                key.clipping = TextClipping.Overflow;
                key.normal.textColor = new Color(1f, 0.85f, 0.4f);
                act.normal.textColor = Color.white;
                title.normal.textColor = new Color(0.8f, 0.8f, 0.8f);
            }
            const float rowH = 16f, keyW = 128f, actW = 300f, pad = 8f;
            float w = keyW + actW + pad * 3f, h = rows.Count * rowH + 26f + pad;
            float x = Ui.W - w - 10f, y = Ui.H - h - 10f;
            GUI.Box(new Rect(x, y, w, h), GUIContent.none, box);
            string device = d == Device.Keyboard ? "keyboard and mouse" : d == Device.Xbox ? "controller" : "8BitDo controller";
            GUI.Label(new Rect(x + pad, y + 4f, w - pad * 2f, 18f), $"Controls ({device})", title);
            for (int i = 0; i < rows.Count; i++)
            {
                float ry = y + 24f + i * rowH;
                GUI.Label(new Rect(x + pad, ry, keyW, rowH + 2f), rows[i].key, key);
                GUI.Label(new Rect(x + pad * 2f + keyW, ry, actW, rowH + 2f), rows[i].action, act);
            }
        }

        /// <summary>The list shrunk to one line, once you have had time to read it.</summary>
        public static void DrawHint(Device d)
        {
            string text = d == Device.Keyboard ? "H  controls" : "D-pad left  controls and readout";
            hint ??= new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.LowerRight };
            var r = new Rect(Ui.W - 262f, Ui.H - 34f, 250f, 24f);
            hint.normal.textColor = new Color(0f, 0f, 0f, 0.7f); GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, hint);
            hint.normal.textColor = new Color(1f, 1f, 1f, 0.75f); GUI.Label(r, text, hint);
        }

        static void Row(string k, string a) => rows.Add((k, a));
    }
}
