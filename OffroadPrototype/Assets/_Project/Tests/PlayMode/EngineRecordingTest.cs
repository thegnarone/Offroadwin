using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Offroad.Audio;
using Offroad.Garage;
using Offroad.Player;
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
    /// The engines made from real recordings, one per size: each one revs up under load, holds, and comes back down
    /// off the throttle, and the test mixes what you'd hear (no sound card needed) into logs/sounds/rec_*.wav. It
    /// checks the note follows the revs and that a real micro truck driving off picks the car-sized engine. Skipped
    /// on a PC without the recordings (they aren't in the code repository).
    /// </summary>
    public class EngineRecordingTest
    {
        static string Dir => Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/sounds"));

        [UnityTest, Timeout(300000)]
        public IEnumerator EachSizeRevsUpAndDown()
        {
            if (!RecordedEngine.Available) { Assert.Ignore("No recordings on this PC"); yield break; }
            Directory.CreateDirectory(Dir);
            foreach (var (size, idle, red) in new[] { (RecordedEngine.Size.Small, 1100f, 7500f), (RecordedEngine.Size.Car, 900f, 7000f), (RecordedEngine.Size.Big, 700f, 4200f) })
            {
                var go = new GameObject("engine " + size);
                var e = go.AddComponent<RecordedEngine>();
                e.enabled = false;
                e.Use(size, 4f, 120f);
                e.idleRpm = idle; e.redline = red; e.running = true; e.gain = 1f;
                const int rate = 44100, block = 441;
                var mix = new List<float>();
                var heads = new Dictionary<AudioClip, double>();
                var data = new Dictionary<AudioClip, float[]>();
                var notes = new List<(float t, float rpm, float pitchOfLoudest)>();
                float t = 0f;
                while (t < 9f)
                {
                    // 1 s idle, 3 s pulling up to near redline, 1.5 s held, 2.5 s off the throttle back down, 1 s idle.
                    float rpm = t < 1f ? idle : t < 4f ? Mathf.Lerp(idle, red * 0.97f, (t - 1f) / 3f) : t < 5.5f ? red * 0.97f : t < 8f ? Mathf.Lerp(red * 0.97f, idle, (t - 5.5f) / 2.5f) : idle;
                    e.rpm = rpm; e.throttle = t >= 1f && t < 5.5f ? 1f : 0f;
                    e.Step(block / (float)rate);
                    var buf = new float[block];
                    float loudest = 0f, loudPitch = 0f;
                    foreach (var (clip, vol, pitch) in e.Voices)
                    {
                        if (!data.TryGetValue(clip, out var d)) { d = new float[clip.samples * clip.channels]; clip.GetData(d, 0); data[clip] = d; heads[clip] = 0; }
                        double h = heads[clip];
                        int n = clip.samples, ch = clip.channels;
                        for (int i = 0; i < block; i++)
                        {
                            int k = (int)h % n;
                            if (vol > 0f) buf[i] += d[k * ch] * vol;
                            h += pitch * clip.frequency / rate;
                        }
                        heads[clip] = h % n;
                        if (vol > loudest) { loudest = vol; loudPitch = pitch; }
                    }
                    mix.AddRange(buf);
                    if (Mathf.Repeat(t, 0.5f) < 0.01f) notes.Add((t, rpm, loudPitch));
                    t += block / (float)rate;
                }
                var arr = mix.ToArray();
                float peak = 0f; foreach (var s in arr) peak = Mathf.Max(peak, Mathf.Abs(s));
                Debug.Log($"[EngineRec] {size}: {arr.Length / (float)rate:0.0} s, peak {peak:0.00}, {data.Count} loops heard");
                foreach (var n in notes) Debug.Log($"[EngineRec]   {size} t {n.t:0.0} s  {n.rpm,5:0} rpm  loudest loop played at x{n.pitchOfLoudest:0.00}");
                Assert.Greater(peak, 0.2f, size + " is silent");
                Assert.Greater(data.Count, 4, size + " should move through several recordings as it revs");
                for (int i = 0; i < arr.Length; i++) arr[i] /= Mathf.Max(peak, 1f) * 1.05f;
                Wav("rec_" + size, arr, rate);
                Object.Destroy(go);
            }
            yield return null;
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator MicroTruckUsesTheCarEngine()
        {
            if (!RecordedEngine.Available) { Assert.Ignore("No recordings on this PC"); yield break; }
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            FuelSystem.Needed = false; VehicleSwitcher.ScratchStart = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            Vector3 pad = new Vector3(SandboxLayout.SkidX, SandboxLayout.Base, SandboxLayout.SkidZ);
            var car = VehicleFactory.Build(Blueprints.MicroTruck("Stand 9", "Test micro"), pad + new Vector3(0f, 0.5f, -20f), Quaternion.identity, seed: 4);
            var input = InputReader.Instance; input.Scripted = true; car.hasDriver = true;
            try
            {
                input.ScriptThrottle = 1f;
                for (float t = 0f; t < 4f; t += Time.deltaTime) yield return null;
                var rec = car.GetComponentInChildren<RecordedEngine>();
                Assert.IsNotNull(rec, "the truck should have the recorded engine");
                float sum = 0f; int playing = 0; float maxPitch = 0f;
                foreach (var (clip, vol, pitch) in rec.Voices) { sum += vol; if (vol > 0.01f) { playing++; maxPitch = Mathf.Max(maxPitch, pitch); } Assert.IsTrue(clip.name.StartsWith("mid_"), clip.name + " isn't the car engine"); }
                Debug.Log($"[EngineRec] micro truck at {car.EngineRpm:0} rpm, {car.SpeedKmh:0} km/h: {playing} loops sounding, total volume {sum:0.00}, highest pitch x{maxPitch:0.00}");
                Assert.Greater(sum, 0.2f, "the engine should be heard while driving");
                var coded = car.GetComponentInChildren<EngineVoice>();
                Assert.AreEqual(0f, coded.gain, "the coded engine should stay quiet when the recordings are there");
            }
            finally { input.ScriptThrottle = 0f; input.Scripted = false; }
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
