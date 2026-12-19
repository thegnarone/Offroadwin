using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Offroad.Player
{
    /// <summary>
    /// The player as a real rigged person: the Quaternius base body (CC0) dressed in code as a mechanic in coloured
    /// overalls, boots and a cap, animated with the Quaternius Universal Animation Library (CC0, same skeleton).
    /// Files live in Resources/Worker. The clips are blended from how fast the root moves, so it needs nothing
    /// from game code but <see cref="PlayerLook.action"/> and <see cref="PlayerLook.grounded"/>.
    /// To change the body later: drop another humanoid FBX in Resources/Worker and point <see cref="BodyName"/> at it.
    /// </summary>
    public class WorkerLook : PlayerLook
    {
        public static string BodyName = "Superhero_Male_FullBody";
        public const float Height = 1.75f;

        // Loaded once and shared by every player.
        static GameObject body;
        static AnimationClip[] clips;
        static Mesh splitMesh;
        static bool looked;

        /// <summary>Debug: every clip name in the animation library.</summary>
        public static IEnumerable<string> ClipNames { get { Load(); foreach (var c in clips) yield return c.name; } }

        Animator animator;
        Transform rightHand;
        /// <summary>The hand that holds the tool.</summary>
        public Transform RightHand => rightHand != null ? rightHand : rightHand = animator != null ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationLayerMixerPlayable layers;
        AnimationClipPlayable[] slots;
        float[] naturalSpeed;
        Vector3 lastPos;
        bool started;
        float speed, carry, work, air;

        // Mixer inputs: what each one is, and the clip names to look for (first match wins).
        enum Slot { Idle, Walk, Jog, Sprint, Air, Work, Count }
        static readonly string[][] Wanted =
        {
            new[] { "Idle_Loop", "Idle" },
            new[] { "Walk_Loop", "Walk_Fwd", "Walk" },
            new[] { "Jog_Fwd_Loop", "Jog_Loop", "Jog" },
            new[] { "Sprint_Loop" },
            new[] { "Jump_Loop", "Fall", "Jump" },
            new[] { "Fixing_Kneeling", "Crouch_Idle_Loop", "Interact" },
        };
        // How fast the clip itself walks (m/s), so feet don't slide when we speed it up or slow it down.
        static readonly float[] Natural = { 0f, 1.4f, 3.4f, 6.2f, 0f, 0f };

        static void Load()
        {
            if (looked) return;
            looked = true;
            body = Resources.Load<GameObject>("Worker/" + BodyName);
            var all = Resources.LoadAll<AnimationClip>("Worker/UAL1_Standard");
            var list = new List<AnimationClip>();
            foreach (var c in all) if (c != null && !c.name.StartsWith("__preview__")) list.Add(c);
            clips = list.ToArray();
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

        /// <summary>Make a worker under `parent`, or null if the model files aren't there (then use the mannequin).</summary>
        public static new WorkerLook Build(Transform parent, Color overalls)
        {
            Load();
            if (body == null || clips.Length == 0) return null;
            var go = Instantiate(body, parent, false);
            go.name = "Worker";
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // the model faces -Z; the player faces +Z
            var anim = go.GetComponentInChildren<Animator>();
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman) { Destroy(go); return null; }

            var w = go.AddComponent<WorkerLook>();
            w.animator = anim;
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = null;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            w.Dress(overalls);
            w.FitHeight();
                        w.StartAnimation();
            return w;
        }

        void FitHeight()
        {
            var r = GetComponentInChildren<SkinnedMeshRenderer>();
            if (r == null) return;
            float h = r.sharedMesh.bounds.size.y * r.transform.lossyScale.y / Mathf.Max(transform.lossyScale.y, 0.0001f);
            // The mesh's own bounds are in the renderer's space; fall back to the world box if that looks wrong.
            if (h < 0.5f || h > 4f) h = r.bounds.size.y / Mathf.Max(transform.lossyScale.y, 0.0001f);
            if (h > 0.5f && h < 4f) transform.localScale *= Height / h;
        }

        // ------------------------------------------------------------------ clothes

        void Dress(Color overalls)
        {
            var skinTex = Resources.Load<Texture2D>("Worker/T_Superhero_Male_Ligh");
            var skinNormal = Resources.Load<Texture2D>("Worker/T_Superhero_Male_Normal");
            var skin = Mat("Worker skin", Color.white, 0.35f, skinTex, skinNormal, 1f);
            var suit = Mat("Worker overalls", overalls, 0.18f, null, null, 0f);
            var boots = Mat("Worker boots", new Color(0.13f, 0.1f, 0.08f), 0.3f, null, null, 0f);
            var eye = Mat("Worker eyes", Color.white, 0.8f, Resources.Load<Texture2D>("Worker/T_Eye_Brown"), null, 0f);

            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                string n = r.name.ToLowerInvariant();
                if (n.Contains("eye") && !n.Contains("brow")) { r.sharedMaterial = eye; continue; }
                if (n.Contains("brow") || n.Contains("lash") || n.Contains("hair")) { r.sharedMaterial = Mat("Worker brows", new Color(0.12f, 0.09f, 0.07f), 0.2f, null, null, 0f); continue; }
                var split = Split(r);
                if (split != null)
                {
                    r.sharedMesh = split;
                    r.sharedMaterials = new[] { suit, skin, boots };
                }
                else r.sharedMaterial = suit;
            }

            // A work cap, so the head reads at a distance and the look stays neutral.
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head != null)
            {
                var cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(cap.GetComponent<Collider>());
                cap.name = "Cap";
                cap.transform.SetParent(head, false);
                capFor = cap.transform;
                cap.GetComponent<Renderer>().sharedMaterial = suit;
                var brim = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(brim.GetComponent<Collider>());
                brim.name = "Brim";
                brim.transform.SetParent(cap.transform, false);
                brim.transform.localPosition = new Vector3(0f, -0.12f, 0.42f);
                brim.transform.localScale = new Vector3(0.85f, 0.02f, 0.7f);
                brim.GetComponent<Renderer>().sharedMaterial = suit;
            }
        }

        Transform capFor;

        /// <summary>Place the cap on the head once the model is scaled (head size from the head bone to the top of the mesh).</summary>
        void FitCap()
        {
            if (capFor == null) return;
            var head = capFor.parent;
            // Cap sizes are in metres; undo the head bone's own world scale.
            float s = Mathf.Max(head.lossyScale.x, 0.0001f);
            capFor.localScale = Vector3.one * (0.215f * (transform.parent != null ? transform.parent.lossyScale.y : 1f) / s);
            float world = transform.parent != null ? transform.parent.lossyScale.y : 1f;   // metres in the player's own scale
            capFor.position = head.position + transform.up * 0.15f * world - transform.forward * 0.015f * world;   // -forward is the face side
            capFor.rotation = transform.rotation * Quaternion.Euler(4f, 180f, 0f);   // brim over the face
            var sc = capFor.localScale; sc.y *= 0.62f; capFor.localScale = sc;
            capFor = null;
        }

        /// <summary>Copy the body mesh into three parts by which bone moves each triangle: clothes, bare skin (head and hands), boots.</summary>
        Mesh Split(SkinnedMeshRenderer r)
        {
            if (splitMesh != null) return splitMesh;
            var src = r.sharedMesh;
            if (src == null || !src.isReadable || src.subMeshCount < 1) return null;
            var bones = r.bones;
            var kind = new int[bones.Length];   // 0 clothes, 1 skin, 2 boots
            void Mark(HumanBodyBones hb, int k)
            {
                var t = animator.GetBoneTransform(hb);
                if (t == null) return;
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null && (bones[i] == t || bones[i].IsChildOf(t))) kind[i] = k;
            }
            Mark(HumanBodyBones.Neck, 1);
            Mark(HumanBodyBones.Head, 1);
            Mark(HumanBodyBones.LeftHand, 1);
            Mark(HumanBodyBones.RightHand, 1);
            Mark(HumanBodyBones.LeftFoot, 2);
            Mark(HumanBodyBones.RightFoot, 2);

            var weights = src.boneWeights;
            if (weights == null || weights.Length != src.vertexCount) return null;
            var lower = new List<int>[] { new List<int>(), new List<int>(), new List<int>() };
            int VertexKind(int v) => kind[weights[v].boneIndex0];
            for (int sm = 0; sm < src.subMeshCount; sm++)
            {
                var tris = src.GetTriangles(sm);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int a = VertexKind(tris[i]), b = VertexKind(tris[i + 1]), c = VertexKind(tris[i + 2]);
                    int k = a == b || a == c ? a : b == c ? b : 0;
                    lower[k].Add(tris[i]); lower[k].Add(tris[i + 1]); lower[k].Add(tris[i + 2]);
                }
            }
            var m = Instantiate(src);
            m.name = src.name + " (dressed)";
            m.subMeshCount = 3;
            for (int k = 0; k < 3; k++) m.SetTriangles(lower[k], k);
            splitMesh = m;
            return m;
        }

        static Material Mat(string name, Color c, float smooth, Texture2D albedo, Texture2D normal, float bump)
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
                m.SetTextureScale("_BaseColorMap", Vector2.one);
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
            speed = Mathf.Lerp(speed, flat, 1f - Mathf.Exp(-10f * dt));

            carry = Mathf.MoveTowards(carry, action == Action.Carry ? 1f : 0f, dt * 4f);
            work = Mathf.MoveTowards(work, action == Action.Work && speed < 0.5f ? 1f : 0f, dt * 3f);
            air = Mathf.MoveTowards(air, grounded ? 0f : 1f, dt * 6f);

            // Ground movement: idle -> walk -> jog -> sprint by speed.
            float idle, walk = 0f, jog = 0f, sprint = 0f;
            if (speed < 1.4f) { walk = Mathf.Clamp01(speed / 1.0f); idle = 1f - walk; }
            else if (speed < 4.5f) { float t = Mathf.InverseLerp(2.2f, 4.0f, speed); jog = t; walk = 1f - t; idle = 0f; }
            else { float t = Mathf.InverseLerp(5.2f, 7.5f, speed); sprint = t; jog = 1f - t; idle = 0f; }
            float ground = (1f - air) * (1f - work);
            float[] wts = { idle * ground, walk * ground, jog * ground, sprint * ground, air, work * (1f - air) };
            for (int i = 0; i < wts.Length; i++)
            {
                if (!slots[i].IsValid()) continue;
                mixer.SetInputWeight(i, wts[i]);
                if (naturalSpeed[i] > 0f) slots[i].SetSpeed(Mathf.Clamp(speed / naturalSpeed[i], 0.6f, 1.6f));
            }
            if (layers.GetInputCount() > 1 && layers.GetInput(1).IsValid()) layers.SetInputWeight(1, carry * (1f - work));
        }

        void LateUpdate()
        {
            FitCap();
        }
    }
}
