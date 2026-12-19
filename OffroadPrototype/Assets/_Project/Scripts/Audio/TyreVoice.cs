using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>What a tyre is rolling on, as far as the sound goes.</summary>
    public enum Ground { Hard, Gravel, Dirt, Mud, Sand, Snow, Ice, Count }

    /// <summary>
    /// The sound of all four tyres on whatever they are on: road hum, gravel crackle, dirt rumble, mud slosh,
    /// sand and snow hiss and crunch; and when they slip, howling rubber on hard ground, or digging, flung stones and mud on loose.
    /// The truck sets <see cref="roll"/> and <see cref="skid"/> (loudness per ground type) and <see cref="speed"/>.
    /// </summary>
    public class TyreVoice : SynthVoice
    {
        public readonly float[] roll = new float[(int)Ground.Count];
        public readonly float[] skid = new float[(int)Ground.Count];
        /// <summary>m/s along the ground (sets how bright the rolling noise is).</summary>
        public float speed;
        /// <summary>m/s the spinning tread goes round, and how much faster than the ground that is.</summary>
        public float tread, slip;

        readonly float[] rollNow = new float[(int)Ground.Count];
        readonly float[] skidNow = new float[(int)Ground.Count];
        Noise noise = new Noise(777);
        Svf road, gravelRumble, crackle, dirt, mud, hiss, crunch, squeal, scrub, stoneA, stoneB, blob, slap, spray;
        OnePole mudSlow, patch, churn, rumble;
        float squealPhase, speedNow, treadNow, slipNow, lugPhase;
        float grab = 0.6f, grabTo = 0.6f, grabWait, stoneHzA = 700f, stoneHzB = 1100f, blobEnv, blobAge, blobTop = 500f;

        protected override float Sample()
        {
            for (int i = 0; i < rollNow.Length; i++)
            {
                rollNow[i] += (roll[i] - rollNow[i]) * 0.003f;
                skidNow[i] += (skid[i] - skidNow[i]) * 0.003f;
            }
            speedNow += (speed - speedNow) * 0.001f;
            treadNow += (tread - treadNow) * 0.001f;
            slipNow += (slip - slipNow) * 0.001f;
            float v = Mathf.Clamp(speedNow, 0f, 40f);
            float n = noise.Next();
            float s = 0f;
            // No ground is the same all the way along: loudness drifts as patches go by, quicker the faster you drive.
            float uneven = 1f + Mathf.Clamp(patch.Run(noise.Next(), 1.5f + v * 0.35f, rate) * (150f / Mathf.Sqrt(1f + v * 0.25f)), -0.6f, 0.9f) * 0.6f;

            // Tarmac: a soft roar that brightens with speed.
            road.Run(n, 140f + v * 16f, 0.7f, rate);
            s += road.Low * rollNow[(int)Ground.Hard] * 0.6f * uneven;

            // Gravel: stones popping, more of them the faster you go.
            float pops = (noise.Unit() < (0.002f + v * 0.0011f) ? noise.Next() * 6f : 0f);
            crackle.Run(pops + n * 0.03f, 2300f, 1.1f, rate);
            s += crackle.Band * rollNow[(int)Ground.Gravel] * 0.9f * uneven;
            gravelRumble.Run(n, 110f + v * 9f, 0.8f, rate);
            s += gravelRumble.Low * rollNow[(int)Ground.Gravel] * 0.4f * uneven;

            // Dirt and grass: a lower, softer rumble with the odd stone.
            dirt.Run(n + pops * 0.35f, 190f + v * 10f, 0.7f, rate);
            s += dirt.Band * rollNow[(int)Ground.Dirt] * 0.95f * uneven;

            // Mud: slow sloshing and sucking.
            float slosh = mudSlow.Run(noise.Next(), 3f, rate) * 40f;
            mud.Run(n, 200f + 160f * Mathf.Abs(slosh), 2.2f, rate);
            s += mud.Band * rollNow[(int)Ground.Mud] * (0.5f + 0.8f * Mathf.Abs(slosh));

            // Sand: dry hiss. Snow: hiss with squeaky crunch.
            hiss.Run(n, 1700f, 0.7f, rate);
            s += hiss.Band * (rollNow[(int)Ground.Sand] * 0.38f + rollNow[(int)Ground.Snow] * 0.2f) * uneven;
            crunch.Run(pops * 0.7f + n * 0.08f, 1700f, 2f, rate);
            s += crunch.Band * rollNow[(int)Ground.Snow] * 0.7f * uneven;

            // Ice: almost nothing but a faint whisper.
            s += hiss.Band * rollNow[(int)Ground.Ice] * 0.12f;

            float hard = skidNow[(int)Ground.Hard] + skidNow[(int)Ground.Ice] * 0.35f, wet = skidNow[(int)Ground.Mud];
            float gravel = skidNow[(int)Ground.Gravel], earth = skidNow[(int)Ground.Dirt], sand = skidNow[(int)Ground.Sand] + skidNow[(int)Ground.Snow];
            if (hard + wet + gravel + earth + sand > 0.001f) s += Slip(n, hard, wet, gravel, earth, sand);
            return s / Mathf.Sqrt(1f + s * s);   // a big stone gets squashed, not clipped
        }

        /// <summary>
        /// Tyres slipping. Nothing here holds still: the tread bites and lets go a few times a second, the lugs beat
        /// at the speed they go round, stones ring off the wheel arches and mud comes off in slaps.
        /// </summary>
        float Slip(float n, float hard, float wet, float gravel, float earth, float sand)
        {
            grabWait -= 1f / rate;
            if (grabWait <= 0f)
            {
                float was = grabTo;
                grabTo = was > 0.6f ? 0.15f + 0.4f * noise.Unit() : 0.65f + 0.35f * noise.Unit();
                grabWait = 0.07f + 0.24f * noise.Unit();
            }
            grab += (grabTo - grab) * 0.0012f;
            float sl = Mathf.Clamp(slipNow, 0f, 25f), s = 0f;

            lugPhase += Mathf.Clamp(treadNow, 0.5f, 40f) / 0.11f / rate;
            if (lugPhase >= 1f) lugPhase -= 1f;
            float lug = 1f - lugPhase;
            lug *= lug;

            float loose = gravel + earth + sand;
            if (loose > 0.001f)
            {
                // Digging: a low churn beaten by the lugs, with a scrape over it that opens as the tyre lets go.
                float low = rumble.Run(n, 170f, rate) * 5f;
                s += low * (0.25f + 0.9f * lug) * (0.4f + 0.6f * grab) * loose * 0.5f;
                scrub.Run(n, (380f + sl * 45f) * (1.35f - 0.6f * grab), 0.9f, rate);
                s += scrub.Band * (0.35f + 0.65f * lug) * (0.3f + 0.7f * (1f - grab)) * (gravel * 0.7f + earth * 0.6f + sand * 0.35f);
                spray.Run(n, 2100f, 0.8f, rate);
                s += spray.Band * ((1.15f - grab) * (1.15f - grab) * (gravel * 0.1f + earth * 0.05f) + grab * sand * 0.2f);

                // Stones hitting the arches and the floor.
                float chance = (1.5f + sl * 2.5f) / rate, a = 0f, b = 0f;
                if (noise.Unit() < chance) { float big = noise.Unit(); a = big * big * 22f; stoneHzA = 420f + 700f * noise.Unit(); }
                if (noise.Unit() < chance * 1.6f) { float big = noise.Unit(); b = big * big * 14f; stoneHzB = 900f + 1500f * noise.Unit(); }
                stoneA.Run(a, stoneHzA, 5f, rate);
                stoneB.Run(b, stoneHzB, 6f, rate);
                s += (stoneA.Band + stoneB.Band * 0.6f) * (gravel * 1.1f + earth * 0.45f + sand * 0.05f);
            }

            if (wet > 0.001f)
            {
                // Mud: a thick churn, and gobs sucked up and slapped off.
                float low = churn.Run(n, 130f + 90f * grab, rate) * 5f;
                s += low * (0.3f + 0.8f * lug) * (0.35f + 0.65f * grab) * wet * 0.6f;
                if (noise.Unit() < (3f + sl * 0.8f) / rate) { blobEnv = 0.5f + 0.5f * noise.Unit(); blobAge = 0f; blobTop = 350f + 450f * noise.Unit(); }
                blobAge += 1f / rate;
                blobEnv *= 1f - 22f / rate;
                blob.Run(n, Mathf.Lerp(150f, blobTop, Mathf.Clamp01(blobAge / 0.07f)), 5f, rate);
                slap.Run(n, 1300f, 0.8f, rate);
                s += (blob.Band * 1.1f + slap.Band * blobEnv * 0.5f) * blobEnv * wet;
            }

            if (hard > 0.001f)
            {
                // Rubber on tarmac: chirps and howls that slide about and break up, not a held whistle.
                float hold = Mathf.Clamp01((grab - 0.45f) * 2.5f);
                float f = (520f + sl * 26f) * (0.9f + 0.22f * grab) * (1f + n * 0.05f);
                squealPhase += f / rate;
                if (squealPhase >= 1f) squealPhase -= 1f;
                float a = squealPhase * 6.2832f;
                float howl = Mathf.Sin(a) * 0.5f + Mathf.Sin(a * 2f) * 0.3f + Mathf.Sin(a * 3f) * 0.16f;
                squeal.Run(n, 800f + sl * 22f, 1.1f, rate);
                s += (howl * hold * 0.34f + squeal.Band * (0.1f + 0.16f * grab)) * hard;
            }
            return s * (0.25f + 1f * grab);   // the whole tyre swells as it bites and drops as it lets go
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
