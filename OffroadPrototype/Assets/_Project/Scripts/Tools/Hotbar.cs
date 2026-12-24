using System.Collections.Generic;
using Offroad.Garage;
using Offroad.Player;
using Offroad.UI;
using UnityEngine;

namespace Offroad.Tools
{
    public enum Tool : byte { Hands, Wrench, Shovel, Axe, Pickaxe, Torch, ComeAlong }

    /// <summary>
    /// Six slots along the bottom of the screen while you're on foot, tools only: what you dig up, cut down and
    /// strip off stays a real thing in the world. Number keys pick one (Y / X on a controller steps through them),
    /// and looking at a job and holding the button takes out the right tool by itself if you have it.
    ///
    /// The sandbox gives you all six. The game starts you with your hands and a wrench; the rest you find or make.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class Hotbar : MonoBehaviour
    {
        public const int Count = 7;
        public static Hotbar Instance { get; private set; }
        static readonly bool[] owned = { true, false, false, false, false, false, false };

        public Tool Current { get; private set; }
        /// <summary>Working with it right now (it swings).</summary>
        public bool Working;
        float shownAt = -10f;

        public static string NameOf(Tool t) => t == Tool.Torch ? "Cutting torch" : t == Tool.ComeAlong ? "Come-along" : t.ToString();
        public static bool Has(Tool t) => owned[(int)t];

        /// <summary>You have this tool now.</summary>
        public static void Give(Tool t, bool quiet = false)
        {
            if (Has(t)) return;
            owned[(int)t] = true;
            if (!quiet) Notice.Show($"You've got the {NameOf(t).ToLowerInvariant()} ({(int)t + 1})");
            if (Instance != null && !quiet) Instance.Pick(t);
        }

        /// <summary>Bare hands (the game: the wrench is in the toolbox in the garage), or everything (the sandbox).</summary>
        public static void Reset(bool everything) { for (int i = 0; i < Count; i++) owned[i] = everything || i < 1; if (Instance != null) Instance.Current = Tool.Hands; }

        /// <summary>The tools you have, one bit each (for saving).</summary>
        public static int OwnedBits { get { int b = 0; for (int i = 0; i < Count; i++) if (owned[i]) b |= 1 << i; return b; } set { for (int i = 0; i < Count; i++) owned[i] = i == 0 || (value & 1 << i) != 0; } }

        public static void EnsureExists()
        {
            if (Instance == null) Instance = new GameObject("Hotbar").AddComponent<Hotbar>();
            Reset(!VehicleSwitcher.ScratchStart);
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public void Pick(Tool t)
        {
            if (!Has(t)) { Notice.Show($"You don't have {(t == Tool.Axe ? "an" : "a")} {NameOf(t).ToLowerInvariant()} yet"); return; }
            if (t != Current) Offroad.Audio.Sfx.At("pickup", transform.position, 0.35f, 1.2f);
            Current = t;
            shownAt = Time.unscaledTime;
        }

        static OnFootPlayer Me
        {
            get
            {
                var sw = VehicleSwitcher.Instance;
                return sw != null && sw.OnFoot && sw.player != null && sw.player.gameObject.activeInHierarchy ? sw.player : null;
            }
        }

        void Update()
        {
            var me = Me;
            var input = InputReader.Instance;
            if (me == null || input == null || GarageBuilder.Open || VehicleSwitcher.Busy) return;
            transform.position = me.transform.position;
            int n = input.ToolNumber;
            if (n >= 0 && n < Count) Pick((Tool)n);
            else if (input.NextToolPressed && !Offroad.Salvage.SalvageHands.HoldingSomething)
                for (int i = 1; i < Count; i++)
                {
                    var t = (Tool)(((int)Current + i) % Count);
                    if (Has(t)) { Pick(t); break; }
                }
        }

        // ------------------------------------------------------------ in your hand

        GameObject held; Tool heldIs = Tool.Hands;
        float swing;

        void LateUpdate()
        {
            PartIcons.Warm(Camera.main, 1);
            var me = Me;
            bool show = me != null && Current != Tool.Hands && !Offroad.Salvage.SalvageHands.HoldingSomething && !GarageBuilder.Open && !Offroad.Crafting.Workbench.IsOpen;
            if (held != null && (!show || heldIs != Current)) { Destroy(held); held = null; }
            if (!show) return;
            if (held == null)
            {
                held = ToolLooks.Make(Current);
                foreach (var c in held.GetComponentsInChildren<Collider>()) Destroy(c);
                heldIs = Current;
            }
            // In the right hand, swung from it: back slowly, through fast.
            Transform body = me.transform;
            Vector3 grip = me.Look is WorkerLook w && w.RightHand != null ? w.RightHand.position : body.TransformPoint(new Vector3(0.3f, 1f, 0.2f));
            swing = Working ? (swing + Time.deltaTime / SwingSeconds) % 1f : Mathf.MoveTowards(swing, 0f, Time.deltaTime * 3f);
            float a = swing < 0.65f ? Mathf.SmoothStep(0f, -70f, swing / 0.65f) : Mathf.Lerp(-70f, 45f, (swing - 0.65f) / 0.35f);
            if (!Working) a = -10f;
            if (Current == Tool.Torch || Current == Tool.Wrench) a = Working ? 6f * Mathf.Sin(Time.time * 9f) : 20f;
            if (Current == Tool.Shovel) a = Working ? 70f + 25f * Mathf.Sin(swing * Mathf.PI * 2f) : 10f;
            held.transform.SetPositionAndRotation(grip, body.rotation * Quaternion.Euler(a, 0f, 0f));
        }

        public const float SwingSeconds = 0.62f;

        // ------------------------------------------------------------ on the screen

        static GUIStyle name, number, small;

        void OnGUI()
        {
            if (Me == null || GarageBuilder.Open || Offroad.Crafting.Workbench.IsOpen) return;
            Ui.Begin();
            if (name == null)
            {
                name = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                number = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft };
                small = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            }
            const float size = 62f, gap = 6f;
            float x = (Ui.W - Count * size - (Count - 1) * gap) * 0.5f, y = Ui.H - size - 14f;
            for (int i = 0; i < Count; i++)
            {
                var t = (Tool)i;
                bool have = Has(t), on = t == Current;
                var r = new Rect(x + i * (size + gap), on ? y - 6f : y, size, size);
                Box(r, new Color(0.06f, 0.07f, 0.08f, have ? 0.72f : 0.38f));
                if (on) Frame(r, new Color(1f, 0.72f, 0.2f), 3f); else Frame(r, new Color(1f, 1f, 1f, have ? 0.25f : 0.1f), 1f);
                var pic = have ? PartIcons.Get("tool." + i) : null;
                // (The wrench is so small it needs a closer look.)
                float crop = t == Tool.Wrench ? 0.24f : 0f;
                if (pic != null) GUI.DrawTextureWithTexCoords(new Rect(r.x + 5f, r.y + 5f, size - 10f, size - 10f), pic, new Rect(crop, crop, 1f - 2f * crop, 1f - 2f * crop));
                else if (!have) { small.normal.textColor = new Color(1f, 1f, 1f, 0.35f); GUI.Label(r, NameOf(t), small); }
                number.normal.textColor = new Color(1f, 1f, 1f, have ? 0.9f : 0.35f);
                if (InputReader.Instance == null || !InputReader.Instance.UsingPad) GUI.Label(new Rect(r.x + 5f, r.y + 2f, 20f, 16f), (i + 1).ToString(), number);
            }
            float left = 2.2f - (Time.unscaledTime - shownAt);
            if (left <= 0f) return;
            name.normal.textColor = new Color(1f, 1f, 1f, Mathf.Clamp01(left));
            GUI.Label(new Rect(Ui.W * 0.5f - 150f, y - 34f, 300f, 22f), NameOf(Current), name);
        }

        static void Box(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }

        static void Frame(Rect r, Color c, float w)
        {
            Box(new Rect(r.x, r.y, r.width, w), c); Box(new Rect(r.x, r.yMax - w, r.width, w), c);
            Box(new Rect(r.x, r.y + w, w, r.height - 2f * w), c); Box(new Rect(r.xMax - w, r.y + w, w, r.height - 2f * w), c);
        }
    }
}
