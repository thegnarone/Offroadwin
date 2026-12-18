using Offroad.Player;
using Offroad.Vehicle;
using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>
    /// A person's sounds, yours or another player's: footsteps on whatever is underfoot, the wrench ratcheting
    /// while they work, and a scrape and thud as they pick up and set down parts. Driven by the look's movement
    /// and action, so it needs nothing extra over co-op.
    /// </summary>
    public class PersonAudio : MonoBehaviour
    {
        PlayerLook look;
        Vector3 last;
        float walked, ratchetWait, burst;
        PlayerLook.Action lastAction;
        bool wasGrounded = true, started;

        public static void Attach(PlayerLook l)
        {
            if (l.GetComponent<PersonAudio>() == null) l.gameObject.AddComponent<PersonAudio>().look = l;
        }

        void Update()
        {
            if (look == null) look = GetComponent<PlayerLook>();
            if (look == null) return;
            Vector3 p = transform.position;
            if (!started) { last = p; started = true; lastAction = look.action; }
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 d = p - last; d.y = 0f;
            last = p;
            float speed = d.magnitude / dt;
            if (speed > 20f) speed = 0f;   // teleported

            // Footsteps: one per stride, longer strides when running. A landing thumps too.
            if (look.grounded)
            {
                walked += speed * dt;
                float stride = Mathf.Lerp(0.75f, 1.5f, Mathf.InverseLerp(2f, 7f, speed));
                if (walked > stride && speed > 0.4f)
                {
                    walked = 0f;
                    Sfx.At(StepSound(p), p, Mathf.Lerp(0.35f, 0.8f, Mathf.InverseLerp(1f, 7f, speed)), 1f, 1.5f);
                }
                if (!wasGrounded) Sfx.At(StepSound(p), p, 0.9f, 0.85f, 1.5f);
            }
            wasGrounded = look.grounded;

            // Wrench: bursts of clicks, like cranking a ratchet back and forth.
            if (look.action == PlayerLook.Action.Work)
            {
                ratchetWait -= dt;
                if (ratchetWait <= 0f)
                {
                    burst += 1f;
                    Sfx.At("ratchet", p + transform.forward * 0.5f + Vector3.up * 0.4f, 0.55f, 1f, 1.5f);
                    ratchetWait = burst % 5f == 0f ? Random.Range(0.25f, 0.4f) : 0.075f;
                }
            }
            if (look.action != lastAction)
            {
                Vector3 hands = p + transform.forward * 0.6f + Vector3.up * 0.8f;
                if (look.action == PlayerLook.Action.Carry) Sfx.At("pickup", hands, 0.7f);
                else if (lastAction == PlayerLook.Action.Carry) Sfx.At("thud", p + transform.forward * 0.7f, 0.8f);
                lastAction = look.action;
            }
        }

        static string StepSound(Vector3 p)
        {
            var t = Offroad.Terrain.DeformableTerrain.At(p);
            if (t == null) return "step_hard";
            switch (TyreVoice.Classify(t.SampleSoil(p).Name))
            {
                case Ground.Hard: case Ground.Ice: return "step_hard";
                case Ground.Gravel: return "step_gravel";
                case Ground.Mud: return "step_mud";
                case Ground.Sand: return "step_sand";
                case Ground.Snow: return "step_snow";
                default:
                    string n = t.SampleSoil(p).Name.ToLowerInvariant();
                    return n.Contains("grass") ? "step_grass" : "step_dirt";
            }
        }
    }

    /// <summary>The winch motor whining as it reels, straining under load, and a clink when the hook goes on or off.</summary>
    public class WinchAudio : MonoBehaviour
    {
        Winch winch;
        MotorVoice motor;
        float lastLength;
        bool wasHooked;

        public static void Attach(Winch w)
        {
            if (w.GetComponent<WinchAudio>() == null) w.gameObject.AddComponent<WinchAudio>();
        }

        void Awake()
        {
            winch = GetComponent<Winch>();
            var go = new GameObject("Winch sound");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = winch != null ? winch.hookPoint : Vector3.zero;
            Sfx.Setup3D(go.AddComponent<AudioSource>(), 2f, 60f);
            motor = go.AddComponent<MotorVoice>();
        }

        void Update()
        {
            if (winch == null) return;
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            float rate = Mathf.Abs(winch.Length - lastLength) / dt;
            lastLength = winch.Length;
            bool reeling = winch.Hooked && (winch.Reel != 0 || rate > 0.05f) && rate < 20f;
            motor.spin = reeling ? Mathf.Clamp01(0.35f + rate / Mathf.Max(winch.reelSpeed, 0.1f) * 0.65f) : 0f;
            motor.load = Mathf.Clamp01(winch.Tension / Mathf.Max(winch.maxPull, 1f));
            motor.gain = reeling ? 0.7f : 0f;
            if (winch.Hooked != wasHooked)
            {
                Sfx.At("clink", winch.Hooked ? winch.TargetWorld : winch.HookWorld, 0.6f, 0.8f);
                wasHooked = winch.Hooked;
            }
        }
    }

    /// <summary>Wind around the listener (stronger the faster you go) and the odd bird nearby.</summary>
    public class Ambience : MonoBehaviour
    {
        WindVoice wind;
        Vector3 last;
        float birdWait = 4f;

        void Awake()
        {
            // On a child: the listener's own object can't also host a coded sound.
            var go = new GameObject("Wind");
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            wind = go.AddComponent<WindVoice>();
        }

        void Update()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 p = transform.position;
            float v = (p - last).magnitude / dt;
            last = p;
            wind.moving = v > 60f ? 0f : v;
            wind.gain = 0.22f;
            birdWait -= dt;
            if (birdWait <= 0f)
            {
                birdWait = Random.Range(3f, 11f);
                Vector2 r = Random.insideUnitCircle.normalized * Random.Range(15f, 45f);
                Sfx.At("bird", p + new Vector3(r.x, Random.Range(4f, 12f), r.y), Random.Range(0.12f, 0.3f), Random.Range(0.9f, 1.2f), 6f);
            }
        }
    }
}
