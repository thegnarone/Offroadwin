using Offroad.Vehicle;
using UnityEngine;

namespace Offroad.Look
{
    /// <summary>
    /// Clods of mud flung off the tyres: in mud, clay, bog or shallow water, each spinning tyre throws lumps of that
    /// ground back and up off its tread, more the faster it turns and far more when it spins. On dry dirt and gravel
    /// a few small bits flick off at speed. One particle system per vehicle, emitted by hand, so it costs next to
    /// nothing when you're not in the muck. Cosmetic only: each PC works it out from the wheels it sees.
    /// </summary>
    public class MudSling : MonoBehaviour
    {
        // ---------------------------------------------------------------- the dials
        /// <summary>Clods a second per wheel in mud, per m/s of tread speed, and extra for wheelspin (per unit of slip).</summary>
        public static float PerSpeed = 7f, PerSlip = 60f;
        /// <summary>Bits a second per wheel on dry ground, per m/s of tread speed above 4 m/s.</summary>
        public static float DryPerSpeed = 0.6f;
        /// <summary>Most clods one vehicle has in the air at once.</summary>
        public const int MaxClods = 220;

        PickupTruck truck;
        ParticleSystem clods;
        Material mat;
        float[] owed;
        static Mesh lump;

        public static MudSling On(PickupTruck t)
        {
            if (t == null || t.name.StartsWith("Wreck")) return null;
            return t.TryGetComponent(out MudSling m) ? m : t.gameObject.AddComponent<MudSling>();
        }

        void Awake()
        {
            truck = GetComponent<PickupTruck>();
        }

        void OnDestroy()
        {
            if (clods != null) Destroy(clods.gameObject);
            if (mat != null) Destroy(mat);
        }

        void Make()
        {
            if (lump == null)
            {
                var p = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                lump = p.GetComponent<MeshFilter>().sharedMesh;
                p.SetActive(false);
                Destroy(p);
            }
            mat = Offroad.World.Surfaces.Worn("Mud clods", new Color(0.27f, 0.20f, 0.13f), 0.55f, 0f, Offroad.World.Surfaces.Bump.Grime, 0.3f);
            // Its own object at the middle of the world: the clods fly free of the vehicle once thrown.
            var g = new GameObject($"Mud clods ({name})");
            clods = g.AddComponent<ParticleSystem>();
            clods.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = clods.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;
            main.maxParticles = MaxClods;
            main.gravityModifier = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSize3D = true;   // squashed lumps, not marbles
            var em = clods.emission; em.enabled = false;   // emitted by hand, per wheel
            var shape = clods.shape; shape.enabled = false;
            // Clods land and stop: a cheap ground plane test against the world, then they shrink away.
            var col = clods.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.quality = ParticleSystemCollisionQuality.Low;
            col.bounce = 0.05f;
            col.dampen = 0.9f;
            col.lifetimeLoss = 0.4f;
            col.collidesWith = ~(1 << 2);   // not Ignore Raycast
            var size = clods.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f)));
            var r = g.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = lump;
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = true;
            clods.Play();
        }

        static Vector3 Lumpy(float s) => new Vector3(s * Random.Range(0.8f, 1.3f), s * Random.Range(0.45f, 0.7f), s * Random.Range(0.7f, 1.1f));

        void Update()
        {
            if (truck == null || truck.Wheels == null || truck.Wheels.Length == 0 || truck.Skids) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            var wheels = truck.Wheels;
            if (owed == null || owed.Length != wheels.Length) owed = new float[wheels.Length];
            Vector3 carried = truck.Body != null ? truck.Body.linearVelocity : Vector3.zero;
            Color colour = default;
            bool any = false;
            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                if (w == null || !w.isActiveAndEnabled || !w.Grounded || w.WaterDepth > 0.35f) { owed[i] = 0f; continue; }
                string s = (w.Surface ?? "").ToLowerInvariant();
                float tread = w.Omega * w.radius;          // how fast the tread moves round, m/s
                float spin = Mathf.Abs(tread);
                if (spin < 0.8f) { owed[i] = 0f; continue; }
                bool wet = s.Contains("mud") || s.Contains("bog") || s.Contains("clay") || s.Contains("swamp") || (w.WaterDepth > 0.02f && !s.Contains("rock") && !s.Contains("pavement"));
                bool dry = !wet && (s.Contains("dirt") || s.Contains("sand") || s.Contains("gravel") || s.Contains("topsoil") || s.Contains("loose") || s.Contains("hardpack"));
                float rate = wet ? PerSpeed * Mathf.Min(spin, 12f) + PerSlip * Mathf.Min(Mathf.Abs(w.SlipRatio), 1f)
                           : dry ? DryPerSpeed * Mathf.Max(0f, Mathf.Min(spin, 20f) - 4f) : 0f;
                if (rate <= 0f) { owed[i] = 0f; continue; }
                owed[i] += rate * dt;
                if (owed[i] < 1f) continue;
                if (clods == null) Make();
                if (!any) { colour = wet ? VehicleDirt.SoilColour(s) : Color.Lerp(VehicleDirt.SoilColour(s), Color.white, 0.15f); any = true; }
                // Off the back of the tyre, along the way the tread is moving there: back and up, a little to the side.
                Transform t = w.transform;
                Vector3 fwd = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
                if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
                float dir = Mathf.Sign(tread);
                Vector3 hub = w.ContactPoint + w.ContactNormal * w.radius;
                Vector3 from = hub - fwd * dir * w.radius * 0.75f + Vector3.up * w.radius * 0.25f;
                float throwSpeed = Mathf.Min(spin, 14f) * (wet ? 0.55f : 0.4f);
                int n = Mathf.Min((int)owed[i], 12);
                owed[i] -= n;
                for (int k = 0; k < n; k++)
                {
                    Vector3 side = t.right * Random.Range(-0.6f, 0.6f);
                    Vector3 v = carried + (-fwd * dir * Random.Range(0.6f, 1.1f) + Vector3.up * Random.Range(0.35f, 0.9f) + side) * throwSpeed;
                    var p = new ParticleSystem.EmitParams
                    {
                        position = from + Random.insideUnitSphere * 0.05f,
                        velocity = v,
                        startSize3D = Lumpy(wet ? Random.Range(0.03f, 0.07f) : Random.Range(0.012f, 0.025f)),
                        rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f),
                        startLifetime = Random.Range(0.5f, 0.9f),
                        applyShapeToPosition = false,
                    };
                    clods.Emit(p, 1);
                }
            }
            if (any) mat.SetColor("_BaseColor", Color.Lerp(mat.GetColor("_BaseColor"), colour, 0.2f));
        }
    }
}
