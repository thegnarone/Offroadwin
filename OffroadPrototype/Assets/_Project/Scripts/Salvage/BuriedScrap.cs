using System;
using Offroad.UI;
using Offroad.Vehicle;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// Scrap stuck half in the ground. It won't move until a winch rope hooked to it pulls harder than the
    /// ground holds it, for a moment. The ground holds it less the more of it is uncovered: dig around it
    /// (the dig tool, T) and it comes free with less pull. A micro truck's winch can only pull as hard as
    /// the truck can hold still, so brace it (handbrake, low range) or back away on a tight rope.
    ///
    /// The PC whose winch pulls it free takes it and tells the others.
    /// </summary>
    [RequireComponent(typeof(LoosePart))]
    public class BuriedScrap : MonoBehaviour
    {
        /// <summary>Newtons it takes to break free when fully buried.</summary>
        public float grip = 20000f;
        /// <summary>Its height, metres (how far it reaches up out of the ground when it's free).</summary>
        public float height = 0.5f;
        /// <summary>Can be lifted out by hand once dug round (not a car).</summary>
        public bool byHand = true;
        /// <summary>What it's stuck in, for the words on screen.</summary>
        public string stuckIn = "the ground";
        /// <summary>What it says when it comes free, if not the usual.</summary>
        public string freedSay;

        /// <summary>It broke free on this PC (co-op tells the others).</summary>
        public static event Action<LoosePart> Freed;

        public LoosePart Part { get; private set; }
        public bool Stuck => Part != null && Part.Stuck;
        /// <summary>Pull in the ropes hooked to it right now, newtons.</summary>
        public float Pull { get; private set; }
        float strain;

        void Awake() => Part = GetComponent<LoosePart>();

        /// <summary>How much of it is under the ground, 0..1 (sampled at its middle and four corners).</summary>
        public float Burial
        {
            get
            {
                var b = PartLooks.Bounds(gameObject);
                float under = 0f;
                int n = 0;
                foreach (var c in new[] { Vector3.zero, new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1) })
                {
                    Vector3 local = b.center + Vector3.Scale(b.extents * 0.8f, c);
                    Vector3 top = transform.TransformPoint(local + Vector3.up * b.extents.y);
                    Vector3 bottom = transform.TransformPoint(local - Vector3.up * b.extents.y);
                    float ground = ScrapPiles.HeightAt(top);
                    float h = Mathf.Max(0.05f, top.y - bottom.y);
                    under += Mathf.Clamp01((ground - bottom.y) / h);
                    n++;
                }
                return under / n;
            }
        }

        /// <summary>The pull it needs to come free now, newtons: its weight to lift, plus the ground's grip on it.</summary>
        public float Breakout
        {
            get
            {
                float bur = Burial;
                float weight = (Part != null && Part.Body != null ? Part.Body.mass : 80f) * 9.81f;
                return weight * 1.2f + grip * bur * bur;
            }
        }

        void FixedUpdate()
        {
            if (!Stuck) { Pull = 0f; return; }
            // Only ropes this PC runs decide it: the pull is worked out the same everywhere, but one PC must call it.
            float pull = 0f, mine = 0f;
            foreach (var w in Winch.All)
            {
                if (!w.Hooked) continue;
                bool onThis = (w.TargetAnchor != null && w.TargetAnchor.transform.IsChildOf(transform)) || (w.hand && w.transform.IsChildOf(transform));
                if (!onThis) continue;
                pull += w.Tension;
                if (w.IsOwner()) mine += w.Tension;
            }
            Pull = pull;
            if (mine <= 0f) { strain = 0f; return; }
            strain = mine > Breakout ? strain + Time.fixedDeltaTime : Mathf.Max(0f, strain - Time.fixedDeltaTime);
            if (strain > 0.35f) Free(SalvageHands.LocalPlayer());
        }

        /// <summary>It comes up out of the ground and is a normal loose part, `owner`'s to move.</summary>
        public void Free(int owner, bool fromNetwork = false)
        {
            if (!Stuck) return;
            Part.Stuck = false;
            Part.owner = owner;
            // Lift it so it rests on the ground instead of in it (the ground's collider would fling it).
            var b = PartLooks.Bounds(gameObject);
            float lowest = float.MaxValue, highestGround = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = transform.TransformPoint(c);
                lowest = Mathf.Min(lowest, p.y);
                highestGround = Mathf.Max(highestGround, ScrapPiles.HeightAt(p));
            }
            float up = Mathf.Max(0f, highestGround - lowest + 0.05f);
            Vector3 pos = transform.position + Vector3.up * up;
            Part.Body.position = pos;
            transform.position = pos;
            Part.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (!Part.Remote) { Part.Body.isKinematic = false; Part.Body.linearVelocity = Vector3.up * 0.5f; }
            Offroad.Audio.Sfx.At(Offroad.Audio.SoundBank.Has("scrapdrop") ? "scrapdrop" : "thud", pos, 1f, Offroad.Audio.SoundBank.Has("scrapdrop") ? 1f : 0.7f, 4f);
            Offroad.Garage.JoinFx.Sparks(pos + Vector3.up * 0.2f, Vector3.up, 10);
            if (!fromNetwork)
            {
                Notice.Show(freedSay ?? $"The {Part.Spec?.name ?? "scrap"} broke free of {stuckIn}!");
                Freed?.Invoke(Part);
            }
        }

        /// <summary>Dug out far enough to lift out by hand.</summary>
        public bool DugOut => byHand && Stuck && Burial < DugOutBelow;
        public const float DugOutBelow = 0.2f;

        /// <summary>The line for the winch readout while a rope pulls on buried scrap, or null.</summary>
        public static string HudLine(Winch w)
        {
            if (w == null || !w.Hooked || w.TargetAnchor == null) return null;
            var b = w.TargetAnchor.GetComponentInParent<BuriedScrap>();
            if (b == null) return Offroad.Wilderness.Wild.HudLine(w);
            if (!b.Stuck) return null;
            return $"Stuck in {b.stuckIn}: pulling {w.Tension / 1000f:0.0} of the {b.Breakout / 1000f:0.0} kN it needs. Dig round it (T) to loosen it.";
        }

        /// <summary>What to show on foot when you look at it.</summary>
        public string Describe()
            => DugOut ? "Dug out: press E to pull it free." : !byHand ? $"Stuck in {stuckIn}. Needs about {Breakout / 1000f:0.0} kN of pull: a come-along to something solid, or a winch.\nDigging round it (T) makes it come easier"
             : $"Stuck in the ground ({Burial * 100f:0}% buried). Needs about {Breakout / 1000f:0.0} kN of pull: hook a winch to it (R in a truck).\nOr dig round it (T): the more you uncover, the easier it comes, and under {DugOutBelow * 100f:0}% you can pull it out by hand.";
    }
}
