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
            float x = (Ui.W - Width) * 0.5f, y = Ui.H - Height - 12f;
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

            // Petrol: a bar under the revs, amber when low, with how long is left while it leaks away.
            if (FuelSystem.Needed && t.TryGetComponent(out FuelSystem fuel))
            {
                float cap = Mathf.Max(fuel.Capacity, 0.01f), part = Mathf.Clamp01(fuel.Litres / cap);
                GUI.color = new Color(1f, 1f, 1f, 0.15f);
                GUI.DrawTexture(new Rect(rx, y + 10, rw, 8), Texture2D.whiteTexture);
                GUI.color = part < 0.15f ? new Color(1f, 0.45f, 0.2f) : new Color(0.55f, 0.85f, 0.45f);
                GUI.DrawTexture(new Rect(rx, y + 10, rw * part, 8), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }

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
            if (FuelSystem.Needed && t.TryGetComponent(out FuelSystem tank)) status += tank.Dry ? "NO FUEL   " : tank.Leaking ? $"FUEL LEAK {tank.Litres:0} L   " : $"FUEL {tank.Litres:0} L   ";
            if (towing) status += "TOWING   ";
            if (w != null && w.Hooked) status += w.Reel > 0 ? "WINCH IN   " : "WINCH ON   ";
            if (t.InWater > 0.02f) status += $"WATER {t.InWater:0.0} m";
            GUI.Label(new Rect(x + 200, y + 66, Width - 210, 20), status.Trim(), small);
            GUI.Label(new Rect(x + 200, y + 86, Width - 210, 20), DriveHint(t.driveMode), unit);
            TractionLamp(t, x + Width + 8f, y + Height - 70f, input);
        }

        static float lampAlpha, lampHold;
        static float[] wheelWarn = new float[0];

        /// <summary>
        /// The slip warning: a small amber four-wheel lamp beside the dash, out of sight until a wheel spins
        /// or sinks, with that wheel lit. It fades out a second after grip returns. Also rumbles the controller:
        /// a buzz for wheelspin, a heavy shake for sinking.
        /// </summary>
        static void TractionLamp(PickupTruck t, float x, float y, InputReader input)
        {
            var wheels = t.Wheels;
            if (wheels == null || wheels.Length == 0) return;
            if (wheelWarn.Length != wheels.Length) wheelWarn = new float[wheels.Length];
            bool repaint = Event.current.type == EventType.Repaint;
            float spinMax = 0f, sinkMax = 0f;
            Vector3 lo = Vector3.one * 1e9f, hi = -lo;
            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                float spin = 0f, sink = 0f;
                if (w.Grounded)
                {
                    if (Mathf.Abs(w.Omega * w.radius) > 1f) spin = Mathf.Clamp01((Mathf.Abs(w.SlipRatio) - 0.3f) / 0.4f);
                    sink = Mathf.Clamp01((w.Sinkage - 0.25f * w.radius) / (0.2f * w.radius));
                }
                spinMax = Mathf.Max(spinMax, spin); sinkMax = Mathf.Max(sinkMax, sink);
                float target = Mathf.Max(spin, sink);
                if (repaint) wheelWarn[i] = Mathf.MoveTowards(wheelWarn[i], target, Time.unscaledDeltaTime * (target > wheelWarn[i] ? 8f : 1.5f));
                Vector3 lp = t.transform.InverseTransformPoint(w.transform.position);
                lo = Vector3.Min(lo, lp); hi = Vector3.Max(hi, lp);
            }
            if (!repaint) return;
            if (input != null) input.Rumble(sinkMax * 0.6f + spinMax * 0.15f, spinMax * 0.45f);

            bool warn = spinMax > 0.05f || sinkMax > 0.05f;
            if (warn) lampHold = 1f; else lampHold -= Time.unscaledDeltaTime;
            lampAlpha = Mathf.MoveTowards(lampAlpha, lampHold > 0f ? 1f : 0f, Time.unscaledDeltaTime * (lampHold > 0f ? 6f : 2f));
            if (lampAlpha <= 0.01f) return;

            var keep = GUI.color;
            const float W = 46f, H = 64f;
            GUI.color = new Color(1f, 1f, 1f, lampAlpha);
            GUI.Box(new Rect(x, y, W, H), GUIContent.none, panel);
            // Body outline, then one block per wheel where it sits on the truck (front at the top).
            GUI.color = new Color(1f, 1f, 1f, 0.25f * lampAlpha);
            GUI.DrawTexture(new Rect(x + 17, y + 10, 12, H - 20), Texture2D.whiteTexture);
            float sx = Mathf.Max(hi.x - lo.x, 0.01f), sz = Mathf.Max(hi.z - lo.z, 0.01f);
            for (int i = 0; i < wheels.Length; i++)
            {
                Vector3 lp = t.transform.InverseTransformPoint(wheels[i].transform.position);
                float u = (lp.x - lo.x) / sx, v = 1f - (lp.z - lo.z) / sz;
                GUI.color = Color.Lerp(new Color(1f, 1f, 1f, 0.35f * lampAlpha), new Color(1f, 0.68f, 0.12f, lampAlpha), wheelWarn[i]);
                GUI.DrawTexture(new Rect(x + 8 + u * (W - 26), y + 8 + v * (H - 30), 10, 14), Texture2D.whiteTexture);
            }
            GUI.color = keep;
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
