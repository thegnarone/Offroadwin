using System;
using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>
    /// Every short sound in the game, by name. A recording wins: put files named like "clunk", "clunk_2", ... in
    /// Resources/Sounds and they are used (picked at random). Without a recording the sound is built in code, so
    /// the game is never silent while we gather recordings. Names: clunk, impact, impact_soft, ratchet, clink, thud,
    /// pickup, step_hard, step_dirt, step_grass, step_gravel, step_mud, step_sand, step_snow, bird.
    /// </summary>
    public static class SoundBank
    {
        const int Rate = 44100;
        static readonly Dictionary<string, AudioClip[]> cache = new Dictionary<string, AudioClip[]>();

        /// <summary>All the variants of a sound (at least one).</summary>
        public static AudioClip[] Get(string name)
        {
            if (cache.TryGetValue(name, out var found)) return found;
            var list = new List<AudioClip>();
            // Licensed recordings first (kept on this PC only, not in the code repository), then the free ones.
            foreach (var folder in new[] { "SoundsRec/Sfx", "Sounds" })
            {
                foreach (var c in Resources.LoadAll<AudioClip>(folder))
                {
                    if (c == null) continue;
                    string n = c.name.ToLowerInvariant();
                    if (n == name || (n.StartsWith(name + "_") && int.TryParse(n.Substring(name.Length + 1), out _))) list.Add(c);
                }
                if (list.Count > 0) break;
            }
            if (list.Count == 0)
                for (int v = 0; v < 4; v++) list.Add(Build(name, (uint)(v * 7919 + name.GetHashCode())));
            var arr = list.ToArray();
            cache[name] = arr;
            return arr;
        }

        /// <summary>True if there is a recording of this sound (otherwise <see cref="Get"/> would build one in code).</summary>
        public static bool Has(string name) => Recorded(name);

        /// <summary>A random variant.</summary>
        public static AudioClip Pick(string name)
        {
            var a = Get(name);
            return a[UnityEngine.Random.Range(0, a.Length)];
        }

        /// <summary>True if this sound comes from a recording rather than code.</summary>
        public static bool Recorded(string name) => Get(name).Length > 0 && !Get(name)[0].name.StartsWith("coded ");

        // ------------------------------------------------------------------ coded sounds

        static AudioClip Clip(string name, float secs, Func<int, float, float> sample)
        {
            int n = Mathf.Max(1, (int)(secs * Rate));
            var data = new float[n];
            float peak = 0.0001f;
            for (int i = 0; i < n; i++) { data[i] = sample(i, i / (float)Rate); peak = Mathf.Max(peak, Mathf.Abs(data[i])); }
            float g = 0.9f / peak;
            // Short fade in and out so nothing clicks.
            for (int i = 0; i < n; i++)
            {
                float fade = Mathf.Min(1f, i / 40f, (n - 1 - i) / 200f);
                data[i] *= g * fade;
            }
            var clip = AudioClip.Create("coded " + name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Env(float t, float decay) => Mathf.Exp(-t / decay);

        static AudioClip Build(string name, uint seed)
        {
            var rnd = new Noise(seed);
            float v = 0.9f + 0.2f * rnd.Unit();   // a little different each variant
            var f1 = new Svf(); var f2 = new Svf(); var lp = new OnePole();
            switch (name)
            {
                case "clunk":   // suspension bottoming: a dull thump with a short metal rattle
                    return Clip(name, 0.35f, (i, t) =>
                    {
                        float thump = Mathf.Sin(2f * Mathf.PI * 62f * v * t) * Env(t, 0.06f);
                        f1.Run(rnd.Next(), 900f * v, 2f, Rate);
                        float rattle = f1.Band * Env(t, 0.03f) * 0.8f;
                        float ring = (Mathf.Sin(2f * Mathf.PI * 410f * v * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 1130f * v * t)) * Env(t, 0.09f) * 0.12f;
                        return thump + rattle + ring;
                    });
                case "impact":  // the truck hitting something hard: crash of metal
                    return Clip(name, 0.9f, (i, t) =>
                    {
                        float thump = Mathf.Sin(2f * Mathf.PI * 48f * v * t) * Env(t, 0.1f);
                        f1.Run(rnd.Next(), 2200f * v, 0.8f, Rate);
                        float crash = f1.Band * Env(t, 0.18f) * 1.3f;
                        float ring = 0f;
                        float[] partials = { 523f, 1187f, 1931f, 2870f };
                        for (int k = 0; k < partials.Length; k++) ring += Mathf.Sin(2f * Mathf.PI * partials[k] * v * t) * Env(t, 0.35f / (k + 1)) / (k + 1);
                        return thump + crash + ring * 0.25f;
                    });
                case "impact_soft":   // into dirt or a bush
                    return Clip(name, 0.5f, (i, t) =>
                    {
                        float thump = Mathf.Sin(2f * Mathf.PI * 55f * v * t) * Env(t, 0.09f);
                        float dirt = lp.Run(rnd.Next(), 700f, Rate) * Env(t, 0.12f) * 2f;
                        return thump + dirt;
                    });
                case "chop":   // an axe biting into a trunk: a hard knock, then the wood rings dully
                    return Clip(name, 0.32f, (i, t) =>
                    {
                        float knock = Mathf.Sin(2f * Mathf.PI * 175f * v * t) * Env(t, 0.035f) + 0.5f * Mathf.Sin(2f * Mathf.PI * 92f * v * t) * Env(t, 0.07f);
                        f1.Run(rnd.Next(), 1450f * v, 1.4f, Rate);
                        f2.Run(rnd.Next(), 520f * v, 3f, Rate);
                        return knock * 0.9f + f1.Band * Env(t, 0.012f) * 1.5f + f2.Band * Env(t, 0.05f) * 0.6f;
                    });
                case "pick":   // steel on stone
                    return Clip(name, 0.4f, (i, t) =>
                    {
                        f1.Run(rnd.Next(), 3100f * v, 1.2f, Rate);
                        float ring = (Mathf.Sin(2f * Mathf.PI * 2240f * v * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * 3710f * v * t)) * Env(t, 0.05f) * 0.22f;
                        return Mathf.Sin(2f * Mathf.PI * 130f * v * t) * Env(t, 0.025f) * 0.8f + f1.Band * Env(t, 0.015f) * 1.2f + ring;
                    });
                case "creak":   // wood fibres giving: a run of small ticks that speeds up and slows down
                {
                    float phase = 0f, last = 0f;
                    return Clip(name, 0.95f, (i, t) =>
                    {
                        float rate = (38f + 55f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.95f))) * v;
                        phase += rate / Rate;
                        float tick = 0f;
                        if (phase >= 1f) { phase -= 1f; tick = 5f + 3f * rnd.Unit(); }
                        f1.Run(tick, 620f * v, 5f, Rate);
                        f2.Run(tick, 1380f * v, 6f, Rate);
                        last = lp.Run(f1.Band + 0.5f * f2.Band, 2600f, Rate);
                        return last * 1.6f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.95f));
                    });
                }
                case "crack":   // a trunk or a rock letting go: a few sharp breaks close together
                    return Clip(name, 0.7f, (i, t) =>
                    {
                        float s = 0f;
                        f1.Run(rnd.Next(), 1700f * v, 0.9f, Rate);
                        for (int k = 0; k < 4; k++) { float tt = t - k * 0.052f * v - k * k * 0.011f; if (tt > 0f) s += f1.Band * Env(tt, 0.014f + 0.012f * k) * (1.5f - 0.28f * k); }
                        return s + Mathf.Sin(2f * Mathf.PI * 74f * v * t) * Env(t, 0.09f) * 0.9f;
                    });
                case "ratchet":   // one click of a socket wrench
                    return Clip(name, 0.06f, (i, t) =>
                    {
                        f1.Run(rnd.Next(), 3800f * v, 3f, Rate);
                        float click = f1.Band * Env(t, 0.004f);
                        float ring = Mathf.Sin(2f * Mathf.PI * 2600f * v * t) * Env(t, 0.012f) * 0.3f;
                        return click + ring;
                    });
                case "clink":   // a bolt dropping out, part free
                    return Clip(name, 0.7f, (i, t) =>
                        (Mathf.Sin(2f * Mathf.PI * 1760f * v * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * 4410f * v * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * 6620f * v * t))
                        * Env(t, 0.18f) * (1f + 0.6f * Env(t - 0.11f, 0.05f) * (t > 0.11f ? 1f : 0f)));
                case "thud":   // a heavy part set down
                    return Clip(name, 0.4f, (i, t) =>
                    {
                        float thump = Mathf.Sin(2f * Mathf.PI * 85f * v * t) * Env(t, 0.07f);
                        float scrape = lp.Run(rnd.Next(), 1500f, Rate) * Env(t, 0.05f);
                        float ring = Mathf.Sin(2f * Mathf.PI * 690f * v * t) * Env(t, 0.1f) * 0.15f;
                        return thump + scrape + ring;
                    });
                case "pickup":   // lifting a part: a short scrape and clank
                    return Clip(name, 0.3f, (i, t) =>
                    {
                        f1.Run(rnd.Next(), 1800f * v, 1.2f, Rate);
                        return f1.Band * Env(t, 0.07f) + Mathf.Sin(2f * Mathf.PI * 930f * v * t) * Env(t, 0.06f) * 0.2f;
                    });
                case "step_hard":   // boot on tarmac or concrete
                    return Clip(name, 0.18f, (i, t) =>
                    {
                        f1.Run(rnd.Next(), 2400f * v, 1.5f, Rate);
                        float heel = f1.Band * Env(t, 0.012f);
                        float knock = Mathf.Sin(2f * Mathf.PI * 120f * v * t) * Env(t, 0.03f) * 0.6f;
                        float sole = t > 0.05f ? f1.Band * Env(t - 0.05f, 0.02f) * 0.4f : 0f;
                        return heel + knock + sole;
                    });
                case "step_dirt":
                case "step_grass":
                {
                    bool grass = name == "step_grass";
                    return Clip(name, 0.25f, (i, t) =>
                    {
                        f1.Run(rnd.Next(), (grass ? 2600f : 1400f) * v, 0.9f, Rate);
                        float swish = f1.Band * Env(t, grass ? 0.07f : 0.04f);
                        float knock = Mathf.Sin(2f * Mathf.PI * 90f * v * t) * Env(t, 0.025f) * 0.5f;
                        return swish + knock;
                    });
                }
                case "step_gravel":
                case "step_snow":
                case "step_sand":
                {
                    // Lots of tiny grains cracking: random clicks through a band pass.
                    float band = name == "step_gravel" ? 3000f : name == "step_snow" ? 1900f : 4200f;
                    float rate = name == "step_gravel" ? 0.006f : name == "step_snow" ? 0.003f : 0.02f;
                    float len = name == "step_snow" ? 0.28f : 0.22f;
                    return Clip(name, len, (i, t) =>
                    {
                        float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / len)) * Env(t, len * 0.5f);
                        float x = rnd.Unit() < rate * 44f / 44.1f ? rnd.Next() * 4f : rnd.Next() * (name == "step_sand" ? 0.25f : 0.05f);
                        f1.Run(x, band * v, 1.4f, Rate);
                        return f1.Band * env;
                    });
                }
                case "step_mud":   // suck and squelch
                    return Clip(name, 0.35f, (i, t) =>
                    {
                        float sweep = Mathf.Lerp(180f, 700f, Mathf.Clamp01(t / 0.25f)) * v;
                        f1.Run(rnd.Next(), sweep, 6f, Rate);
                        f2.Run(rnd.Next(), 300f, 1f, Rate);
                        return f1.Band * Env(t, 0.12f) * 0.7f + f2.Low * Env(t, 0.05f);
                    });
                case "splash":   // petrol glugging out of a can: a few round bubbles over a wet hiss
                {
                    float glug = 0f, ph = 0f;
                    return Clip(name, 0.5f, (i, t) =>
                    {
                        float beat = Mathf.Repeat(t * 7.5f * v, 1f);
                        glug = Mathf.Lerp(210f, 430f, beat) * v;
                        ph += 2f * Mathf.PI * glug / Rate;
                        f1.Run(rnd.Next(), 1500f, 1.2f, Rate);
                        return (Mathf.Sin(ph) * Mathf.Exp(-beat * 4f) * 0.8f + f1.Band * 0.22f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.5f));
                    });
                }
                case "radio":   // a voice that can't be made out, under static
                {
                    float ph = 0f;
                    return Clip(name, 1.6f, (i, t) =>
                    {
                        float word = Mathf.Clamp01(Mathf.PerlinNoise(t * 9f, v * 7f) * 2.4f - 0.8f), pitch = 120f + 60f * Mathf.PerlinNoise(t * 4f, 3f);
                        ph += pitch / Rate;
                        f1.Run(Mathf.Repeat(ph, 1f) * 2f - 1f, 600f + 900f * Mathf.PerlinNoise(t * 7f, 11f), 4f, Rate);
                        f2.Run(rnd.Next(), 2600f, 1.5f, Rate);
                        float edge = Mathf.Min(1f, Mathf.Min(t / 0.03f, (1.6f - t) / 0.05f));
                        return (f1.Band * word * 0.55f + f2.Band * (0.35f - 0.2f * word)) * edge * 0.7f;
                    });
                }
                case "bird":   // a short slurred call
                {
                    // Slurred whistles with a breath of overtone and echo off the trees.
                    float baseF = 1900f + 1300f * rnd.Unit(), slur = 0.12f + 0.3f * rnd.Unit(), gap = 0.13f + 0.09f * rnd.Unit();
                    int notes = 2 + (int)(rnd.Unit() * 3.9f);
                    float down = rnd.Unit() < 0.5f ? -1f : 1f, trill = rnd.Unit() < 0.4f ? 0.05f : 0.012f, phase = 0f;
                    var echo = new float[(int)(Rate * 0.16f)];
                    return Clip(name, gap * notes + 0.45f, (i, t) =>
                    {
                        int k = (int)(t / gap);
                        float x = (t - k * gap) / (gap * 0.72f), s = 0f;
                        if (k < notes && x < 1f)
                        {
                            float f = baseF * (1f + 0.07f * (k % 3)) * (1f + down * slur * (x - 0.5f)) * (1f + trill * Mathf.Sin(t * 260f));
                            phase += 2f * Mathf.PI * f / Rate;
                            float env = Mathf.Sin(Mathf.PI * x);
                            s = (Mathf.Sin(phase) + 0.12f * Mathf.Sin(phase * 2f)) * env * env * (1f - 0.12f * k);
                        }
                        float e = echo[i % echo.Length];
                        echo[i % echo.Length] = lp.Run(s * 0.35f + e * 0.45f, 3000f, Rate);
                        return s + e;
                    });
                }
                default:
                    return Clip(name, 0.1f, (i, t) => 0f);
            }
        }
    }
}
