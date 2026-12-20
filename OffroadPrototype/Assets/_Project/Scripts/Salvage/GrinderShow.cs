using System.Collections.Generic;
using Offroad.Audio;
using Offroad.Garage;
using Offroad.World;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// What you see when the grinder eats something: two toothed rollers turning into each other, the part standing up on
    /// end and being dragged down between them in jerks, the whole machine shaking, bits flying, smoke out of the stack.
    /// The old one chokes halfway, backs up, and has another go.
    /// Only a show: the real part lies still and unseen in the hopper until the Grinder is done with it.
    /// </summary>
    public class GrinderShow : MonoBehaviour
    {
        const float RollerR = 0.15f, ToothR = 0.225f, Apart = 0.2f;

        /// <summary>Everything that shakes hangs under this (what you bump into stays still).</summary>
        public Transform Works { get; private set; }
        public Transform Eaten => pivot;
        public bool Jammed { get; private set; }

        Transform left, right, wheel, pulley, flap;
        Vector3 stack;
        float floorY, side, turn, kick, chipWait, puffWait, crunchWait, flapAngle;
        static Mesh rollerMesh, wheelMesh, cylinder;

        // The part going through: a stand-in made of its own meshes.
        LoosePart eating;
        Transform pivot;
        readonly List<Renderer> hidden = new List<Renderer>();
        Material bits;
        Quaternion lying, standing;
        Vector3 from, size;
        int tall;

        public void Build(float inner, float floor, float chuteSide, Material frame, Material dark)
        {
            floorY = floor; side = chuteSide;
            Works = new GameObject("Works").transform;
            Works.SetParent(transform, false);
            if (cylinder == null) { var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder); cylinder = c.GetComponent<MeshFilter>().sharedMesh; c.SetActive(false); Destroy(c); }
            if (rollerMesh == null) rollerMesh = Roller(inner - 0.06f);
            if (wheelMesh == null) wheelMesh = Flywheel();
            var steel = Surfaces.Worn("Grinder teeth", new Color(0.42f, 0.41f, 0.39f), 0.5f, 0.85f, Surfaces.Bump.Grime, 0.5f);
            left = Part("Roller", rollerMesh, steel, new Vector3(0f, floor - 0.05f, -Apart));
            right = Part("Roller", rollerMesh, steel, new Vector3(0f, floor - 0.05f, Apart));
            // A big flywheel on the front, belted to the motor.
            float face = -inner * 0.5f - 0.14f, mx = chuteSide * (-inner * 0.5f - 0.35f);
            var hub = new Vector3(chuteSide * -0.2f, floor - 0.3f, face); var small = new Vector3(mx, floor - 0.1f, face);
            wheel = Part("Flywheel", wheelMesh, frame, hub);
            pulley = Part("Pulley", wheelMesh, frame, small); pulley.localScale = new Vector3(0.36f, 0.36f, 1f);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 along = small - hub, across = Vector3.Cross(along.normalized, Vector3.forward) * s;
                Vector3 a = hub + across * 0.262f, b = small + across * 0.095f;
                var belt = Part("Belt", Surfaces.MetricBox(new Vector3(Mathf.Round((b - a).magnitude * 100f) / 100f, 0.014f, 0.045f)), dark, (a + b) * 0.5f);
                belt.localRotation = Quaternion.FromToRotation(Vector3.right, b - a);
            }
            // The exhaust stack, with a flap on top that chatters.
            stack = new Vector3(mx, floor + 0.75f, 0.12f);
            var pipe = Part("Stack", cylinder, dark, new Vector3(mx, floor + 0.42f, 0.12f)); pipe.localScale = new Vector3(0.075f, 0.32f, 0.075f);
            flap = new GameObject("Flap").transform; flap.SetParent(Works, false); flap.localPosition = stack + new Vector3(0f, 0f, 0.045f);
            var lid = Part("Lid", cylinder, frame, Vector3.zero); lid.SetParent(flap, false); lid.localPosition = new Vector3(0f, 0.006f, -0.045f); lid.localScale = new Vector3(0.095f, 0.005f, 0.095f);
        }

        Transform Part(string name, Mesh m, Material mat, Vector3 at)
        {
            var g = new GameObject(name);
            g.transform.SetParent(Works, false);
            g.transform.localPosition = at;
            g.AddComponent<MeshFilter>().sharedMesh = m;
            g.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return g.transform;
        }

        static Mesh Join(List<CombineInstance> parts, string name)
        {
            var m = new Mesh { name = name };
            m.CombineMeshes(parts.ToArray(), true, true);
            return m;
        }

        /// <summary>A shaft along x with discs of teeth, each disc turned a little on from the last.</summary>
        static Mesh Roller(float length)
        {
            var l = new List<CombineInstance> { new CombineInstance { mesh = cylinder, transform = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0f, 0f, 90f), new Vector3(RollerR * 2f, length * 0.5f, RollerR * 2f)) } };
            const int discs = 9, teeth = 6;
            var tooth = Surfaces.MetricBox(new Vector3(0.055f, 0.1f, 0.075f));
            for (int d = 0; d < discs; d++)
                for (int t = 0; t < teeth; t++)
                {
                    var turned = Quaternion.Euler(t * 360f / teeth + d * 23f, 0f, 0f);
                    l.Add(new CombineInstance { mesh = tooth, transform = Matrix4x4.TRS(turned * new Vector3(0f, ToothR - 0.05f, 0f) + Vector3.right * ((d + 0.5f) / discs - 0.5f) * (length - 0.06f), turned * Quaternion.Euler(24f, 0f, 0f), Vector3.one) });
                }
            return Join(l, "Grinder roller");
        }

        /// <summary>A rim, a hub and five spokes, turning about z.</summary>
        static Mesh Flywheel()
        {
            var l = new List<CombineInstance> { new CombineInstance { mesh = cylinder, transform = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(0.11f, 0.04f, 0.11f)) } };
            const int rim = 20; const float r = 0.24f;
            var piece = Surfaces.MetricBox(new Vector3(0.08f, 0.035f, 0.06f)); var spoke = Surfaces.MetricBox(new Vector3(0.04f, 0.22f, 0.025f));
            for (int i = 0; i < rim; i++) { var q = Quaternion.Euler(0f, 0f, i * 360f / rim); l.Add(new CombineInstance { mesh = piece, transform = Matrix4x4.TRS(q * new Vector3(0f, r, 0f), q, Vector3.one) }); }
            for (int i = 0; i < 5; i++) { var q = Quaternion.Euler(0f, 0f, i * 72f); l.Add(new CombineInstance { mesh = spoke, transform = Matrix4x4.TRS(q * new Vector3(0f, 0.12f, 0f), q, Vector3.one) }); }
            return Join(l, "Grinder flywheel");
        }

        // ------------------------------------------------------------------ running

        /// <summary>Every frame. `part`: what is in it (null: nothing), `done` 0..1 how far, `spin` how fast it runs.</summary>
        public void Run(LoosePart part, float done, float spin, bool old)
        {
            float dt = Time.deltaTime, now = Time.time;
            if (part != eating) { Let(); if (part != null) Take(part); }

            // The old one chokes halfway: stops, backs up, then bites through with a bang.
            bool jam = old && part != null && done > 0.44f && done < 0.56f;
            if (Jammed && !jam && part != null) { kick = 1f; Sfx.At("impact", transform.position + Vector3.up * floorY, 0.45f, 1.2f, 3f); Chips(16); for (int i = 0; i < 4; i++) Puff(true); }
            else if (jam && !Jammed) { kick = 0.7f; Sfx.At("clunk", transform.position + Vector3.up * floorY, 0.9f, 0.7f, 3f); }
            Jammed = jam;

            float speed = jam ? (done < 0.48f ? 0f : -0.35f) : spin;
            turn += speed * 260f * dt;
            if (left != null)
            {
                left.localRotation = Quaternion.Euler(turn, 0f, 0f);
                right.localRotation = Quaternion.Euler(30f - turn, 0f, 0f);
                wheel.localRotation = Quaternion.Euler(0f, 0f, -side * turn * 2.2f);
                pulley.localRotation = Quaternion.Euler(0f, 0f, -side * turn * 6f);
            }

            kick = Mathf.MoveTowards(kick, 0f, dt * 2.5f);
            float shake = (old ? 0.013f : 0.005f) * spin * (part != null ? 1f : 0.4f) * (jam ? 1.5f : 1f) + kick * 0.03f;
            Works.localPosition = new Vector3(N(now * 23f, 1f), N(now * 29f, 2f) * 0.6f, N(now * 21f, 3f)) * shake;
            Works.localRotation = Quaternion.Euler(N(now * 19f, 4f) * shake * 70f, 0f, N(now * 17f, 5f) * shake * 70f);
            flapAngle = Mathf.Lerp(flapAngle, spin > 0.05f ? -35f - 30f * N(now * 14f, 6f) * spin : 0f, dt * 18f);
            flap.localRotation = Quaternion.Euler(flapAngle, 0f, 0f);

            puffWait -= dt;
            if (spin > 0.1f && puffWait <= 0f) { puffWait = old ? jam ? 0.07f : 0.16f : 0.45f; Puff(old); }
            Smoke(dt);
            if (part == null) return;

            Chew(part, done, jam, now);
            chipWait -= dt; crunchWait -= dt;
            if (!jam && done > 0.12f && chipWait <= 0f) { chipWait = Random.Range(0.1f, 0.22f); Chips(Random.Range(2, 5)); }
            if (!jam && done > 0.12f && crunchWait <= 0f)
            {
                crunchWait = Random.Range(0.35f, 0.8f); kick = Mathf.Max(kick, Random.Range(0.1f, 0.3f));
                Sfx.At(Random.value < 0.5f ? "clink" : "clunk", transform.position + Vector3.up * floorY, Random.Range(0.25f, 0.5f), Random.Range(0.6f, 1.3f), 3f);
            }
        }

        static float N(float t, float seed) => Mathf.PerlinNoise(t, seed * 7.3f) * 2f - 1f;

        /// <summary>Stand in for the part: its own meshes, about its middle, and the real one out of sight.</summary>
        void Take(LoosePart lp)
        {
            eating = lp;
            var t = lp.transform;
            Bounds b = lp.LocalBox;
            pivot = new GameObject("Going through").transform;
            pivot.SetPositionAndRotation(lp.Centre, t.rotation);
            float biggest = 0f;
            foreach (var r in lp.GetComponentsInChildren<MeshRenderer>())
            {
                var f = r.GetComponent<MeshFilter>();
                if (!r.enabled || f == null || f.sharedMesh == null) continue;
                var g = new GameObject(r.name);
                g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                g.transform.localScale = r.transform.lossyScale;
                g.transform.SetParent(pivot, true);
                g.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
                g.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
                if (r.bounds.size.sqrMagnitude > biggest) { biggest = r.bounds.size.sqrMagnitude; bits = r.sharedMaterial; }
                r.enabled = false;
                hidden.Add(r);
            }
            from = pivot.position; lying = pivot.rotation; size = Vector3.Scale(b.size, t.lossyScale);
            tall = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            // Up on its longest end, thinnest way across the rollers, whichever end is nearer.
            int thin = tall == 0 ? (size.y < size.z ? 1 : 2) : tall == 1 ? (size.x < size.z ? 0 : 2) : (size.x < size.y ? 0 : 1);
            Vector3 up = Axis(tall), across = Axis(thin);
            if (Vector3.Dot(lying * up, Vector3.up) < 0f) up = -up;
            standing = transform.rotation * Quaternion.Inverse(Quaternion.LookRotation(across, up));
        }

        static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;

        void Chew(LoosePart lp, float done, bool jam, float now)
        {
            if (pivot == null) return;
            float stand = Mathf.SmoothStep(0f, 1f, done / 0.14f), through = Mathf.Clamp01((done - 0.12f) / 0.86f);
            // Down in bites, not smoothly; and back up a hand's breadth while it is stuck.
            float bite = through + Mathf.Sin(through * 60f) * 0.012f - (jam ? Mathf.Sin((done - 0.44f) / 0.12f * Mathf.PI) * 0.07f : 0f);
            float high = size[tall];
            Vector3 mouth = transform.TransformPoint(new Vector3(0f, floorY + 0.12f + high * 0.5f, 0f));
            Vector3 at = Vector3.Lerp(from, mouth, stand) + Vector3.down * (bite * (high + 0.3f));
            float rattle = through > 0f ? jam ? 0.012f : 0.022f : 0f;
            at += transform.TransformVector(new Vector3(N(now * 15f, 8f), 0f, N(now * 18f, 9f) * 0.6f)) * rattle;
            pivot.position = at;
            pivot.rotation = Quaternion.Euler(N(now * 9f, 10f) * rattle * 260f, N(now * 6f, 11f) * rattle * 300f, N(now * 11f, 12f) * rattle * 260f) * Quaternion.Slerp(lying, standing, stand);
            // It buckles as it goes, and never sticks out through the sides.
            Vector3 s = Vector3.one;
            for (int i = 0; i < 3; i++) if (i != tall) s[i] = Mathf.Lerp(1f, Mathf.Min(0.85f, 0.95f / Mathf.Max(size[i], 0.01f)), Mathf.Max(stand * 0.5f, Mathf.Clamp01(through * 4f)));
            pivot.localScale = s;
        }

        void Let()
        {
            foreach (var r in hidden) if (r != null) r.enabled = true;
            hidden.Clear();
            if (pivot != null) Destroy(pivot.gameObject);
            if (eating != null || pivot != null) { kick = 0.6f; }
            pivot = null; eating = null; Jammed = false;
        }

        void OnDestroy()
        {
            if (pivot != null) Destroy(pivot.gameObject);
            foreach (var p in puffs) if (p.t != null) Destroy(p.t.gameObject);
        }

        void Chips(int n) => JoinFx.Chips(transform.TransformPoint(new Vector3(Random.Range(-0.35f, 0.35f), floorY + 0.2f, Random.Range(-0.15f, 0.15f))), Vector3.up, bits, n);

        // ------------------------------------------------------------------ smoke

        class Smudge { public Transform t; public Renderer r; public Vector3 v; public float age, life, size, dark; }
        readonly List<Smudge> puffs = new List<Smudge>();
        static Material haze; static Mesh quad;
        static MaterialPropertyBlock paint;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        void Puff(bool dirty)
        {
            if (Sfx.Muted) return;
            if (haze == null)
            {
                var src = Resources.Load<Material>("GarageGhost");
                if (src == null) return;
                haze = new Material(src) { name = "Exhaust" };
                haze.SetTexture("_BaseColorMap", Cloud());
                haze.SetColor("_EmissiveColor", Color.black);
                haze.SetFloat("_Smoothness", 0f);
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad); quad = q.GetComponent<MeshFilter>().sharedMesh; q.SetActive(false); Destroy(q);
                paint = new MaterialPropertyBlock();
            }
            Smudge s = null;
            foreach (var p in puffs) if (p.age >= p.life) { s = p; break; }
            if (s == null)
            {
                if (puffs.Count >= 40) return;
                var g = new GameObject("Puff");
                g.AddComponent<MeshFilter>().sharedMesh = quad;
                s = new Smudge { t = g.transform, r = g.AddComponent<MeshRenderer>() };
                s.r.sharedMaterial = haze; s.r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                puffs.Add(s);
            }
            s.age = 0f; s.life = Random.Range(1.3f, 2.2f); s.size = Random.Range(0.14f, 0.24f) * (dirty ? 1.5f : 0.8f); s.dark = dirty ? Random.Range(0.05f, 0.13f) : 0.35f;
            s.v = new Vector3(Random.Range(-0.1f, 0.25f), Random.Range(1.1f, 1.7f), Random.Range(-0.15f, 0.15f));
            s.t.position = transform.TransformPoint(stack);
            s.r.enabled = true;
        }

        void Smoke(float dt)
        {
            var cam = Camera.main;
            foreach (var s in puffs)
            {
                if (s.age >= s.life) continue;
                s.age += dt;
                if (s.age >= s.life) { s.r.enabled = false; continue; }
                float k = s.age / s.life;
                s.v = Vector3.Lerp(s.v, new Vector3(0.45f, 0.45f, 0.1f), dt * 1.2f);   // slows, and drifts off on the wind
                s.t.position += s.v * dt;
                s.t.localScale = Vector3.one * s.size * (1f + 4.5f * k);
                if (cam != null) s.t.rotation = Quaternion.LookRotation(s.t.position - cam.transform.position) * Quaternion.Euler(0f, 0f, s.size * 2000f + k * 40f);
                paint.SetColor(BaseColor, new Color(s.dark, s.dark * 0.97f, s.dark * 0.93f, 0.95f * (1f - k) * Mathf.Clamp01(k * 12f)));
                s.r.SetPropertyBlock(paint);
            }
        }

        /// <summary>A soft, lumpy round smudge.</summary>
        static Texture2D Cloud()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Smoke puff", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float lumps = Mathf.PerlinNoise(x * 0.09f, y * 0.09f) * 0.6f + Mathf.PerlinNoise(x * 0.21f + 9f, y * 0.21f) * 0.4f;
                    float a = Mathf.Clamp01(1.1f - Mathf.Sqrt(u * u + v * v) * (1.15f + 0.5f * (1f - lumps))) * (0.45f + 0.8f * lumps);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            tex.SetPixels32(px); tex.Apply(true, true);
            return tex;
        }
    }
}
