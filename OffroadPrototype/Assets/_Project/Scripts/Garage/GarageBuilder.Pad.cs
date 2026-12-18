using System.Collections.Generic;
using Offroad.Player;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// The garage on a controller. The left stick moves a pointer that works like the mouse: A is a left click
    /// (hold it on a part to unbolt, press it on buttons and in the bin), X is a right click (hold to bolt on).
    /// The right stick turns the view, the triggers zoom, Y re-centres, B puts a picked part back or leaves.
    /// Clicks are fed to the same code as the mouse, so both always behave the same.
    /// </summary>
    public partial class GarageBuilder
    {
        Vector2 padCursor;
        bool padPlaced, padPrevClick, padPrevAlt;
        readonly Queue<(EventType type, int button)> padQueue = new Queue<(EventType, int)>();

        static bool OnPad => InputReader.Instance != null && InputReader.Instance.UsingPad;

        /// <summary>A controller's Back button opens the garage here (in the bay, or out on a test drive), so it doesn't reset the truck.</summary>
        public static bool WantsBackButton(PickupTruck t) => InBay(t) || (Instance != null && Instance.testing != null);

        /// <summary>Where the controller pointer is (GUI pixels, from the top left). Tests set it.</summary>
        public Vector2 PadCursor { get => padCursor; set { padCursor = value; padPlaced = true; } }
        /// <summary>The screen point (GUI pixels) to aim at for a part, or null if it isn't on screen.</summary>
        public Vector2? ScreenPointOf(PartPlacement p)
        {
            var g = GrabPoint(p);
            var cam = Camera.main;
            if (g == null || cam == null) return null;
            Vector3 s = cam.WorldToScreenPoint(g.Value);
            if (s.z <= 0f) return null;
            return new Vector2(s.x, Screen.height - s.y);
        }

        static string LeftBtn => InputReader.Button("left click", "A", "A");
        static string RightBtn => InputReader.Button("right click", "X", "X");
        static string LeaveBtn => InputReader.Button("B", "Back", "minus");

        void PadUpdate(InputReader input)
        {
            bool click = input.PadClick, alt = input.PadAlt;
            Cursor.visible = !input.UsingPad;
            if (!input.UsingPad) { padPrevClick = click; padPrevAlt = alt; return; }
            float dt = Time.unscaledDeltaTime;
            if (!padPlaced) { padCursor = new Vector2(Screen.width * 0.5f, Screen.height * 0.45f); padPlaced = true; }

            // Pointer: gentle near the middle of the stick for fine aiming, quick at the edge.
            Vector2 s = input.PadPoint;
            float m = s.magnitude;
            s = m < 0.15f ? Vector2.zero : s / m * Mathf.Pow(Mathf.Min(1f, (m - 0.15f) / 0.85f), 1.8f);
            padCursor += new Vector2(s.x, -s.y) * 1300f * (Screen.height / 1080f) * dt;
            padCursor.x = Mathf.Clamp(padCursor.x, 0f, Screen.width);
            padCursor.y = Mathf.Clamp(padCursor.y, 0f, Screen.height);

            Vector2 l = input.PadLook;
            if (l.sqrMagnitude > 0.02f)
            {
                yaw += l.x * 110f * dt;
                pitch = Mathf.Clamp(pitch - l.y * 70f * dt, -5f, 75f);
            }
            dist = Mathf.Clamp(dist + (input.Brake - input.Throttle) * 5f * dt, 2.5f, 12f);
            if (input.PadCentrePressed) { pan = Vector3.zero; dist = 6.5f; }
            if (input.MenuLeftPressed) Undo();
            if (input.MenuRightPressed) Redo();
            if (input.PadCancelPressed)
            {
                if (Placing != null || selPart != null || selSlot != null) { picked = null; dragging = null; selPart = null; selSlot = null; workingKey = null; }
                else { Close(test: false); return; }
            }
            PadButton(click, padPrevClick, 0);
            PadButton(alt, padPrevAlt, 1);
            padPrevClick = click; padPrevAlt = alt;
        }

        /// <summary>
        /// A press on a part of the vehicle starts turning its nuts right here (A: off, X: on) and the release stops
        /// it. Everything else (panels, the bin, fitting a picked part) goes through the GUI like a mouse click.
        /// </summary>
        void PadButton(bool down, bool wasDown, int button)
        {
            if (down == wasDown) return;
            if (down && Placing == null && !OverPanels(padCursor))
            {
                var part = PartUnder(Camera.main, padCursor);
                if (part != null)
                {
                    selPart = part; selSlot = null;
                    workingKey = Key(part);
                    workDir = button == 0 ? -1 : 1;
                    padWorking = button;
                    return;
                }
            }
            if (!down && padWorking == button) { workingKey = null; padWorking = -1; return; }
            padQueue.Enqueue((down ? EventType.MouseDown : EventType.MouseUp, button));
        }

        int padWorking = -1;

        /// <summary>
        /// Play one queued controller click through the GUI as if it were the mouse. One a frame, so a press and
        /// its release never land in the same pass (the GUI matches them up by order).
        /// </summary>
        void PadEvents()
        {
            if (Event.current.type != EventType.Repaint || padQueue.Count == 0) return;
            var real = Event.current;
            var (type, button) = padQueue.Dequeue();
            Event.current = new Event { type = type, button = button, mousePosition = padCursor, clickCount = 1 };
            DrawOpen();
            Event.current = real;
        }

        void DrawPadPointer()
        {
            if (!OnPad || Event.current.type != EventType.Repaint) return;
            var c = GUI.color;
            GUI.color = new Color(1f, 0.85f, 0.3f, 0.9f);
            GUI.DrawTexture(new Rect(padCursor.x - 14f, padCursor.y - 14f, 28f, 28f), Glow);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(padCursor.x - 3f, padCursor.y - 3f, 6f, 6f), Texture2D.whiteTexture);
            GUI.color = c;
        }
    }
}
