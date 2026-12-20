using System;
using System.Collections.Generic;
using Offroad.Garage;
using Offroad.UI;
using Offroad.World;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// The scrap grinder outside the garage. Drop a junk part into its hopper and leave it: after a few
    /// seconds of noise and sparks it's gone, and bundles of steel, rubber and copper tumble out of the chute
    /// on the side. Other materials in it (aluminium, plastic, concrete, wood) go straight into your stock.
    /// What comes out depends on what the part is made of and how worn it is (Scrap).
    ///
    /// In co-op, the PC that moves the part runs the grinder for it; the bundles it makes are sent to the others.
    /// </summary>
    public class Grinder : MonoBehaviour
    {
        public static Grinder Instance { get; private set; }
        /// <summary>A bundle came out (co-op sends it to the others).</summary>
        public static event Action<LoosePart> BundleSpawned;
        /// <summary>A bundle made some other way (cut up, dug up, gathered): tell the others about it too.</summary>
        public static void Announce(LoosePart lp) => BundleSpawned?.Invoke(lp);
        /// <summary>Seconds a part takes to grind.</summary>
        public static float GrindSeconds = 3f;

        /// <summary>The middle of the hopper's floor, and where bundles come out.</summary>
        public Vector3 Hopper => transform.TransformPoint(new Vector3(0f, FloorY, 0f));
        public Vector3 Chute => transform.TransformPoint(new Vector3(side * 1.05f, 0.45f, 0f));
        /// <summary>The part being ground now, and how far (0..1).</summary>
        public LoosePart Grinding { get; private set; }
        public float Progress => Grinding != null ? grindTime / Seconds : 0f;

        const float FloorY = 0.62f, Inner = 1.1f, WallH = 0.5f;
        float grindTime, sparkWait;
        Offroad.Audio.MotorVoice motor;
        GrinderShow show;
        LoosePart theirs; float theirTime;
        /// <summary>Which side the chute is on, and whether it throws what it makes (the yard's).</summary>
        float side = 1f; bool spits;
        bool painted;
        readonly List<MeshRenderer> sheet = new List<MeshRenderer>();
        static Material green, rust;

        void Repaint()
        {
            painted = Old;
            foreach (var r in sheet) if (r != null) r.sharedMaterial = Old ? rust : green;
        }

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Builds the grinder with its back to the garage wall, at ground point `at`.</summary>
        public static Grinder Build(Transform parent, Vector3 at, bool onPosts = false)
        {
            var go = new GameObject("Grinder");
            go.transform.SetParent(parent, false);
            go.transform.position = at;
            var gr = go.AddComponent<Grinder>();
            if (onPosts) { gr.side = -1f; gr.spits = true; }
            gr.MakeLook(onPosts);
            return gr;
        }

        void MakeLook(bool onPosts)
        {
            var frame = Surfaces.Worn("Grinder frame", new Color(0.25f, 0.27f, 0.28f), 0.35f, 0.6f, Surfaces.Bump.Grime, 0.7f);
            var paint = Surfaces.Worn("Grinder paint", new Color(0.12f, 0.42f, 0.22f), 0.35f, 0.2f, Surfaces.Bump.Grime, 0.6f);
            green = paint;
            rust = Surfaces.Worn("Grinder rust", new Color(0.3f, 0.15f, 0.08f), 0.15f, 0.25f, Surfaces.Bump.Grime, 0.9f);
            var black = Surfaces.Worn("Grinder black", new Color(0.05f, 0.05f, 0.05f), 0.3f, 0.3f, Surfaces.Bump.Grime, 0.5f);
            var hazard = Surfaces.Worn("Grinder hazard", new Color(0.9f, 0.65f, 0.08f), 0.25f, 0f, Surfaces.Bump.Grime, 0.5f);
            float h = Inner * 0.5f;
            show = gameObject.AddComponent<GrinderShow>();
            show.Build(Inner, FloorY, side, frame, black);
            // Four legs and the hopper: a floor and four walls, all solid, so a part dropped in stays in.
            foreach (var (x, z) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
                Block("Leg", new Vector3(x * (h - 0.05f), FloorY * 0.5f, z * (h - 0.05f)), new Vector3(0.1f, FloorY, 0.1f), frame, true);
            Block("Hopper floor", new Vector3(0f, FloorY - 0.04f, 0f), new Vector3(Inner + 0.1f, 0.08f, Inner + 0.1f), null, true);   // you see the rollers, not this
            // The box the rollers sit in: closed all round, so what goes down between them is gone.
            for (int s = -1; s <= 1; s += 2)
            {
                Block("Skirt", new Vector3(0f, FloorY * 0.5f + 0.03f, s * (h - 0.01f)), new Vector3(Inner, FloorY - 0.06f, 0.03f), paint, false);
                Block("Skirt", new Vector3(s * (h - 0.01f), FloorY * 0.5f + 0.03f, 0f), new Vector3(0.03f, FloorY - 0.06f, Inner), paint, false);
                var lip = Block("Feed plate", new Vector3(0f, FloorY + 0.07f, s * (h - 0.1f)), new Vector3(Inner, 0.02f, 0.26f), frame, false);
                lip.localRotation = Quaternion.Euler(s * -38f, 0f, 0f);
            }
            Block("Pit", new Vector3(0f, 0.1f, 0f), new Vector3(Inner, 0.02f, Inner), black, false);
            Block("Hopper wall", new Vector3(-h - 0.04f, FloorY + WallH * 0.5f, 0f), new Vector3(0.08f, WallH, Inner + 0.16f), paint, true);
            Block("Hopper wall", new Vector3(h + 0.04f, FloorY + WallH * 0.5f, 0f), new Vector3(0.08f, WallH, Inner + 0.16f), paint, true);
            Block("Hopper wall", new Vector3(0f, FloorY + WallH * 0.5f, -h - 0.04f), new Vector3(Inner, WallH, 0.08f), paint, true);
            Block("Hopper wall", new Vector3(0f, FloorY + WallH * 0.5f, h + 0.04f), new Vector3(Inner, WallH, 0.08f), paint, true);
            Block("Rim", new Vector3(0f, FloorY + WallH + 0.02f, -h - 0.04f), new Vector3(Inner + 0.16f, 0.04f, 0.1f), hazard, false);
            // The motor and the chute out the side.
            Block("Motor", new Vector3(side * (-h - 0.35f), FloorY - 0.1f, 0f), new Vector3(0.5f, 0.45f, 0.45f), paint, true);
            Block("Motor fins", new Vector3(side * (-h - 0.62f), FloorY - 0.1f, 0f), new Vector3(0.05f, 0.38f, 0.38f), black, false);
            Block("Chute", new Vector3(side * (h + 0.3f), FloorY - 0.15f, 0f), new Vector3(0.6f, 0.06f, 0.5f), frame, true, Quaternion.Euler(0f, 0f, side * -25f));
            // A sign above it on the garage wall.
            var tex = PixelFont.Render("GRINDER", new Color(0.97f, 0.9f, 0.8f), new Color(0.12f, 0.42f, 0.22f));
            var sign = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(sign.GetComponent<Collider>());
            sign.name = "Sign: GRINDER";
            sign.transform.SetParent(transform, false);
            // ...or on two posts of its own, where there is no wall.
            sign.transform.localPosition = onPosts ? new Vector3(0f, 2.25f, 0.95f) : new Vector3(0f, 2.6f, 4.4f);
            if (onPosts) foreach (float px in new[] { -0.6f, 0.6f }) Block("Sign post", new Vector3(px, 1.25f, 0.99f), new Vector3(0.07f, 2.5f, 0.07f), frame, true);
            float w = onPosts ? 1.5f : 2.2f;
            sign.transform.localScale = new Vector3(w, w * tex.height / tex.width, 1f);
            sign.GetComponent<Renderer>().sharedMaterial = Surfaces.Picture("Sign GRINDER", tex);

            var snd = new GameObject("Grinder sound");
            snd.transform.SetParent(transform, false);
            snd.transform.localPosition = new Vector3(0f, FloorY, 0f);
            Offroad.Audio.Sfx.Setup3D(snd.AddComponent<AudioSource>(), 3f, 70f);
            motor = snd.AddComponent<Offroad.Audio.MotorVoice>();
        }

        /// <summary>A box: what you see shakes with the machine, what you bump into stays still.</summary>
        Transform Block(string name, Vector3 local, Vector3 size, Material m, bool solid, Quaternion? turned = null)
        {
            if (solid)
            {
                var hit = new GameObject(name);
                hit.transform.SetParent(transform, false);
                hit.transform.localPosition = local; hit.transform.localRotation = turned ?? Quaternion.identity;
                hit.AddComponent<BoxCollider>().size = size;
            }
            if (m == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(show.Works, false);
            go.transform.localPosition = local; go.transform.localRotation = turned ?? Quaternion.identity;
            go.AddComponent<MeshFilter>().sharedMesh = Surfaces.MetricBox(size);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            if (m == green) sheet.Add(r);
            return go.transform;
        }

        /// <summary>Is this loose part sitting in the hopper?</summary>
        public bool InHopper(LoosePart lp)
        {
            if (lp == null) return false;
            Vector3 p = transform.InverseTransformPoint(lp.Centre);
            return Mathf.Abs(p.x) < Inner * 0.5f + 0.15f && Mathf.Abs(p.z) < Inner * 0.5f + 0.15f && p.y > FloorY - 0.1f && p.y < FloorY + 1.2f;
        }

        /// <summary>The one that came with the yard: it works, but it is slow and half of what goes in is lost, until it is fixed up (YardJobs).</summary>
        public static bool Old;
        const float OldSeconds = 8f, OldShare = 0.65f;
        public static float Seconds => Old ? OldSeconds : GrindSeconds;
        /// <summary>How much of what is in a part comes out.</summary>
        public static float Share => Old ? OldShare : 1f;

        /// <summary>Thrown in by hand. False if it doesn't take that.</summary>
        public static bool Takes(LoosePart lp) => lp != null && !lp.IsBundle && !lp.Keep && lp.Kg <= HeaveKg;
        /// <summary>The most one person can heave up into the hopper. Anything heavier needs a winch or a ramp.</summary>
        const float HeaveKg = 160f;
        public void ThrowIn(LoosePart lp)
        {
            Vector3 to = Hopper + Vector3.up * (0.3f + Mathf.Min(lp.Size * 0.25f, 0.35f));
            lp.Body.position += to - lp.Centre;
            lp.transform.position = lp.Body.position;
            lp.Body.linearVelocity = Vector3.zero; lp.Body.angularVelocity = Vector3.zero;
            lp.Body.WakeUp();
            Offroad.Audio.Sfx.At("clunk", to, 0.7f, 1.1f, 3f);
        }

        void FixedUpdate()
        {
            // Keep grinding the same part while it stays put; otherwise look for one.
            if (Grinding == null || !Grindable(Grinding)) { Grinding = null; grindTime = 0f; }
            // Somebody else's part in it: their PC does the work, but it looks the same here.
            if (theirs != null && !Showing(theirs)) theirs = null;
            if (Grinding == null && theirs == null)
                foreach (var lp in LoosePart.All) if (Showing(lp)) { theirs = lp; theirTime = 0f; break; }
            if (Grinding == null)
                foreach (var lp in LoosePart.All)
                    if (Grindable(lp)) { Grinding = lp; grindTime = 0f; Notice.Show($"Grinding the {lp.Spec?.name}..."); break; }
        }

        bool Showing(LoosePart lp) => lp != null && lp.Remote && !lp.Delivered && !lp.IsBundle && !lp.Stuck && !lp.Keep && lp.Cart == null && lp.HeldBy < 0 && lp.StrappedTo == null && InHopper(lp);

        bool Grindable(LoosePart lp) => lp != null && !lp.Delivered && !lp.IsBundle && !lp.Stuck && lp.Cart == null && lp.partId != Offroad.Crafting.Crafted.Cart && lp.partId != Offroad.Crafting.Crafted.Sled && !lp.Remote && lp.HeldBy < 0 && lp.StrappedTo == null && InHopper(lp);

        void Update()
        {
            float dt = Time.deltaTime;
            bool on = Grinding != null;
            if (theirs != null) theirTime += dt;
            var seen = on ? Grinding : theirs;
            bool runs = seen != null;
            if (painted != Old) Repaint();
            if (motor != null) { motor.spin = Mathf.MoveTowards(motor.spin, runs ? Old ? show.Jammed ? 0.12f : 0.55f + 0.12f * Mathf.Sin(Time.time * 9f) : 1f : 0f, dt * 2f); motor.load = show.Jammed ? 1f : runs ? 0.6f + 0.3f * Mathf.PerlinNoise(Time.time * 6f, 0f) : 0f; }
            show.Run(seen, on ? Progress : Mathf.Min(0.99f, theirTime / Seconds), motor != null ? motor.spin : runs ? 1f : 0f, Old);
            if (!on) return;
            grindTime += dt;
            sparkWait -= dt;
            if (sparkWait <= 0f)
            {
                sparkWait = show.Jammed ? 0.06f : UnityEngine.Random.Range(0.12f, 0.3f);
                JoinFx.Sparks(Hopper + Vector3.up * 0.15f + transform.right * UnityEngine.Random.Range(-0.3f, 0.3f), Vector3.up, 5);
            }
            if (grindTime >= Seconds) Finish();
        }

        /// <summary>The part is gone: bundles out the chute, the rest into stock. Tests call this to skip the wait.</summary>
        public List<LoosePart> Finish()
        {
            var made = new List<LoosePart>();
            var lp = Grinding;
            Grinding = null; grindTime = 0f;
            if (lp == null) return made;
            var spec = lp.Spec;
            var yield = Scrap.Yield(spec, lp.condition);
            lp.Consume();
            var straight = new List<string>();
            int n = 0;
            foreach (var (mat, all) in yield)
            {
                float kg = all * Share;
                if (kg < 0.3f) continue;
                if (!Scrap.IsBundled(mat)) { MaterialStock.Add(mat, kg); straight.Add($"+{kg:0} kg {MaterialStock.Name(mat).ToLowerInvariant()}"); continue; }
                foreach (var b in Scrap.Bundles(kg))
                {
                    var at = Chute + transform.right * (side * 0.15f * (n % 3)) + Vector3.up * (0.25f * (n / 3)) + transform.forward * ((n % 2) * 0.3f - 0.15f);
                    var bundle = Bundles.Spawn(mat, b, at, transform.rotation * Quaternion.Euler(0f, 90f, 0f));
                    // The yard's is none too gentle: it spits them across the yard.
                    bundle.Body.linearVelocity = spits ? transform.right * (side * UnityEngine.Random.Range(4f, 4.8f)) + Vector3.up * UnityEngine.Random.Range(2.2f, 2.8f) : transform.right * 0.8f + Vector3.up * 0.5f;
                    bundle.StowSoon(1.6f);
                    made.Add(bundle);
                    BundleSpawned?.Invoke(bundle);
                    n++;
                }
            }
            Offroad.Audio.Sfx.At("clunk", Chute, 0.9f, 0.8f, 3f);
            Notice.Show($"{spec?.name} ground down: {made.Count} bundle{(made.Count == 1 ? "" : "s")} out the chute, into your stock" + (straight.Count > 0 ? $" ({string.Join(", ", straight)} into stock)" : ""));
            return made;
        }
    }
}
