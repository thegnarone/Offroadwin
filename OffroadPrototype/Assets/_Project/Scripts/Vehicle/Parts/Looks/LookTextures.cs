using UnityEngine;

namespace Offroad.Vehicle.Parts.Looks
{
    /// <summary>
    /// Pictures drawn by code when the game starts (no image files): weathered side grain for sawn timber with
    /// a couple of knots, its bump, and end grain with growth rings, a drying crack and saw marks. They repeat
    /// seamlessly, so a long beam is one texture laid end to end.
    /// </summary>
    public static class LookTextures
    {
        static Texture2D grain, grainBump, endGrain;

        const int GW = 128, GH = 512;   // across the grain, along it

        /// <summary>Side grain: 128 pixels round a beam (0.5 m), 512 along it (2 m).</summary>
        public static Texture2D Grain { get { if (grain == null) MakeGrain(); return grain; } }
        public static Texture2D GrainBump { get { if (grainBump == null) MakeGrain(); return grainBump; } }
        public static Texture2D EndGrain { get { if (endGrain == null) MakeEnd(); return endGrain; } }

        static Texture2D grime;
        /// <summary>
        /// Soft grime for parts: mostly near white (the part's own colour shows), with gentle dirty patches, fine
        /// speckle and a few darker smudges. Repeats seamlessly.
        /// </summary>
        public static Texture2D Grime
        {
            get
            {
                if (grime != null) return grime;
                const int S = 256;
                var px = new Color[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float u = x / (float)S, v = y / (float)S;
                        float patches = Smooth(0.5f, 0.9f, Noise(u, v, 4, 4, 81) * 0.65f + Noise(u, v, 9, 9, 82) * 0.35f);
                        float smudge = Smooth(0.78f, 0.95f, Noise(u, v, 14, 14, 83));
                        float speck = Noise(u, v, 96, 96, 84);
                        float k = 1f - patches * 0.14f - smudge * 0.14f - (speck - 0.5f) * 0.08f;
                        // Dirt is a warm brown, not grey.
                        px[y * S + x] = new Color(k, k * 0.97f + 0.02f * (1f - k), k * 0.92f + 0.03f * (1f - k), 1f);
                    }
                grime = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = "Part grime", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
                grime.SetPixels(px); grime.Apply(true, true);
                return grime;
            }
        }

        internal static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        /// <summary>Value noise that wraps round at whole numbers of cells: (u, v) in 0..1, cells across and down.</summary>
        internal static float Noise(float u, float v, int cu, int cv, int seed)
        {
            float x = u * cu, y = v * cv;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Cell(x0, y0, cu, cv, seed), b = Cell(x0 + 1, y0, cu, cv, seed), c = Cell(x0, y0 + 1, cu, cv, seed), d = Cell(x0 + 1, y0 + 1, cu, cv, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }
        static float Cell(int x, int y, int cu, int cv, int seed) => LookKit.Rand(seed, ((x % cu + cu) % cu) * 7919 + ((y % cv + cv) % cv));

        static float Height(float u, float v, out float late, out float knotDark)
        {
            const float TAU = Mathf.PI * 2f;
            // Bends in the grain: sums of waves with whole-number frequencies, so it wraps.
            float warp = 0.55f * Mathf.Sin(TAU * (u + 2f * v) + 1.3f) + 0.35f * Mathf.Sin(TAU * (2f * u - 3f * v) + 0.4f)
                       + 0.2f * Mathf.Sin(TAU * (3f * u + 5f * v) + 2.1f) + 0.9f * Noise(u, v, 4, 6, 7);
            float f = u * 36f + warp * 0.45f;
            // Knots: the grain swirls round them.
            knotDark = 0f;
            Vector2[] knots = { new Vector2(0.3f, 0.22f), new Vector2(0.78f, 0.68f) };
            foreach (var k in knots)
            {
                float du = Mathf.Repeat(u - k.x + 0.5f, 1f) - 0.5f, dv = (Mathf.Repeat(v - k.y + 0.5f, 1f) - 0.5f) * 0.28f;
                float d2 = du * du + dv * dv;
                f += 0.012f / (d2 * 250f + 0.012f) * Mathf.Sign(du);
                knotDark = Mathf.Max(knotDark, Smooth(0.0005f, 0.0001f, d2));
            }
            float ring = f - Mathf.Floor(f);
            late = Smooth(0.62f, 0.86f, ring) * (1f - Smooth(0.9f, 1f, ring));
            float fibre = Noise(u, v, 96, 6, 3) * 0.6f + Noise(u, v, 48, 3, 5) * 0.4f;
            return late * 0.5f + fibre * 0.5f;
        }

        static void MakeGrain()
        {
            var col = new Color[GW * GH];
            var hgt = new float[GW * GH];
            var early = new Color(0.6f, 0.49f, 0.35f); var lateC = new Color(0.47f, 0.36f, 0.24f);
            var grey = new Color(0.55f, 0.51f, 0.46f); var dirt = new Color(0.3f, 0.24f, 0.18f);
            for (int y = 0; y < GH; y++)
                for (int x = 0; x < GW; x++)
                {
                    float u = x / (float)GW, v = y / (float)GH;
                    float h = Height(u, v, out float late, out float knot);
                    Color c = Color.Lerp(early, lateC, late * 0.75f);
                    c *= 0.9f + 0.2f * Noise(u, v, 64, 4, 11);
                    // Weathering: silvered patches and grime in streaks.
                    float weather = Smooth(0.45f, 0.85f, Noise(u, v, 3, 5, 21));
                    c = Color.Lerp(c, grey * (0.9f + 0.2f * late), weather * 0.45f);
                    float grime = Smooth(0.55f, 0.95f, Noise(u, v, 8, 12, 31)) * 0.5f + Smooth(0.7f, 1f, Noise(u, v, 24, 40, 41)) * 0.3f;
                    c = Color.Lerp(c, dirt, grime * 0.55f);
                    c = Color.Lerp(c, new Color(0.22f, 0.14f, 0.08f), knot);
                    c.a = 1f;
                    col[y * GW + x] = c;
                    hgt[y * GW + x] = h - knot * 0.5f;
                }
            grain = new Texture2D(GW, GH, TextureFormat.RGBA32, true, false) { name = "Timber grain", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            grain.SetPixels(col); grain.Apply(true, true);
            grainBump = NormalFrom(hgt, GW, GH, 1.4f, "Timber grain bump");
        }

        static Texture2D NormalFrom(float[] h, int w, int hgt, float strength, string name)
        {
            var px = new Color[w * hgt];
            for (int y = 0; y < hgt; y++)
                for (int x = 0; x < w; x++)
                {
                    float l = h[y * w + (x + w - 1) % w], r = h[y * w + (x + 1) % w];
                    float d = h[((y + hgt - 1) % hgt) * w + x], u = h[((y + 1) % hgt) * w + x];
                    var n = new Vector3((l - r) * strength, (d - u) * strength * 0.5f, 1f).normalized;
                    px[y * w + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, 1f, 1f);
                }
            var t = new Texture2D(w, hgt, TextureFormat.RGBA32, true, true) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            t.SetPixels(px); t.Apply(true, true);
            return t;
        }

        static void MakeEnd()
        {
            const int S = 128;
            var col = new Color[S * S];
            var early = new Color(0.52f, 0.42f, 0.3f); var lateC = new Color(0.38f, 0.28f, 0.18f);
            Vector2 pith = new Vector2(0.78f, 0.18f);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S, v = y / (float)S;
                    Vector2 d = new Vector2(u, v) - pith;
                    float ang = Mathf.Atan2(d.y, d.x);
                    float r = d.magnitude * (1f + 0.04f * Mathf.Sin(ang * 5f + 0.7f) + 0.03f * Mathf.Sin(ang * 9f + 2f));
                    float f = r * 22f + Noise(u, v, 8, 8, 51) * 0.6f;
                    float ring = f - Mathf.Floor(f);
                    float late = Smooth(0.6f, 0.85f, ring) * (1f - Smooth(0.9f, 1f, ring));
                    Color c = Color.Lerp(early, lateC, late * 0.8f);
                    // Saw marks across it, a drying crack from the heart, grime round the edge.
                    c *= 0.93f + 0.07f * Mathf.Sin((u * 0.6f + v) * 140f);
                    float crack = Smooth(0.03f, 0.0f, Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, 145f)) * Mathf.Deg2Rad * r * 8f) * Smooth(0.05f, 0.15f, r) * (1f - Smooth(0.45f, 0.7f, r));
                    c = Color.Lerp(c, new Color(0.12f, 0.08f, 0.05f), crack);
                    float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    c = Color.Lerp(c, new Color(0.3f, 0.23f, 0.16f), Smooth(0.12f, 0f, edge) * 0.6f);
                    c *= 0.92f + 0.16f * Noise(u, v, 16, 16, 61);
                    c.a = 1f;
                    col[y * S + x] = c;
                }
            endGrain = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = "End grain", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            endGrain.SetPixels(col); endGrain.Apply(true, true);
        }

        /// <summary>A worn material wearing one of these pictures. `tile` is how many pictures per metre (u, v).</summary>
        public static Material Wearing(string name, Texture2D albedo, Texture2D bump, Vector2 tile, float smooth, float bumpScale)
        {
            var m = Offroad.World.Surfaces.Worn(name, Color.white, smooth, 0f, Offroad.World.Surfaces.Bump.Grime, bumpScale);
            if (m.HasProperty("_BaseColorMap"))
            {
                m.SetTexture("_BaseColorMap", albedo);
                m.SetTextureScale("_BaseColorMap", tile);
            }
            if (m.HasProperty("_MainTex")) { m.mainTexture = albedo; m.mainTextureScale = tile; }
            if (bump != null && m.HasProperty("_NormalMap")) m.SetTexture("_NormalMap", bump);
            return m;
        }
    }
}
