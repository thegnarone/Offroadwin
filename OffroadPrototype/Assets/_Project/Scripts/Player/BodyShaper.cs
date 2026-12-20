using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Player
{
    /// <summary>
    /// Turns the free "superhero" body into an ordinary person wearing clothes, in code, once per look:
    /// arms, shoulders and chest are taken in towards the bones, a belly goes on if wanted, and everything under
    /// the clothes is smoothed (so no six-pack shows through a jacket) and let out a little. The mesh comes back in
    /// four parts by which bone moves each triangle: 0 top, 1 bare skin (neck, head, hands), 2 boots, 3 trousers.
    /// The skin weights are untouched, so every animation still fits.
    /// </summary>
    public static class BodyShaper
    {
        public const int Top = 0, Skin = 1, Boots = 2, Bottom = 3, Cap = 4;
        /// <summary>Where the cap's peak goes, in the head bone's own space (set when a capped body is made).</summary>
        public static readonly Dictionary<string, (Vector3 at, Vector3 forward, Vector3 up, float width)> Peaks = new Dictionary<string, (Vector3, Vector3, Vector3, float)>();
        static readonly Dictionary<string, Mesh> made = new Dictionary<string, Mesh>();

        public static string Key(SkinnedMeshRenderer r, Outfits.Outfit o) => $"{r.sharedMesh.name}|{o.lean:0.00}|{o.belly:0.00}|{o.cap}|{o.coveralls}";

        public static Mesh Make(SkinnedMeshRenderer r, Animator a, Outfits.Outfit o)
        {
            string key = Key(r, o);
            if (made.TryGetValue(key, out var done) && done != null) return done;
            var src = r.sharedMesh;
            if (src == null || !src.isReadable) return null;
            var bones = r.bones;
            var bind = src.bindposes;
            var weights = src.boneWeights;
            if (weights == null || weights.Length != src.vertexCount || bind.Length != bones.Length) return null;

            // ---- which bone is which ----
            int Index(HumanBodyBones hb) { var t = a.GetBoneTransform(hb); return t == null ? -1 : System.Array.IndexOf(bones, t); }
            Vector3 At(int i) => i < 0 ? Vector3.zero : bind[i].inverse.MultiplyPoint3x4(Vector3.zero);
            var kind = new int[bones.Length];
            var squeeze = new float[bones.Length];   // how much each bone's flesh is taken in towards it
            var line = new (Vector3 a, Vector3 b)[bones.Length];
            for (int i = 0; i < bones.Length; i++) { kind[i] = Top; line[i] = (At(i), At(i)); }
            void Mark(HumanBodyBones hb, int k, bool below)
            {
                var t = a.GetBoneTransform(hb);
                if (t == null) return;
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null && (bones[i] == t || below && bones[i].IsChildOf(t))) kind[i] = k;
            }
            Mark(HumanBodyBones.Hips, Bottom, false);
            Mark(HumanBodyBones.LeftUpperLeg, Bottom, true);
            Mark(HumanBodyBones.RightUpperLeg, Bottom, true);
            Mark(HumanBodyBones.LeftFoot, Boots, true);
            Mark(HumanBodyBones.RightFoot, Boots, true);
            Mark(HumanBodyBones.Neck, Skin, true);
            Mark(HumanBodyBones.LeftHand, Skin, true);
            Mark(HumanBodyBones.RightHand, Skin, true);

            void Limb(HumanBodyBones from, HumanBodyBones to, float k)
            {
                int i = Index(from), j = Index(to);
                if (i < 0 || j < 0) return;
                line[i] = (At(i), At(j));
                squeeze[i] = k;
            }
            float lean = o.lean;
            Limb(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.26f * lean);
            Limb(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.26f * lean);
            Limb(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.16f * lean);
            Limb(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.16f * lean);
            Limb(HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, 0.22f * lean);
            Limb(HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, 0.22f * lean);
            Limb(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.1f * lean);
            Limb(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.1f * lean);
            Limb(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.08f * lean);
            Limb(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.08f * lean);
            Limb(HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, 0f);
            Limb(HumanBodyBones.RightFoot, HumanBodyBones.RightToes, 0f);
            Limb(HumanBodyBones.Neck, HumanBodyBones.Head, 0f);
            int spine = Index(HumanBodyBones.Spine), chest = Index(HumanBodyBones.Chest), upper = Index(HumanBodyBones.UpperChest), neck = Index(HumanBodyBones.Neck), hips = Index(HumanBodyBones.Hips);
            Vector3 hipAt = At(hips), neckAt = At(neck);
            // The mesh's own axes (these bodies stand on their own z): up the spine, forward along the feet, and across.
            Vector3 U = (neckAt - hipAt).normalized;
            int toe = Index(HumanBodyBones.LeftToes), foot0 = Index(HumanBodyBones.LeftFoot);
            Vector3 F = toe >= 0 && foot0 >= 0 ? Vector3.ProjectOnPlane(At(toe) - At(foot0), U).normalized : Vector3.Cross(U, Vector3.right).normalized;
            Vector3 S = Vector3.Cross(U, F);
            float H(Vector3 p) => Vector3.Dot(p, U);
            float lowH = float.MaxValue, highH = float.MinValue;
            foreach (var q in src.vertices) { float h = H(q); lowH = Mathf.Min(lowH, h); highH = Mathf.Max(highH, h); }
            float unit = (highH - lowH) / 1.8f;   // the mesh's own units per metre
            var torso = new HashSet<int> { spine, chest, upper };

            // ---- reshape ----
            var v = src.vertices;
            var domBone = new int[v.Length];
            for (int n = 0; n < v.Length; n++)
            {
                var w = weights[n];
                Vector3 p = v[n], moved = Vector3.zero;
                float total = 0f;
                void One(int b, float wt)
                {
                    if (wt <= 0f || b < 0) return;
                    total += wt;
                    Vector3 q = p;
                    if (torso.Contains(b))
                    {
                        // Narrower lats and a flatter chest: in towards the spine's line.
                        float t = Mathf.InverseLerp(H(hipAt), H(neckAt), H(p));
                        Vector3 c = Vector3.Lerp(hipAt, neckAt, t), dp = p - c;
                        q = c + U * Vector3.Dot(dp, U) + S * (Vector3.Dot(dp, S) * (1f - 0.17f * lean * Mathf.SmoothStep(0.2f, 0.8f, t))) + F * (Vector3.Dot(dp, F) * (1f - 0.12f * lean));
                    }
                    else if (squeeze[b] > 0f)
                    {
                        Vector3 a0 = line[b].a, d = line[b].b - a0;
                        float s = Mathf.Clamp01(Vector3.Dot(p - a0, d) / Mathf.Max(d.sqrMagnitude, 1e-8f));
                        Vector3 c = a0 + d * s;
                        q = c + (p - c) * (1f - squeeze[b]);
                    }
                    moved += q * wt;
                }
                One(w.boneIndex0, w.weight0); One(w.boneIndex1, w.weight1); One(w.boneIndex2, w.weight2); One(w.boneIndex3, w.weight3);
                p = total > 0f ? moved / total : p;
                // A belly: out at the front, low on the trunk.
                if (o.belly > 0f)
                {
                    float t = Mathf.InverseLerp(H(hipAt), H(neckAt), H(p)), g = Mathf.Exp(-Mathf.Pow((t - 0.32f) / 0.2f, 2f));
                    Vector3 dp = p - Vector3.Lerp(hipAt, neckAt, t);
                    float front = Mathf.Clamp01(Vector3.Dot(dp, F) / (0.12f * unit));
                    p += F * (o.belly * 0.085f * unit * g * front) + S * (Vector3.Dot(dp, S) * 0.12f * o.belly * g);
                }
                v[n] = p;
                float best = -1f; int bi = 0;
                if (w.weight0 > best) { best = w.weight0; bi = w.boneIndex0; }
                if (w.weight1 > best) { best = w.weight1; bi = w.boneIndex1; }
                if (w.weight2 > best) { best = w.weight2; bi = w.boneIndex2; }
                if (w.weight3 > best) { bi = w.boneIndex3; }
                domBone[n] = bi;
            }

            int headIdx = Index(HumanBodyBones.Head);
            Vector3 headC = (headIdx >= 0 ? At(headIdx) : neckAt) + U * (0.09f * unit);
            // ---- weld (the same point split for its texture) ----
            var id = new int[v.Length];
            var at = new Dictionary<Vector3Int, int>();
            var spots = new List<int>();
            float grid = unit * 0.0005f;
            for (int n = 0; n < v.Length; n++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(v[n].x / grid), Mathf.RoundToInt(v[n].y / grid), Mathf.RoundToInt(v[n].z / grid));
                if (!at.TryGetValue(k, out int s)) { s = spots.Count; at[k] = s; spots.Add(n); }
                id[n] = s;
            }
            int m = spots.Count;
            var pos = new Vector3[m];
            var region = new int[m];
            var group = new int[m];   // which line a point hangs round: -1 torso, else the bone
            bool[] belt = new bool[m];
            float neckY = H(neckAt), waistY = H(hipAt) + 0.1f * unit;
            int footL = Index(HumanBodyBones.LeftFoot), footR = Index(HumanBodyBones.RightFoot);
            float ankleY = footL >= 0 ? H(At(footL)) : lowH + 0.08f * unit;
            var headBones = new HashSet<int>();
            foreach (var hb in new[] { HumanBodyBones.Neck, HumanBodyBones.Head })
            {
                var t = a.GetBoneTransform(hb);
                if (t != null) for (int i = 0; i < bones.Length; i++) if (bones[i] != null && (bones[i] == t || bones[i].IsChildOf(t))) headBones.Add(i);
            }
            // The forearms: where the sleeve stops, as a fraction along forearm to wrist.
            int laL = Index(HumanBodyBones.LeftLowerArm), laR = Index(HumanBodyBones.RightLowerArm), hL = Index(HumanBodyBones.LeftHand), hR = Index(HumanBodyBones.RightHand);
            var armBones = new Dictionary<int, (Vector3 a, Vector3 b)>();
            void Arm(HumanBodyBones lower, int la, int hand)
            {
                var t = a.GetBoneTransform(lower);
                if (t == null || la < 0 || hand < 0) return;
                for (int i = 0; i < bones.Length; i++) if (bones[i] != null && (bones[i] == t || bones[i].IsChildOf(t))) armBones[i] = (At(la), At(hand));
            }
            Arm(HumanBodyBones.LeftLowerArm, laL, hL);
            Arm(HumanBodyBones.RightLowerArm, laR, hR);
            const float Cuff = 0.97f;
            float ArmT(int b, Vector3 p) { var l = armBones[b]; Vector3 d = l.b - l.a; return Vector3.Dot(p - l.a, d) / Mathf.Max(d.sqrMagnitude, 1e-10f); }
            float neckCut = neckY + 0.02f * unit, ankleCut = ankleY + 0.09f * unit;
            for (int s = 0; s < m; s++)
            {
                int n = spots[s], b = domBone[n];
                Vector3 p = v[n];
                pos[s] = p;
                int rg = kind[b];
                bool trunk = torso.Contains(b) || b == hips || headBones.Contains(b) && H(p) < neckY + 0.02f * unit;
                // Clean lines where cloth stops: a collar round the base of the neck, the waistband, the top of the boots.
                if (headBones.Contains(b)) rg = H(p) < neckCut ? Top : Skin;
                if (trunk && rg != Skin) rg = H(p) > neckCut ? Skin : H(p) < waistY ? Bottom : Top;
                if ((rg == Bottom || rg == Boots) && !trunk) rg = H(p) < ankleCut ? Boots : Bottom;
                if (armBones.ContainsKey(b)) rg = ArmT(b, p) > Cuff ? Skin : Top;
                if (trunk && !o.coveralls && Mathf.Abs(H(p) - waistY) < 0.022f * unit) belt[s] = true;
                region[s] = rg;
                group[s] = trunk ? -1 : b;
                // A work cap: the top of the head itself, let out a little, down to the brow at the front and lower at the back.
                if (o.cap && rg == Skin && headBones.Contains(b))
                {
                    Vector3 dp = p - headC;
                    float back = Mathf.Clamp01(-Vector3.Dot(dp, F) / (0.09f * unit));
                    if (H(p) > H(headC) + (0.042f - 0.06f * back) * unit) { rg = Cap; region[s] = Cap; group[s] = -2; }
                }
            }
            var near = new HashSet<int>[m];
            for (int s = 0; s < m; s++) near[s] = new HashSet<int>();
            var tris = new List<int>();
            for (int sm = 0; sm < src.subMeshCount; sm++) tris.AddRange(src.GetTriangles(sm));
            for (int i = 0; i < tris.Count; i += 3)
                for (int e = 0; e < 3; e++)
                {
                    int x = id[tris[i + e]], y = id[tris[i + (e + 1) % 3]];
                    if (x != y) { near[x].Add(y); near[y].Add(x); }
                }

            // ---- shrink-wrap: clothes hang over the body instead of clinging to it ----
            // Every clothed point is smoothed towards its neighbours (which fills hollows and drops the six-pack),
            // but never let in closer to its own bone line than the body under it, blurred, plus some ease.
            Vector3 Centre(int s, Vector3 p)
            {
                if (group[s] == -2) return headC;
                if (group[s] < 0) { float t = Mathf.Clamp01((H(p) - H(hipAt)) / Mathf.Max(H(neckAt) - H(hipAt), 1e-5f)); Vector3 c = Vector3.Lerp(hipAt, neckAt, t); return c + U * (H(p) - H(c)); }
                Vector3 a0 = line[group[s]].a, d = line[group[s]].b - a0;
                if (d.sqrMagnitude < 1e-10f) return a0;
                return a0 + d * Mathf.Clamp01(Vector3.Dot(p - a0, d) / d.sqrMagnitude);
            }
            var wrap = new bool[m];
            for (int s = 0; s < m; s++) wrap[s] = region[s] != Skin;
            // The body under the clothes, with small detail smoothed away (Taubin: smooths without shrinking).
            var body = (Vector3[])pos.Clone();
            var step = new Vector3[m];
            for (int it = 0; it < 30; it++)
            {
                float f = it % 2 == 0 ? 0.5f : -0.53f;
                for (int s = 0; s < m; s++)
                {
                    step[s] = body[s];
                    if (!wrap[s] || near[s].Count == 0) continue;
                    Vector3 sum = Vector3.zero;
                    foreach (int t in near[s]) sum += body[t];
                    step[s] = body[s] + (sum / near[s].Count - body[s]) * f;
                }
                (body, step) = (step, body);
            }
            // Then a plain smoothing on the clothes, which takes the last of the anatomy off (it shrinks a little; the ease makes up for it).
            for (int it = 0; it < 14; it++)
            {
                for (int s = 0; s < m; s++)
                {
                    step[s] = body[s];
                    if (!wrap[s] || region[s] == Boots || near[s].Count == 0) continue;
                    Vector3 sum = Vector3.zero;
                    foreach (int t in near[s]) sum += body[t];
                    step[s] = body[s] + (sum / near[s].Count - body[s]) * 0.5f;
                }
                (body, step) = (step, body);
            }
            var rMin = new float[m];
            for (int s = 0; s < m; s++) if (wrap[s]) rMin[s] = (body[s] - Centre(s, body[s])).magnitude;
            for (int s = 0; s < m; s++)
            {
                if (!wrap[s]) continue;
                float loose = o.coveralls ? 0.01f : 0f;
                float ease = belt[s] ? 0.03f : region[s] == Top ? 0.026f + loose : region[s] == Bottom ? 0.018f + loose : region[s] == Cap ? 0.022f : 0.016f;
                bool edge = false;
                foreach (int t in near[s]) if (!wrap[t]) { edge = true; break; }
                if (edge) ease += 0.006f;   // a lip at the collar and cuffs
                rMin[s] += ease * unit;
            }
            var next = new Vector3[m];
            for (int it = 0; it < 60; it++)
            {
                for (int s = 0; s < m; s++)
                {
                    next[s] = pos[s];
                    if (!wrap[s] || near[s].Count == 0) continue;
                    Vector3 sum = Vector3.zero;
                    foreach (int t in near[s]) sum += pos[t];
                    Vector3 q = pos[s] + (sum / near[s].Count - pos[s]) * 0.5f;
                    Vector3 c = Centre(s, q), out_ = q - c;
                    float rr = out_.magnitude;
                    if (rr < rMin[s]) q = c + (rr > 1e-6f ? out_ / rr : (pos[s] - c).normalized) * rMin[s];
                    next[s] = q;
                }
                (pos, next) = (next, pos);
            }
            // Straight hems: points on the line between two kinds of cloth go to the height of that line.
            int Kind(int s) => belt[s] ? Boots : region[s];

            for (int s = 0; s < m; s++)
            {
                int other = -1;
                foreach (int t in near[s]) if (Kind(t) != Kind(s)) { other = Kind(t); break; }
                if (other < 0) continue;
                int mine = Kind(s);
                bool Pair(int x, int y) => mine == x && other == y || mine == y && other == x;
                float h = H(pos[s]), best = float.MaxValue, to = h;
                int bone = domBone[spots[s]];
                if (armBones.ContainsKey(bone))
                {
                    // Cuffs: along the forearm to the cuff line.
                    var l = armBones[bone]; Vector3 d = l.b - l.a;
                    float t = ArmT(bone, pos[s]);
                    if (Mathf.Abs(Cuff - t) * d.magnitude < 0.04f * unit) pos[s] += d * (Cuff - t);
                    continue;
                }
                if (mine == Cap || other == Cap) continue;
                if (group[s] == -1 || headBones.Contains(bone) || bone == Index(HumanBodyBones.LeftShoulder) || bone == Index(HumanBodyBones.RightShoulder))
                {
                    if (Pair(Top, Skin)) to = neckCut;
                    else if (Pair(Top, Bottom)) to = waistY;
                    else if (Pair(Top, Boots)) to = waistY + 0.022f * unit;
                    else if (Pair(Bottom, Boots)) to = waistY - 0.022f * unit;
                    best = Mathf.Abs(to - h);
                }
                else if (Pair(Bottom, Boots)) { to = ankleCut; best = Mathf.Abs(to - h); }
                if (best < (h < waistY ? 0.08f : 0.05f) * unit) pos[s] += U * (to - h);
            }
            var normal = Normals(pos, id, tris);
            if (o.cap && headIdx >= 0)
            {
                // The peak sits on the cap's front edge.
                int best = -1; float most = float.MinValue;
                for (int s = 0; s < m; s++)
                {
                    if (region[s] != Cap) continue;
                    float f = Vector3.Dot(pos[s] - headC, F) - 0.5f * Mathf.Abs(H(pos[s]) - H(headC) - 0.042f * unit) - Mathf.Abs(Vector3.Dot(pos[s] - headC, S));
                    if (f > most) { most = f; best = s; }
                }
                if (best >= 0)
                {
                    var bp = bind[headIdx];
                    Peaks[key] = (bp.MultiplyPoint3x4(pos[best]), bp.MultiplyVector(F).normalized, bp.MultiplyVector(U).normalized, bp.MultiplyVector(S * 0.19f * unit).magnitude);
                }
            }

            var mesh = Object.Instantiate(src);
            mesh.name = src.name + " (" + key + ")";
            for (int n = 0; n < v.Length; n++) v[n] = pos[id[n]];
            var nv = new Vector3[v.Length];
            for (int n = 0; n < v.Length; n++) nv[n] = normal[id[n]];
            mesh.vertices = v;
            mesh.normals = nv;
            var parts = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            int Part(int vtx) { int s = id[vtx]; return belt[s] ? Boots : region[s]; }
            for (int i = 0; i < tris.Count; i += 3)
            {
                int ra = Part(tris[i]), rb = Part(tris[i + 1]), rc = Part(tris[i + 2]);
                int k = ra == rb || ra == rc ? ra : rb == rc ? rb : ra;
                parts[k].Add(tris[i]); parts[k].Add(tris[i + 1]); parts[k].Add(tris[i + 2]);
            }
            mesh.subMeshCount = 5;
            for (int k = 0; k < 5; k++) mesh.SetTriangles(parts[k], k);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            made[key] = mesh;
            return mesh;
        }

        static Vector3[] Normals(Vector3[] pos, int[] id, List<int> tris)
        {
            var n = new Vector3[pos.Length];
            for (int i = 0; i < tris.Count; i += 3)
            {
                int a = id[tris[i]], b = id[tris[i + 1]], c = id[tris[i + 2]];
                Vector3 f = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
                n[a] += f; n[b] += f; n[c] += f;
            }
            for (int i = 0; i < n.Length; i++) n[i] = n[i].sqrMagnitude > 0f ? n[i].normalized : Vector3.up;
            return n;
        }

        // ------------------------------------------------------------ cloth

        static readonly Dictionary<string, Texture2D> cloths = new Dictionary<string, Texture2D>();

        /// <summary>A small grey-scale weave the colour is multiplied by (check: in two colours).</summary>
        public static Texture2D Cloth(Outfits.Pattern p, Color a, Color b)
        {
            string key = p == Outfits.Pattern.Check ? $"{p}{a}{b}" : p.ToString();
            if (cloths.TryGetValue(key, out var t) && t != null) return t;
            const int N = 64;
            t = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "Cloth " + key, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var px = new Color[N * N];
            var r = new System.Random(7);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float grain = 0.93f + 0.07f * (float)r.NextDouble();
                    Color c;
                    switch (p)
                    {
                        case Outfits.Pattern.Denim:
                            // Diagonal twill: dark threads with pale ones showing through.
                            c = Color.white * (((x + y) % 4 < 2 ? 1f : 0.82f) * grain + ((x * 7 + y * 3) % 11 == 0 ? 0.15f : 0f));
                            break;
                        case Outfits.Pattern.Check:
                            {
                                bool u = (x / 8) % 4 == 0, w = (y / 8) % 4 == 0, thin = x % 32 == 20 || y % 32 == 20;
                                c = u && w ? Color.Lerp(a, b, 0.85f) : u || w ? Color.Lerp(a, b, 0.55f) : a;
                                if (thin) c = Color.Lerp(c, new Color(0.75f, 0.7f, 0.6f), 0.35f);
                                c = c * grain;
                                c.a = 1f;
                                break;
                            }
                        case Outfits.Pattern.Canvas:
                            c = Color.white * ((x % 2 == y % 2 ? 1f : 0.9f) * grain);
                            break;
                        default:
                            c = Color.white * grain;
                            break;
                    }
                    c.a = 1f;
                    px[y * N + x] = c;
                }
            t.SetPixels(px);
            t.Apply(true);
            cloths[key] = t;
            return t;
        }
    }
}
