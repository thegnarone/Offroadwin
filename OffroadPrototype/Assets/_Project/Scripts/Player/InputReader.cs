using UnityEngine;
using UnityEngine.InputSystem;

namespace Offroad.Player
{
    /// <summary>
    /// Every control in the game is defined here, for keyboard/mouse and gamepad.
    /// Other scripts read values from this instead of talking to devices.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class InputReader : MonoBehaviour
    {
        public static InputReader Instance { get; private set; }

        InputActionMap map;
        InputAction throttle, brake, steer, handbrake, look, zoom, primary, secondary;
        InputAction driveMode, locker, reset, debug, tool, help, pointer, devMenu;
        InputAction move, jump, sprint, interact, fillMaterial;
        InputAction hitch, build, turn;
        InputAction nextTool;
        readonly InputAction[] toolKeys = new InputAction[7];
        InputAction winch, reelIn, reelOut, zoomPad;
        InputAction lookPadX, lookPadY;
        InputAction menuUp, menuDown, menuLeft, menuRight, menuPick, menuPrevTab, menuNextTab;
        InputAction padPoint, padLook, padClick, padAlt, padCancel, padCentre;

        /// <summary>Which devices this window listens to: "keyboard" (keyboard + mouse), "gamepad", or "" for all. From -input on the command line.</summary>
        public static string DeviceChoice = "";
        /// <summary>True when the last control used was a controller (the dig tool then aims ahead of you instead of at the mouse).</summary>
        public bool UsingPad { get; private set; }
        /// <summary>The controller in use is a plain joystick (such as the 8BitDo Lite 2 in D mode) rather than an Xbox-style pad.</summary>
        public bool UsingJoystick { get; private set; }
        /// <summary>The controller this window reads, for the HUD ("none" if not found).</summary>
        public string PadName
        {
            get
            {
                foreach (var d in InputSystem.devices)
                    if ((d is Gamepad || d is Joystick) && (map.devices == null || System.Linq.Enumerable.Contains(map.devices.Value, d))) return d.displayName + (d is Gamepad ? "" : " (not recognised as a gamepad)");
                return "none";
            }
        }
        float rampedThrottle, rampedBrake;

        /// <summary>Automated tests set this to drive the truck without a keyboard.</summary>
        public bool Scripted;
        public float ScriptThrottle, ScriptBrake, ScriptSteer;
        public Vector2 ScriptMove;
        bool scriptInteract;
        /// <summary>Tests call this to press the get-in/get-out key once.</summary>
        public void ScriptPressInteract() => scriptInteract = true;

        public float Throttle => Scripted ? ScriptThrottle : rampedThrottle;
        public float Brake => Scripted ? ScriptBrake : rampedBrake;
        public float Steer => Scripted ? ScriptSteer : steer.ReadValue<float>();
        public bool Handbrake => handbrake.IsPressed();
        public Vector2 Look => look.ReadValue<Vector2>() + JoystickLook();

        /// <summary>Right stick on a plain-joystick controller (z/rz), with a dead zone.</summary>
        Vector2 JoystickLook()
        {
            if (lookPadX == null || lookPadX.activeControl == null && lookPadY.activeControl == null) return Vector2.zero;
            Vector2 v = new Vector2(lookPadX.ReadValue<float>(), -lookPadY.ReadValue<float>());
            if (v.magnitude < 0.2f) return Vector2.zero;
            return v * 3f;
        }
        public float Zoom => zoom.ReadValue<float>() + zoomPad.ReadValue<float>() * Mathf.Min(Time.unscaledDeltaTime, 0.05f) * 1.4f;
        public bool Primary => ScriptPrimary || primary.IsPressed();
        public bool Secondary => ScriptSecondary || secondary.IsPressed();
        /// <summary>For tests: hold the work buttons.</summary>
        public bool ScriptPrimary, ScriptSecondary;
        public Vector2 Pointer => pointer.ReadValue<Vector2>();

        public bool DriveModePressed => driveMode.WasPressedThisFrame();
        public bool LockerPressed => locker.WasPressedThisFrame();
        public bool ResetPressed => reset.WasPressedThisFrame();
        public bool DebugPressed => debug.WasPressedThisFrame();
        public bool ToolPressed => tool.WasPressedThisFrame();
        public bool HelpPressed => help.WasPressedThisFrame();
        public bool FillMaterialPressed => fillMaterial.WasPressedThisFrame();
        /// <summary>X (d-pad right on a controller): hitch up the trailer behind you, or drop it.</summary>
        public bool HitchPressed => hitch.WasPressedThisFrame();
        /// <summary>R (Y on a controller) on foot: turn what you carry a quarter turn.</summary>
        public bool TurnPressed => turn.WasPressedThisFrame();
        /// <summary>B: garage build mode (mouse).</summary>
        public bool BuildPressed => build.WasPressedThisFrame() || ScriptBuildPress();
        /// <summary>Tests: press B once.</summary>
        public bool ScriptBuild;
        bool ScriptBuildPress() { if (!ScriptBuild) return false; ScriptBuild = false; return true; }
        /// <summary>1 to 6: which hotbar slot was pressed this frame (0 to 5), or -1.</summary>
        public int ToolNumber { get { for (int i = 0; i < toolKeys.Length; i++) if (toolKeys[i].WasPressedThisFrame()) return i; return -1; } }
        /// <summary>Controller: step to the next tool you have (on foot, hands empty).</summary>
        public bool NextToolPressed => nextTool.WasPressedThisFrame();
        public bool DevMenuPressed => devMenu.WasPressedThisFrame();

        // ---- On foot ----
        public Vector2 Move => Scripted ? ScriptMove : Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f);
        public bool JumpPressed => jump.WasPressedThisFrame();
        public bool Sprint => sprint.IsPressed();
        public bool WinchPressed => winch.WasPressedThisFrame() || ScriptWinchPress();
        public bool ReelIn => ScriptReel > 0 || reelIn.IsPressed();
        public bool ReelOut => ScriptReel < 0 || reelOut.IsPressed();
        /// <summary>Tests: press the winch button once, and hold reel in (1) or out (-1).</summary>
        public bool ScriptWinch;
        public int ScriptReel;
        bool ScriptWinchPress() { if (!ScriptWinch) return false; ScriptWinch = false; return true; }
        /// <summary>Get in or out of a vehicle. Read once per frame by the vehicle switcher.</summary>
        public bool InteractPressed
        {
            get
            {
                if (scriptInteract) { scriptInteract = false; return true; }
                return interact.WasPressedThisFrame();
            }
        }

        void Awake()
        {
            Instance = this;
            map = new InputActionMap("Game");
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-input") DeviceChoice = args[i + 1].ToLowerInvariant();

            throttle = map.AddAction("Throttle");
            throttle.AddBinding("<Keyboard>/w"); throttle.AddBinding("<Keyboard>/upArrow");
            throttle.AddBinding("<Gamepad>/rightTrigger");

            brake = map.AddAction("Brake");
            brake.AddBinding("<Keyboard>/s"); brake.AddBinding("<Keyboard>/downArrow");
            brake.AddBinding("<Gamepad>/leftTrigger");

            steer = map.AddAction("Steer");
            steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/a").With("Positive", "<Keyboard>/d");
            steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/leftArrow").With("Positive", "<Keyboard>/rightArrow");
            steer.AddBinding("<Gamepad>/leftStick/x");

            handbrake = map.AddAction("Handbrake");
            handbrake.AddBinding("<Keyboard>/space"); handbrake.AddBinding("<Gamepad>/buttonSouth");

            look = map.AddAction("Look");
            look.AddBinding("<Mouse>/delta").WithProcessor("scaleVector2(x=0.12,y=0.12)");
            look.AddBinding("<Gamepad>/rightStick").WithProcessor("scaleVector2(x=3,y=3)");

            zoom = map.AddAction("Zoom");
            zoom.AddBinding("<Mouse>/scroll/y").WithProcessor("scale(factor=0.01)");
            // Controllers zoom while the d-pad is held, a little each frame (a step per frame flew straight to the end).
            zoomPad = map.AddAction("ZoomPad");
            zoomPad.AddCompositeBinding("1DAxis").With("Negative", "<Gamepad>/dpad/down").With("Positive", "<Gamepad>/dpad/up");

            primary = map.AddAction("Primary", binding: "<Mouse>/leftButton");
            secondary = map.AddAction("Secondary", binding: "<Mouse>/rightButton");
            pointer = map.AddAction("Pointer", binding: "<Mouse>/position");

            driveMode = map.AddAction("DriveMode");
            driveMode.AddBinding("<Keyboard>/q"); driveMode.AddBinding("<Gamepad>/buttonNorth");
            locker = map.AddAction("Locker");
            locker.AddBinding("<Keyboard>/l"); locker.AddBinding("<Gamepad>/buttonWest");
            reset = map.AddAction("Reset");
            reset.AddBinding("<Keyboard>/backspace"); reset.AddBinding("<Gamepad>/select");
            debug = map.AddAction("Debug", binding: "<Keyboard>/f1");
            tool = map.AddAction("Tool", binding: "<Keyboard>/t");
            help = map.AddAction("Help", binding: "<Keyboard>/h");
            move = map.AddAction("Move");
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            move.AddBinding("<Gamepad>/leftStick");
            jump = map.AddAction("Jump");
            jump.AddBinding("<Keyboard>/space"); jump.AddBinding("<Gamepad>/buttonSouth");
            sprint = map.AddAction("Sprint");
            sprint.AddBinding("<Keyboard>/leftShift"); sprint.AddBinding("<Gamepad>/leftStickPress");
            interact = map.AddAction("Interact");
            interact.AddBinding("<Keyboard>/e"); interact.AddBinding("<Gamepad>/buttonEast");

            devMenu = map.AddAction("DevMenu");
            devMenu.AddBinding("<Keyboard>/f2"); devMenu.AddBinding("<Keyboard>/backquote"); devMenu.AddBinding("<Gamepad>/start");
            fillMaterial = map.AddAction("FillMaterial", binding: "<Keyboard>/g");
            hitch = map.AddAction("Hitch", binding: "<Keyboard>/x");
            hitch.AddBinding("<Gamepad>/dpad/right"); hitch.AddBinding("<Joystick>/hat/right");
            build = map.AddAction("Build", binding: "<Keyboard>/b");
            turn = map.AddAction("Turn", binding: "<Keyboard>/r");
            turn.AddBinding("<Gamepad>/buttonNorth"); turn.AddBinding("<Joystick>/button4");
            for (int i = 0; i < toolKeys.Length; i++) toolKeys[i] = map.AddAction("Tool" + (i + 1), binding: "<Keyboard>/" + (i + 1));
            nextTool = map.AddAction("NextTool", binding: "<Gamepad>/buttonNorth"); nextTool.AddBinding("<Joystick>/button4");
            // Winch: R hooks / lets go, hold F to reel in, V to let out. On a controller: left stick click hooks,
            // the shoulder buttons reel (while the dig tool is off).
            winch = map.AddAction("Winch", binding: "<Keyboard>/r");
            winch.AddBinding("<Gamepad>/leftStickPress"); winch.AddBinding("<Joystick>/button14");
            reelIn = map.AddAction("ReelIn", binding: "<Keyboard>/f");
            reelOut = map.AddAction("ReelOut", binding: "<Keyboard>/v");

            // Controller extras: dig tool on the shoulders, tool on/off on the right stick click,
            // fill type and the info panel on the d-pad (up/down is camera zoom and tool size).
            primary.AddBinding("<Gamepad>/rightShoulder");
            secondary.AddBinding("<Gamepad>/leftShoulder");
            tool.AddBinding("<Gamepad>/rightStickPress");
            fillMaterial.AddBinding("<Gamepad>/dpad/right");
            debug.AddBinding("<Gamepad>/dpad/left");
            // Controllers Unity doesn't know as a gamepad (the 8BitDo Lite 2 in D mode shows up as a plain
            // "joystick"): buttons by their number. Checked on Kyle's Lite 2: left stick = stick, right stick =
            // z/rz, d-pad = hat, A "trigger" (Unity's name for button 1), B 2, X 4, Y 5, L 7, R 8, ZL 9, ZR 10, minus 11, plus 12, stick clicks 14/15.
            steer.AddBinding("<Joystick>/stick/x");
            move.AddBinding("<Joystick>/stick");
            throttle.AddBinding("<Joystick>/button10");
            brake.AddBinding("<Joystick>/button9");
            handbrake.AddBinding("<Joystick>/button2");
            jump.AddBinding("<Joystick>/button2");
            // Unity calls a plain joystick's first button "trigger" (there is no button1): on the Lite 2 that is A.
            interact.AddBinding("<Joystick>/trigger");
            driveMode.AddBinding("<Joystick>/button4");
            locker.AddBinding("<Joystick>/button5");
            reset.AddBinding("<Joystick>/button11");
            devMenu.AddBinding("<Joystick>/button12");
            sprint.AddBinding("<Joystick>/button14");
            tool.AddBinding("<Joystick>/button15");
            primary.AddBinding("<Joystick>/button8");
            secondary.AddBinding("<Joystick>/button7");
            fillMaterial.AddBinding("<Joystick>/hat/right");
            debug.AddBinding("<Joystick>/hat/left");
            zoomPad.AddCompositeBinding("1DAxis").With("Negative", "<Joystick>/hat/down").With("Positive", "<Joystick>/hat/up");
            lookPadX = map.AddAction("LookPadX", binding: "<Joystick>/z");
            lookPadY = map.AddAction("LookPadY", binding: "<Joystick>/rz");

            // Moving around the dev menu with a controller.
            menuUp = map.AddAction("MenuUp", binding: "<Gamepad>/dpad/up");
            menuDown = map.AddAction("MenuDown", binding: "<Gamepad>/dpad/down");
            menuLeft = map.AddAction("MenuLeft", binding: "<Gamepad>/dpad/left");
            menuRight = map.AddAction("MenuRight", binding: "<Gamepad>/dpad/right");
            menuPick = map.AddAction("MenuPick", binding: "<Gamepad>/buttonSouth");
            menuPrevTab = map.AddAction("MenuPrevTab", binding: "<Gamepad>/leftShoulder");
            menuNextTab = map.AddAction("MenuNextTab", binding: "<Gamepad>/rightShoulder");
            menuUp.AddBinding("<Joystick>/hat/up"); menuDown.AddBinding("<Joystick>/hat/down");
            menuLeft.AddBinding("<Joystick>/hat/left"); menuRight.AddBinding("<Joystick>/hat/right");
            menuPick.AddBinding("<Joystick>/trigger");
            menuPrevTab.AddBinding("<Joystick>/button7"); menuNextTab.AddBinding("<Joystick>/button8");

            // The garage on a controller: left stick moves a pointer, A is a left click, X a right click,
            // B steps back, Y re-centres the view, the right stick turns it. Back / minus opens and closes it.
            build.AddBinding("<Gamepad>/select"); build.AddBinding("<Joystick>/button11");
            padPoint = map.AddAction("PadPoint", binding: "<Gamepad>/leftStick"); padPoint.AddBinding("<Joystick>/stick");
            padLook = map.AddAction("PadLook", binding: "<Gamepad>/rightStick");
            padClick = map.AddAction("PadClick", binding: "<Gamepad>/buttonSouth"); padClick.AddBinding("<Joystick>/trigger");
            padAlt = map.AddAction("PadAlt", binding: "<Gamepad>/buttonWest"); padAlt.AddBinding("<Joystick>/button4");
            padCancel = map.AddAction("PadCancel", binding: "<Gamepad>/buttonEast"); padCancel.AddBinding("<Joystick>/button2");
            padCentre = map.AddAction("PadCentre", binding: "<Gamepad>/buttonNorth"); padCentre.AddBinding("<Joystick>/button5");

            ApplyDeviceChoice();
            InputSystem.onDeviceChange += OnDeviceChange;
            if (DeviceChoice == "gamepad")
            {
                // The controller window shows controller buttons from the start.
                UsingPad = true;
                bool xbox = false, plain = false;
                foreach (var d in InputSystem.devices) { xbox |= d is Gamepad; plain |= d is Joystick; }
                UsingJoystick = plain && !xbox;
            }
            foreach (var d in InputSystem.devices) LogDevice(d);
            map.Enable();
        }

        /// <summary>Controller pointer (garage): left stick.</summary>
        public Vector2 PadPoint => padPoint.ReadValue<Vector2>();
        /// <summary>Controller view turn (garage): right stick.</summary>
        public Vector2 PadLook => padLook.ReadValue<Vector2>() + JoystickLook();
        public bool PadClick => padClick.IsPressed();
        public bool PadAlt => padAlt.IsPressed();
        public bool PadCancelPressed => padCancel.WasPressedThisFrame();
        public bool PadCentrePressed => padCentre.WasPressedThisFrame();
        /// <summary>The button name to show: the keyboard/mouse one, or the controller one if a controller is in use.</summary>
        public string Btn(string keyboard, string pad, string joystick) => !UsingPad ? keyboard : UsingJoystick ? joystick : pad;
        public static string Button(string keyboard, string pad, string joystick) => Instance != null ? Instance.Btn(keyboard, pad, joystick) : keyboard;

        public bool MenuUpPressed => menuUp.WasPressedThisFrame();
        public bool MenuDownPressed => menuDown.WasPressedThisFrame();
        public bool MenuLeftPressed => menuLeft.WasPressedThisFrame();
        public bool MenuRightPressed => menuRight.WasPressedThisFrame();
        public bool MenuPickPressed => menuPick.WasPressedThisFrame();
        public bool MenuPrevTabPressed => menuPrevTab.WasPressedThisFrame();
        public bool MenuNextTabPressed => menuNextTab.WasPressedThisFrame();

        /// <summary>
        /// Two game windows on one PC: one listens to the keyboard and mouse only, the other to controllers only,
        /// and the controller one keeps reading its controller while the other window has focus.
        /// </summary>
        void ApplyDeviceChoice()
        {
            if (DeviceChoice == "keyboard")
                map.devices = new InputDevice[] { Keyboard.current, Mouse.current };
            else if (DeviceChoice == "gamepad")
            {
                var pads = new System.Collections.Generic.List<InputDevice>();
                foreach (var d in InputSystem.devices)
                    if (d is Gamepad || d is Joystick) pads.Add(d);
                map.devices = pads.ToArray();
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            }
            else map.devices = null;
        }

        /// <summary>Writes what Unity sees for a controller into the log, so an unknown one can be mapped.</summary>
        static void LogDevice(InputDevice d)
        {
            if (d is Keyboard || d is Mouse) return;
            var desc = d.description;
            var controls = new System.Text.StringBuilder();
            foreach (var c in d.allControls) if (c.children.Count == 0) controls.Append(c.path.Substring(d.path.Length + 1)).Append(' ');
            Debug.Log($"[Input] device '{d.displayName}' layout {d.layout} ({(d is Gamepad ? "gamepad" : d is Joystick ? "joystick" : d.GetType().Name)}), interface {desc.interfaceName}, product '{desc.product}' by '{desc.manufacturer}'\n[Input]   controls: {controls}\n[Input]   capabilities: {desc.capabilities}");
        }

        void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (change == InputDeviceChange.Added) LogDevice(device);
            if (change == InputDeviceChange.Added || change == InputDeviceChange.Removed) ApplyDeviceChoice();
        }

        void Update()
        {
            // Some controllers (the 8BitDo Lite 2 among them) have on/off triggers. Full throttle the instant
            // a trigger is touched would spin the tyres in mud, so controller pedals ease in over ~0.4 s.
            // Keys stay instant as before; letting go is always instant.
            float dt = Time.unscaledDeltaTime;
            rampedThrottle = Ramp(throttle, rampedThrottle, dt);
            rampedBrake = Ramp(brake, rampedBrake, dt);

            foreach (var a in map.actions)
                if (a.WasPerformedThisFrame() && a.activeControl != null && a != pointer && a != look)
                {
                    UsingPad = a.activeControl.device is Gamepad || a.activeControl.device is Joystick;
                    if (UsingPad) UsingJoystick = a.activeControl.device is Joystick;
                }
            if (look.activeControl != null && look.activeControl.device is Mouse && look.ReadValue<Vector2>().sqrMagnitude > 4f) UsingPad = false;
        }

        static float Ramp(InputAction a, float current, float dt)
        {
            float target = a.ReadValue<float>();
            bool pad = a.activeControl != null && (a.activeControl.device is Gamepad || a.activeControl.device is Joystick);
            if (!pad || target <= current) return target;
            return Mathf.Min(target, current + dt / 0.4f);
        }

        // ---- Controller rumble (the slip warning): asked for every frame while it should run, stops by itself ----
        float rumbleLow, rumbleHigh, rumbleAsked = -1f;
        bool rumbling;
        /// <summary>Feel the tyres: low = heavy (sinking), high = buzzy (wheelspin), 0..1. Call every frame you want it.</summary>
        public void Rumble(float low, float high) { rumbleLow = Mathf.Clamp01(low); rumbleHigh = Mathf.Clamp01(high); rumbleAsked = Time.unscaledTime; }
        /// <summary>Dev menu: rumble on or off.</summary>
        public static bool RumbleOn = true;

        void LateUpdate()
        {
            var pad = Gamepad.current;
            if (pad == null) return;
            bool want = RumbleOn && UsingPad && Time.unscaledTime - rumbleAsked < 0.2f && (rumbleLow > 0.01f || rumbleHigh > 0.01f);
            if (want) { pad.SetMotorSpeeds(rumbleLow, rumbleHigh); rumbling = true; }
            else if (rumbling) { pad.SetMotorSpeeds(0f, 0f); rumbling = false; }
        }

        void OnApplicationFocus(bool focus) { if (!focus && rumbling) { Gamepad.current?.SetMotorSpeeds(0f, 0f); rumbling = false; } }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (rumbling) Gamepad.current?.SetMotorSpeeds(0f, 0f);
            InputSystem.onDeviceChange -= OnDeviceChange;
            map?.Dispose();
        }
    }
}
