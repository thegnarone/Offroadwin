using Offroad.Player;
using Offroad.Vehicle;
using UnityEngine;

namespace Offroad.UI
{
    /// <summary>
    /// The driving dashboard at the bottom middle of the screen: a big speed readout, the gear, an rpm bar
    /// with the redline, and lit chips for the drive mode (2H / 4H / 4L), the rear locker, the handbrake,
    /// towing, the winch and deep water. Each player's own screen shows their own truck.
    /// </summary>
    public static class Dashboard
    {
        static GUIStyle panel, big, unit, gearStyle, small, chipOn, chipOff;
        static Texture2D dark, chipOnTex, chipOffTex;

        public const float Width = 470f, Height = 112f;

        public static void Draw(PickupTruck t)
        {
            if (t == null) return;
            Styles();
            float x = (Screen.width - Width) * 0.5f, y = Screen.height - Height - 12f;
            GUI.Box(new Rect(x, y, Width, Height), GUIContent.none, panel);

            // Speed
            GUI.Label(new Rect(x + 10, y + 8, 120, 56), $"{Mathf.Abs(t.SpeedKmh):0}", big);
            GUI.Label(new Rect(x + 10, y + 62, 120, 20), "km/h", unit);

            // Gear and rpm
            string gear = t.Gear < 0 ? "R" : t.Gear.ToString();
            GUI.Label(new Rect(x + 134, y + 8, 60, 50), gear, gearStyle);
            GUI.Label(new Rect(x + 134, y + 56, 60, 18), t.Shifting ? "shifting" : "gear", unit);
            float rx = x + 200, rw = 120, ry = y + 26;
            float frac = Mathf.Clamp01(t.EngineRpm / Mathf.Max(1f, t.redlineRpm * 1.08f));
            float red = t.redlineRpm / (t.redlineRpm * 1.08f) * 0.92f;
            GUI.color = new Color(1f, 1f, 1f, 0.15f);
            GUI.DrawTexture(new Rect(rx, ry, rw, 12), Texture2D.whiteTexture);
            GUI.color = new Color(0.9f, 0.2f, 0.15f, 0.55f);
            GUI.DrawTexture(new Rect(rx + rw * red, ry, rw * (1f - red), 12), Texture2D.whiteTexture);
            GUI.color = frac > red ? new Color(1f, 0.35f, 0.25f) : new Color(1f, 0.8f, 0.35f);
            GUI.DrawTexture(new Rect(rx, ry, rw * frac, 12), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(rx, ry + 14, rw, 18), $"{t.EngineRpm:0} rpm", unit);

            // Drive mode chips
            float cx = x + 330, cy = y + 10;
            Chip(new Rect(cx, cy, 40, 24), "2H", t.driveMode == DriveMode.TwoHigh);
            Chip(new Rect(cx + 44, cy, 40, 24), "4H", t.driveMode == DriveMode.FourHigh);
            Chip(new Rect(cx + 88, cy, 40, 24), "4L", t.driveMode == DriveMode.FourLow);
            Chip(new Rect(cx, cy + 28, 128, 22), t.rearLocker ? "Rear locker ON" : "Rear locker off", t.rearLocker);

            // What's going on: handbrake, tow, winch, water
            var input = InputReader.Instance;
            bool hb = input != null && input.Handbrake;
            var w = t.GetComponent<Winch>();
            bool towing = TrailerHitch.TowedByTruck(t) != null;
            string status = "";
            if (hb) status += "HANDBRAKE   ";
            if (towing) status += "TOWING   ";
            if (w != null && w.Hooked) status += w.Reel > 0 ? "WINCH IN   " : "WINCH ON   ";
            if (t.InWater > 0.02f) status += $"WATER {t.InWater:0.0} m";
            GUI.Label(new Rect(x + 200, y + 66, Width - 210, 20), status.Trim(), small);
            GUI.Label(new Rect(x + 200, y + 86, Width - 210, 20), DriveHint(t.driveMode), unit);
        }

        static string DriveHint(DriveMode m) => m switch
        {
            DriveMode.TwoHigh => "rear wheels drive",
            DriveMode.FourHigh => "all four drive",
            _ => "all four, low range: slow and strong",
        };

        static void Chip(Rect r, string text, bool on) => GUI.Box(r, text, on ? chipOn : chipOff);

        static void Styles()
        {
            if (panel != null) return;
            dark = Tex(new Color(0.05f, 0.06f, 0.07f, 0.78f));
            chipOnTex = Tex(new Color(1f, 0.72f, 0.2f, 0.95f));
            chipOffTex = Tex(new Color(1f, 1f, 1f, 0.1f));
            panel = new GUIStyle(GUI.skin.box); panel.normal.background = dark;
            big = new GUIStyle(GUI.skin.label) { fontSize = 46, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            big.normal.textColor = Color.white;
            gearStyle = new GUIStyle(big) { fontSize = 38 };
            gearStyle.normal.textColor = new Color(1f, 0.82f, 0.4f);
            unit = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.UpperCenter };
            unit.normal.textColor = new Color(0.75f, 0.78f, 0.82f);
            small = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
            small.normal.textColor = new Color(0.45f, 0.9f, 1f);
            chipOn = new GUIStyle(GUI.skin.box) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            chipOn.normal.background = chipOnTex; chipOn.normal.textColor = new Color(0.1f, 0.08f, 0.02f);
            chipOff = new GUIStyle(chipOn) { fontStyle = FontStyle.Normal };
            chipOff.normal.background = chipOffTex; chipOff.normal.textColor = new Color(1f, 1f, 1f, 0.55f);
        }

        static Texture2D Tex(Color c)
        {
            var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply();
            return t;
        }
    }
}
