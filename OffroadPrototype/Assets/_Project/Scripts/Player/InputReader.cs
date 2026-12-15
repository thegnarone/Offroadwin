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

        InputAction throttle, brake, steer, handbrake, look, zoom, primary, secondary;
        InputAction driveMode, locker, reset, debug, tool, help, pointer, devMenu;

        /// <summary>Automated tests set this to drive the truck without a keyboard.</summary>
        public bool Scripted;
        public float ScriptThrottle, ScriptBrake, ScriptSteer;

        public float Throttle => Scripted ? ScriptThrottle : throttle.ReadValue<float>();
        public float Brake => Scripted ? ScriptBrake : brake.ReadValue<float>();
        public float Steer => Scripted ? ScriptSteer : steer.ReadValue<float>();
        public bool Handbrake => handbrake.IsPressed();
        public Vector2 Look => look.ReadValue<Vector2>();
        public float Zoom => zoom.ReadValue<float>();
        public bool Primary => primary.IsPressed();
        public bool Secondary => secondary.IsPressed();
        public Vector2 Pointer => pointer.ReadValue<Vector2>();

        public bool DriveModePressed => driveMode.WasPressedThisFrame();
        public bool LockerPressed => locker.WasPressedThisFrame();
        public bool ResetPressed => reset.WasPressedThisFrame();
        public bool DebugPressed => debug.WasPressedThisFrame();
        public bool ToolPressed => tool.WasPressedThisFrame();
        public bool HelpPressed => help.WasPressedThisFrame();
        public bool DevMenuPressed => devMenu.WasPressedThisFrame();

        void Awake()
        {
            Instance = this;

            throttle = new InputAction("Throttle");
            throttle.AddBinding("<Keyboard>/w"); throttle.AddBinding("<Keyboard>/upArrow");
            throttle.AddBinding("<Gamepad>/rightTrigger");

            brake = new InputAction("Brake");
            brake.AddBinding("<Keyboard>/s"); brake.AddBinding("<Keyboard>/downArrow");
            brake.AddBinding("<Gamepad>/leftTrigger");

            steer = new InputAction("Steer");
            steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/a").With("Positive", "<Keyboard>/d");
            steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/leftArrow").With("Positive", "<Keyboard>/rightArrow");
            steer.AddBinding("<Gamepad>/leftStick/x");

            handbrake = new InputAction("Handbrake");
            handbrake.AddBinding("<Keyboard>/space"); handbrake.AddBinding("<Gamepad>/buttonSouth");

            look = new InputAction("Look");
            look.AddBinding("<Mouse>/delta").WithProcessor("scaleVector2(x=0.12,y=0.12)");
            look.AddBinding("<Gamepad>/rightStick").WithProcessor("scaleVector2(x=3,y=3)");

            zoom = new InputAction("Zoom");
            zoom.AddBinding("<Mouse>/scroll/y").WithProcessor("scale(factor=0.01)");
            zoom.AddCompositeBinding("1DAxis").With("Negative", "<Gamepad>/dpad/down").With("Positive", "<Gamepad>/dpad/up");

            primary = new InputAction("Primary", binding: "<Mouse>/leftButton");
            secondary = new InputAction("Secondary", binding: "<Mouse>/rightButton");
            pointer = new InputAction("Pointer", binding: "<Mouse>/position");

            driveMode = new InputAction("DriveMode");
            driveMode.AddBinding("<Keyboard>/q"); driveMode.AddBinding("<Gamepad>/buttonNorth");
            locker = new InputAction("Locker");
            locker.AddBinding("<Keyboard>/l"); locker.AddBinding("<Gamepad>/buttonWest");
            reset = new InputAction("Reset");
            reset.AddBinding("<Keyboard>/backspace"); reset.AddBinding("<Gamepad>/select");
            debug = new InputAction("Debug", binding: "<Keyboard>/f1");
            tool = new InputAction("Tool", binding: "<Keyboard>/t");
            help = new InputAction("Help", binding: "<Keyboard>/h");
            devMenu = new InputAction("DevMenu");
            devMenu.AddBinding("<Keyboard>/f2"); devMenu.AddBinding("<Keyboard>/backquote"); devMenu.AddBinding("<Gamepad>/start");

            foreach (var a in new[] { throttle, brake, steer, handbrake, look, zoom, primary, secondary, pointer,
                                      driveMode, locker, reset, debug, tool, help, devMenu })
                a.Enable();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var a in new[] { throttle, brake, steer, handbrake, look, zoom, primary, secondary, pointer,
                                      driveMode, locker, reset, debug, tool, help, devMenu })
                a?.Dispose();
        }
    }
}
