using Offroad.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Offroad.Player
{
    /// <summary>
    /// "Who are you?": look through the people in <see cref="Outfits"/> on your own player, then keep one.
    /// Comes up by itself on a first game, and from F2 > You any time after. Your pick is kept on this PC and
    /// sent to the other players in co-op.
    /// </summary>
    public class CharacterPicker : MonoBehaviour
    {
        static CharacterPicker instance;
        public static bool IsOpen => instance != null && instance.open;

        bool open, waitingToOpen;
        int index, startedAs;
        ChaseCamera chase;
        GUIStyle title, big, body, hint;

        void Awake()
        {
            instance = this;
            // A first game on this PC: ask, once the start question (if any) is answered.
            if (!Outfits.Chosen && !Outfits.Automated) waitingToOpen = true;
        }

        void OnDestroy() { if (instance == this) instance = null; }

        /// <summary>Open the picker (F2 > You).</summary>
        public static void Open()
        {
            if (instance != null) instance.Show();
        }

        void Show()
        {
            var sw = VehicleSwitcher.Instance;
            if (sw != null && !sw.OnFoot) return;   // only on foot, so you can see yourself
            open = true;
            waitingToOpen = false;
            index = startedAs = Outfits.Mine;
            VehicleSwitcher.Busy = true;
            if (chase == null) chase = FindAnyObjectByType<ChaseCamera>();
            if (chase != null) chase.PanelOpen = true;
        }

        void Close(bool keep)
        {
            if (!keep && index != startedAs) Wear(startedAs);
            if (keep) { Outfits.Mine = index; Outfits.Chosen = true; }
            open = false;
            VehicleSwitcher.Busy = false;
            if (chase != null) chase.PanelOpen = false;
        }

        void Wear(int i)
        {
            index = (i + Outfits.All.Length) % Outfits.All.Length;
            var me = GetComponent<OnFootPlayer>();
            if (me != null) me.SetOutfit(index);
        }

        void Update()
        {
            if (waitingToOpen && Time.timeSinceLevelLoad > 1.5f && !Offroad.Saving.SaveGame.Asking && !VehicleSwitcher.Busy)
            {
                var sw = VehicleSwitcher.Instance;
                if (sw != null && sw.OnFoot) Show();
            }
            if (!open) return;
            var input = InputReader.Instance;
            var kb = Keyboard.current;
            bool left = kb != null && (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) || input != null && input.MenuLeftPressed;
            bool right = kb != null && (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) || input != null && input.MenuRightPressed;
            bool keep = kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) || input != null && input.MenuPickPressed;
            bool back = kb != null && kb.escapeKey.wasPressedThisFrame || input != null && input.PadCancelPressed;
            if (left) Wear(index - 1);
            if (right) Wear(index + 1);
            if (keep) Close(true);
            else if (back) Close(false);
        }

        void OnGUI()
        {
            if (!open) return;
            Ui.Begin();
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.85f, 0.8f, 0.68f) } };
                big = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
                body = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter, wordWrap = true, normal = { textColor = new Color(0.92f, 0.9f, 0.85f) } };
                hint = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.75f, 0.72f, 0.66f) } };
            }
            var o = Outfits.Get(index);
            float w = 560f, h = 190f;
            var r = new Rect((Ui.W - w) * 0.5f, Ui.H - h - 40f, w, h);
            GUI.color = new Color(0.08f, 0.07f, 0.06f, 0.82f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x, r.y + 10f, w, 24f), $"Who are you?   ({index + 1} of {Outfits.All.Length})", title);
            if (GUI.Button(new Rect(r.x + 16f, r.y + 46f, 56f, 56f), "<")) Wear(index - 1);
            if (GUI.Button(new Rect(r.xMax - 72f, r.y + 46f, 56f, 56f), ">")) Wear(index + 1);
            GUI.Label(new Rect(r.x + 80f, r.y + 40f, w - 160f, 44f), o.name, big);
            GUI.Label(new Rect(r.x + 80f, r.y + 84f, w - 160f, 48f), o.blurb, body);
            if (GUI.Button(new Rect(r.x + w * 0.5f - 90f, r.y + 136f, 180f, 34f), "Keep " + o.name)) Close(true);
            GUI.Label(new Rect(r.x, r.yMax + 4f, w, 22f), "Left / right (or the d-pad) to look through.  Enter or A to keep.  Esc or B to go back.", hint);
        }
    }
}
