using System;
using System.Collections.Generic;
using Offroad.Audio;
using Offroad.Player;
using Offroad.Saving;
using Offroad.UI;
using Offroad.World;
using UnityEngine;

namespace Offroad.Yard
{
    /// <summary>A place you can walk up to and use: press E, or hold the button for a job that takes a while.</summary>
    public class YardSpot
    {
        public Vector3 at;
        public float reach = 2.4f;
        /// <summary>What it says when you look at it (null: it isn't there right now).</summary>
        public Func<string> text;
        public Action press;
        /// <summary>The turn button (R), if it does anything here.</summary>
        public Action turn;
        /// <summary>Seconds of holding the button, and whether you may (it says why not itself).</summary>
        public float seconds;
        public Func<bool> may;
        public Action done;
        public Action<float> working;
        public float progress;

        /// <summary>The button is down (or not) while you look at it. True while it's being worked on.</summary>
        public bool Hold(bool down, bool pressed, float dt)
        {
            if (done == null) return false;
            if (!down || (pressed || progress > 0f) && may != null && !may()) { progress = 0f; return false; }
            if (!pressed && progress <= 0f) return false;   // held since before you looked here
            progress += dt / Mathf.Max(0.1f, seconds);
            working?.Invoke(dt);
            if (progress >= 1f) { progress = 0f; done(); }
            return true;
        }
    }

    /// <summary>The house's few comforts: the bed, the radio and the map table. (YardJobs adds its own spots.)</summary>
    public static class YardSpots
    {
        public static readonly List<YardSpot> All = new List<YardSpot>();

        /// <summary>The spot you're looking at, within reach.</summary>
        public static YardSpot Aim(Vector3 body, Ray look)
        {
            YardSpot best = null; float bestOff = 0.75f;
            foreach (var s in All)
            {
                if (Vector3.Distance(s.at, body) > s.reach) continue;
                Vector3 to = s.at - look.origin;
                if (Vector3.Dot(to, look.direction) < 0f) continue;
                float off = Vector3.Cross(look.direction, to).magnitude;
                if (off < bestOff && s.text() != null) { bestOff = off; best = s; }
            }
            return best;
        }

        static string Use => InputReader.Button("E", "X", "Square");

        static readonly string[] OnTheAir =
        {
            "...kkhh... anybody got eyes on my left rear wheel? Last seen going past me downhill... kkh",
            "...and the weather for the valley: mud. Back to you... kkhh",
            "...Ray, this is Doreen. I know you can hear me. Where is my car, Ray... kkhh",
            "...fishing report from the creek: one station wagon, nose down, not biting... kkh",
            "...breaker breaker, this is Big Dennis. I have lost Big Dennis... kkh",
            "...no, YOU turn it off and on again. It's a river... kkhhh",
            "...selling one winch, slightly used. Also one tree, still attached... kkh",
            "...that yard east of town? Some fool bought it. Never even looked... kkhh",
            "...if you can hear this you're on the wrong channel, and so am I... kkh",
            "...tip of the day: the ground is softer than it looks, and so is my axle... kkhh",
            "...plane came down up the far end years back. Nobody's been daft enough to fetch what's in it... kkh",
            "...kkhh... (somebody is eating crisps)",
        };
        static int tuned = -1;

        public static void SetUp()
        {
            All.Clear();
            if (!SandboxTown.AtYard) return;
            All.Add(new YardSpot { at = SandboxYard.Bed, text = () => $"Your bed. It came with the place\n{Use}  lie down for a bit (saves the game)", press = Sleep });
            All.Add(new YardSpot { at = SandboxYard.Radio, text = () => $"CB radio\n{Use}  see who's about", press = Listen });
            All.Add(new YardSpot
            {
                at = SandboxYard.MapTable, text = () => $"The old owner's map of the valley\n{Use}  look at the rings",
                press = () => Notice.Show("Ringed in pencil: the wood and stones south of the road. Scrap along the east road. And far up the valley, past everything: a plane"),
            });
        }

        static void Sleep()
        {
            if (SaveGame.Instance != null) { SaveGame.Instance.Save(); Notice.Show("You shut your eyes for a minute. Something runs over your foot. (Game saved)"); }
            else Notice.Show("The mattress crunches");
        }

        static void Listen()
        {
            tuned = tuned < 0 ? UnityEngine.Random.Range(0, OnTheAir.Length) : (tuned + 1) % OnTheAir.Length;
            Sfx.At("radio", SandboxYard.Radio, 0.7f, 1f, 2f);
            Notice.Show(OnTheAir[tuned]);
        }
    }
}
