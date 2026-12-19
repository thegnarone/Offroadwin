using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>
    /// A small petrol engine built from its firing: each cylinder's bang is sent down an exhaust pipe that echoes
    /// back on itself, which is what gives an engine its own voice. Foot down it is open, loud and hard-edged; foot
    /// off it closes up, goes quiet and pops on the overrun. It wanders a little like a real one, flutters as
    /// spinning tyres grab and let go, stutters on the rev limiter, and cranks over when you get in.
    /// </summary>
    public class EngineVoice : SynthVoice
    {
        /// <summary>Set from the truck every frame.</summary>
        public float rpm = 800f, throttle, cylinders = 3f, redline = 6300f;
        /// <summary>0..1, how much the driven wheels are spinning free.</summary>
        public float spin;
        public bool running = true;

        double phase;
        int cyl;
        float bang, grit, step = 1f;
        float rpmNow = 800f, throttleNow, spinNow, crank;
        bool wasRunning;
        Noise noise = new Noise(12345);
        OnePole drift, flutter, dc, pipeLoss, boxLoss, muffler, muffler2;
        Svf intake, tick, starter;
        float tickEnv, limiter, starterPhase, crankPhase;
        readonly float[] pipe = new float[1024], box = new float[1024];
        int at;
        readonly float[] cylGain = { 1f, 0.8f, 0.93f, 0.86f, 0.97f, 0.83f, 1f, 0.9f };
        readonly float[] cylTiming = { 1f, 1.02f, 0.985f, 1.012f, 0.99f, 1.015f, 0.98f, 1.005f };

        protected override float Sample()
        {
            if (running && !wasRunning) crank = 0.75f;   // just got in: turn it over first
            wasRunning = running;
            if (!running) return 0f;

            rpmNow += (rpm - rpmNow) * 0.002f;
            throttleNow += (throttle - throttleNow) * 0.0012f;
            spinNow += (spin - spinNow) * 0.001f;
            float n = noise.Next();
            float wander = Mathf.Clamp(drift.Run(n, 1.3f, rate) * 180f, -2f, 2f), shake = Mathf.Clamp(flutter.Run(noise.Next(), 5f, rate) * 90f, -2f, 2f);
            float idle = Mathf.Clamp01((1500f - rpmNow) / 700f);
            float r = Mathf.Max(rpmNow * (1f + wander * (0.005f + 0.014f * idle) + shake * 0.035f * spinNow), 60f);

            // Rev limiter: the spark cuts in and out, "brap-brap-brap", instead of one held note.
            bool cut = false;
            if (rpmNow > redline - 150f && throttleNow > 0.4f)
            {
                limiter += 12f / rate;
                if (limiter >= 1f) limiter -= 1f;
                cut = limiter < 0.42f;
                r *= cut ? 0.955f : 1f;
            }

            float s0 = 0f;
            if (crank > 0f)
            {
                // Starter motor straining against each compression.
                crank -= 1f / rate;
                crankPhase += 7.5f / rate;
                if (crankPhase >= 1f) crankPhase -= 1f;
                float strain = 0.55f + 0.45f * Mathf.Sin(crankPhase * 6.2832f);
                starterPhase += (170f + 90f * strain) / rate;
                if (starterPhase >= 1f) starterPhase -= 1f;
                starter.Run((starterPhase * 2f - 1f) * 0.6f + n * 0.5f, 900f + 500f * strain, 1.5f, rate);
                return starter.Band * 0.3f * strain;
            }

            // Four-stroke: each cylinder fires once every two turns, never quite evenly.
            float fireHz = r / 60f * cylinders * 0.5f;
            phase += fireHz * step / rate;
            bool overrun = throttleNow < 0.1f && rpmNow > 1700f;
            if (phase >= 1.0)
            {
                phase -= 1.0;
                cyl = (cyl + 1) % Mathf.Max(1, (int)cylinders);
                step = cylTiming[cyl % cylTiming.Length] * (1f + noise.Next() * (0.006f + 0.025f * idle));
                float uneven = 1f + noise.Next() * (0.07f + 0.15f * idle);
                bang = Mathf.Lerp(0.55f, 1f, throttleNow) * cylGain[cyl % cylGain.Length] * uneven;
                grit = 0.25f + 0.35f * throttleNow;
                if (overrun)
                {
                    bang *= 0.7f;
                    if (noise.Unit() < 0.05f) { bang = 0.9f + 0.6f * noise.Unit(); grit = 1.1f; }   // pop
                }
                if (cut) bang *= 0.12f;
                tickEnv = 1f;
            }
            bang *= 1f - (420f + r * 0.12f) / rate;
            float x = bang * (0.8f + noise.Next() * grit);
            x -= dc.Run(x, 22f, rate);

            // Down the pipe and back (upside down from the open end), through a second shorter chamber. Bigger engines, longer pipes.
            float size = Mathf.Clamp01((cylinders - 3f) / 5f);
            int pipeLen = Mathf.Min(1000, (int)(rate / (2f * Mathf.Lerp(88f, 62f, size)))), boxLen = Mathf.Min(1000, (int)(rate / (2f * Mathf.Lerp(235f, 180f, size))));
            float back = pipeLoss.Run(pipe[(at - pipeLen) & 1023], 1500f + 2500f * throttleNow, rate);
            float p = x - back * 0.6f;
            pipe[at] = p;
            float back2 = boxLoss.Run(box[(at - boxLen) & 1023], 2600f, rate);
            float b = p * 0.8f - back2 * 0.45f;
            box[at] = b;
            at = (at + 1) & 1023;

            // The muffler opens with the gas; hard load folds the wave over a bit for a rasp.
            float open = 520f + 2700f * throttleNow * throttleNow + 900f * throttleNow + r * 0.09f;
            float s = muffler2.Run(muffler.Run(b, open, rate), open * 1.7f, rate);
            float drive = 1.5f + 1.1f * throttleNow;
            s = s * drive / (1f + Mathf.Abs(s * drive) * 0.7f);

            // Air rushing in, breathing with each bang, and the light clatter of the valve gear.
            intake.Run(noise.Next(), 450f + r * 0.16f, 1.6f, rate);
            s0 += intake.Band * throttleNow * throttleNow * (0.05f + 0.35f * Mathf.Min(bang, 1f)) * Mathf.Clamp01(r / 4500f);
            tick.Run(noise.Next() * tickEnv, 3100f, 2.5f, rate);
            tickEnv *= 1f - 900f / rate;
            s0 += tick.Band * 0.05f * (0.5f + idle);
            return s * 0.62f + s0;
        }
    }
}
