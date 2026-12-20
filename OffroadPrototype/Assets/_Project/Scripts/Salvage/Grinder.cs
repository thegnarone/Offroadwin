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
        public Vector3 Chute => transform.TransformPoint(new Vector3(1.05f, 0.45f, 0f));
        /// <summary>The part being ground now, and how far (0..1).</summary>
        public LoosePart Grinding { get; private set; }
        public float Progress => Grinding != null ? grindTime / GrindSeconds : 0f;

        const float FloorY = 0.62f, Inner = 1.1f, WallH = 0.5f;
        float grindTime, sparkWait;
        Offroad.Audio.MotorVoice motor;
        Transform drum;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Builds the grinder with its back to the garage wall, at ground point `at`.</summary>
        public static Grinder Build(Transform parent, Vector3 at, bool onPosts = false)
        {
            var go = new GameObject("Grinder");
            go.transform.SetParent(parent, false);
            go.transform.position = at;
            var gr = go.AddComponent<Grinder>();
            gr.MakeLook(onPosts);
            return gr;
        }

        void MakeLook(bool onPosts)
        {
            var frame = Surfaces.Worn("Grinder frame", new Color(0.25f, 0.27f, 0.28f), 0.35f, 0.6f, Surfaces.Bump.Grime, 0.7f);
            var paint = Surfaces.Worn("Grinder paint", new Color(0.12f, 0.42f, 0.22f), 0.35f, 0.2f, Surfaces.Bump.Grime, 0.6f);
            var black = Surfaces.Worn("Grinder black", new Color(0.05f, 0.05f, 0.05f), 0.3f, 0.3f, Surfaces.Bump.Grime, 0.5f);
            var hazard = Surfaces.Worn("Grinder hazard", new Color(0.9f, 0.65f, 0.08f), 0.25f, 0f, Surfaces.Bump.Grime, 0.5f);
            float h = Inner * 0.5f;
            // Four legs and the hopper: a floor and four walls, all solid, so a part dropped in stays in.
            foreach (var (x, z) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
                Block("Leg", new Vector3(x * (h - 0.05f), FloorY * 0.5f, z * (h - 0.05f)), new Vector3(0.1f, FloorY, 0.1f), frame, true);
            Block("Hopper floor", new Vector3(0f, FloorY - 0.04f, 0f), new Vector3(Inner + 0.1f, 0.08f, Inner + 0.1f), black, true);
            Block("Hopper wall", new Vector3(-h - 0.04f, FloorY + WallH * 0.5f, 0f), new Vector3(0.08f, WallH, Inner + 0.16f), paint, true);
            Block("Hopper wall", new Vector3(h + 0.04f, FloorY + WallH * 0.5f, 0f), new Vector3(0.08f, WallH, Inner + 0.16f), paint, true);
            Block("Hopper wall", new Vector3(0f, FloorY + WallH * 0.5f, -h - 0.04f), new Vector3(Inner, WallH, 0.08f), paint, true);
            Block("Hopper wall", new Vector3(0f, FloorY + WallH * 0.5f, h + 0.04f), new Vector3(Inner, WallH, 0.08f), paint, true);
            Block("Rim", new Vector3(0f, FloorY + WallH + 0.02f, -h - 0.04f), new Vector3(Inner + 0.16f, 0.04f, 0.1f), hazard, false);
            // The cutter drum you can see through the floor slot, the motor and the chute out the side.
            var d = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(d.GetComponent<Collider>());
            d.name = "Cutter drum";
            d.transform.SetParent(transform, false);
            d.transform.localPosition = new Vector3(0f, FloorY - 0.18f, 0f);
            d.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            d.transform.localScale = new Vector3(0.3f, Inner * 0.45f, 0.3f);
            d.GetComponent<Renderer>().sharedMaterial = frame;
            drum = d.transform;
            Block("Motor", new Vector3(-h - 0.35f, FloorY - 0.1f, 0f), new Vector3(0.5f, 0.45f, 0.45f), paint, true);
            Block("Motor fins", new Vector3(-h - 0.62f, FloorY - 0.1f, 0f), new Vector3(0.05f, 0.38f, 0.38f), black, false);
            var chute = Block("Chute", new Vector3(h + 0.3f, FloorY - 0.15f, 0f), new Vector3(0.6f, 0.06f, 0.5f), frame, true);
            chute.transform.localRotation = Quaternion.Euler(0f, 0f, -25f);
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

        GameObject Block(string name, Vector3 local, Vector3 size, Material m, bool solid)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = local;
            go.AddComponent<MeshFilter>().sharedMesh = Surfaces.MetricBox(size);
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            if (solid) go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        /// <summary>Is this loose part sitting in the hopper?</summary>
        public bool InHopper(LoosePart lp)
        {
            if (lp == null) return false;
            Vector3 p = transform.InverseTransformPoint(lp.Centre);
            return Mathf.Abs(p.x) < Inner * 0.5f + 0.15f && Mathf.Abs(p.z) < Inner * 0.5f + 0.15f && p.y > FloorY - 0.1f && p.y < FloorY + 1.2f;
        }

        /// <summary>Rusted solid: nothing gets ground until somebody frees it up (YardJobs).</summary>
        public static bool Seized;
        LoosePart told;

        void FixedUpdate()
        {
            if (Seized)
            {
                Grinding = null; grindTime = 0f;
                foreach (var lp in LoosePart.All)
                    if (lp != told && Grindable(lp)) { told = lp; Notice.Show("The grinder is rusted solid. Free it up first"); break; }
                return;
            }
            // Keep grinding the same part while it stays put; otherwise look for one.
            if (Grinding == null || !Grindable(Grinding)) { Grinding = null; grindTime = 0f; }
            if (Grinding == null)
                foreach (var lp in LoosePart.All)
                    if (Grindable(lp)) { Grinding = lp; grindTime = 0f; Notice.Show($"Grinding the {lp.Spec?.name}..."); break; }
        }

        bool Grindable(LoosePart lp) => lp != null && !lp.Delivered && !lp.IsBundle && !lp.Stuck && lp.Cart == null && lp.partId != Offroad.Crafting.Crafted.Cart && lp.partId != Offroad.Crafting.Crafted.Sled && !lp.Remote && lp.HeldBy < 0 && lp.StrappedTo == null && InHopper(lp);

        void Update()
        {
            float dt = Time.deltaTime;
            bool on = Grinding != null;
            if (motor != null) { motor.spin = Mathf.MoveTowards(motor.spin, on ? 1f : 0f, dt * 2f); motor.load = on ? 0.6f + 0.3f * Mathf.PerlinNoise(Time.time * 6f, 0f) : 0f; }
            if (drum != null && motor != null) drum.Rotate(Vector3.up, motor.spin * 1400f * dt, Space.Self);
            if (!on) return;
            grindTime += dt;
            sparkWait -= dt;
            if (sparkWait <= 0f)
            {
                sparkWait = 0.12f;
                JoinFx.Sparks(Hopper + Vector3.up * 0.15f + transform.right * UnityEngine.Random.Range(-0.3f, 0.3f), Vector3.up, 6);
                // The part shudders as the cutters bite.
                if (Grinding.Body != null && !Grinding.Body.isKinematic) Grinding.Body.AddForce(UnityEngine.Random.insideUnitSphere * Grinding.Body.mass * 0.3f + Vector3.up * Grinding.Body.mass * 0.15f, ForceMode.Impulse);
            }
            if (grindTime >= GrindSeconds) Finish();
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
            foreach (var (mat, kg) in yield)
            {
                if (!Scrap.IsBundled(mat)) { MaterialStock.Add(mat, kg); straight.Add($"+{kg:0} kg {MaterialStock.Name(mat).ToLowerInvariant()}"); continue; }
                foreach (var b in Scrap.Bundles(kg))
                {
                    var at = Chute + transform.right * (0.15f * (n % 3)) + Vector3.up * (0.25f * (n / 3)) + transform.forward * ((n % 2) * 0.3f - 0.15f);
                    var bundle = Bundles.Spawn(mat, b, at, transform.rotation * Quaternion.Euler(0f, 90f, 0f));
                    bundle.Body.linearVelocity = transform.right * 0.8f + Vector3.up * 0.5f;
                    made.Add(bundle);
                    BundleSpawned?.Invoke(bundle);
                    n++;
                }
            }
            Offroad.Audio.Sfx.At("clunk", Chute, 0.9f, 0.8f, 3f);
            Notice.Show($"{spec?.name} ground down: {made.Count} bundle{(made.Count == 1 ? "" : "s")} out the chute" + (straight.Count > 0 ? $" ({string.Join(", ", straight)} into stock)" : ""));
            return made;
        }
    }
}
