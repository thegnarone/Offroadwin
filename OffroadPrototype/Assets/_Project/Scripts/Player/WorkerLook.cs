using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Offroad.Player
{
    /// <summary>
    /// The player as a real rigged person: one of the Quaternius base bodies (CC0), reshaped to an everyday build and
    /// dressed in code from an <see cref="Outfits.Outfit"/> (clothes, boots, hair, beard, cap), animated with the
    /// Quaternius Universal Animation Library (CC0, same skeleton). Files live in Resources/Worker.
    /// The clips are blended from how fast the root moves, so it needs nothing from game code but
    /// <see cref="PlayerLook.action"/> and <see cref="PlayerLook.grounded"/>. Movement is kept calm on purpose:
    /// a walk, not a jog, for normal speed, and a standing breath rather than the clip's full sway.
    /// </summary>
    public class WorkerLook : PlayerLook
    {
        // Loaded once and shared by every player.
        static readonly Dictionary<string, GameObject> bodies = new Dictionary<string, GameObject>();
        static AnimationClip[] clips;
        static bool looked;
        static int made;

        /// <summary>Debug: every clip name in the animation library.</summary>
        public static IEnumerable<string> ClipNames { get { Load(); foreach (var c in clips) yield return c.name; } }

        public int Outfit { get; private set; }
        Animator animator;
        Transform rightHand;
        /// <summary>The hand that holds the tool.</summary>
        public Transform RightHand => rightHand != null ? rightHand : rightHand = animator != null ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
        Transform leftHand;
        Transform LeftHand => leftHand != null ? leftHand : leftHand = animator != null ? animator.GetBoneTransform(HumanBodyBones.LeftHand) : null;
        public override Vector3? HoldPoint => RightHand != null && LeftHand != null ? (RightHand.position + LeftHand.position) * 0.5f : (Vector3?)null;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationLayerMixerPlayable layers;
        AnimationClipPlayable[] slots;
        float[] naturalSpeed;
        Vector3 lastPos;
        bool started;
        float speed, carry, work, air;

        // Mixer inputs: what each one is, and the clip names to look for (first match wins).
        // Still is the idle clip held on one frame: mixed with the live idle it keeps a person breathing, not swaying.
        enum Slot { Idle, Walk, Jog, Sprint, Air, Work, Still, Count }
        static readonly string[][] Wanted =
        {
            new[] { "Idle_Loop", "Idle" },
            new[] { "Walk_Loop", "Walk_Fwd", "Walk" },
            new[] { "Jog_Fwd_Loop", "Jog_Loop", "Jog" },
            new[] { "Sprint_Loop" },
            new[] { "Jump_Loop", "Fall", "Jump" },
            new[] { "Fixing_Kneeling", "Crouch_Idle_Loop", "Interact" },
            new[] { "Idle_Loop", "Idle" },
        };
        // How fast the clip itself walks (m/s), so feet don't slide when we speed it up or slow it down.
        static readonly float[] Natural = { 0f, 1.5f, 3.4f, 6.2f, 0f, 0f, 0f };

        static void Load()
        {
            if (looked) return;
            looked = true;
            var all = Resources.LoadAll<AnimationClip>("Worker/UAL1_Standard");
            var list = new List<AnimationClip>();
            foreach (var c in all) if (c != null && !c.name.StartsWith("__preview__")) list.Add(c);
            clips = list.ToArray();
        }

        static GameObject Body(bool female)
        {
            string name = female ? "Superhero_Female_FullBody" : "Superhero_Male_FullBody";
            if (!bodies.TryGetValue(name, out var b)) bodies[name] = b = Resources.Load<GameObject>("Worker/" + name);
            return b;
        }

        /// <summary>Clip name without the "Armature|" the FBX puts in front.</summary>
        static string Short(AnimationClip c) { int bar = c.name.LastIndexOf('|'); return bar >= 0 ? c.name.Substring(bar + 1) : c.name; }

        static AnimationClip Find(string[] names)
        {
            foreach (var n in names)
                foreach (var c in clips)
                    if (Short(c) == n) return c;
            foreach (var n in names)
                foreach (var c in clips)
                    if (c.name.IndexOf(n, System.StringComparison.OrdinalIgnoreCase) >= 0) return c;
            return null;
        }

        /// <summary>Make outfit number `outfit` under `parent`, or null if the model files aren't there (then use the mannequin).</summary>
        public static WorkerLook Build(Transform parent, int outfit) => Build(parent, Outfits.Get(outfit), outfit);

        /// <summary>Make this person (someone in town, say: number -1) under `parent`, or null if the model files aren't there.</summary>
        public static WorkerLook Build(Transform parent, Outfits.Outfit o, int outfit)
        {
            Load();
            var body = Body(o.female);
            if (body == null || clips.Length == 0) return null;
            var go = Instantiate(body, parent, false);
            go.name = "Worker " + o.name;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // the model faces -Z; the player faces +Z
            var anim = go.GetComponentInChildren<Animator>();
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman) { Destroy(go); return null; }

            var w = go.AddComponent<WorkerLook>();
            w.Outfit = outfit;
            w.animator = anim;
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = null;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            w.FitHeight(o.height);
            w.Dress(o);
            w.StartAnimation();
            return w;
        }

        void FitHeight(float height)
        {
            SkinnedMeshRenderer r = null;
            foreach (var s in GetComponentsInChildren<SkinnedMeshRenderer>()) if (r == null || s.sharedMesh.vertexCount > r.sharedMesh.vertexCount) r = s;
            if (r == null) return;
            float h = r.sharedMesh.bounds.size.y * r.transform.lossyScale.y / Mathf.Max(transform.lossyScale.y, 0.0001f);
            // The mesh's own bounds are in the renderer's space; fall back to the world box if that looks wrong.
            if (h < 0.5f || h > 4f) h = r.bounds.size.y / Mathf.Max(transform.lossyScale.y, 0.0001f);
            if (h > 0.5f && h < 4f) transform.localScale *= height / h;
        }

        // ------------------------------------------------------------------ clothes

        void Dress(Outfits.Outfit o)
        {
            string skinName = o.female ? (o.darkSkin ? "T_Superhero_Female_Dark_BaseColor" : "T_Superhero_Female_Light_BaseColor")
                                       : (o.darkSkin ? "T_Superhero_Male_Dark" : "T_Superhero_Male_Ligh");
            var skinTex = Resources.Load<Texture2D>("Worker/" + skinName);
            var skinNormal = Resources.Load<Texture2D>("Worker/" + (o.female ? "T_Superhero_Female_Normal" : "T_Superhero_Male_Normal"));
            var skin = Mat("Worker skin", Color.white, 0.3f, skinTex, skinNormal, 0.6f, 1f);
            // Worn, washed-out cloth: a little grey and dust mixed into every colour.
            Color Worn(Color c) => Color.Lerp(c, new Color(0.47f, 0.44f, 0.39f), 0.18f);
            var top = Mat("Worker top", o.topPattern == Outfits.Pattern.Check ? Color.white : Worn(o.top), 0.12f,
                BodyShaper.Cloth(o.topPattern, Worn(o.top), Worn(o.check)), null, 0f, 14f);
            var bottom = o.coveralls ? top : Mat("Worker trousers", Worn(o.bottom), 0.12f, BodyShaper.Cloth(o.bottomPattern, o.bottom, o.bottom), null, 0f, 14f);
            var boots = Mat("Worker boots", o.boots, 0.28f, null, null, 0f, 1f);
            var eye = Mat("Worker eyes", Color.white, 0.8f, Resources.Load<Texture2D>("Worker/T_Eye_Brown"), null, 0f, 1f);
            var hair = Mat("Worker hair", o.hairColour, 0.25f, null, Resources.Load<Texture2D>("Worker/Hair/T_Hair_1_Normal"), 1f, 1f);
            var capMat = Mat("Worker cap", Worn(o.cap ? o.capColour : o.top), 0.1f, BodyShaper.Cloth(Outfits.Pattern.Canvas, o.capColour, o.capColour), null, 0f, 10f);
            string shapeKey = null;

            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                string n = r.name.ToLowerInvariant();
                if (n.Contains("eye") && !n.Contains("brow")) { r.sharedMaterial = eye; continue; }
                if (n.Contains("brow") || n.Contains("lash") || n.Contains("hair")) { r.sharedMaterial = hair; continue; }
                shapeKey = BodyShaper.Key(r, o);
                var shaped = BodyShaper.Make(r, animator, o);
                if (shaped != null)
                {
                    r.sharedMesh = shaped;
                    r.sharedMaterials = new[] { top, skin, boots, bottom, capMat };
                }
                else r.sharedMaterial = top;
            }

            Attach(o.female ? "Eyebrows_Female" : "Eyebrows_Regular", hair);
            switch (o.hair)
            {
                case Outfits.Hair.Buzzed: Attach("Hair_Buzzed", hair); break;
                case Outfits.Hair.BuzzedFemale: Attach("Hair_BuzzedFemale", hair); break;
                case Outfits.Hair.Parted: Attach("Hair_SimpleParted", hair); break;
                case Outfits.Hair.Long: Attach("Hair_Long", hair); break;
                case Outfits.Hair.Buns: Attach("Hair_Buns", hair); break;
            }
            if (o.beard) Attach("Hair_Beard", hair);

            if (o.cap && shapeKey != null && BodyShaper.Peaks.TryGetValue(shapeKey, out var peak)) Peak(peak, capMat);
        }

        /// <summary>The cap's peak: a curved half-oval out over the brow, on the head bone (the cap itself is part of the body mesh).</summary>
        void Peak((Vector3 at, Vector3 forward, Vector3 up, float width) p, Material m)
        {
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return;
            float k = p.width / 0.19f;   // metres to the bone's own units
            Vector3 f = p.forward, u = p.up, s = Vector3.Cross(u, f);
            const int N = 14;
            var vs = new List<Vector3>();
            var tris = new List<int>();
            for (int face = 0; face < 2; face++)
            {
                Vector3 down = -u * (face * 0.005f * k);
                for (int i = 0; i <= N; i++)
                {
                    float a = Mathf.PI * (i / (float)N - 0.5f), sn = Mathf.Sin(a), cs = Mathf.Cos(a);
                    vs.Add(p.at + down + s * (sn * p.width * 0.47f) - f * (0.012f * k * cs) - u * (0.004f * k));
                    vs.Add(p.at + down + s * (sn * p.width * 0.5f) + f * (0.072f * k * cs) - u * (0.018f * k * cs));
                }
                int b = face * (N + 1) * 2;
                for (int i = 0; i < N; i++)
                {
                    int a0 = b + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                    if (face == 0) tris.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
                    else tris.AddRange(new[] { a0, a1, b0, a1, b1, b0 });
                }
            }
            var mesh = new Mesh { name = "Cap peak" };
            mesh.SetVertices(vs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject("Cap peak");
            go.transform.SetParent(head, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
        }

        /// <summary>
        /// Put on a hair piece. The pieces are skinned to their own copy of the skeleton, so each one's bones are
        /// swapped for the body's bones of the same name; a piece that can't be matched is hung on the head.
        /// </summary>
        void Attach(string file, Material m)
        {
            var prefab = Resources.Load<GameObject>("Worker/Hair/" + file);
            if (prefab == null) return;
            var byName = new Dictionary<string, Transform>();
            foreach (var t in GetComponentsInChildren<Transform>()) if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            var go = Instantiate(prefab, transform, false);
            go.name = file;
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var bones = r.bones;
                bool all = bones.Length > 0;
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] != null && byName.TryGetValue(bones[i].name, out var mine)) bones[i] = mine;
                    else all = false;
                }
                if (all)
                {
                    r.bones = bones;
                    if (r.rootBone != null && byName.TryGetValue(r.rootBone.name, out var root)) r.rootBone = root;
                    r.transform.SetParent(transform, false);
                }
                else if (head != null) r.transform.SetParent(head, true);
                r.sharedMaterial = m;
            }
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                r.sharedMaterial = m;
                if (head != null) r.transform.SetParent(head, true);
            }
            Destroy(go);
        }

        static Material Mat(string name, Color c, float smooth, Texture2D albedo, Texture2D normal, float bump, float tile)
        {
            var template = Resources.Load<Material>("Surfaces/WornLit");
            Material m;
            if (template != null)
            {
                m = new Material(template) { name = name };
                m.SetTexture("_MaskMap", null);
                m.SetTexture("_DetailMap", null);
                m.SetFloat("_MetallicRemapMin", 0f);
                m.SetFloat("_MetallicRemapMax", 0f);
                m.SetFloat("_SmoothnessRemapMin", smooth);
                m.SetFloat("_SmoothnessRemapMax", smooth);
                m.SetTexture("_BaseColorMap", albedo);
                m.SetTextureScale("_BaseColorMap", Vector2.one * tile);
                m.SetTexture("_NormalMap", normal);
                m.SetFloat("_NormalScale", bump);
            }
            else
            {
                var sh = Shader.Find("HDRP/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                m = new Material(sh) { name = name };
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                if (albedo != null && m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", albedo);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }

        // ------------------------------------------------------------------ animation

        void StartAnimation()
        {
            graph = PlayableGraph.Create("Worker");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(graph, "Body", animator);
            int n = (int)Slot.Count;
            mixer = AnimationMixerPlayable.Create(graph, n);
            slots = new AnimationClipPlayable[n];
            naturalSpeed = new float[n];
            for (int i = 0; i < n; i++)
            {
                var clip = Find(Wanted[i]) ?? Find(Wanted[0]);
                if (clip == null) continue;
                slots[i] = AnimationClipPlayable.Create(graph, clip);
                slots[i].SetApplyFootIK(true);
                graph.Connect(slots[i], 0, mixer, i);
                naturalSpeed[i] = Natural[i];
            }
            // Each person breathes on their own beat, so a crew standing about doesn't move as one.
            var idleSlot = slots[(int)Slot.Idle];
            if (idleSlot.IsValid()) idleSlot.SetTime((++made * 0.37f % 1f) * idleSlot.GetAnimationClip().length);
            var still = slots[(int)Slot.Still];
            if (still.IsValid()) { still.SetTime(0.0); still.SetSpeed(0.0); }
            mixer.SetInputWeight(0, 1f);
            // Carrying: the arms (only) take the arms-forward pose from the driving clip, over whatever the legs are doing.
            layers = AnimationLayerMixerPlayable.Create(graph, 2);
            graph.Connect(mixer, 0, layers, 0);
            layers.SetInputWeight(0, 1f);
            var hold = Find(new[] { "Driving_Loop" });
            if (hold != null)
            {
                var holdPlay = AnimationClipPlayable.Create(graph, hold);
                graph.Connect(holdPlay, 0, layers, 1);
                var arms = new AvatarMask();
                for (int b = 0; b < (int)AvatarMaskBodyPart.LastBodyPart; b++) arms.SetHumanoidBodyPartActive((AvatarMaskBodyPart)b, false);
                arms.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
                arms.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
                arms.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
                arms.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
                layers.SetLayerMaskFromAvatarMask(1, arms);
            }
            output.SetSourcePlayable(layers);
            graph.Play();
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }

        /// <summary>How much of the clip's own idle sway is kept (the rest is held still).</summary>
        public static float IdleSway = 0.4f;

        void Update()
        {
            if (!graph.IsValid()) return;
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 p = transform.position;
            if (!started) { lastPos = p; started = true; }
            Vector3 v = (p - lastPos) / dt;
            lastPos = p;
            float flat = new Vector2(v.x, v.z).magnitude;
            if (flat > 20f) flat = 0f;   // teleported
            // Eased, so a change of gait takes a step or two rather than snapping.
            speed = Mathf.Lerp(speed, flat, 1f - Mathf.Exp(-5f * dt));

            carry = Mathf.MoveTowards(carry, action == Action.Carry ? 1f : 0f, dt * 3f);
            work = Mathf.MoveTowards(work, action == Action.Work && speed < 0.5f ? 1f : 0f, dt * 2.5f);
            air = Mathf.MoveTowards(air, grounded ? 0f : 1f, dt * 5f);

            // Ground movement: stand, walk (up to a brisk 2.7 m/s), jog, and a real sprint only at the very top.
            float idle, walk = 0f, jog = 0f, sprint = 0f;
            if (speed < 1.2f) { walk = Mathf.Clamp01(speed / 0.9f); idle = 1f - walk; }
            else if (speed < 5.5f) { float t = Mathf.InverseLerp(2.7f, 3.6f, speed); jog = t; walk = 1f - t; idle = 0f; }
            else { float t = Mathf.InverseLerp(6.0f, 7.5f, speed); sprint = t; jog = 1f - t; idle = 0f; }
            float ground = (1f - air) * (1f - work);
            float[] wts = { idle * ground * IdleSway, walk * ground, jog * ground, sprint * ground, air, work * (1f - air), idle * ground * (1f - IdleSway) };
            for (int i = 0; i < wts.Length; i++)
            {
                if (!slots[i].IsValid()) continue;
                mixer.SetInputWeight(i, wts[i]);
                if (naturalSpeed[i] > 0f) slots[i].SetSpeed(Mathf.Clamp(speed / naturalSpeed[i], 0.6f, 1.8f));
            }
            if (layers.GetInputCount() > 1 && layers.GetInput(1).IsValid()) layers.SetInputWeight(1, carry * (1f - work));
        }

    }
}
