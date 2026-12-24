using System.Collections;
using System.IO;
using NUnit.Framework;
using Offroad.Audio;
using Offroad.Player;
using Offroad.Terrain;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// The sounds: every short sound exists and isn't silent or broken, the engine and tyre voices make sane
    /// waves, and a driven truck gets its sound hooked up with the right ground. Writes WAV files to
    /// logs/sounds so they can be listened to.
    /// </summary>
    public class SoundTest
    {
        static string Dir => Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/sounds"));

        static readonly string[] Names = { "clunk", "impact", "impact_soft", "ratchet", "clink", "thud", "pickup",
            "step_hard", "step_dirt", "step_grass", "step_gravel", "step_mud", "step_sand", "step_snow", "bird" };

        [Test]
        public void EveryShortSoundIsThereAndClean()
        {
            Directory.CreateDirectory(Dir);
            foreach (var n in Names)
            {
                var clips = SoundBank.Get(n);
                Assert.Greater(clips.Length, 0, n);
                var c = clips[0];
                var data = new float[c.samples * c.channels];
                c.GetData(data, 0);
                float peak = 0f, energy = 0f;
                foreach (var s in data) { Assert.IsFalse(float.IsNaN(s), n + " has NaN"); peak = Mathf.Max(peak, Mathf.Abs(s)); energy += s * s; }
                Assert.Greater(peak, 0.1f, n + " is silent");
                Assert.LessOrEqual(peak, 1.0001f, n + " clips");
                Debug.Log($"[Sound] {n}: {c.length:0.00} s, peak {peak:0.00}, rms {Mathf.Sqrt(energy / data.Length):0.000}, {(SoundBank.Recorded(n) ? "recorded" : "coded")}");
                Wav(n, data, c.frequency);
            }
        }

        [Test]
        public void EngineAndTyreVoicesSoundSane()
        {
            Directory.CreateDirectory(Dir);
            var go = new GameObject("voices");
            go.AddComponent<AudioSource>();
            var engine = go.AddComponent<EngineVoice>();
            var loud = new System.Collections.Generic.Dictionary<(float, float), float>();
            foreach (var (rpm, thr) in new[] { (800f, 0f), (2500f, 0.3f), (4500f, 1f), (6200f, 1f), (1500f, 1f) })
            {
                engine.rpm = rpm; engine.throttle = thr;
                engine.Render(44100);   // settle
                var d = engine.Render(44100 * 2);
                float rms = Rms(d);
                Assert.Greater(rms, 0.01f, $"engine {rpm} silent");
                // The loudest repeating period should be the firing rate (3 cylinders: rpm / 40 Hz) or a multiple.
                float hz = Period(d, 15f, 400f);
                Debug.Log($"[Sound] engine {rpm} rpm, throttle {thr:0.0}: rms {rms:0.000}, peak {Peak(d):0.00}, strongest pitch {hz:0} Hz (firing {rpm / 40f:0} Hz)");
                Debug.Log($"[Sound]   brightness {Bright(d):0} Hz, liveliness {Liveliness(d):0.00}");
                loud[(rpm, thr)] = rms;
                Assert.Less(Peak(d), 1f, $"engine {rpm} clips");
                Wav($"engine_{rpm:0}_{thr:0.0}", d, 44100);
            }
            Assert.Greater(loud[(4500f, 1f)], loud[(800f, 0f)] * 2f, "foot down should be much louder than idling");
            // Flat out with the wheels spinning: on the limiter it stutters rather than holding one note.
            engine.rpm = 6500f; engine.throttle = 1f; engine.spin = 1f;
            engine.Render(44100);
            var limit = engine.Render(44100 * 3);
            Debug.Log($"[Sound] engine on the limiter: rms {Rms(limit):0.000}, peak {Peak(limit):0.00}, brightness {Bright(limit):0} Hz, liveliness {Liveliness(limit):0.00}");
            Assert.Greater(Liveliness(limit), 0.1f, "the limiter should stutter");
            Wav("engine_limiter", limit, 44100);
            engine.spin = 0f;
            engine.running = false; engine.Render(100); engine.running = true; engine.rpm = 900f; engine.throttle = 0f;
            Wav("engine_start", engine.Render(44100 * 3), 44100);
            // A rev up and down, to hear the pitch follow.
            var sweep = new float[44100 * 5];
            for (int i = 0; i < sweep.Length; i += 441)
            {
                float t = i / 44100f;
                engine.rpm = t < 2.5f ? Mathf.Lerp(800f, 6000f, t / 2.5f) : Mathf.Lerp(6000f, 800f, (t - 2.5f) / 2.5f);
                engine.throttle = t < 2.5f ? 1f : 0f;
                System.Array.Copy(engine.Render(441), 0, sweep, i, Mathf.Min(441, sweep.Length - i));
            }
            Wav("engine_rev", sweep, 44100);

            var tyres = go.AddComponent<TyreVoice>();
            var steady = new System.Collections.Generic.List<string>();
            for (int g = 0; g < (int)Ground.Count; g++)
            {
                for (int k = 0; k < tyres.roll.Length; k++) { tyres.roll[k] = 0f; tyres.skid[k] = 0f; }
                tyres.roll[g] = 1f; tyres.speed = 12f;
                tyres.Render(22050);
                var d = tyres.Render(44100 * 2);
                Debug.Log($"[Sound] tyres on {(Ground)g}: rms {Rms(d):0.000}, peak {Peak(d):0.00}");
                Assert.Greater(Rms(d), 0.002f, $"tyres on {(Ground)g} silent");
                Wav("tyres_" + (Ground)g, d, 44100);
                tyres.roll[g] = 0.3f; tyres.skid[g] = 1f; tyres.slip = 8f; tyres.tread = 11f; tyres.speed = 3f;
                tyres.Render(22050);
                d = tyres.Render(44100 * 2);
                Debug.Log($"[Sound] skid on {(Ground)g}: rms {Rms(d):0.000}, peak {Peak(d):0.00}, brightness {Bright(d):0} Hz, liveliness {Liveliness(d):0.00}");
                Assert.Less(Peak(d), 1.0001f);
                if (g != (int)Ground.Ice && Liveliness(d) < 0.15f) steady.Add(((Ground)g).ToString());
                Wav("skid_" + (Ground)g, d, 44100);
            }
            Object.DestroyImmediate(go);
            Assert.IsEmpty(steady, "spinning should never be one steady noise");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator DrivenTruckGetsItsSound()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            // On the pavement strip.
            var at = new Vector3(440f, 0f, 545f);
            float y = DeformableTerrain.HeightAt(at, SandboxLayout.Base);
            var truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro S", "Sound micro"), new Vector3(at.x, y + 0.6f, at.z), Quaternion.Euler(0f, -90f, 0f), seed: 5);
            truck.hasDriver = true;
            var input = InputReader.Instance;
            input.Scripted = true;
            input.ScriptThrottle = 1f; input.ScriptBrake = 0f; input.ScriptSteer = 0f;
            float end = Time.time + 3f;
            while (Time.time < end) yield return null;
            var audio = truck.GetComponent<TruckAudio>();
            Assert.IsNotNull(audio, "no truck sound attached");
            var engine = truck.GetComponentInChildren<EngineVoice>();
            var tyres = truck.GetComponentInChildren<TyreVoice>();
            Debug.Log($"[Sound] driving: {truck.SpeedKmh:0} km/h, rpm {engine.rpm:0}, engine gain {engine.gain:0.00}, cylinders {engine.cylinders}, tyre gain {tyres.gain:0.00}, hard {tyres.roll[(int)Ground.Hard]:0.00}, surface {truck.Wheels[0].Surface}");
            var rec = truck.GetComponentInChildren<RecordedEngine>();
            if (rec == null) Assert.Greater(engine.gain, 0.3f);
            else { float heard = 0f; foreach (var v in rec.Voices) heard += v.volume; Assert.Greater(heard, 0.3f, "the recorded engine should be heard"); }
            Assert.AreEqual(3f, engine.cylinders);
            Assert.Greater(tyres.roll[(int)Ground.Hard], 0.05f, "pavement should sound like a road");
            input.Scripted = false;
        }

        /// <summary>How much the loudness moves about: spread of 50 ms loudness over its average. Near 0 is a held drone.</summary>
        static float Liveliness(float[] d)
        {
            const int W = 2205;
            int n = d.Length / W;
            double sum = 0, sq = 0;
            for (int k = 0; k < n; k++)
            {
                double e = 0;
                for (int i = 0; i < W; i++) e += d[k * W + i] * d[k * W + i];
                double r = System.Math.Sqrt(e / W);
                sum += r; sq += r * r;
            }
            double mean = sum / n;
            return (float)(System.Math.Sqrt(System.Math.Max(0, sq / n - mean * mean)) / System.Math.Max(mean, 1e-9));
        }

        /// <summary>Rough brightness in Hz, from how fast the wave moves compared with its size.</summary>
        static float Bright(float[] d)
        {
            double a = 0, b = 0;
            for (int i = 1; i < d.Length; i++) { double x = d[i] - d[i - 1]; a += x * x; b += d[i] * d[i]; }
            return (float)(System.Math.Sqrt(a / System.Math.Max(b, 1e-12)) * 44100 / (2 * System.Math.PI));
        }

        static float Rms(float[] d) { double e = 0; foreach (var s in d) e += s * s; return (float)System.Math.Sqrt(e / d.Length); }
        static float Peak(float[] d) { float p = 0f; foreach (var s in d) p = Mathf.Max(p, Mathf.Abs(s)); return p; }

        /// <summary>Strongest repeat rate in Hz between lo and hi (autocorrelation), on the first half second.</summary>
        static float Period(float[] d, float lo, float hi)
        {
            int n = Mathf.Min(d.Length, 22050);
            int minLag = (int)(44100f / hi), maxLag = (int)(44100f / lo);
            float best = 0f; int bestLag = minLag;
            for (int lag = minLag; lag <= maxLag; lag++)
            {
                double s = 0;
                for (int i = 0; i + lag < n; i += 2) s += d[i] * d[i + lag];
                if (s > best) { best = (float)s; bestLag = lag; }
            }
            return 44100f / bestLag;
        }

        static void Wav(string name, float[] data, int rate)
        {
            using var f = new FileStream(Path.Combine(Dir, name + ".wav"), FileMode.Create);
            using var w = new BinaryWriter(f);
            int bytes = data.Length * 2;
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (var s in data) w.Write((short)(Mathf.Clamp(s, -1f, 1f) * 32000f));
        }
    }
}
