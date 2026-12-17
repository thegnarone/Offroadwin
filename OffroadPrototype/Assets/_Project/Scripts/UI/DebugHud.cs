using Offroad.Player;
using Offroad.Vehicle;
using Offroad.World;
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
        float fpsTimer, fpsShown, worstFrame, worstShown;
        int fpsFrames;

        void Start() => Winch.PadButtonsBusy = () => tool != null && tool.Active;

        void Update()
        {
            var input = InputReader.Instance;
            if (input == null) return;
            if (input.DebugPressed) showWheels = !showWheels;
            if (input.HelpPressed) showHelp = !showHelp;
        }

        void LateUpdate()
        {
            // Frames per second and the slowest frame over each half second, for spotting stutter.
            float dt = Time.unscaledDeltaTime;
            fpsTimer += dt; fpsFrames++; worstFrame = Mathf.Max(worstFrame, dt);
            if (fpsTimer >= 0.5f)
            {
                fpsShown = fpsFrames / fpsTimer; worstShown = worstFrame * 1000f;
                fpsTimer = 0f; fpsFrames = 0; worstFrame = 0f;
            }
        }

        void OnGUI()
        {
            if (box == null)
            {
                box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 15, padding = new RectOffset(10, 10, 8, 8) };
                box.normal.textColor = Color.white;
                label = new GUIStyle(GUI.skin.label) { fontSize = 14 };
                label.normal.textColor = Color.white;
            }
            GUI.Label(new Rect(Screen.width - 230, 8, 220, 22), $"{fpsShown:0} fps   slowest {worstShown:0} ms", label);
            var coop = Offroad.Net.CoopSession.Instance != null ? Offroad.Net.CoopSession.Instance.HudLine : null;
            if (coop != null) GUI.Box(new Rect(Screen.width - 640, 32, 630, 46), coop, box);
            pad = InputReader.Instance != null && InputReader.Instance.UsingPad;
            var sw = VehicleSwitcher.Instance;
            if (sw != null)
            {
                truck = sw.Current;
                if (truck == null) { if (sw.player != null) AreaGui(sw.player.transform.position); OnFootGui(sw); return; }
            }
            if (truck == null) return;
            AreaGui(truck.transform.position);

            string mode = truck.driveMode switch
            {
                DriveMode.TwoHigh => "2H (rear wheels only)",
                DriveMode.FourHigh => "4H (all four, normal gearing)",
                _ => "4L (all four, low range: 2.6x torque, soft pedal)",
            };
            string gear = truck.Gear < 0 ? "R" : truck.Gear.ToString();
            string main = $"{truck.displayName}   {(sw != null ? "E  get out" : "")}\n" +
                          $"{truck.SpeedKmh,5:0} km/h   gear {gear}{(truck.Shifting ? "*" : " ")}   {truck.EngineRpm,5:0} rpm\n" +
                          $"Drive {mode}   Rear locker {(truck.rearLocker ? "ON" : "off")}";
            if (truck.InWater > 0.02f) main += $"   IN WATER {truck.InWater:0.0} m";
            if (tool != null && tool.Active) main += $"\nTOOL: dig (left) / fill with {tool.FillName} (right, G to switch), size {tool.radius:0.0} m (scroll)";
            GUI.Box(new Rect(12, 12, tool != null && tool.Active ? 600 : 470, tool != null && tool.Active ? 100 : 78), main, box);

            float y = 98;
            WinchGui(truck, ref y);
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
                var asm = truck.GetComponent<Offroad.Vehicle.Parts.VehicleAssembly>();
                if (asm != null)
                {
                    string p = "Parts (condition)\n";
                    foreach (var part in asm.parts)
                    {
                        var spec = part.Spec;
                        if (spec == null || spec.kind == Offroad.Vehicle.Parts.PartKind.Wheel) continue;
                        p += $"{spec.name,-36} {part.condition * 100f,3:0}%  {Offroad.Vehicle.Parts.VehiclePart.Describe(part.condition)}\n";
                    }
                    p += $"Weight {truck.mass:0} kg, balance {truck.centerOfMass.z:+0.00;-0.00} m forward";
                    int lines = p.Split('\n').Length;
                    GUI.Box(new Rect(12, y, 560, 16 + lines * 18), p, box);
                    y += 22 + lines * 18;
                }
            }

            if (showHelp && pad)
                GUI.Box(new Rect(12, Screen.height - 100, 1000, 88),
                    "RT / LT  gas / brake (they ease in)    Left stick  steer    Bottom  handbrake    Right  get out    Top  2H > 4H > 4L\n" +
                    "Left  rear locker    Select  put truck back on its wheels    Right stick  look    D-pad up/down  zoom    D-pad left  tyre readout\nLeft stick click  winch hook/let go (then RB reel in, LB let out)    " +
                    "Right stick click  dig tool (RB dig, LB fill, D-pad right gravel/dirt)    Start  dev menu " + PadNames, box);
            else if (showHelp)
            {
                const string help =
                    "W/S  gas / brake (hold S when stopped to reverse)    A/D  steer    Space  handbrake\n" +
                    "Q  2H > 4H > 4L    L  rear locker    Backspace  put truck back on its wheels    E  get out    R  winch hook/let go, hold F in, V out\n" +
                    "Mouse  look    Scroll  zoom    T  dig/fill tool    F1  tyre readout    F2  dev menu (Places: teleports)    H  hide help";
                GUI.Box(new Rect(12, Screen.height - 82, 1000, 70), help, box);
            }
        }

        void WinchGui(PickupTruck t, ref float y)
        {
            var w = t.GetComponent<Winch>();
            if (w == null) return;
            string text;
            if (w.Hooked)
            {
                string target = w.TargetWinch != null ? w.TargetWinch.DisplayName : w.TargetAnchor != null ? w.TargetAnchor.name.Replace("Anchor: ", "") : "?";
                string reel = w.Reel > 0 ? "REELING IN" : w.Reel < 0 ? "letting out" : "holding";
                string keys = pad ? "RB in, LB out, left stick click let go" : "F in, V out, R let go";
                text = $"WINCH to {target}: {w.Distance:0.0} m, {reel}, pull {w.Tension / 1000f:0} kN   ({keys})";
            }
            else if (w.HasMessage) text = "WINCH: " + w.Message;
            else return;
            if (w.HasMessage && w.Hooked) text += "\n" + w.Message;
            float h = w.HasMessage && w.Hooked ? 54f : 32f;
            GUI.Box(new Rect(12, y, 640, h), text, box);
            y += h + 6f;
        }

        bool pad;
        const string PadNames = "(buttons by position: bottom, right, left, top)";

        void OnFootGui(VehicleSwitcher sw)
        {
            string text = sw.InReach != null ? $"On foot      {(pad ? "Right button" : "E")}  get in: {sw.InReach.displayName}" : "On foot      walk up to a truck to get in";
            if (tool != null && tool.Active) text += $"\nTOOL: dig (left) / fill with {tool.FillName} (right, G to switch), size {tool.radius:0.0} m (scroll)";
            GUI.Box(new Rect(12, 12, tool != null && tool.Active ? 600 : 470, tool != null && tool.Active ? 56 : 34), text, box);
            if (showHelp && pad)
                GUI.Box(new Rect(12, Screen.height - 60, 860, 48),
                    "Left stick  walk    Left stick click  run    Bottom  jump    Right  get in a truck    Right stick  look    D-pad up/down  zoom\n" +
                    "Right stick click  dig tool (RB dig, LB fill, D-pad right gravel/dirt)    Start  dev menu " + PadNames, box);
            else if (showHelp)
                GUI.Box(new Rect(12, Screen.height - 60, 760, 48),
                    "WASD  walk    Shift  run    Space  jump    E  get in a truck    Mouse  look    Scroll  zoom\n" +
                    "T  dig/fill tool    F2  dev menu (Places: teleports)    H  hide help", box);
        }

        void AreaGui(Vector3 p)
        {
            if (!MapPoints.AreaAt(p, out var a)) return;
            string text = string.IsNullOrEmpty(a.note) ? a.name : a.name + "\n" + a.note;
            float w = 520f, h = string.IsNullOrEmpty(a.note) ? 32f : 54f;
            GUI.Box(new Rect((Screen.width - w) * 0.5f, 12, w, h), text, box);
        }

        static string Trim(string s) => string.IsNullOrEmpty(s) ? "-" : (s.Length > 10 ? s.Substring(0, 10) : s);
    }
}
