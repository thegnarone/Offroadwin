using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>Tiny sound-building blocks used by the coded sounds: noise, filters, a resonator. Audio-thread safe.</summary>
    public struct Noise
    {
        uint s;
        public Noise(uint seed) { s = seed == 0 ? 0x9E3779B9u : seed; }
        /// <summary>White noise, -1..1.</summary>
        public float Next()
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return (s & 0xFFFFFF) / 8388608f - 1f;
        }
        /// <summary>0..1.</summary>
        public float Unit() => (Next() + 1f) * 0.5f;
    }

    /// <summary>State-variable filter (Chamberlin): low, band and high pass from one input.</summary>
    public struct Svf
    {
        float low, band;
        public float Low, Band, High;
        public void Run(float x, float freq, float q, float rate)
        {
            float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Min(freq, rate * 0.16f) / rate);
            float damp = 1f / Mathf.Max(q, 0.5f);
            low += f * band;
            float high = x - low - damp * band;
            band += f * high;
            if (float.IsNaN(low) || float.IsNaN(band)) { low = band = 0f; }
            Low = low; Band = band; High = high;
        }
    }

    /// <summary>One-pole low pass.</summary>
    public struct OnePole
    {
        public float y;
        public float Run(float x, float freq, float rate)
        {
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * freq / rate);
            y += a * (x - y);
            return y;
        }
    }
}
