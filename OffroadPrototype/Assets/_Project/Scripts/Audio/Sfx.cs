using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>
    /// Plays short sounds in the world, from a small pool of 3D sources so many can overlap.
    /// Also starts the sound for everything at scene start (see <see cref="AudioDirector"/>).
    /// </summary>
    public static class Sfx
    {
        const int PoolSize = 24;
        static AudioSource[] pool;
        static int next;

        /// <summary>Master loudness of the whole game, 0..1 (F2 dev menu).</summary>
        public static float Volume
        {
            get => AudioListener.volume;
            set => AudioListener.volume = Mathf.Clamp01(value);
        }

        static void EnsurePool()
        {
            if (pool != null && pool[0] != null) return;
            var root = new GameObject("Sfx pool");
            Object.DontDestroyOnLoad(root);
            pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("sfx " + i);
                go.transform.SetParent(root.transform, false);
                var s = go.AddComponent<AudioSource>();
                Setup3D(s, 2f, 80f);
                s.playOnAwake = false;
                pool[i] = s;
            }
        }

        /// <summary>Standard settings for a sound that comes from a place in the world.</summary>
        public static void Setup3D(AudioSource s, float near, float far)
        {
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = near;
            s.maxDistance = far;
            s.dopplerLevel = 0.3f;
            s.spread = 30f;
        }

        /// <summary>No sounds, sparks, chips or notices just now (a saved game is being put back).</summary>
        public static bool Muted;

        /// <summary>Play the named sound at a point. Volume 0..1, pitch around 1 (varied a little each time).</summary>
        public static void At(string name, Vector3 position, float volume = 1f, float pitch = 1f, float near = 2f)
        {
            if (Muted || volume <= 0.01f) return;
            EnsurePool();
            // Use a free source, or steal the quietest one.
            AudioSource s = null;
            for (int k = 0; k < PoolSize; k++)
            {
                var c = pool[(next + k) % PoolSize];
                if (!c.isPlaying) { s = c; next = (next + k + 1) % PoolSize; break; }
            }
            if (s == null) { s = pool[next]; next = (next + 1) % PoolSize; }
            s.transform.position = position;
            s.clip = SoundBank.Pick(name);
            s.volume = Mathf.Clamp01(volume);
            s.pitch = pitch * Random.Range(0.94f, 1.06f);
            s.minDistance = near;
            s.Play();
        }
    }
}
