using System.Collections.Generic;
using Offroad.Player;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>The other wrecks: dead micro trucks, tractors, a tipped trailer, and crates you prise open. ScrapSites says where.</summary>
    public partial class Wreck
    {
        static void EnsureSites(GameObject pickup)
        {
            var have = new HashSet<int>();
            foreach (var w in All) have.Add(w.index);
            for (int i = 0; i < ScrapSites.All.Count; i++)
            {
                if (have.Contains(i + 1)) continue;
                var s = ScrapSites.All[i];
                // In the game there are no micro trucks about, dead or alive: you build your own.
                if (s.kind == ScrapSites.Kind.Micro && VehicleSwitcher.ScratchStart) continue;
                Vector3 at = ScrapPiles.Ground(s.at);
                if (float.IsNaN(at.y)) continue;
                Wreck w = s.kind switch
                {
                    ScrapSites.Kind.Pickup => pickup != null ? CopyPickup(pickup, i + 1, s.variant) : null,
                    ScrapSites.Kind.Micro => FromBlueprint(Blueprints.MicroTruck("Wreck", "Micro truck"), i + 1, s.variant),
                    ScrapSites.Kind.Trailer => FromBlueprint(Blueprints.Trailer("Wreck", "Trailer"), i + 1, s.variant),
                    ScrapSites.Kind.Tractor => Tractor(i + 1, s.variant),
                    _ => Crate(i + 1, s.variant, s.inside),
                };
                if (w == null) continue;
                w.name = s.name;
                Vector3 up = ScrapPiles.Normal(at);
                var rot = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(s.pitch, s.yaw, s.roll);
                // On its side or roof it lies on whatever is lowest; on its wheels it stands on them.
                float lift = 0f;
                if (Mathf.Abs(s.roll) > 60f)
                {
                    var b = PartLooks.Bounds(w.gameObject);
                    float low = float.MaxValue;
                    for (int c = 0; c < 8; c++)
                        low = Mathf.Min(low, (rot * (b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1)))).y);
                    lift = -low - 0.06f;
                }
                else lift = -s.sink;
                w.transform.SetPositionAndRotation(at + Vector3.up * lift, rot);
                w.gameObject.SetActive(true);
                ItemMesh.HideFarAway(w.gameObject, s.kind == ScrapSites.Kind.Crate ? 0.008f : 0.01f);
            }
        }

        /// <summary>Everything that makes it drive comes out, leaving the shapes and the solid bits.</summary>
        static void Strip(GameObject g)
        {
            foreach (var j in g.GetComponentsInChildren<Joint>(true)) DestroyImmediate(j);
            // Some scripts need others: go round again for the ones that wouldn't go the first time.
            for (int pass = 0; pass < 3; pass++)
                foreach (var mb in g.GetComponentsInChildren<MonoBehaviour>(true))
                    if (mb != null && !(mb is Wreck)) DestroyImmediate(mb);
            foreach (var rb in g.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
            foreach (var lr in g.GetComponentsInChildren<LineRenderer>(true)) DestroyImmediate(lr);
        }

        /// <summary>A dead one of the vehicles the game can build: its wheels, engine, seat and winch come off, if they're still there.</summary>
        static Wreck FromBlueprint(Blueprint bp, int index, int variant)
        {
            var truck = VehicleFactory.Build(bp, Vector3.zero, Quaternion.identity, 1000 + index);
            if (truck == null) return null;
            var g = truck.gameObject;
            g.GetComponent<SuspensionRig>()?.Pose();   // its springs and arms, where they belong
            g.SetActive(false);
            var found = new List<(string id, Transform look, Vector3 at)>();
            int wheel = 0;
            foreach (var p in g.GetComponent<VehicleAssembly>().parts)
            {
                var spec = p.Spec;
                bool takes = spec.kind == PartKind.Wheel || spec.kind == PartKind.Engine || spec.kind == PartKind.Seat || spec.kind == PartKind.Winch || p.partId == PartIds.TrailerDeck;
                if (!takes) continue;
                // Somebody has been here before: one wheel is always gone.
                if (spec.kind == PartKind.Wheel && wheel++ == (variant & 3)) { p.gameObject.SetActive(false); continue; }
                Vector3 side = spec.kind == PartKind.Wheel ? Vector3.right * Mathf.Sign(p.transform.localPosition.x) * 0.1f : Vector3.zero;
                found.Add((p.partId, p.transform, p.transform.localPosition + spec.massCenter + side));
            }
            Strip(g);
            var w = g.AddComponent<Wreck>();
            w.index = index;
            w.Rust(g, variant);
            for (int k = 0; k < found.Count; k++)
                w.points.Add(new Point { partId = found[k].id, condition = Wear(index, k), local = found[k].at, look = found[k].look, freshLook = true });
            return w;
        }

        static GameObject Show(string partId, Transform on, Vector3 at, Vector3 euler, bool solid = false)
        {
            var g = PartLooks.Make(partId, 0.5f);
            if (!solid) foreach (var c in g.GetComponentsInChildren<Collider>()) DestroyImmediate(c);
            g.transform.SetParent(on, false);
            g.transform.localPosition = at;
            g.transform.localRotation = Quaternion.Euler(euler);
            return g;
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>An old farm tractor: nose and seat, big tyres behind, little wheels in front.</summary>
        static Wreck Tractor(int index, int variant)
        {
            var paint = Junk.Painted(variant);
            var g = ItemMesh.Make($"Old tractor {variant & 3}", m =>
            {
                var black = PartMaterials.Black; var metal = PartMaterials.Metal; var rust = PartMaterials.Rust;
                m.Box(V(0f, 0.62f, 0.5f), V(0.3f, 0.2f, 2.1f), metal);                                                    // spine
                m.Box(V(0f, 0.72f, -0.55f), V(0.5f, 0.5f, 0.7f), metal);                                                  // gearbox and back axle
                m.Bar(V(-0.75f, 0.72f, -0.6f), V(0.75f, 0.72f, -0.6f), 0.2f, metal);
                m.Bar(V(-0.62f, 0.4f, 1.35f), V(0.62f, 0.4f, 1.35f), 0.09f, rust); m.Box(V(0f, 0.5f, 1.35f), V(0.14f, 0.2f, 0.14f), rust);
                m.Box(V(0f, 1.34f, 0.85f), V(0.56f, 0.06f, 1.35f), paint); m.Box(V(0f, 1.3f, 0.85f), V(0.62f, 0.06f, 1.35f), paint);   // hood
                m.Box(V(0f, 1.0f, 1.54f), V(0.6f, 0.62f, 0.05f), paint);
                for (int i = 0; i < 6; i++) m.Box(V(0f, 0.8f + i * 0.08f, 1.57f), V(0.44f, 0.03f, 0.03f), black);          // grille
                m.Box(V(0f, 1.05f, 0.14f), V(0.6f, 0.6f, 0.06f), paint); m.Box(V(0f, 1.3f, 0.06f), V(0.4f, 0.2f, 0.08f), black);
                foreach (float s in new[] { -1f, 1f })
                {
                    m.Cyl(V(s * 0.36f, 1.12f, 1.5f), 0.17f, 0.12f, rust, V(90f, 0f, 0f)); m.Cyl(V(s * 0.36f, 1.12f, 1.565f), 0.14f, 0.01f, PartMaterials.Lamp, V(90f, 0f, 0f));
                    // Mudguards, bent over the back wheels.
                    for (int i = 0; i < 5; i++)
                    {
                        float a = (-20f + i * 32f) * Mathf.Deg2Rad;
                        m.Box(V(s * 0.72f, 0.72f + Mathf.Sin(a) * 0.82f, -0.6f + Mathf.Cos(a) * 0.82f), V(0.44f, 0.02f, 0.48f), paint, V(90f - a * Mathf.Rad2Deg, 0f, 0f));
                    }
                    m.Cyl(V(s * 0.75f, 0.72f, -0.6f), 0.74f, 0.1f, paint, V(0f, 0f, 90f)); m.Cyl(V(s * 0.79f, 0.72f, -0.6f), 0.26f, 0.12f, metal, V(0f, 0f, 90f));
                    m.Box(V(s * 0.36f, 0.6f, 0f), V(0.3f, 0.03f, 0.4f), rust);                                           // footplates
                }
                m.Bar(V(0f, 1.25f, 0.06f), V(0f, 1.42f, -0.2f), 0.035f, metal);
                m.Coil(V(0f, 1.42f, -0.22f), 0.19f, 0.03f, 1f, 0.03f, black, V(-57f, 0f, 0f)); m.Box(V(0f, 1.43f, -0.21f), V(0.36f, 0.02f, 0.03f), black, V(-57f, 0f, 0f)); // steering wheel
                m.Bar(V(0.2f, 1.36f, 0.7f), V(0.2f, 1.95f, 0.7f), 0.06f, rust); m.Cyl(V(0.2f, 1.62f, 0.7f), 0.12f, 0.3f, rust);            // stack
                m.Box(V(0f, 0.55f, -1.02f), V(0.12f, 0.06f, 0.35f), rust);                                                // drawbar
            });
            g.SetActive(false);
            void Solid(Vector3 c, Vector3 s) { var b = g.AddComponent<BoxCollider>(); b.center = c; b.size = s; }
            Solid(V(0f, 0.95f, 0.8f), V(0.62f, 0.85f, 1.6f)); Solid(V(0f, 0.75f, -0.55f), V(1.6f, 0.5f, 0.8f)); Solid(V(0f, 0.42f, 1.35f), V(1.2f, 0.16f, 0.2f));
            var w = g.AddComponent<Wreck>();
            w.index = index;
            int k = 0;
            void Take(string id, Vector3 at, Vector3 euler, Vector3 aim, bool solid = false)
                => w.points.Add(new Point { partId = id, condition = Wear(index, k++), local = aim, look = Show(id, g.transform, at, euler, solid).transform, freshLook = true });
            // The junk tyre lies flat at y 0: stand it up against the hub.
            Take(Junk.TractorTyre, V(0.95f, 0.72f, -0.6f), V(0f, 0f, 90f), V(0.95f, 0.8f, -0.6f), true);
            Take(Junk.TractorTyre, V(-0.55f, 0.72f, -0.6f), V(0f, 0f, 90f), V(-0.95f, 0.8f, -0.6f), true);
            if ((variant & 1) == 0) Take(PartIds.WheelMud, V(0.68f, 0.08f, 1.35f), default, V(0.75f, 0.4f, 1.35f), true);
            Take(PartIds.WheelMud, V(-0.68f, 0.08f, 1.35f), default, V(-0.75f, 0.4f, 1.35f), true);
            Take(PartIds.EngineRattler, V(0f, 0.66f, 0.85f), default, V(0f, 1.05f, 0.8f));
            Take(PartIds.BucketSeat, V(0f, 1.0f, -0.6f), default, V(0f, 1.25f, -0.6f));
            Take(Junk.Radiator, V(0f, 1.02f, 1.42f), V(90f, 0f, 0f), V(0f, 1.05f, 1.5f));
            Take(Junk.Battery, V(-0.36f, 0.62f, 0.05f), default, V(-0.42f, 0.75f, 0.05f));
            return w;
        }

        /// <summary>A plank crate with a lid. Prise it open and what's inside comes out; then the crate is planks.</summary>
        static Wreck Crate(int index, int variant, string inside)
        {
            const float L = 1.1f, W = 0.95f, H = 0.8f, T = 0.03f;
            var g = new GameObject("Crate");
            g.SetActive(false);
            var box = ItemMesh.Make("Crate box", m =>
            {
                var wood = Junk.Wood;
                for (int i = 0; i < 4; i++)
                {
                    float y = 0.14f + i * 0.19f;
                    foreach (float s in new[] { -1f, 1f }) { m.Box(V(0f, y, s * W * 0.5f), V(L, 0.17f, T), wood); m.Box(V(s * L * 0.5f, y, 0f), V(T, 0.17f, W), wood); }
                }
                m.Box(V(0f, 0.04f, 0f), V(L, 0.04f, W), wood);
                foreach (float x in new[] { -1f, 1f })
                    foreach (float z in new[] { -1f, 1f }) { m.Box(V(x * (L * 0.5f + 0.02f), H * 0.5f, z * (W * 0.5f - 0.05f)), V(0.03f, H, 0.09f), wood); m.Box(V(x * (L * 0.5f - 0.05f), H * 0.5f, z * (W * 0.5f + 0.02f)), V(0.09f, H, 0.03f), wood); }
                m.Box(V(0f, 0.1f, 0f), V(L * 0.92f, 0.08f, W * 0.9f), PartMaterials.Spring);   // straw
            });
            box.transform.SetParent(g.transform, false);
            void Solid(Vector3 c, Vector3 s) { var b = box.AddComponent<BoxCollider>(); b.center = c; b.size = s; }
            Solid(V(0f, 0.05f, 0f), V(L, 0.1f, W));
            foreach (float s in new[] { -1f, 1f }) { Solid(V(0f, H * 0.5f, s * W * 0.5f), V(L, H, 0.06f)); Solid(V(s * L * 0.5f, H * 0.5f, 0f), V(0.06f, H, W)); }
            var lid = ItemMesh.Make("Crate lid", m =>
            {
                for (int i = 0; i < 5; i++) m.Box(V((i - 2) * 0.228f, 0f, 0f), V(0.215f, T, W + 0.08f), Junk.Wood);
                foreach (float z in new[] { -0.3f, 0.3f }) m.Box(V(0f, 0.03f, z), V(L + 0.06f, T, 0.09f), Junk.Wood);
                foreach (float x in new[] { -0.45f, 0.45f }) foreach (float z in new[] { -0.3f, 0.3f }) m.Cyl(V(x, 0.05f, z), 0.02f, 0.012f, PartMaterials.Rust);
            });
            lid.transform.SetParent(g.transform, false);
            lid.transform.localPosition = V(0f, H + 0.02f, 0f);
            lid.AddComponent<BoxCollider>().size = V(L, 0.08f, W);
            var w = g.AddComponent<Wreck>();
            w.index = index;
            w.points.Add(new Point { partId = inside, condition = 0.55f + 0.4f * Wear(index, 0), local = V(0f, H, 0f), look = lid.transform, freshLook = true, title = "A nailed-up crate", verb = "prise the lid off", above = true });
            w.points.Add(new Point { partId = Junk.Planks, condition = 0.6f, local = V(0f, H * 0.5f, 0f), look = box.transform, freshLook = true, title = "Empty crate", verb = "knock it apart for planks", after = 0, above = true });
            return w;
        }
    }
}
