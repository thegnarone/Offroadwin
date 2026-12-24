using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Offroad.Look
{
    /// <summary>
    /// Mud and dust on a vehicle. Driving through mud, clay or bog cakes the lower body in that ground's colour,
    /// spinning the wheels flings it higher; dry dirt, sand and gravel lay a dust film over everything; driving
    /// through water washes both off. Shown with decals boxed round the vehicle, so it costs no extra meshes.
    /// Cosmetic only: each PC works it out from the wheels it sees.
    /// </summary>
    public class VehicleDirt : MonoBehaviour
    {
        // ---------------------------------------------------------------- the dials
        /// <summary>Mud gained a second per wheel in mud: a base, more with speed (per m/s up to 10), more with wheelspin.</summary>
        public static float MudBase = 0.006f, MudPerSpeed = 0.0012f, MudPerSlip = 0.03f;
        /// <summary>Dust gained a second per wheel on dry ground, per m/s (up to 15).</summary>
        public static float DustPerSpeed = 0.0009f;
        /// <summary>How fast water washes it off, a second, when the wheels are at least this deep.</summary>
        public static float WashRate = 0.12f, WashDepth = 0.2f;

        /// <summary>0 clean .. 1 caked.</summary>
        public float mud, dust;
        public Color mudColour = new Color(0.30f, 0.22f, 0.14f), dustColour = new Color(0.62f, 0.55f, 0.44f);

        PickupTruck truck;
        Transform box;
        DecalProjector[] mudSides = new DecalProjector[4], dustSides = new DecalProjector[5];
        Material mudMat, dustMat;
        Bounds outline;
        float tick;
        static Material mudTemplate, dustTemplate;

        public static VehicleDirt On(PickupTruck t)
        {
            if (t == null) return null;
            if (!t.TryGetComponent(out VehicleDirt d)) d = t.gameObject.AddComponent<VehicleDirt>();
            return d;
        }

        void Awake()
        {
            truck = GetComponent<PickupTruck>();
            MudSling.On(truck);
            // Wrecks have stood out in the weather: dusty, with old dried mud.
            if (name.StartsWith("Wreck")) { dust = 0.7f; mud = 0.35f; mudColour = new Color(0.40f, 0.31f, 0.21f); }
            if (System.Environment.CommandLine.Contains("-muddy")) { mud = 0.8f; dust = 0.3f; }   // for pictures
        }

        void OnDestroy()
        {
            if (mudMat != null) Destroy(mudMat);
            if (dustMat != null) Destroy(dustMat);
        }

        void Update()
        {
            tick += Time.deltaTime;
            if (tick < 0.25f) return;
            float dt = tick; tick = 0f;
            Gather(dt);
            Show();
        }

        /// <summary>Picks up mud and dust from what the wheels are on, and washes it off in water.</summary>
        void Gather(float dt)
        {
            if (truck == null || truck.Wheels == null || truck.Wheels.Length == 0) return;
            float speed = truck.Body != null ? Mathf.Min(truck.Body.linearVelocity.magnitude, 15f) : 0f;
            int n = truck.Wheels.Length;
            foreach (var w in truck.Wheels)
            {
                if (w == null) continue;
                if (w.WaterDepth > WashDepth) { mud -= WashRate * dt / n * 4f * Mathf.Clamp01(speed / 2f + 0.3f); dust -= WashRate * 2f * dt / n * 4f; continue; }
                if (!w.Grounded) continue;
                string s = (w.Surface ?? "").ToLowerInvariant();
                if (IsWet(s, w))
                {
                    float gain = (MudBase + MudPerSpeed * Mathf.Min(speed, 10f) + MudPerSlip * Mathf.Min(Mathf.Abs(w.SlipRatio), 1f)) * dt;
                    mudColour = Color.Lerp(mudColour, SoilColour(s), Mathf.Clamp01(gain * 3f / Mathf.Max(mud, 0.05f)));
                    mud += gain;
                    dust -= gain * 0.5f;   // wet mud covers the dust
                }
                else if (IsDusty(s) && speed > 2f)
                {
                    float gain = DustPerSpeed * speed * dt;
                    dustColour = Color.Lerp(dustColour, Color.Lerp(SoilColour(s), Color.white, 0.25f), Mathf.Clamp01(gain * 3f / Mathf.Max(dust, 0.05f)));
                    dust += gain;
                }
            }
            if (truck.InWater > 0.5f) { mud -= WashRate * dt; dust -= WashRate * dt; }
            mud = Mathf.Clamp01(mud); dust = Mathf.Clamp01(dust);
        }

        static bool IsWet(string s, RaycastWheel w) => s.Contains("mud") || s.Contains("bog") || s.Contains("clay") || s.Contains("swamp") || (w.WaterDepth > 0.02f && !s.Contains("rock") && !s.Contains("pavement"));
        static bool IsDusty(string s) => s.Contains("dirt") || s.Contains("sand") || s.Contains("gravel") || s.Contains("hardpack") || s.Contains("washboard") || s.Contains("topsoil") || s.Contains("loose");

        /// <summary>The colour that ground leaves on a vehicle.</summary>
        public static Color SoilColour(string s)
        {
            if (s.Contains("clay")) return new Color(0.46f, 0.30f, 0.19f);
            if (s.Contains("bog") || s.Contains("swamp")) return new Color(0.20f, 0.16f, 0.11f);
            if (s.Contains("mud")) return new Color(0.27f, 0.20f, 0.13f);
            if (s.Contains("sand")) return new Color(0.66f, 0.57f, 0.42f);
            if (s.Contains("gravel") || s.Contains("hardpack") || s.Contains("washboard")) return new Color(0.58f, 0.54f, 0.47f);
            if (s.Contains("topsoil") || s.Contains("grass")) return new Color(0.32f, 0.25f, 0.17f);
            return new Color(0.50f, 0.40f, 0.28f);   // plain dirt
        }

        // ---------------------------------------------------------------- the decals

        void Show()
        {
            bool any = mud > 0.01f || dust > 0.01f;
            if (!any) { if (box != null) box.gameObject.SetActive(false); return; }
            if (box == null && !Make()) return;
            box.gameObject.SetActive(true);
            // A rebuild changes the vehicle's size: fit the boxes again.
            var asm = GetComponent<VehicleAssembly>();
            if (asm != null)
            {
                asm.ComputeMass(out _, out _, out _, out Bounds b);
                if (b.size.sqrMagnitude > 0.01f && (b.center - outline.center).sqrMagnitude + (b.size - outline.size).sqrMagnitude > 0.0004f) { outline = b; Fit(); }
            }
            mudMat.SetColor("_BaseColor", mudColour);
            dustMat.SetColor("_BaseColor", dustColour);
            float mudUp = Mathf.Lerp(0.3f, 0.75f, mud);          // how far up the sides it reaches, of the height
            for (int i = 0; i < 4; i++) { Side(mudSides[i], i, mudUp); mudSides[i].fadeFactor = Mathf.Clamp01(mud * 1.6f); }
            for (int i = 0; i < 5; i++) dustSides[i].fadeFactor = dust * 0.7f;
        }

        bool Make()
        {
            mudTemplate ??= Resources.Load<Material>("Look/MudDecal");
            dustTemplate ??= Resources.Load<Material>("Look/DustDecal");
            if (mudTemplate == null || dustTemplate == null) { enabled = false; Debug.LogWarning("[Look] mud and dust decals are missing: run Offroad > Make Mud And Dust"); return false; }
            // (A rebuild takes the boxes away with the old parts; the materials stay ours.)
            if (mudMat == null) mudMat = new Material(mudTemplate) { name = "Mud on " + name };
            if (dustMat == null) dustMat = new Material(dustTemplate) { name = "Dust on " + name };
            box = new GameObject("Mud and dust").transform;
            box.SetParent(transform, false);
            for (int i = 0; i < 4; i++) mudSides[i] = Projector("Mud " + i, mudMat);
            for (int i = 0; i < 5; i++) dustSides[i] = Projector("Dust " + i, dustMat);
            outline = default;
            return true;
        }

        DecalProjector Projector(string n, Material m)
        {
            var go = new GameObject(n);
            go.transform.SetParent(box, false);
            var p = go.AddComponent<DecalProjector>();
            p.material = m;
            p.startAngleFade = 55f;
            p.endAngleFade = 80f;   // only the faces turned toward it: no smear down the far side
            p.drawDistance = 120f;
            p.fadeFactor = 0f;
            return p;
        }

        /// <summary>Sets the boxes round the outline: four sides for mud and dust, and dust from above.</summary>
        void Fit()
        {
            for (int i = 0; i < 4; i++) Side(dustSides[i], i, 1f);
            Vector3 c = outline.center, e = outline.extents;
            var top = dustSides[4].transform;
            top.localPosition = new Vector3(c.x, c.y + e.y + 0.2f, c.z);
            top.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            dustSides[4].size = new Vector3(e.x * 2f + 0.3f, e.z * 2f + 0.3f, e.y * 2f + 0.4f);
            dustSides[4].pivot = new Vector3(0f, 0f, dustSides[4].size.z * 0.5f);
        }

        /// <summary>Box `i` (0 left, 1 right, 2 front, 3 back) covering the bottom `up` of the height.</summary>
        void Side(DecalProjector p, int i, float up)
        {
            Vector3 c = outline.center, e = outline.extents;
            float bottom = c.y - e.y - 0.15f, h = (e.y * 2f + 0.15f) * up;
            Vector3 into = i switch { 0 => Vector3.right, 1 => Vector3.left, 2 => Vector3.back, _ => Vector3.forward };
            float across = i < 2 ? e.z : e.x, deep = i < 2 ? e.x : e.z;
            var t = p.transform;
            t.localPosition = new Vector3(c.x, bottom, c.z) - into * (deep + 0.2f);
            t.localRotation = Quaternion.LookRotation(into, Vector3.up);
            p.size = new Vector3(across * 2f + 0.3f, h, deep * 2f + 0.4f);
            p.pivot = new Vector3(0f, h * 0.5f, p.size.z * 0.5f);
        }
    }
}
