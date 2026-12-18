using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>
    /// A continuous sound made in code, sample by sample (engine, tyres, wind, winch motor). The source plays a
    /// silent-ish constant clip so Unity treats it as a normal 3D sound (distance and left/right), and the
    /// subclass fills in the actual wave on the audio thread. Main-thread code only sets plain float fields.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public abstract class SynthVoice : MonoBehaviour
    {
        protected AudioSource source;
        protected float rate = 44100f;
        static AudioClip one;

        /// <summary>Overall loudness this frame, 0..1 (smoothed on the audio thread).</summary>
        public float gain;
        float gainNow;

        protected virtual void Awake()
        {
            rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 44100;
            source = GetComponent<AudioSource>();
            if (one == null)
            {
                var data = new float[4410];
                for (int i = 0; i < data.Length; i++) data[i] = 1f;
                one = AudioClip.Create("constant one", data.Length, 1, 44100, false);
                one.SetData(data, 0);
            }
            source.clip = one;
            source.loop = true;
            source.playOnAwake = false;
            source.volume = 1f;
        }

        protected virtual void Start()
        {
            source.Play();
        }

        /// <summary>Tests and tools: make `n` samples now, at 44.1 kHz, without the audio device.</summary>
        public float[] Render(int n)
        {
            rate = 44100f;
            var o = new float[n];
            for (int i = 0; i < n; i++) o[i] = Mathf.Clamp(Sample(), -1f, 1f);
            return o;
        }

        /// <summary>One sample of the sound, roughly -1..1. Audio thread.</summary>
        protected abstract float Sample();

        void OnAudioFilterRead(float[] data, int channels)
        {
            float target = gain;
            for (int i = 0; i < data.Length; i += channels)
            {
                gainNow += (target - gainNow) * 0.0015f;
                float s = gainNow > 0.0005f ? Sample() * gainNow : 0f;
                if (s > 1f) s = 1f; else if (s < -1f) s = -1f;
                for (int c = 0; c < channels; c++) data[i + c] *= s;
            }
        }
    }
}
