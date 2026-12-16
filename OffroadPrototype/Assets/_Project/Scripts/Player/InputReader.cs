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
        InputAction move, jump, sprint, interact, fillMaterial;

        /// <summary>Automated tests set this to drive the truck without a keyboard.</summary>
        public bool Scripted;
        public float ScriptThrottle, ScriptBrake, ScriptSteer;
        public Vector2 ScriptMove;
        bool scriptInteract;
        /// <summary>Tests call this to press the get-in/get-out key once.</summary>
        public void ScriptPressInteract() => scriptInteract = true;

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
        public bool FillMaterialPressed => fillMaterial.WasPressedThisFrame();
        public bool DevMenuPressed => devMenu.WasPressedThisFrame();

        // ---- On foot ----
        public Vector2 Move => Scripted ? ScriptMove : Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f);
        public bool JumpPressed => jump.WasPressedThisFrame();
        public bool Sprint => sprint.IsPressed();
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
            move = new InputAction("Move");
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            move.AddBinding("<Gamepad>/leftStick");
            jump = new InputAction("Jump");
            jump.AddBinding("<Keyboard>/space"); jump.AddBinding("<Gamepad>/buttonSouth");
            sprint = new InputAction("Sprint");
            sprint.AddBinding("<Keyboard>/leftShift"); sprint.AddBinding("<Gamepad>/leftStickPress");
            interact = new InputAction("Interact");
            interact.AddBinding("<Keyboard>/e"); interact.AddBinding("<Gamepad>/buttonEast");

            devMenu = new InputAction("DevMenu");
            devMenu.AddBinding("<Keyboard>/f2"); devMenu.AddBinding("<Keyboard>/backquote"); devMenu.AddBinding("<Gamepad>/start");
            fillMaterial = new InputAction("FillMaterial", binding: "<Keyboard>/g");

            foreach (var a in new[] { throttle, brake, steer, handbrake, look, zoom, primary, secondary, pointer,
                                      driveMode, locker, reset, debug, tool, help, devMenu, move, jump, sprint, interact, fillMaterial })
                a.Enable();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var a in new[] { throttle, brake, steer, handbrake, look, zoom, primary, secondary, pointer,
                                      driveMode, locker, reset, debug, tool, help, devMenu, move, jump, sprint, interact, fillMaterial })
                a?.Dispose();
        }
    }
}
