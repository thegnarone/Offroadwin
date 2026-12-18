using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>
    /// A small petrol engine built from its firing pulses: each cylinder firing is a thump that rings through
    /// the exhaust (two resonances), with intake roar that grows with throttle and a gear whine. Pitch follows rpm
    /// exactly, and load (throttle at low rpm) makes it deeper and rougher, like lugging up a hill.
    /// </summary>
    public class EngineVoice : SynthVoice
    {
        /// <summary>Set from the truck every frame.</summary>
        public float rpm = 800f, throttle, cylinders = 3f;
        public bool running = true;

        double phase;
        int cyl;
        float pulse;
        Svf exhaustLow, exhaustHigh, intake;
        OnePole body;
        Noise noise = new Noise(12345);
        float whinePhase;
        float rpmNow = 800f, throttleNow;
        readonly float[] cylGain = { 1f, 0.86f, 0.94f, 0.9f, 0.97f, 0.88f, 1f, 0.92f };

        protected override float Sample()
        {
            rpmNow += (rpm - rpmNow) * 0.002f;
            throttleNow += (throttle - throttleNow) * 0.001f;
            float r = Mathf.Max(rpmNow, 60f);
            // Four-stroke: each cylinder fires once every two turns.
            float fireHz = r / 60f * cylinders * 0.5f;
            phase += fireHz / rate;
            if (phase >= 1.0)
            {
                phase -= 1.0;
                cyl = (cyl + 1) % Mathf.Max(1, (int)cylinders);
                // Fuller bangs with throttle; a lumpy idle has a bit of randomness.
                pulse = (0.45f + 0.75f * throttleNow) * cylGain[cyl % cylGain.Length] * (0.88f + 0.24f * noise.Unit());
            }
            float excite = pulse;
            pulse *= 1f - 600f / rate;   // each bang dies away quickly

            float x = excite * 0.6f + noise.Next() * excite * 0.5f;
            // Exhaust pipe: a low boom and a higher bark that both rise a little with revs.
            exhaustLow.Run(x, 85f + r * 0.012f, 3.5f, rate);
            exhaustHigh.Run(x, 320f + r * 0.06f, 2.5f, rate);
            float exhaust = exhaustLow.Band * 1.4f + exhaustHigh.Band * (0.35f + 0.5f * throttleNow);

            // Intake and mechanical noise, mostly heard on throttle and high revs.
            intake.Run(noise.Next(), 900f + r * 0.25f, 1.2f, rate);
            float roar = intake.Band * (0.04f + 0.22f * throttleNow) * Mathf.Clamp01(r / 5000f);

            whinePhase += 2f * Mathf.PI * (r / 60f * 4.1f) / rate;
            if (whinePhase > 1000f) whinePhase -= 2f * Mathf.PI * 150f;
            float whine = Mathf.Sin(whinePhase) * 0.015f * Mathf.Clamp01(r / 4000f);

            float s = exhaust + roar + whine;
            s = body.Run(s, 4500f, rate);
            return running ? s * 1.0f : 0f;
        }
    }
}
