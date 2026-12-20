using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Vehicle.Parts.Looks
{
    /// <summary>
    /// How worn a part looks follows its condition. Painted panels fade, then the paint wears through to grey primer,
    /// then to rust; bare steel goes from a little surface rust to scabby brown. Timber, rubber, glass and lamps are
    /// left alone. Each material gets one of five wear steps, made once and shared by every part at that step.
    /// </summary>
    public static class Weathering
    {
        public const int Steps = 5;
        // Colours
        static readonly Color Primer = new Color(0.50f, 0.49f, 0.46f);
        static readonly Color RustLight = new Color(0.46f, 0.23f, 0.10f);
        static readonly Color RustDark = new Color(0.22f, 0.11f, 0.06f);

        // Keyed by material name (paint by its colour too: each vehicle makes its own paint material, often the same colour).
        static readonly Dictionary<string, Material[]> made = new Dictionary<string, Material[]>();
        static readonly HashSet<Material> ours = new HashSet<Material>();

        /// <summary>Which of the five wear steps a condition (1 = like new, 0 = scrap) falls in.</summary>
        public static int Step(float condition) => Mathf.Clamp(Mathf.FloorToInt((1f - Mathf.Clamp01(condition)) * Steps), 0, Steps - 1);

        /// <summary>Swap every paint and bare-steel material under `part` for its worn version at this condition.</summary>
        public static void Apply(GameObject part, float condition)
        {
            if (part == null) return;
            int step = Step(condition);
            foreach (var r in part.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var w = Worn(mats[i], step);
                    if (w != mats[i]) { mats[i] = w; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        enum Kind { None, Paint, Steel }

        static Kind KindOf(Material m)
        {
            if (m == null || !m.HasProperty("_BaseColorMap") || !m.HasProperty("_MetallicRemapMax")) return Kind.None;
            string n = m.name;
            if (n.StartsWith("TruckPaint") || n.StartsWith("Part engine")) return Kind.Paint;
            if (n.Contains("timber") || n.Contains("Timber") || n.Contains("grain") || n.Contains("rubber") || n.Contains("tread")
                || n.Contains("sidewall") || n.Contains("hemp") || n.Contains("bark") || n.Contains("seat") || n.Contains("vinyl")
                || n.Contains("tape") || n.Contains("seam") || n.Contains("lamp") || n.Contains("glass") || n.Contains("rust")) return Kind.None;
            return m.GetFloat("_MetallicRemapMax") >= 0.3f ? Kind.Steel : Kind.None;
        }

        /// <summary>The worn version of `m` at this step, or `m` itself when it doesn't weather.</summary>
        public static Material Worn(Material m, int step)
        {
            if (m == null || ours.Contains(m)) return m;
            var kind = KindOf(m);
            if (kind == Kind.None) return m;
            Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
            string key = kind == Kind.Paint ? m.name + ColorUtility.ToHtmlStringRGB(c) : m.name;
            if (!made.TryGetValue(key, out var steps)) made[key] = steps = new Material[Steps];
            var w = steps[step];
            if (w != null) return w;
            w = new Material(m) { name = m.name + " (wear " + step + ")" };
            var tex = Texture(c, kind == Kind.Paint, step, m.name.GetHashCode());
            w.SetTexture("_BaseColorMap", tex);
            w.SetColor("_BaseColor", Color.white);
            // Rust and bare primer are rough: the worse it is, the less it shines.
            float wear = step / (float)(Steps - 1);
            if (w.HasProperty("_SmoothnessRemapMax")) w.SetFloat("_SmoothnessRemapMax", w.GetFloat("_SmoothnessRemapMax") * (1f - 0.55f * wear));
            if (w.HasProperty("_MetallicRemapMax") && kind == Kind.Steel) w.SetFloat("_MetallicRemapMax", w.GetFloat("_MetallicRemapMax") * (1f - 0.6f * wear));
            steps[step] = w; ours.Add(w);
            return w;
        }

        const int S = 128;
        /// <summary>The noise behind the pictures, worked out once (it's the slow part): grime, wear pattern, roughness.</summary>
        static float[] grimeK, wearT, roughN;

        static void Patterns()
        {
            if (grimeK != null) return;
            grimeK = new float[S * S]; wearT = new float[S * S]; roughN = new float[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S, v = y / (float)S;
                    float patches = LookTextures.Smooth(0.5f, 0.9f, LookTextures.Noise(u, v, 4, 4, 81) * 0.65f + LookTextures.Noise(u, v, 9, 9, 82) * 0.35f);
                    float smudge = LookTextures.Smooth(0.78f, 0.95f, LookTextures.Noise(u, v, 14, 14, 83));
                    float speck = LookTextures.Noise(u, v, 64, 64, 84);
                    int i = y * S + x;
                    grimeK[i] = 1f - patches * 0.14f - smudge * 0.14f - (speck - 0.5f) * 0.08f;
                    wearT[i] = LookTextures.Noise(u, v, 5, 5, 901) * 0.6f + LookTextures.Noise(u, v, 13, 13, 902) * 0.28f + LookTextures.Noise(u, v, 41, 41, 903) * 0.12f;
                    roughN[i] = LookTextures.Noise(u, v, 64, 64, 904);
                }
        }

        /// <summary>
        /// The wear picture: the material's own colour with soft grime, and at higher steps patches worn through.
        /// Paint: faded, then primer showing at the patches' edges and rust in their middles. Steel: rust patches
        /// and orange speckle. Repeats seamlessly, like the grime picture it replaces. Only blends colours over the
        /// noise worked out once, so a new one takes a millisecond or two (no hitch when you pick a part up).
        /// </summary>
        static Texture2D Texture(Color c, bool paint, int step, int seed)
        {
            Patterns();
            float wear = step / (float)(Steps - 1);                 // 0 .. 1
            Color faded = paint ? Color.Lerp(c, Color.Lerp(c, new Color(0.62f, 0.6f, 0.56f), 0.45f), wear * 0.6f) : c;
            var px = new Color32[S * S];
            for (int i = 0; i < px.Length; i++)
            {
                float g = grimeK[i], t = wearT[i], rough = roughN[i];
                Color col = faded;
                if (paint)
                {
                    float through = LookTextures.Smooth(1f - wear * 0.42f, 1.02f - wear * 0.42f, t);
                    float rusty = LookTextures.Smooth(1.04f - wear * 0.34f, 1.07f - wear * 0.34f, t);
                    col = Color.Lerp(col, Primer, through);
                    col = Color.Lerp(col, Color.Lerp(RustLight, RustDark, rough), rusty);
                    if (wear > 0.2f && rough > 1f - wear * 0.08f) col = Color.Lerp(col, RustLight, 0.7f);
                }
                else
                {
                    float rusty = LookTextures.Smooth(1.0f - wear * 0.55f, 1.04f - wear * 0.55f, t);
                    col = Color.Lerp(col, Color.Lerp(RustLight, RustDark, rough) * 0.9f, rusty * 0.95f);
                    if (rough > 1f - (0.03f + wear * 0.12f)) col = Color.Lerp(col, RustLight, 0.5f);
                }
                col.r *= g; col.g *= g * 0.97f + 0.02f * (1f - g); col.b *= g * 0.92f + 0.03f * (1f - g); col.a = 1f;
                px[i] = col;
            }
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true, false)
            { name = (paint ? "Paint wear " : "Steel wear ") + step, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
            tex.SetPixels32(px); tex.Apply(true, true);
            return tex;
        }
    }
}
