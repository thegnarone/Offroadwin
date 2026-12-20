using System;
using System.Collections.Generic;
using Offroad.Terrain;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// A dead full-size pickup nosed into the ditch beside the east road, rusting. Walk up to it and hold left
    /// click on a wheel or under the hood to unbolt that part (the same nuts as the garage), and it drops
    /// loose beside the wreck for you to carry off. The look is a copy of the scene's drivable pickup with
    /// everything that makes it drive taken out.
    ///
    /// Every PC builds the same wreck in the same place with the same part wear, so co-op only has to say
    /// which parts are gone.
    /// </summary>
    public partial class Wreck : MonoBehaviour
    {
        public static readonly List<Wreck> All = new List<Wreck>();
        /// <summary>A part came off here (co-op tells the others).</summary>
        public static event Action<Wreck, int> PartRemoved;

        /// <summary>One thing you can unbolt from the wreck.</summary>
        public class Point
        {
            public string partId;
            public float condition;
            /// <summary>Where you aim, in the wreck's own space.</summary>
            public Vector3 local;
            /// <summary>The bit of the wreck that comes off with it (hidden once it's off).</summary>
            public Transform look;
            /// <summary>1 = bolted, 0 = off.</summary>
            public float progress = 1f;
            /// <summary>The loose part it became, once it's off.</summary>
            public int looseId;
            /// <summary>Its loose look is made fresh from the part (scrap piles), not copied from `look`.</summary>
            public bool freshLook;
            public bool Removed => progress <= 0f;
            /// <summary>What to call it and what you do to it, when it isn't a bolted-on part (a crate's lid).</summary>
            public string title, verb;
            /// <summary>Only once this other point is off (-1 = any time).</summary>
            public int after = -1;
            /// <summary>It comes out of the top, not off the side.</summary>
            public bool above;
        }

        public readonly List<Point> points = new List<Point>();
        /// <summary>It can come off now.</summary>
        public bool Ready(int i) => !points[i].Removed && (points[i].after < 0 || points[points[i].after].Removed);
        public int index;
        Transform hood;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public static readonly (string name, Vector3 spot, float yaw, float pitch, float roll)[] Sites =
        {
            // Off the north side of the east road, nose down in the ditch, leaning on its right.
            ("Wreck: rusty pickup", new Vector3(792f, 0f, 513.5f), 62f, 9f, -7f),
        };

        /// <summary>Make the wrecks if they aren't there yet. Needs the scene's "Pickup" to copy the look from.</summary>
        public static void EnsureAll()
        {
            var src = GameObject.Find("Pickup");
            if (src != null && src.GetComponent<PickupTruck>() != null)
                for (int i = 0; i < Sites.Length; i++)
                {
                    if (GameObject.Find(Sites[i].name) != null) continue;
                    Make(src, i);
                }
            if (DeformableTerrain.At(new Vector3(500f, 0f, 500f)) != null) EnsureSites(src != null && src.GetComponent<PickupTruck>() != null ? src : null);
            // Scrap piles and buried junk all over the map (after the pickup, so it stays wreck 0).
            ScrapPiles.EnsureAll();
            Offroad.World.SandboxYard.EnsureJunk();
            if (DeformableTerrain.At(new Vector3(500f, 0f, 500f)) != null) ScrapSites.EnsureLoose();
        }

        /// <summary>The full-size pickup wreck by the east road (not a scrap pile).</summary>
        public static Wreck Pickup => All.Find(w => w.index == 0);

        static Wreck Make(GameObject src, int i)
        {
            var site = Sites[i];
            var w = CopyPickup(src, i, 0);
            var g = w.gameObject;
            g.name = site.name;
            // Sit it in the ditch: tipped nose-down and leaning, low on the ground.
            Vector3 p = site.spot;
            p.y = DeformableTerrain.At(p) != null ? DeformableTerrain.HeightAt(p) : 10f;
            g.transform.SetPositionAndRotation(p + Vector3.up * 0.04f, Quaternion.Euler(site.pitch, site.yaw, site.roll));
            g.SetActive(true);
            return w;
        }

        /// <summary>A dead copy of the scene's pickup, switched off and not yet put anywhere.</summary>
        static Wreck CopyPickup(GameObject src, int i, int variant)
        {
            // Copy while the original is switched off, so none of the copy's driving scripts ever wake up.
            bool was = src.activeSelf;
            src.SetActive(false);
            var g = Instantiate(src);
            src.SetActive(was);
            g.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            // The wheels' looks, before the scripts that know them go.
            var wheels = new List<(Transform look, RaycastWheel rw)>();
            foreach (var rw in g.GetComponentsInChildren<RaycastWheel>(true))
                if (rw.visual != null) wheels.Add((rw.visual, rw));
            var wheelInfo = new List<(Transform look, Vector3 hub, float side, float radius)>();
            foreach (var (look, rw) in wheels)
            {
                Vector3 hub = g.transform.InverseTransformPoint(look.position);
                wheelInfo.Add((look, hub, Mathf.Sign(hub.x == 0f ? 1f : hub.x), rw.radius));
            }

            Strip(g);

            var w = g.AddComponent<Wreck>();
            w.index = i;
            w.Rust(g, variant);

            // What comes off: four wheels and the engine.
            int k = 0;
            foreach (var (look, hub, side, radius) in wheelInfo)
            {
                w.points.Add(new Point
                {
                    partId = PartIds.WheelPickup,
                    condition = Wear(i, k++),
                    local = hub + Vector3.right * side * 0.18f,
                    look = look,
                });
            }
            w.hood = Find(g.transform, "Hood");
            var bay = Find(g.transform, "EngineBay");
            Vector3 engineAt = bay != null ? g.transform.InverseTransformPoint(bay.position) : new Vector3(0f, 1.0f, 1.9f);
            w.points.Add(new Point
            {
                partId = PartIds.EnginePickup,
                condition = Wear(i, k++),
                local = new Vector3(0f, Mathf.Max(engineAt.y, 0.9f) + 0.25f, engineAt.z),
                look = null,
            });
            // The hood and doors are sheet steel: worth having too. (The hood once the engine's out from under it.)
            if (w.hood != null) w.points.Add(new Point { partId = Junk.Hood, condition = Wear(i, k++), local = new Vector3(0f, 1.15f, 1.6f), look = w.hood, freshLook = true, after = 4 });
            foreach (var name in new[] { "DoorFL", "DoorFR", "DoorRL", "DoorRR" })
            {
                var d = Find(g.transform, name);
                if (d == null) continue;
                var b = PartLooks.Bounds(d.gameObject);
                w.points.Add(new Point { partId = Junk.Door, condition = Wear(i, k++), local = g.transform.InverseTransformPoint(d.TransformPoint(b.center)), look = d, freshLook = true });
            }
            return w;
        }

        /// <summary>The same wear on every PC: a hash of the wreck and the part.</summary>
        static float Wear(int wreck, int part)
        {
            uint h = (uint)(wreck * 7919 + part * 104729 + 12345);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return 0.3f + (h % 1000) / 1000f * 0.5f;
        }

        static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var f = Find(c, name); if (f != null) return f; }
            return null;
        }

        /// <summary>Paint goes to rust and faded primer; glass goes grimy.</summary>
        void Rust(GameObject g, int variant)
        {
            var sh = Shader.Find("HDRP/Lit"); if (sh == null) sh = Shader.Find("Standard");
            var rust = new Material(sh) { name = "Rust" };
            rust.SetColor("_BaseColor", variant == 0 ? new Color(0.42f, 0.24f, 0.14f) : Color.Lerp(new Color(0.42f, 0.24f, 0.14f), Offroad.Salvage.Junk.Painted(variant).GetColor("_BaseColor"), 0.65f));
            rust.SetFloat("_Smoothness", 0.12f);
            rust.SetFloat("_Metallic", 0.2f);
            var grime = new Material(sh) { name = "Grimy glass" };
            grime.SetColor("_BaseColor", new Color(0.16f, 0.17f, 0.15f));
            grime.SetFloat("_Smoothness", 0.35f);
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null) continue;
                    string n = mats[m].name.ToLowerInvariant();
                    if (n.Contains("paint")) mats[m] = rust;
                    else if (n.Contains("glass")) mats[m] = grime;
                }
                r.sharedMaterials = mats;
            }
        }

        public Vector3 WorldPoint(int i) => transform.TransformPoint(points[i].local);

        /// <summary>
        /// Turn a point's nuts for `seconds` (direction -1 off, +1 back on). All the way off, the part drops
        /// loose beside the wreck. Returns the loose part when that happens.
        /// </summary>
        public LoosePart Work(int i, int direction, float seconds, float speed)
        {
            var pt = points[i];
            if (!Ready(i)) return null;
            if (pt.partId == PartIds.EnginePickup && hood != null) hood.localRotation = Quaternion.Euler(-55f, 0f, 0f);
            float rate = speed / Mathf.Max(0.01f, Offroad.Garage.BoltTuning.NutsPerPart * Offroad.Garage.BoltTuning.SecondsPerNut);
            pt.progress = Mathf.Clamp01(pt.progress + direction * rate * seconds);
            if (!pt.Removed) return null;
            var lp = SpawnLoose(i, 0);
            PartRemoved?.Invoke(this, i);
            return lp;
        }

        /// <summary>A part is off: hide it on the wreck and put a loose one beside it. `id` 0 makes a new id.</summary>
        public LoosePart SpawnLoose(int i, int id)
        {
            var pt = points[i];
            pt.progress = 0f;
            GameObject look;
            Vector3 at;
            Quaternion rot;
            if (pt.freshLook)
            {
                look = PartLooks.Make(pt.partId, pt.condition, index);
                Vector3 from = pt.look != null ? pt.look.position : WorldPoint(i);
                Vector3 side = WorldPoint(i) - transform.position; side.y = 0f;
                at = from + (side.sqrMagnitude > 0.01f ? side.normalized : transform.right) * 0.6f + Vector3.up * 0.25f;
                if (pt.above) { var b = PartLooks.Bounds(look); at = transform.position + Vector3.up * (pt.after < 0 ? 0.95f : 0.1f) - new Vector3(b.center.x, 0f, b.center.z); }
                rot = Quaternion.Euler(0f, transform.eulerAngles.y + 30f * i, 0f);
                if (pt.look != null) pt.look.gameObject.SetActive(false);
            }
            else if (pt.look != null)
            {
                look = Instantiate(pt.look.gameObject);
                pt.look.gameObject.SetActive(false);
                at = pt.look.position + transform.right * Mathf.Sign(pt.local.x) * 0.5f + Vector3.up * 0.15f;
                rot = pt.look.rotation;
                var tyre = Find(look.transform, "Tyre");
                var mf = (tyre != null ? tyre : look.transform).GetComponentInChildren<MeshFilter>();
                if (mf != null)
                {
                    var mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.convex = true;
                }
                else look.AddComponent<SphereCollider>().radius = 0.4f;
            }
            else
            {
                look = EngineLook();
                at = WorldPoint(i) + transform.right * 1.6f + Vector3.up * 0.2f;
                rot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            }
            var lp = LoosePart.Spawn(pt.partId, pt.condition, look, at, rot, id);
            pt.looseId = lp.id;
            return lp;
        }

        /// <summary>A rough engine and gearbox, from boxes: block, head, cover, pulley, gearbox.</summary>
        static GameObject EngineLook()
        {
            var root = new GameObject("Engine");
            var sh = Shader.Find("HDRP/Lit"); if (sh == null) sh = Shader.Find("Standard");
            var iron = new Material(sh) { name = "Engine iron" };
            iron.SetColor("_BaseColor", new Color(0.22f, 0.21f, 0.2f));
            iron.SetFloat("_Smoothness", 0.25f);
            var alu = new Material(sh) { name = "Engine alloy" };
            alu.SetColor("_BaseColor", new Color(0.55f, 0.55f, 0.53f));
            alu.SetFloat("_Smoothness", 0.35f);
            var rust = new Material(sh) { name = "Engine rust" };
            rust.SetColor("_BaseColor", new Color(0.4f, 0.22f, 0.12f));
            rust.SetFloat("_Smoothness", 0.1f);
            void Box(string n, Vector3 c, Vector3 s, Material m, bool col = false)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                b.name = n;
                if (!col) Destroy(b.GetComponent<Collider>());
                b.transform.SetParent(root.transform, false);
                b.transform.localPosition = c;
                b.transform.localScale = s;
                b.GetComponent<Renderer>().sharedMaterial = m;
            }
            Box("Block", new Vector3(0f, 0.22f, 0.1f), new Vector3(0.42f, 0.44f, 0.58f), iron, col: true);
            Box("Head", new Vector3(0f, 0.5f, 0.1f), new Vector3(0.36f, 0.14f, 0.56f), alu);
            Box("Cover", new Vector3(0f, 0.6f, 0.1f), new Vector3(0.3f, 0.07f, 0.5f), rust);
            Box("Pulley", new Vector3(0f, 0.2f, 0.42f), new Vector3(0.2f, 0.2f, 0.05f), iron);
            Box("Gearbox", new Vector3(0f, 0.17f, -0.42f), new Vector3(0.3f, 0.3f, 0.4f), alu, col: true);
            Box("Manifold", new Vector3(0.24f, 0.3f, 0.1f), new Vector3(0.08f, 0.12f, 0.46f), rust);
            return root;
        }

        /// <summary>Another PC took this part off: do the same here, with its id.</summary>
        public void RemoveFromNetwork(int i, int id, int owner)
        {
            if (i < 0 || i >= points.Count || points[i].Removed) return;
            var lp = SpawnLoose(i, id);
            lp.owner = owner;
            lp.Body.isKinematic = lp.Remote;
        }
    }
}
