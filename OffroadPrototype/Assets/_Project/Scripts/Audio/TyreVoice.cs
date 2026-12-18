using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>What a tyre is rolling on, as far as the sound goes.</summary>
    public enum Ground { Hard, Gravel, Dirt, Mud, Sand, Snow, Ice, Count }

    /// <summary>
    /// The sound of all four tyres on whatever they are on: road hum, gravel crackle, dirt rumble, mud slosh,
    /// sand and snow hiss and crunch; and when they slip, a squeal on hard ground or a scrub and spray on loose.
    /// The truck sets <see cref="roll"/> and <see cref="skid"/> (loudness per ground type) and <see cref="speed"/>.
    /// </summary>
    public class TyreVoice : SynthVoice
    {
        public readonly float[] roll = new float[(int)Ground.Count];
        public readonly float[] skid = new float[(int)Ground.Count];
        /// <summary>m/s along the ground (sets how bright the rolling noise is).</summary>
        public float speed;

        readonly float[] rollNow = new float[(int)Ground.Count];
        readonly float[] skidNow = new float[(int)Ground.Count];
        Noise noise = new Noise(777);
        Svf road, gravelRumble, crackle, dirt, mud, hiss, crunch, squeal, scrub;
        OnePole mudSlow;
        float squealPhase, wobble;

        protected override float Sample()
        {
            for (int i = 0; i < rollNow.Length; i++)
            {
                rollNow[i] += (roll[i] - rollNow[i]) * 0.003f;
                skidNow[i] += (skid[i] - skidNow[i]) * 0.003f;
            }
            float v = Mathf.Clamp(speed, 0f, 40f);
            float n = noise.Next();
            float s = 0f;

            // Tarmac: a smooth roar that brightens with speed.
            road.Run(n, 180f + v * 22f, 0.9f, rate);
            s += road.Low * rollNow[(int)Ground.Hard] * 0.9f;

            // Gravel: stones popping, more of them the faster you go.
            float pops = (noise.Unit() < (0.002f + v * 0.0011f) ? noise.Next() * 6f : 0f);
            crackle.Run(pops + n * 0.05f, 2600f, 1.1f, rate);
            s += crackle.Band * rollNow[(int)Ground.Gravel] * 0.9f;
            gravelRumble.Run(n, 120f + v * 12f, 0.9f, rate);
            s += gravelRumble.Low * rollNow[(int)Ground.Gravel] * 0.4f;

            // Dirt and grass: a lower, softer rumble with the odd stone.
            dirt.Run(n + pops * 0.2f, 260f + v * 14f, 0.8f, rate);
            s += dirt.Band * rollNow[(int)Ground.Dirt] * 1.1f;

            // Mud: slow sloshing and sucking.
            float slosh = mudSlow.Run(noise.Next(), 3f, rate) * 40f;
            mud.Run(n, 220f + 160f * Mathf.Abs(slosh), 3f, rate);
            s += mud.Band * rollNow[(int)Ground.Mud] * (0.7f + 0.6f * Mathf.Abs(slosh));

            // Sand: dry hiss. Snow: hiss with squeaky crunch.
            hiss.Run(n, 3500f, 0.8f, rate);
            s += hiss.Band * (rollNow[(int)Ground.Sand] * 0.5f + rollNow[(int)Ground.Snow] * 0.25f);
            crunch.Run(pops * 0.7f + n * 0.08f, 1700f, 2f, rate);
            s += crunch.Band * rollNow[(int)Ground.Snow] * 1.1f;

            // Ice: almost nothing but a faint whisper.
            s += hiss.Band * rollNow[(int)Ground.Ice] * 0.12f;

            // Skids. Hard ground and ice squeal; loose ground scrubs and throws stuff.
            float squealAmp = skidNow[(int)Ground.Hard] + skidNow[(int)Ground.Ice] * 0.4f;
            if (squealAmp > 0.001f)
            {
                wobble += (noise.Next() * 0.02f - wobble * 0.001f);
                squealPhase += 2f * Mathf.PI * (820f + 90f * wobble + 40f * Mathf.Sin(squealPhase * 0.0021f)) / rate;
                if (squealPhase > 6283f) squealPhase -= 6283.1853f;
                squeal.Run(n, 1600f, 2f, rate);
                s += (Mathf.Sin(squealPhase) * 0.35f + squeal.Band * 0.5f) * squealAmp;
            }
            float looseSkid = skidNow[(int)Ground.Gravel] + skidNow[(int)Ground.Dirt] + skidNow[(int)Ground.Sand] + skidNow[(int)Ground.Snow];
            if (looseSkid > 0.001f)
            {
                scrub.Run(n + pops * 0.5f, 1200f, 0.7f, rate);
                s += scrub.Band * looseSkid * 0.9f;
            }
            s += mud.Band * skidNow[(int)Ground.Mud] * 1.2f;
            return s;
        }

        /// <summary>Sort a soil name (as the wheel reports it) into a sound ground type.</summary>
        public static Ground Classify(string surface)
        {
            if (string.IsNullOrEmpty(surface)) return Ground.Hard;
            string s = surface.ToLowerInvariant();
            if (s.Contains("pave") || s.Contains("road") || s.Contains("concrete") || s.Contains("asphalt") || s == "hard" || s == "object") return Ground.Hard;
            if (s.Contains("ice")) return Ground.Ice;
            if (s.Contains("snow")) return Ground.Snow;
            if (s.Contains("sand")) return Ground.Sand;
            if (s.Contains("mud") || s.Contains("clay") || s.Contains("bog") || s.Contains("water")) return Ground.Mud;
            if (s.Contains("gravel") || s.Contains("rock") || s.Contains("washboard")) return Ground.Gravel;
            return Ground.Dirt;
        }
    }
}
