using System.Collections.Generic;
using Offroad.Crafting;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.UI
{
    /// <summary>
    /// A small strip in the bottom-left corner: an icon and the kilograms of each material in store (only the ones
    /// you have). A number that just went up or down flashes for a moment. Icons are drawn in code.
    /// </summary>
    public class MaterialHud : MonoBehaviour
    {
        public static MaterialHud Instance { get; private set; }
        static readonly Dictionary<MatKind, Texture2D> icons = new Dictionary<MatKind, Texture2D>();
        readonly Dictionary<MatKind, (float kg, float at)> seen = new Dictionary<MatKind, (float, float)>();
        GUIStyle num;
        Texture2D white;

        public static void EnsureExists()
        {
            if (Instance != null) return;
            Instance = new GameObject("Material HUD").AddComponent<MaterialHud>();
            DontDestroyOnLoad(Instance.gameObject);
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (GarageBuilder.Open || Workbench.IsOpen || VehicleSwitcher.Busy || Offroad.Saving.SaveGame.Asking) return;
            Ui.Begin();
            num ??= new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Overflow };
            if (white == null) { white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); }

            const float h = 30f, icon = 22f, gap = 4f;
            float x = 12f, y = Ui.H - h - 12f;
            foreach (MatKind m in System.Enum.GetValues(typeof(MatKind)))
            {
                float kg = MaterialStock.Kg(m);
                if (!seen.TryGetValue(m, out var s)) s = (kg, -10f);
                if (Mathf.Abs(kg - s.kg) >= 0.5f) s = (kg, Time.unscaledTime);
                seen[m] = s;
                if (kg < 0.5f) continue;
                string text = kg >= 1000f ? $"{kg / 1000f:0.0} t" : $"{kg:0}";
                float w = icon + 8f + num.CalcSize(new GUIContent(text)).x + 8f;
                var r = new Rect(x, y, w, h);
                GUI.color = new Color(0.06f, 0.07f, 0.08f, 0.62f);
                GUI.DrawTexture(r, white);
                float flash = Mathf.Clamp01(1.5f - (Time.unscaledTime - s.at));
                if (flash > 0f) { GUI.color = new Color(1f, 0.75f, 0.25f, flash * 0.8f); GUI.DrawTexture(new Rect(r.x, r.yMax - 2f, r.width, 2f), white); }
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(r.x + 4f, r.y + (h - icon) * 0.5f, icon, icon), Icon(m));
                num.normal.textColor = Color.Lerp(new Color(0.95f, 0.93f, 0.88f), new Color(1f, 0.8f, 0.35f), flash);
                GUI.Label(new Rect(r.x + icon + 8f, r.y, w, h), text, num);
                // The name shows when you point at it.
                if (r.Contains(Event.current.mousePosition)) GUI.Label(new Rect(r.x, r.y - 20f, 160f, 20f), MaterialStock.Name(m) + " (kg)", num);
                x += w + gap;
            }
            // Welding rods: how many are left (a part-used one counts), flashing when it changes.
            {
                int n = Mathf.CeilToInt(WeldRods.Rods - 0.001f);
                if (n != rodsSeen) { rodsSeen = n; rodsAt = Time.unscaledTime; }
                string text = n.ToString();
                float w = icon + 8f + num.CalcSize(new GUIContent(text)).x + 8f;
                var r = new Rect(x, y, w, h);
                GUI.color = new Color(0.06f, 0.07f, 0.08f, 0.62f);
                GUI.DrawTexture(r, white);
                float flash = Mathf.Clamp01(1.5f - (Time.unscaledTime - rodsAt));
                if (flash > 0f) { GUI.color = new Color(1f, 0.75f, 0.25f, flash * 0.8f); GUI.DrawTexture(new Rect(r.x, r.yMax - 2f, r.width, 2f), white); }
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(r.x + 4f, r.y + (h - icon) * 0.5f, icon, icon), RodIcon());
                num.normal.textColor = n == 0 ? new Color(1f, 0.45f, 0.35f) : Color.Lerp(new Color(0.95f, 0.93f, 0.88f), new Color(1f, 0.8f, 0.35f), flash);
                GUI.Label(new Rect(r.x + icon + 8f, r.y, w, h), text, num);
                if (r.Contains(Event.current.mousePosition)) GUI.Label(new Rect(r.x, r.y - 20f, 220f, 20f), "Welding rods (one welds 4 joints)", num);
            }
            GUI.color = Color.white;
            StillNeedsCard();
        }

        int rodsSeen = -1;
        float rodsAt = -10f;
        static Texture2D rodIcon;

        /// <summary>Three welding rods side by side: grey wire with a yellow flux coat and a bare end.</summary>
        static Texture2D RodIcon()
        {
            if (rodIcon != null) return rodIcon;
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                    Color c = Color.clear;
                    for (int k = -1; k <= 1; k++)
                    {
                        // A thin stick on a slant.
                        float along = (u + v) * 0.7071f, across = (u - v) * 0.7071f - k * 0.3f;
                        float d = Mathf.Min(0.09f - Mathf.Abs(across), 0.85f - Mathf.Abs(along));
                        if (d <= -0.05f) continue;
                        var col = along > 0.55f ? new Color(0.6f, 0.62f, 0.65f) : new Color(0.93f, 0.74f, 0.25f) * (0.85f + 0.15f * Mathf.Sign(across));
                        c = A(col, Edge(d));
                    }
                    px[y * S + x] = c;
                }
            rodIcon = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "Icon rods", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            rodIcon.SetPixels(px); rodIcon.Apply(false, true);
            return rodIcon;
        }

        float stillAt = -1f;
        string still, where;

        /// <summary>
        /// Building by hand, once the first-steps card is behind you: a small card at the top right saying what the
        /// build in the garage still needs to drive (from the same guide the drawing screen reads).
        /// </summary>
        void StillNeedsCard()
        {
            if (!Offroad.Salvage.SalvageHands.AtABuild || FirstSteps.Instance != null && FirstSteps.Instance.Now != FirstSteps.Step.Done) return;
            if (Time.unscaledTime - stillAt > 0.5f)
            {
                stillAt = Time.unscaledTime; still = null; where = null;
                var bp = Offroad.Building.BuildGuide.MainBuild();
                if (bp != null)
                {
                    still = Offroad.Building.BuildGuide.StillNeeds(bp);
                    var me = Offroad.Player.VehicleSwitcher.Instance;
                    Vector3 near = me != null && me.OnFoot ? me.transform.position : Offroad.Vehicle.Parts.StarterTrucks.StandSpot;
                    where = Offroad.Building.PartSources.Where(Offroad.Building.BuildGuide.Next(bp), bp, near);
                    where ??= Offroad.Building.BuildGuide.Advice(bp);
                }
            }
            if (still == null) return;
            var r = new Rect(Ui.W - 352f, 40f, 340f, where != null ? 90f : 46f);
            GUI.color = new Color(0.06f, 0.07f, 0.08f, 0.72f);
            GUI.DrawTexture(r, white);
            GUI.color = Color.white;
            num.wordWrap = true;
            num.normal.textColor = still.StartsWith("Ready") ? new Color(0.55f, 0.95f, 0.55f) : new Color(1f, 0.85f, 0.45f);
            GUI.Label(new Rect(r.x + 10f, r.y + 2f, r.width - 16f, 44f), still, num);
            if (where != null) { num.normal.textColor = new Color(0.85f, 0.88f, 0.9f); GUI.Label(new Rect(r.x + 10f, r.y + 44f, r.width - 16f, 44f), where, num); }
            num.wordWrap = false;
        }

        // ---------------------------------------------------------------- icons

        const int S = 32;

        public static Texture2D Icon(MatKind m)
        {
            if (icons.TryGetValue(m, out var t) && t != null) return t;
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                    px[y * S + x] = Pixel(m, (x + 0.5f) / S * 2f - 1f, (y + 0.5f) / S * 2f - 1f, x, y);
            t = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "Icon " + m, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels(px); t.Apply(false, true);
            icons[m] = t;
            return t;
        }

        static float Hash(int x, int y, int s) { uint h = (uint)(x * 73856093 ^ y * 19349663 ^ s * 83492791); h = (h ^ (h >> 13)) * 1274126177u; return (h & 0xFFFF) / 65535f; }
        static Color A(Color c, float a) { c.a = Mathf.Clamp01(a); return c; }
        static float Edge(float d) => Mathf.Clamp01(d * S * 0.5f);   // soft edge: d is distance inside, in -1..1 units

        /// <summary>One pixel of a material's icon; (u, v) run -1..1 with v up.</summary>
        static Color Pixel(MatKind m, float u, float v, int x, int y)
        {
            float n = Hash(x, y, (int)m);
            switch (m)
            {
                case MatKind.Steel:
                {   // an I-beam end-on: two flanges and a web
                    float flange = Mathf.Min(0.8f - Mathf.Abs(u), Mathf.Min(0.8f - Mathf.Abs(v), Mathf.Abs(v) - 0.55f));
                    float web = Mathf.Min(0.16f - Mathf.Abs(u), 0.8f - Mathf.Abs(v));
                    float a = Edge(Mathf.Max(flange, web));
                    return A(Color.Lerp(new Color(0.55f, 0.57f, 0.6f), new Color(0.8f, 0.82f, 0.85f), (v + 1f) * 0.5f), a);
                }
                case MatKind.Aluminium:
                {   // a light bar
                    float d = Mathf.Min(0.85f - Mathf.Abs(u), 0.3f - Mathf.Abs(v));
                    return A(Color.Lerp(new Color(0.75f, 0.77f, 0.8f), Color.white, (v + 0.3f) * 1.3f), Edge(d));
                }
                case MatKind.Timber:
                {   // two sawn planks with grain
                    float d = Mathf.Max(Mathf.Min(0.85f - Mathf.Abs(u), Mathf.Min(0.75f - v, v - 0.08f)), Mathf.Min(0.85f - Mathf.Abs(u), Mathf.Min(-0.08f - v, v + 0.75f)));
                    float grain = 0.85f + 0.15f * Mathf.Sin(v * 40f + Mathf.Sin(u * 6f) * 2f);
                    return A(new Color(0.72f, 0.52f, 0.3f) * grain, Edge(d));
                }
                case MatKind.Logs:
                {   // a log end with rings and bark
                    float r = Mathf.Sqrt(u * u + v * v);
                    var c = r > 0.68f ? new Color(0.36f, 0.24f, 0.14f) : new Color(0.78f, 0.6f, 0.38f) * (0.88f + 0.12f * Mathf.Sin(r * 34f));
                    return A(c, Edge(0.85f - r));
                }
                case MatKind.Rock:
                {   // a lumpy grey stone
                    float ang = Mathf.Atan2(v, u);
                    float r = Mathf.Sqrt(u * u + (v + 0.1f) * (v + 0.1f)) * (1f + 0.12f * Mathf.Sin(ang * 3f) + 0.06f * Mathf.Sin(ang * 7f));
                    return A(Color.Lerp(new Color(0.42f, 0.42f, 0.44f), new Color(0.68f, 0.67f, 0.66f), (v + 1f) * 0.5f) * (0.9f + 0.1f * n), Edge(0.8f - r));
                }
                case MatKind.Gravel:
                {   // a heap of small stones
                    float heap = -0.75f + 1.3f * (1f - u * u) - v;
                    float stone = Hash(x / 4, y / 4, 7);
                    return A(new Color(0.55f, 0.53f, 0.5f) * (0.75f + 0.35f * stone), Edge(heap));
                }
                case MatKind.Sand:
                case MatKind.Dirt:
                {   // a heap
                    float heap = -0.75f + 1.3f * (1f - u * u) - v;
                    var c = m == MatKind.Sand ? new Color(0.86f, 0.75f, 0.52f) : new Color(0.5f, 0.36f, 0.22f);
                    return A(c * (0.9f + 0.1f * n) * (0.85f + 0.15f * (v + 1f)), Edge(heap));
                }
                case MatKind.Rubber:
                {   // a tyre
                    float r = Mathf.Sqrt(u * u + v * v);
                    var c = r < 0.38f ? new Color(0.55f, 0.55f, 0.57f) : new Color(0.12f, 0.12f, 0.12f);
                    return A(c, Edge(Mathf.Min(0.85f - r, r - 0.2f)));
                }
                case MatKind.Copper:
                {   // a coil of wire
                    float r = Mathf.Sqrt(u * u + v * v);
                    float wire = 0.5f + 0.5f * Mathf.Sin(r * 30f);
                    return A(Color.Lerp(new Color(0.62f, 0.3f, 0.14f), new Color(0.95f, 0.6f, 0.35f), wire), Edge(Mathf.Min(0.82f - r, r - 0.3f)));
                }
                default:
                {   // plastic: a rounded blue tub
                    float d = Mathf.Min(0.7f - Mathf.Abs(u) - Mathf.Max(0f, v) * 0.15f, 0.65f - Mathf.Abs(v));
                    return A(new Color(0.25f, 0.5f, 0.8f) * (0.85f + 0.15f * (v + 1f) * 0.5f), Edge(d));
                }
            }
        }
    }
}
