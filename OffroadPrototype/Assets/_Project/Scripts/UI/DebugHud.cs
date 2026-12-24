using Offroad.Garage;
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
        bool showWheels;   // off until asked for (F1): it covers a lot of the view
        bool? helpChoice; // null: show the list for a while, then shrink it to one line
        float helpTime;
        bool helpOnFoot;
        string areaShown;
        float areaSince;
        GUIStyle box, label;
        float fpsTimer, fpsShown, worstFrame, worstShown;
        int fpsFrames;

        void Start() => Winch.PadButtonsBusy = () => tool != null && tool.Active;

        void Update()
        {
            var input = InputReader.Instance;
            if (input == null) return;
            if (input.DebugPressed) showWheels = !showWheels;
            if (input.HelpPressed) helpChoice = !ShowHelp;
            // Getting in or out changes the controls, so show the list again for a bit.
            bool foot = VehicleSwitcher.Instance != null && VehicleSwitcher.Instance.OnFoot;
            if (foot != helpOnFoot) { helpOnFoot = foot; helpTime = 0f; }
            helpTime += Time.unscaledDeltaTime;
        }

        /// <summary>The full list of controls: for the first half minute, or whenever asked for. On a controller the readout button brings it back.</summary>
        bool ShowHelp => helpChoice ?? (helpTime < 30f || (showWheels && pad) || (tool != null && tool.Active));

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
            Ui.Begin();
            if (box == null)
            {
                box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 15, padding = new RectOffset(10, 10, 8, 8) };
                box.normal.textColor = Color.white;
                label = new GUIStyle(GUI.skin.label) { fontSize = 14 };
                label.normal.textColor = Color.white;
            }
            if (showWheels && !GarageBuilder.Open) GUI.Label(new Rect(Ui.W - 230, 8, 220, 22), $"{fpsShown:0} fps   slowest {worstShown:0} ms", label);
            if (GarageBuilder.Open) return;   // the garage draws its own screen (and notices)
            if (Notice.Visible) GUI.Box(new Rect(Ui.W * 0.5f - 380, 70, 760, 32), Notice.Text, box);
            var hh = VehicleSwitcher.HitchHint;
            if (hh != null && VehicleSwitcher.Instance != null && !VehicleSwitcher.Instance.OnFoot) GUI.Box(new Rect(Ui.W * 0.5f - 300, 108, 600, 32), hh, box);
            var coop = Offroad.Net.CoopSession.Instance != null ? Offroad.Net.CoopSession.Instance.HudLine : null;
            if (coop != null) GUI.Box(new Rect(Ui.W - 640, 32, 630, 46), coop, box);
            if (Offroad.Garage.Wallet.Earned) GUI.Box(new Rect(Ui.W - 170, coop != null ? 84 : 32, 160, 32), $"Cash  {Offroad.Garage.Wallet.Text(Offroad.Garage.Wallet.Cash)}", box);
            pad = InputReader.Instance != null && InputReader.Instance.UsingPad;
            var sw = VehicleSwitcher.Instance;
            if (sw != null)
            {
                truck = sw.Current;
                if (truck == null) { if (sw.player != null) AreaGui(sw.player.transform.position); OnFootGui(sw); return; }
            }
            if (truck == null) return;
            AreaGui(truck.transform.position);

            // Speed, gear, drive mode and the rest are on the dashboard at the bottom middle.
            Dashboard.Draw(truck);
            string main = $"{truck.displayName}{(sw != null ? "      E  get out" : "")}";
            if (tool != null && tool.Active) main += $"\nTOOL: dig (left) / fill with {tool.FillName} (right, G to switch), size {tool.radius:0.0} m (scroll)";
            GUI.Box(new Rect(12, 12, tool != null && tool.Active ? 600 : 330, tool != null && tool.Active ? 56 : 34), main, box);

            float y = tool != null && tool.Active ? 76 : 54;
            WinchGui(truck, ref y);
            if (showWheels)
            {
                string t = "Wheel  Surface      Load  Sink   Slip  Grip   Push   Drag\n";
                string[] names = { "FL", "FR", "RL", "RR" };
                for (int i = 0; i < truck.Wheels.Length; i++)
                {
                    var w = truck.Wheels[i];
                    t += $"{(i < 4 ? names[i] : "W" + (i + 1)),-5}  {Trim(w.Surface),-10} {w.Load / 1000f,5:0.0}k {w.Sinkage * 100f,4:0}cm {w.SlipRatio * 100f,5:0}% " +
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

            if (!ShowHelp) ControlsPanel.DrawHint(Device);
            else
            {
                var hooked = truck.GetComponent<Winch>();
                ControlsPanel.Draw(ControlsPanel.Mode.Driving, Device, hooked != null && hooked.Hooked, tool != null && tool.Active);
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
                string keys = Device == ControlsPanel.Device.Keyboard ? "F in, V out, R let go" : Device == ControlsPanel.Device.Xbox ? "RB in, LB out, left stick click let go" : "R in, L out, left stick click let go";
                text = $"WINCH to {target}: {w.Distance:0.0} m, {reel}, pull {w.Tension / 1000f:0} kN   ({keys})";
            }
            else if (w.HasMessage) text = "WINCH: " + w.Message;
            else return;
            string buried = Offroad.Salvage.BuriedScrap.HudLine(w);
            if (w.HasMessage && w.Hooked) text += "\n" + w.Message;
            else if (buried != null) text += "\n" + buried;
            float h = (w.HasMessage || buried != null) && w.Hooked ? 54f : 32f;
            GUI.Box(new Rect(12, y, 640, h), text, box);
            y += h + 6f;
        }

        bool pad;
        ControlsPanel.Device Device => !pad ? ControlsPanel.Device.Keyboard
            : InputReader.Instance != null && InputReader.Instance.UsingJoystick ? ControlsPanel.Device.EightBitDo : ControlsPanel.Device.Xbox;

        void OnFootGui(VehicleSwitcher sw)
        {
            string key = Device == ControlsPanel.Device.Keyboard ? "E" : Device == ControlsPanel.Device.Xbox ? "B" : "A";
            string text = sw.Riding != null ? $"Riding along in the {sw.Riding.displayName}      {key}  get out"
                : sw.InReach == null || sw.InReach.Locked || Offroad.Salvage.SalvageHands.HoldingSomething ? (VehicleSwitcher.ScratchStart ? "On foot" : "On foot      walk up to a truck to get in")
                : sw.InReach.Skids && sw.InReach.TryGetComponent(out EarthAnchor spike) ? $"On foot      {key}  get in: {sw.InReach.displayName}      {(Device == ControlsPanel.Device.Keyboard ? "X" : "D-pad right")}  {(spike.Planted ? "pull up" : "plant")} its anchor"
                : !sw.InReach.isTrailer ? (VehicleSwitcher.CanRide(sw.InReach) ? $"On foot      {key}  ride along: {sw.InReach.displayName}" : $"On foot      {key}  get in: {sw.InReach.displayName}")
                : sw.InReach.TryGetComponent(out EarthAnchor anchor) ? $"On foot      {key}  {(anchor.Planted ? "pull up" : "plant")} the anchor on {sw.InReach.displayName}"
                : $"On foot      {sw.InReach.displayName}: tow it with a truck (X at the tongue)";
            if (tool != null && tool.Active) text += $"\nTOOL: dig (left) / fill with {tool.FillName} (right, G to switch), size {tool.radius:0.0} m (scroll)";
            GUI.Box(new Rect(12, 12, tool != null && tool.Active ? 600 : Mathf.Max(470f, box.CalcSize(new GUIContent(text)).x), tool != null && tool.Active ? 56 : 34), text, box);
            if (!ShowHelp) ControlsPanel.DrawHint(Device);
            else ControlsPanel.Draw(ControlsPanel.Mode.OnFoot, Device, false, tool != null && tool.Active);
        }

        void AreaGui(Vector3 p)
        {
            if (!MapPoints.AreaAt(p, out var a)) { areaShown = null; return; }
            // Tell you where you are as you arrive, then get out of the way.
            if (a.name != areaShown) { areaShown = a.name; areaSince = Time.unscaledTime; }
            float left = 7f - (Time.unscaledTime - areaSince);
            if (left <= 0f) return;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(left));
            string text = string.IsNullOrEmpty(a.note) ? a.name : a.name + "\n" + a.note;
            float w = 520f, h = string.IsNullOrEmpty(a.note) ? 32f : 54f;
            GUI.Box(new Rect((Ui.W - w) * 0.5f, 12, w, h), text, box);
            GUI.color = Color.white;
        }

        static string Trim(string s) => string.IsNullOrEmpty(s) ? "-" : (s.Length > 10 ? s.Substring(0, 10) : s);
    }
}
