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
        Svf gear, growl;
        OnePole sag;
        float ph1, ph2, spinNow, loadNow;

        protected override float Sample()
        {
            spinNow += (spin - spinNow) * 0.001f;
            loadNow += (load - loadNow) * 0.001f;
            // It labours: the speed sags and recovers as the load comes and goes.
            float lurch = Mathf.Clamp(sag.Run(noise.Next(), 3f, rate) * 110f, -1.5f, 1.5f);
            float f = (70f + 330f * spinNow) * (1f - 0.4f * loadNow) * (1f + lurch * (0.015f + 0.05f * loadNow));
            ph1 += f / rate; if (ph1 >= 1f) ph1 -= 1f;
            ph2 += f * 0.117f / rate; if (ph2 >= 1f) ph2 -= 1f;      // drum gear turning over
            float teeth = 0.55f + 0.45f * (1f - ph2) * (1f - ph2);
            gear.Run((ph1 * 2f - 1f) * 0.5f + noise.Next() * 0.35f, 700f + 600f * spinNow, 1.4f, rate);
            growl.Run((ph1 * 2f - 1f) + noise.Next() * 0.6f, 170f, 1.2f, rate);
            float s = gear.Band * 0.45f * teeth + growl.Band * (0.2f + 0.7f * loadNow) * teeth;
            return s * spinNow;
        }
    }
}
