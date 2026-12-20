using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Offroad.World
{
    /// <summary>
    /// Draws thousands of trees, rocks and logs cheaply: each kind is one call however many there are. Things near
    /// the camera get their full shape and shadows; further off trees become two crossed pictures, and small things
    /// drop out. It only draws. What you can bump into (colliders) is added where the things are placed.
    /// </summary>
    public class NatureView : MonoBehaviour
    {
        public static NatureView Instance { get; private set; }

        public struct Part
        {
            public Mesh mesh;
            public Material mat;
            public Part(Mesh mesh, Material mat) { this.mesh = mesh; this.mat = mat; }
        }

        public class Kind
        {
            public string name;
            public Part[] near, far;
            /// <summary>Metres per metre of size: how far away it keeps its full shape, and how far it is drawn at all.</summary>
            public float nearPerSize, farPerSize;
            public readonly List<Matrix4x4> at = new List<Matrix4x4>();
            public readonly List<Vector4> spots = new List<Vector4>();   // position and size
            internal Matrix4x4[] nearNow = new Matrix4x4[64], farNow = new Matrix4x4[64];
            internal int nearCount, farCount;

            public void Add(Vector3 p, Quaternion r, Vector3 scale, float size)
            {
                at.Add(Matrix4x4.TRS(p, r, scale));
                spots.Add(new Vector4(p.x, p.y, p.z, size));
            }
        }

        readonly List<Kind> kinds = new List<Kind>();
        public IReadOnlyList<Kind> Kinds => kinds;
        Vector3 sortedFor = new Vector3(float.MaxValue, 0f, 0f);
        Transform eye;

        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

        /// <summary>One of the materials made by Offroad > Make Nature Looks (null if missing).</summary>
        public static Material Mat(string name)
        {
            if (!mats.TryGetValue(name, out var m) || m == null) mats[name] = m = Resources.Load<Material>("Nature/M_" + name);
            return m;
        }

        public Kind AddKind(string name, float nearPerSize, float farPerSize, Part[] near, Part[] far)
        {
            var k = new Kind { name = name, near = near, far = far, nearPerSize = nearPerSize, farPerSize = farPerSize };
            kinds.Add(k);
            return k;
        }

        /// <summary>Stop drawing this one (it was felled, or pulled out).</summary>
        public void Hide(Kind k, int i) { var s = k.spots[i]; s.w = 0f; k.spots[i] = s; sortedFor = new Vector3(float.MaxValue, 0f, 0f); }
        public void Show(Kind k, int i, float size) { var s = k.spots[i]; s.w = size; k.spots[i] = s; sortedFor = new Vector3(float.MaxValue, 0f, 0f); }

        /// <summary>It stands differently now (bent over, flattened).</summary>
        public void Move(Kind k, int i, in Matrix4x4 m) { k.at[i] = m; sortedFor = new Vector3(float.MaxValue, 0f, 0f); }

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        void LateUpdate()
        {
            if (eye == null) { var c = Camera.main; if (c == null) return; eye = c.transform; }
            DrawFor(eye.position);
        }

        /// <summary>Draws everything for a camera here, this frame. (Tests call it before taking a picture from somewhere else.)</summary>
        public void DrawFor(Vector3 from)
        {
            if ((from - sortedFor).sqrMagnitude > 25f) Sort(from);
            foreach (var k in kinds)
            {
                Draw(k.near, k.nearNow, k.nearCount, ShadowCastingMode.On);
                Draw(k.far, k.farNow, k.farCount, ShadowCastingMode.Off);
            }
        }

        void Sort(Vector3 from)
        {
            sortedFor = from;
            foreach (var k in kinds)
            {
                k.nearCount = k.farCount = 0;
                for (int i = 0; i < k.spots.Count; i++)
                {
                    Vector4 s = k.spots[i];
                    float dx = s.x - from.x, dy = s.y - from.y, dz = s.z - from.z, d2 = dx * dx + dy * dy + dz * dz;
                    float a = k.nearPerSize * s.w, b = k.farPerSize * s.w;
                    if (d2 < a * a) Push(ref k.nearNow, ref k.nearCount, k.at[i]);
                    else if (d2 < b * b) Push(ref k.farNow, ref k.farCount, k.at[i]);
                }
            }
        }

        static void Push(ref Matrix4x4[] list, ref int n, in Matrix4x4 m)
        {
            if (n == list.Length) System.Array.Resize(ref list, n * 2);
            list[n++] = m;
        }

        static readonly Bounds Everywhere = new Bounds(new Vector3(6000f, 500f, 1000f), new Vector3(40000f, 10000f, 40000f));

        public static void Draw(Part[] parts, Matrix4x4[] at, int count, ShadowCastingMode shadows)
        {
            if (parts == null || count == 0) return;
            foreach (var p in parts)
            {
                if (p.mesh == null || p.mat == null) continue;
                var rp = new RenderParams(p.mat) { worldBounds = Everywhere, shadowCastingMode = shadows, receiveShadows = true, motionVectorMode = MotionVectorGenerationMode.Camera };
                for (int i = 0; i < count; i += 1000) Graphics.RenderMeshInstanced(rp, p.mesh, 0, at, Mathf.Min(1000, count - i), i);
            }
        }
    }
}
