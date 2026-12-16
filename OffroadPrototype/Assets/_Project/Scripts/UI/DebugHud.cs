using Offroad.Player;
using Offroad.Vehicle;
using UnityEngine;

namespace Offroad.UI
{
    /// <summary>Plain on-screen readout for testing: speed, gear, 4x4 mode, and (F1) what every tyre is feeling.</summary>
    public class DebugHud : MonoBehaviour
    {
        public PickupTruck truck;
        public TerrainTool tool;
        bool showWheels = true;
        bool showHelp = true;
        GUIStyle box, label;

        void Update()
        {
            var input = InputReader.Instance;
            if (input == null) return;
            if (input.DebugPressed) showWheels = !showWheels;
            if (input.HelpPressed) showHelp = !showHelp;
        }

        void OnGUI()
        {
            if (truck == null) return;
            if (box == null)
            {
                box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 15, padding = new RectOffset(10, 10, 8, 8) };
                box.normal.textColor = Color.white;
                label = new GUIStyle(GUI.skin.label) { fontSize = 14 };
                label.normal.textColor = Color.white;
            }

            string mode = truck.driveMode switch
            {
                DriveMode.TwoHigh => "2H (rear wheels only)",
                DriveMode.FourHigh => "4H (all four, normal gearing)",
                _ => "4L (all four, low range: 2.6x torque, soft pedal)",
            };
            string gear = truck.Gear < 0 ? "R" : truck.Gear.ToString();
            string main = $"{truck.SpeedKmh,5:0} km/h   gear {gear}{(truck.Shifting ? "*" : " ")}   {truck.EngineRpm,5:0} rpm\n" +
                          $"Drive {mode}   Rear locker {(truck.rearLocker ? "ON" : "off")}";
            if (tool != null && tool.Active) main += $"\nTOOL: dig (left) / fill (right), size {tool.radius:0.0} m (scroll)";
            GUI.Box(new Rect(12, 12, 470, tool != null && tool.Active ? 78 : 56), main, box);

            float y = 76;
            if (showWheels)
            {
                string t = "Wheel  Surface      Load  Sink   Slip  Grip   Push   Drag\n";
                string[] names = { "FL", "FR", "RL", "RR" };
                for (int i = 0; i < 4; i++)
                {
                    var w = truck.Wheels[i];
                    t += $"{names[i],-5}  {Trim(w.Surface),-10} {w.Load / 1000f,5:0.0}k {w.Sinkage * 100f,4:0}cm {w.SlipRatio * 100f,5:0}% " +
                         $"{w.GripLimit / 1000f,4:0.0}k {w.Traction / 1000f,5:0.0}k {w.Resistance / 1000f,4:0.0}k\n";
                }
                GUI.Box(new Rect(12, y + 18, 560, 104), t, box);
                y += 126;
            }

            if (showHelp)
            {
                const string help =
                    "W/S  gas / brake (hold S when stopped to reverse)    A/D  steer    Space  handbrake\n" +
                    "Q  2H > 4H > 4L    L  rear locker    Backspace  put truck back on its wheels\n" +
                    "Mouse  look    Scroll  zoom    T  dig/fill tool    F1  tyre readout    F2  dev menu    H  hide help";
                GUI.Box(new Rect(12, Screen.height - 82, 760, 70), help, box);
            }
        }

        static string Trim(string s) => string.IsNullOrEmpty(s) ? "-" : (s.Length > 10 ? s.Substring(0, 10) : s);
    }
}
