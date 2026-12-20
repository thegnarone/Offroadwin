using System.Collections.Generic;
using Offroad.Terrain;
using Offroad.World;
using UnityEngine;

namespace Offroad.Vehicle
{
    /// <summary>
    /// Petrol running out of a hole: a thin stream that arcs out as fast as the fuel above pushes it, breaks into beads on
    /// the way down, splashes, and leaves a wet patch that grows (or a trail of them, if you drive on).
    /// It only shows what FuelSystem works out. Nothing here changes how much is left.
    /// </summary>
    public class FuelJet : MonoBehaviour
    {
        const int Steps = 40, Sides = 6;
        const float G = 9.81f, Thicker = 1.7f;   // a true 8 mm stream is hard to see from the driver's seat

        static Material stream, wet;
        static Mesh dropMesh;
        static readonly List<Vector2> round = new List<Vector2>();

        readonly Vector3[] verts = new Vector3[(Steps + 1) * Sides], normals = new Vector3[(Steps + 1) * Sides];
        Mesh mesh;
        GameObject tube;
        ParticleSystem splash;
        Vector3 outward;
        float speed, litresPerSecond, radius, shown;
        Patch patch;

        public static FuelJet Make(Transform tank, Vector3 at, Vector3 outward)
        {
            var g = new GameObject("Leak");
            g.transform.SetParent(tank, false);
            g.transform.localPosition = at;
            var j = g.AddComponent<FuelJet>();
            j.outward = outward;
            return j;
        }

        void Awake()
        {
            if (stream == null) stream = Surfaces.Worn("Petrol", new Color(0.85f, 0.7f, 0.4f), 0.93f, 0f, Surfaces.Bump.Grime, 0f);
            if (wet == null) wet = Surfaces.Worn("Petrol on the ground", new Color(0.15f, 0.105f, 0.065f), 0.75f, 0f, Surfaces.Bump.Grime, 0.12f);
            if (dropMesh == null) { var p = GameObject.CreatePrimitive(PrimitiveType.Sphere); dropMesh = p.GetComponent<MeshFilter>().sharedMesh; p.SetActive(false); Destroy(p); }
            if (round.Count == 0) for (int s = 0; s < Sides; s++) { float a = s * Mathf.PI * 2f / Sides; round.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a))); }

            // The stream is worked out on the map itself, so its object stays at the middle of the world.
            tube = new GameObject("Petrol stream");
            mesh = new Mesh();
            mesh.MarkDynamic();
            var tris = new int[Steps * Sides * 6];
            for (int i = 0, t = 0; i < Steps; i++)
                for (int s = 0; s < Sides; s++)
                {
                    int a = i * Sides + s, b = i * Sides + (s + 1) % Sides, c = a + Sides, d = b + Sides;
                    tris[t++] = a; tris[t++] = b; tris[t++] = c; tris[t++] = b; tris[t++] = d; tris[t++] = c;
                }
            mesh.vertices = verts; mesh.normals = normals; mesh.triangles = tris;
            tube.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = tube.AddComponent<MeshRenderer>();
            r.sharedMaterial = stream; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var sg = new GameObject("Splash");
            sg.transform.SetParent(tube.transform, false);
            splash = sg.AddComponent<ParticleSystem>();
            splash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = splash.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.playOnAwake = false; main.maxParticles = 60;
            main.gravityModifier = 1f; main.startLifetime = 0.28f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.3f); main.startSize = new ParticleSystem.MinMaxCurve(0.005f, 0.014f);
            var shape = splash.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 50f; shape.radius = 0.02f;
            var sr = sg.GetComponent<ParticleSystemRenderer>();
            sr.renderMode = ParticleSystemRenderMode.Mesh; sr.mesh = dropMesh; sr.sharedMaterial = stream; sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void OnDestroy() { if (tube != null) Destroy(tube); if (mesh != null) Destroy(mesh); }
        void OnDisable() { if (tube != null) tube.SetActive(false); }
        void OnEnable() { if (tube != null) tube.SetActive(true); }

        /// <summary>How fast it comes out (m/s), how big the hole is, and how much that is.</summary>
        public void Flow(float metresPerSecond, float mm2, float litres)
        {
            speed = metresPerSecond; litresPerSecond = litres;
            radius = Mathf.Sqrt(mm2 * 0.62f / Mathf.PI) * 0.001f * Thicker;
        }

        void LateUpdate()
        {
            // Comes on and dies away over a moment, not in one frame.
            shown = Mathf.MoveTowards(shown, speed > 0.05f ? 1f : 0f, Time.deltaTime * 4f);
            var r = tube.GetComponent<MeshRenderer>();
            r.enabled = shown > 0.01f;
            if (!r.enabled) { if (splash.isEmitting) splash.Stop(); return; }

            Vector3 from = transform.position, way = transform.parent != null ? transform.parent.TransformDirection(outward).normalized : Vector3.down;
            Vector3 v = way * speed;
            float floor = DeformableTerrain.At(from) != null ? DeformableTerrain.HeightAt(from, from.y - 1f) : from.y - 1f;
            float Fall(float ground) { float h = Mathf.Max(0.02f, from.y - ground); return (v.y + Mathf.Sqrt(Mathf.Max(0f, v.y * v.y + 2f * G * h))) / G; }
            // The ground where it lands, not under the hole.
            float time = Fall(floor);
            Vector3 land = from + v * time; 
            if (DeformableTerrain.At(land) != null) { floor = DeformableTerrain.HeightAt(land, floor); time = Fall(floor); land = from + v * time; }
            land.y = floor;

            float now = Time.time;
            Vector3 across = Vector3.Cross(way, Vector3.up);
            if (across.sqrMagnitude < 0.01f) across = transform.right;
            across.Normalize();
            for (int i = 0; i <= Steps; i++)
            {
                float f = i / (float)Steps, t = f * time;
                Vector3 at = from + v * t + Vector3.down * (0.5f * G * t * t), dir = v + Vector3.down * (G * t);
                float going = dir.magnitude;
                dir = going > 0.01f ? dir / going : Vector3.down;
                // It thins as it speeds up, and pinches into beads that travel with it.
                float thin = radius * Mathf.Sqrt(Mathf.Clamp(speed / Mathf.Max(going, 0.01f), 0.2f, 1f));
                float bead = Mathf.Sin((t - now) * 95f) * 0.6f + Mathf.Sin((t - now) * 51f + 1f) * 0.4f, broken = Mathf.Clamp01((t - 0.12f) / 0.22f);
                float w = thin * Mathf.Max(0f, 1f + bead * (0.12f + 1.25f * broken)) * shown;
                Vector3 up = Vector3.Cross(dir, across).normalized, side = Vector3.Cross(up, dir);
                at += side * (Mathf.Sin((t - now) * 17f) * 0.012f * broken);
                for (int s = 0; s < Sides; s++)
                {
                    Vector3 o = side * round[s].x + up * round[s].y;
                    verts[i * Sides + s] = at + o * w;
                    normals[i * Sides + s] = o;
                }
            }
            mesh.vertices = verts; mesh.normals = normals;
            mesh.bounds = new Bounds((from + land) * 0.5f, new Vector3(4f, 4f, 4f));

            splash.transform.position = land + Vector3.up * 0.01f;
            splash.transform.rotation = Quaternion.LookRotation(Vector3.up);
            var em = splash.emission; em.rateOverTime = speed > 0.05f ? Mathf.Lerp(20f, 90f, Mathf.InverseLerp(0.02f, 0.4f, litresPerSecond)) : 0f;
            if (!splash.isEmitting) splash.Play();
            if (speed <= 0.05f) return;
            if (patch == null || Vector2.Distance(new Vector2(patch.transform.position.x, patch.transform.position.z), new Vector2(land.x, land.z)) > Mathf.Max(0.35f, patch.Radius * 0.8f)) patch = Patch.At(land);
            patch.Soak(litresPerSecond * Time.deltaTime);
        }

        /// <summary>A wet patch lying on the ground. It spreads as more lands on it and dries up later.</summary>
        class Patch : MonoBehaviour
        {
            const int Spokes = 22;
            static readonly List<Patch> all = new List<Patch>();
            public float Radius { get; private set; }
            float litres, drawn, dry;
            Mesh m;
            readonly Vector3[] v = new Vector3[Spokes * 2 + 1];
            float seed;

            public static Patch At(Vector3 where)
            {
                if (all.Count >= 30) Destroy(all[0].gameObject);   // the oldest (it leaves the list when it goes)
                var g = new GameObject("Petrol patch");
                g.transform.position = where;
                var p = g.AddComponent<Patch>();
                p.seed = where.x * 3.1f + where.z * 1.7f;
                p.m = new Mesh();
                var t = new List<int>();
                for (int i = 0; i < Spokes; i++)
                {
                    int a = 1 + i, b = 1 + (i + 1) % Spokes, c = a + Spokes, d = b + Spokes;
                    t.AddRange(new[] { 0, b, a, a, b, c, b, d, c });
                }
                p.m.vertices = p.v; p.m.SetTriangles(t, 0);
                g.AddComponent<MeshFilter>().sharedMesh = p.m;
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterial = wet; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                p.Draw(0.05f);
                return p;
            }

            void OnEnable() => all.Add(this);
            void OnDisable() => all.Remove(this);
            void OnDestroy() { if (m != null) Destroy(m); }

            public void Soak(float l)
            {
                litres += l; dry = 0f;
                // Soil drinks most of it: a litre wets a patch about 80 cm across.
                float want = Mathf.Min(1.5f, 0.05f + 0.36f * Mathf.Sqrt(litres));
                if (want > drawn * 1.04f) Draw(want);
            }

            void Draw(float r)
            {
                drawn = Radius = r;
                Vector3 c = transform.position;
                v[0] = Lie(c, 0f, 0f);
                for (int i = 0; i < Spokes; i++)
                {
                    float a = i * Mathf.PI * 2f / Spokes, cs = Mathf.Cos(a), sn = Mathf.Sin(a);
                    float edge = r * (0.72f + 0.56f * Mathf.PerlinNoise(seed + cs * 1.3f, seed + sn * 1.3f));
                    v[1 + i] = Lie(c, cs * edge * 0.55f, sn * edge * 0.55f);
                    v[1 + Spokes + i] = Lie(c, cs * edge, sn * edge) + Vector3.down * 0.01f;   // the rim sinks in
                }
                m.vertices = v; m.RecalculateNormals(); m.RecalculateBounds();
            }

            static Vector3 Lie(Vector3 c, float x, float z)
            {
                Vector3 w = new Vector3(c.x + x, c.y, c.z + z);
                return new Vector3(x, (DeformableTerrain.At(w) != null ? DeformableTerrain.HeightAt(w, c.y) : c.y) - c.y + 0.012f, z);
            }

            void Update()
            {
                dry += Time.deltaTime;
                if (dry < 45f) return;
                float left = 1f - (dry - 45f) / 20f;
                if (left <= 0f) { Destroy(gameObject); return; }
                transform.localScale = new Vector3(left, 1f, left);
            }
        }
    }
}
