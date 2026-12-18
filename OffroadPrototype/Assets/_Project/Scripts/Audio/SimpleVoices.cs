using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>Wind: soft noise that gusts slowly, plus rushing air that grows with how fast you move.</summary>
    public class WindVoice : SynthVoice
    {
        /// <summary>How fast the listener moves, m/s.</summary>
        public float moving;
        Noise noise = new Noise(4242);
        Svf low, rush;
        OnePole gust;
        float movingNow;

        protected override float Sample()
        {
            movingNow += (moving - movingNow) * 0.0005f;
            float g = 0.5f + Mathf.Clamp(gust.Run(noise.Next(), 0.25f, rate) * 25f, -0.45f, 0.8f);
            float n = noise.Next();
            low.Run(n, 300f + 250f * g, 0.7f, rate);
            float s = low.Low * 0.5f * g;
            rush.Run(n, 700f + movingNow * 60f, 0.6f, rate);
            s += rush.Band * Mathf.Clamp01(movingNow / 25f) * 0.6f;
            return s;
        }
    }

    /// <summary>An electric winch motor: whine and gear growl that rise with reel speed and drop under load.</summary>
    public class MotorVoice : SynthVoice
    {
        /// <summary>0..1 how fast the drum turns; 0..1 how hard it is pulling.</summary>
        public float spin, load;
        Noise noise = new Noise(99);
        Svf gear;
        float ph1, ph2, spinNow, loadNow;

        protected override float Sample()
        {
            spinNow += (spin - spinNow) * 0.001f;
            loadNow += (load - loadNow) * 0.001f;
            float f = (110f + 700f * spinNow) * (1f - 0.35f * loadNow);
            ph1 += 2f * Mathf.PI * f / rate;
            ph2 += 2f * Mathf.PI * f * 3.02f / rate;
            if (ph1 > 6283f) ph1 -= 6283.1853f;
            if (ph2 > 6283f) ph2 -= 6283.1853f;
            gear.Run(noise.Next(), f * 2f, 4f, rate);
            float s = Mathf.Sin(ph1) * 0.35f + Mathf.Sin(ph2) * 0.15f + gear.Band * (0.4f + loadNow);
            return s * spinNow;
        }
    }
}
