using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>
    /// An engine made from real recordings: short loops cut from a recorded engine revving up under load ("on"),
    /// coming down off the throttle ("off") and ticking over ("idle"), each named for the note it was recorded at
    /// (Resources/SoundsRec/Engine/small_on_73 is the moped under load at 73 firings a second). The two loops nearest
    /// the note the engine should make play together, retuned to it, and the throttle fades between on and off.
    ///
    /// Three sizes: a 50cc moped for little single-cylinder engines, a 2.0 car engine for car-sized ones, a diesel
    /// tractor for the big ones. The loops aren't in the code repository (their licence doesn't allow sharing them):
    /// without them, <see cref="Available"/> is false and the coded engine plays instead.
    /// </summary>
    public class RecordedEngine : MonoBehaviour
    {
        public enum Size { Small, Car, Big }

        class Loop { public AudioClip clip; public float f0; public AudioSource src; }
        class Bank { public Loop idle; public List<Loop> on = new List<Loop>(), off = new List<Loop>(); }

        static Dictionary<Size, Bank> banks;
        static void Load()
        {
            if (banks != null) return;
            banks = new Dictionary<Size, Bank>();
            foreach (var c in Resources.LoadAll<AudioClip>("SoundsRec/Engine"))
            {
                var bits = c.name.Split('_');
                if (bits.Length != 3 || !float.TryParse(bits[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f0)) continue;
                Size size = bits[0] == "small" ? Size.Small : bits[0] == "mid" ? Size.Car : Size.Big;
                if (!banks.TryGetValue(size, out var b)) banks[size] = b = new Bank();
                var l = new Loop { clip = c, f0 = f0 };
                if (bits[1] == "idle") b.idle = l; else if (bits[1] == "on") b.on.Add(l); else b.off.Add(l);
            }
            foreach (var b in banks.Values) { b.on.Sort((x, y) => x.f0.CompareTo(y.f0)); b.off.Sort((x, y) => x.f0.CompareTo(y.f0)); }
        }

        /// <summary>The recordings are on this PC.</summary>
        public static bool Available
        {
            get
            {
                Load();
                if (banks.Count < 3) return false;
                foreach (var b in banks.Values) if (b.idle == null || b.on.Count < 2 || b.off.Count < 1) return false;
                return true;
            }
        }

        // Set from the truck every frame.
        public float rpm = 800f, idleRpm = 700f, redline = 6300f, throttle, spin, gain = 1f;
        public bool running;
        /// <summary>A smaller engine of the same kind sings a little higher.</summary>
        public float tune = 1f;

        Size size; Bank bank;
        readonly List<Loop> mine = new List<Loop>();
        float thr, rpmNow, fade, limiter;
        bool wasRunning;
        float startedAt = -10f, clock;

        /// <summary>Each loop's current volume, pitch and clip, for a test to mix the sound without a sound card.</summary>
        public IEnumerable<(AudioClip clip, float volume, float pitch)> Voices { get { foreach (var l in mine) if (l.src != null) yield return (l.clip, l.src.volume, l.src.pitch); } }

        public void Use(Size s, float near, float far)
        {
            Load();
            if (bank != null && s == size) return;
            foreach (var l in mine) if (l.src != null) Destroy(l.src);
            mine.Clear();
            size = s; bank = banks[s];
            void Add(Loop proto)
            {
                var src = gameObject.AddComponent<AudioSource>();
                Sfx.Setup3D(src, near, far);
                src.clip = proto.clip; src.loop = true; src.volume = 0f; src.playOnAwake = false;
                src.time = Random.value * proto.clip.length * 0.9f;
                src.Play();
                mine.Add(new Loop { clip = proto.clip, f0 = proto.f0, src = src });
            }
            Add(bank.idle); foreach (var l in bank.on) Add(l); foreach (var l in bank.off) Add(l);
        }

        void Update() => Step(Time.deltaTime);

        public void Step(float dt)
        {
            if (bank == null || mine.Count == 0) return;
            clock += dt;
            if (running && !wasRunning) startedAt = clock;
            wasRunning = running;
            fade = Mathf.MoveTowards(fade, running ? 1f : 0f, dt * (running ? 2.5f : 4f));
            thr = Mathf.Lerp(thr, throttle, 1f - Mathf.Exp(-dt * 9f));
            rpmNow = Mathf.Lerp(rpmNow <= 0f ? rpm : rpmNow, rpm, 1f - Mathf.Exp(-dt * 14f));

            // The note: idle rpm plays the idle loop as recorded; redline lands a little past the highest loop.
            var idle = mine[0];
            float onLo = bank.on[0].f0, onHi = bank.on[bank.on.Count - 1].f0;
            float u = Mathf.Clamp01((rpmNow - idleRpm) / Mathf.Max(redline - idleRpm, 100f));
            float note = Mathf.Lerp(idle.f0, onHi * 1.08f, Mathf.Pow(u, 0.85f));
            // A little wander, and flutter as spinning tyres grab and let go.
            note *= 1f + (Mathf.PerlinNoise(clock * 1.7f, 3.1f) - 0.5f) * 0.012f + Mathf.Sin(clock * 31f) * 0.02f * spin;

            // Rev limiter: the spark cuts in and out instead of holding one note.
            float cut = 1f;
            if (rpmNow > redline - 150f && thr > 0.4f) { limiter = (limiter + dt * 11f) % 1f; if (limiter < 0.4f) { cut = 0.35f; note *= 0.96f; } }

            float idleW = 1f - Mathf.SmoothStep(0f, 1f, (note - idle.f0) / Mathf.Max(onLo - idle.f0, 1f));
            float onW = Mathf.Lerp(0.18f, 1f, thr) * (1f - idleW);
            float offW = (1f - Mathf.Lerp(0.18f, 1f, thr)) * (1f - idleW);
            float loud = gain * fade * cut * Mathf.Lerp(0.55f, 1f, Mathf.Max(thr, u * 0.6f));
            // Starting up: it catches and settles.
            if (clock - startedAt < 0.6f) loud *= Mathf.Clamp01((clock - startedAt) / 0.25f);

            Set(idle, dt, idleW * 0.8f * loud, note * tune / idle.f0);
            Layer(1, bank.on.Count, dt, note, onW * loud);
            Layer(1 + bank.on.Count, bank.off.Count, dt, note, offW * 0.7f * loud);
        }

        /// <summary>Of the loops from `first` (sorted by note), the two either side of `note`, faded between and retuned to it.</summary>
        void Layer(int first, int count, float dt, float note, float w)
        {
            int below = first;
            for (int i = first; i < first + count; i++) if (mine[i].f0 <= note) below = i;
            int above = Mathf.Min(below + 1, first + count - 1);
            float t = above == below ? 0f : Mathf.Clamp01(Mathf.InverseLerp(Mathf.Log(mine[below].f0), Mathf.Log(mine[above].f0), Mathf.Log(note)));
            for (int i = first; i < first + count; i++)
            {
                float v = i == below ? (1f - t) : i == above ? t : 0f;
                Set(mine[i], dt, v * w, note * tune / mine[i].f0);
            }
        }

        static void Set(Loop l, float dt, float volume, float pitch)
        {
            var s = l.src;
            if (s == null) return;
            // Quick but not instant, so swapping loops never clicks.
            s.volume = Mathf.MoveTowards(s.volume, Mathf.Clamp01(volume), Mathf.Max(dt, 0.001f) * 6f);
            s.pitch = Mathf.Clamp(pitch, 0.4f, 2.5f);
        }
    }
}
