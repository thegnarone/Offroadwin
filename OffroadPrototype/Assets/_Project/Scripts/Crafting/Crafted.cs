using System;
using Offroad.Garage;
using Offroad.Salvage;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Crafting
{
    /// <summary>
    /// Things you make at the workbench that live out in the world: the handcart, rubber grip mats, plank ramps, cribbing and the log sled. They're
    /// loose parts (so carrying, strapping, winching and co-op all just work), except the garage never takes them in.
    /// </summary>
    public static class Crafted
    {
        public const string Cart = "made.cart", Mat = "made.mat", Ramp = "made.ramp", Crib = "made.crib", Sled = "made.sled", Can = "made.can";
        public const float CanLitres = 20f, CanKg = 4f;

        /// <summary>A can weighs what is in it.</summary>
        public static void WeighCan(LoosePart can)
        {
            if (can == null || can.own == null) return;
            can.own.massKg = CanKg + can.amount * Offroad.Vehicle.FuelSystem.KgPerLitre;
            can.own.name = can.amount < 0.1f ? "Empty jerry can" : $"Jerry can, {can.amount:0} litres";
            if (can.Body != null) can.Body.mass = can.own.massKg;
        }

        public static bool Is(string id) => id != null && id.StartsWith("made.");

        /// <summary>One was made on this PC (co-op tells the others).</summary>
        public static event Action<LoosePart> Made;

        static PartSpec Spec(string id) => id == Cart
            ? new PartSpec { id = Cart, name = "Handcart", kind = PartKind.Junk, massKg = 34f, made = new[] { (MatKind.Logs, 0.55f), (MatKind.Steel, 0.35f), (MatKind.Rubber, 0.1f) } }
            : id == Can ? new PartSpec { id = Can, name = "Empty jerry can", kind = PartKind.Junk, massKg = CanKg, made = new[] { (MatKind.Steel, 1f) } }
            : id == Ramp ? new PartSpec { id = Ramp, name = "Plank ramp", kind = PartKind.Junk, massKg = 22f, made = new[] { (MatKind.Timber, 1f) } }
            : id == Crib ? new PartSpec { id = Crib, name = "Cribbing block", kind = PartKind.Junk, massKg = 11f, made = new[] { (MatKind.Timber, 1f) } }
            : id == Sled ? new PartSpec { id = Sled, name = "Log sled", kind = PartKind.Junk, massKg = 46f, made = new[] { (MatKind.Timber, 0.95f), (MatKind.Steel, 0.05f) } }
            : new PartSpec { id = Mat, name = "Grip mat", kind = PartKind.Junk, massKg = 11f, made = new[] { (MatKind.Rubber, 1f) } };

        /// <summary>A new one in the world. `id` 0 makes a new id (another PC's passes its own).</summary>
        public static LoosePart Spawn(string what, Vector3 pos, Quaternion rot, int id = 0)
        {
            var look = Look(what);
            var lp = LoosePart.Spawn(what, 1f, look, pos, rot, id);
            lp.own = Spec(what);
            look.name = "Made: " + lp.own.name;
            lp.Body.mass = lp.own.massKg;
            if (what == Cart) look.AddComponent<Handcart>().SetUp(lp);
            return lp;
        }

        /// <summary>The jerry can that comes with the place: half full, by the garage wall. The same thing on every PC.</summary>
        public const int FirstCan = 900001;
        public static void PutFirstCan()
        {
            foreach (var p in LoosePart.All) if (p != null && p.id == FirstCan) return;
            var can = Spawn(Can, Offroad.World.SandboxTown.Home(659.2f, Offroad.World.SandboxTown.Ground + 0.03f, 530.6f), Quaternion.Euler(0f, 25f, 0f), FirstCan);
            can.amount = CanLitres * 0.5f;
            WeighCan(can);
        }

        /// <summary>A part that was not in the world a moment ago (off a shelf, off a machine): everyone hears about it.</summary>
        public static void Tell(LoosePart lp) => Made?.Invoke(lp);

        /// <summary>Made here, by you: everyone hears about it.</summary>
        public static LoosePart Make(string what, Vector3 pos, Quaternion rot)
        {
            var lp = Spawn(what, pos, rot);
            Made?.Invoke(lp);
            return lp;
        }

        static Material planks, tyre;
        static Material Planks => planks != null ? planks : planks = Surfaces.Worn("Cart planks", new Color(0.47f, 0.34f, 0.2f), 0.12f, 0f, Surfaces.Bump.Grime, 0.8f);
        static Material Tyre => tyre != null ? tyre : tyre = Surfaces.Worn("Cart tyre", new Color(0.05f, 0.05f, 0.05f), 0.15f, 0f, Surfaces.Bump.Grime, 0.7f);
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>Pictures of the bolting tools for the bench's cards.</summary>
        public static GameObject HandLook(string what) => what == "hand.ratchet"
            ? ItemMesh.Make("Ratchet look", m =>
            {
                m.Bar(V(0f, 0.03f, -0.16f), V(0f, 0.03f, 0.08f), 0.022f, PartMaterials.Steel);
                m.Bar(V(0f, 0.03f, -0.2f), V(0f, 0.03f, -0.06f), 0.034f, PartMaterials.Black);
                m.Cyl(V(0f, 0.03f, 0.1f), 0.06f, 0.03f, PartMaterials.Steel);
                m.Cyl(V(0f, 0f, 0.1f), 0.036f, 0.05f, PartMaterials.Metal);
            })
            : ItemMesh.Make("Impact gun look", m =>
            {
                var red = Surfaces.Worn("Impact red", new Color(0.6f, 0.1f, 0.06f), 0.4f, 0.1f, Surfaces.Bump.Grime, 0.4f);
                m.Bar(V(0f, 0.2f, -0.1f), V(0f, 0.2f, 0.07f), 0.1f, red);
                m.Bar(V(0f, 0.2f, 0.07f), V(0f, 0.2f, 0.13f), 0.07f, PartMaterials.Metal);
                m.Bar(V(0f, 0.2f, 0.13f), V(0f, 0.2f, 0.18f), 0.04f, PartMaterials.Steel);
                m.Box(V(0f, 0.09f, -0.04f), V(0.045f, 0.16f, 0.06f), PartMaterials.Black, V(-10f, 0f, 0f));
                m.Box(V(0f, 0.15f, 0.005f), V(0.02f, 0.04f, 0.02f), PartMaterials.Steel);
                m.Cyl(V(0f, 0.005f, -0.025f), 0.03f, 0.04f, PartMaterials.Steel);
            });

        public const float RampLength = 1.9f, RampHeight = 0.42f, RampWidth = 0.46f;

        static PhysicsMaterial Rough(float grip) => new PhysicsMaterial("Sawn wood") { staticFriction = grip, dynamicFriction = grip * 0.9f, frictionCombine = PhysicsMaterialCombine.Maximum };
        static BoxCollider Solid(GameObject g, Vector3 c, Vector3 s, float grip) { var b = g.AddComponent<BoxCollider>(); b.center = c; b.size = s; b.sharedMaterial = Rough(grip); return b; }

        static GameObject WoodLook(string what)
        {
            var sawn = PartShapes.Sawn;
            if (what == Ramp)
            {
                // Rises along +z from nothing, so a tyre rolls onto it and has no edge to hit.
                float l = RampLength, h = RampHeight, w = RampWidth, a = Mathf.Atan2(h, l) * Mathf.Rad2Deg, slope = Mathf.Sqrt(l * l + h * h);
                var g = ItemMesh.Make("Plank ramp", m =>
                {
                    for (int i = 0; i < 3; i++) m.Box(V((i - 1) * w / 3f, h * 0.5f - 0.02f, 0f), V(w / 3f - 0.008f, 0.04f, slope), sawn, V(-a, 0f, 0f));
                    for (int i = 0; i < 9; i++) { float t = (i + 0.8f) / 9.6f; m.Box(V(0f, h * t + 0.006f, (t - 0.5f) * l), V(w - 0.04f, 0.016f, 0.03f), sawn, V(-a, 0f, 0f)); }
                    for (int s = -1; s <= 1; s += 2)
                    {
                        m.Box(V(s * (w * 0.5f - 0.04f), h * 0.46f, l * 0.44f), V(0.07f, h * 0.9f, 0.07f), sawn);
                        m.Box(V(s * (w * 0.5f - 0.04f), h * 0.22f, 0f), V(0.07f, h * 0.44f, 0.07f), sawn);
                    }
                    m.Box(V(0f, 0.03f, l * 0.2f), V(w * 0.7f, 0.06f, l * 0.55f), sawn);
                });
                var hull = new Mesh { name = "Ramp hull" };
                float x = w * 0.5f, z = l * 0.5f;
                hull.vertices = new[] { V(-x, 0f, -z), V(x, 0f, -z), V(-x, 0f, z), V(x, 0f, z), V(-x, h, z), V(x, h, z) };
                hull.triangles = new[] { 0, 4, 1, 1, 4, 5, 0, 1, 2, 1, 3, 2, 2, 3, 4, 3, 5, 4, 0, 2, 4, 1, 5, 3 };
                var mc = g.AddComponent<MeshCollider>(); mc.convex = true; mc.sharedMesh = hull; mc.sharedMaterial = Rough(1f);
                return g;
            }
            if (what == Crib)
            {
                var g = ItemMesh.Make("Cribbing block", m =>
                {
                    for (int i = 0; i < 3; i++) m.Box(V((i - 1) * 0.16f, 0.04f, 0f), V(0.15f, 0.08f, 0.5f), sawn);
                    for (int i = 0; i < 3; i++) m.Box(V(0f, 0.12f, (i - 1) * 0.16f), V(0.5f, 0.08f, 0.15f), sawn);
                });
                Solid(g, V(0f, 0.08f, 0f), V(0.5f, 0.16f, 0.5f), 1f);
                return g;
            }
            // The sled: a deck on two runners turned up at the front, and a ring to winch or tow it by.
            var sled = ItemMesh.Make("Log sled", m =>
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    m.Box(V(s * 0.45f, 0.06f, -0.05f), V(0.12f, 0.12f, 1.9f), sawn);
                    m.Box(V(s * 0.45f, 0.14f, 1.02f), V(0.12f, 0.11f, 0.36f), sawn, V(-32f, 0f, 0f));
                    m.Box(V(s * 0.45f, 0.005f, -0.05f), V(0.1f, 0.012f, 1.9f), PartMaterials.Rust);
                    m.Box(V(s * 0.58f, 0.22f, -0.05f), V(0.05f, 0.12f, 1.7f), sawn);
                }
                for (int i = 0; i < 9; i++) m.Box(V(0f, 0.14f, -0.88f + i * 0.21f), V(1.2f, 0.04f, 0.19f), sawn);
                m.Box(V(0f, 0.2f, 1.08f), V(1.0f, 0.09f, 0.09f), sawn);
                m.Cyl(V(0f, 0.2f, 1.16f), 0.12f, 0.025f, PartMaterials.Steel);
            });
            for (int s = -1; s <= 1; s += 2)
            {
                Solid(sled, V(s * 0.45f, 0.06f, 0f), V(0.12f, 0.12f, 2f), 0.2f).sharedMaterial =
                    new PhysicsMaterial("Sled runner") { staticFriction = 0.16f, dynamicFriction = 0.12f, frictionCombine = PhysicsMaterialCombine.Minimum };
                Solid(sled, V(s * 0.58f, 0.22f, -0.05f), V(0.05f, 0.12f, 1.7f), 0.8f);
            }
            Solid(sled, V(0f, 0.14f, -0.05f), V(1.2f, 0.04f, 1.9f), 1f);
            return sled;
        }

        public static GameObject Look(string what)
        {
            if (what == Ramp || what == Crib || what == Sled) return WoodLook(what);
            if (what == Can)
            {
                var green = Surfaces.Worn("Jerry can green", new Color(0.16f, 0.2f, 0.09f), 0.35f, 0.2f, Surfaces.Bump.Grime, 0.6f);
                var g = ItemMesh.Make("Jerry can", m =>
                {
                    m.Box(V(0f, 0.2f, 0f), V(0.16f, 0.38f, 0.33f), green);
                    m.Box(V(0f, 0.2f, 0f), V(0.172f, 0.4f, 0.02f), green);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        m.Bar(V(s * 0.082f, 0.08f, -0.11f), V(s * 0.082f, 0.32f, 0.11f), 0.018f, green);
                        m.Bar(V(s * 0.082f, 0.32f, -0.11f), V(s * 0.082f, 0.08f, 0.11f), 0.018f, green);
                    }
                    for (int i = -1; i <= 1; i++) m.Bar(V(i * 0.045f, 0.445f, -0.11f), V(i * 0.045f, 0.445f, 0.05f), 0.02f, green);
                    foreach (float z in new[] { -0.11f, 0.05f }) m.Box(V(0f, 0.415f, z), V(0.11f, 0.07f, 0.02f), green);
                    m.Cyl(V(0f, 0.42f, 0.12f), 0.06f, 0.08f, PartMaterials.Steel, V(35f, 0f, 0f));
                });
                Solid(g, V(0f, 0.215f, 0f), V(0.17f, 0.43f, 0.34f), 0.6f);
                return g;
            }
            if (what == Mat)
            {
                var g = ItemMesh.Make("Grip mat", m =>
                {
                    m.Box(V(0f, 0.015f, 0f), V(0.62f, 0.03f, 1.7f), Tyre);
                    for (int i = 0; i < 12; i++) m.Box(V(0f, 0.036f, -0.77f + i * 0.14f), V(0.58f, 0.014f, 0.05f), Tyre, V(0f, i % 2 == 0 ? 8f : -8f, 0f));
                    for (int s = -1; s <= 1; s += 2) m.Box(V(0f, 0.034f, s * 0.82f), V(0.2f, 0.012f, 0.03f), PartMaterials.Spring);
                });
                var box = g.AddComponent<BoxCollider>();
                box.center = V(0f, 0.02f, 0f); box.size = V(0.62f, 0.04f, 1.7f);
                box.sharedMaterial = new PhysicsMaterial("Mat") { staticFriction = 1.1f, dynamicFriction = 1f, frictionCombine = PhysicsMaterialCombine.Maximum };
                return g;
            }
            var cart = ItemMesh.Make("Handcart", m =>
            {
                float w = Handcart.HalfWidth, z0 = Handcart.Back, z1 = Handcart.Front, y = Handcart.FloorY;
                for (int i = 0; i < 5; i++) m.Box(V(-w + (i + 0.5f) * w * 0.4f, y - 0.015f, (z0 + z1) * 0.5f), V(w * 0.4f - 0.008f, 0.03f, z1 - z0), Planks);
                for (int s = -1; s <= 1; s += 2)
                {
                    m.Box(V(s * (w + 0.012f), y + 0.12f, (z0 + z1) * 0.5f), V(0.024f, 0.2f, z1 - z0 + 0.04f), Planks);
                    m.Bar(V(s * 0.3f, y - 0.06f, z1 - 0.05f), V(s * 0.3f, y - 0.06f, z0), 0.04f, PartMaterials.Tube);
                    m.Bar(V(s * 0.3f, y - 0.06f, z0), V(s * 0.3f, 0.84f, Handcart.HandleZ), 0.04f, PartMaterials.Tube);
                    m.Bar(V(s * 0.3f, y - 0.06f, z0 + 0.08f), V(s * 0.3f, 0.01f, z0 + 0.02f), 0.035f, PartMaterials.Tube);
                    m.Bar(V(s * 0.3f, y - 0.06f, 0.1f), V(s * 0.3f, Handcart.WheelR, 0f), 0.035f, PartMaterials.Tube);
                    m.Bar(V(s * 0.3f, y - 0.06f, -0.1f), V(s * 0.3f, Handcart.WheelR, 0f), 0.035f, PartMaterials.Tube);
                }
                m.Box(V(0f, y + 0.12f, z1 + 0.012f), V(w * 2f + 0.05f, 0.2f, 0.024f), Planks);
                m.Box(V(0f, y + 0.07f, z0 - 0.012f), V(w * 2f + 0.05f, 0.1f, 0.024f), Planks);
                m.Bar(V(-0.3f, 0.84f, Handcart.HandleZ), V(0.3f, 0.84f, Handcart.HandleZ), 0.036f, Tyre);
                m.Bar(V(-0.3f, 0.01f, z0 + 0.02f), V(0.3f, 0.01f, z0 + 0.02f), 0.035f, PartMaterials.Tube);
                m.Bar(V(-0.5f, Handcart.WheelR, 0f), V(0.5f, Handcart.WheelR, 0f), 0.03f, PartMaterials.Metal);
            });
            for (int s = -1; s <= 1; s += 2)
            {
                var wheel = ItemMesh.Make("Cart wheel", m =>
                {
                    m.Tyre(Vector3.zero, Handcart.WheelR, 0.07f, Handcart.WheelR * 0.78f, 18, 0.012f, Tyre);
                    for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4f; m.Bar(Vector3.zero, V(0f, Mathf.Cos(a), Mathf.Sin(a)) * Handcart.WheelR * 0.82f, 0.014f, PartMaterials.SteelWheel); }
                    m.Bar(V(-0.05f, 0f, 0f), V(0.05f, 0f, 0f), 0.07f, PartMaterials.SteelWheel);
                });
                wheel.name = "Wheel";
                wheel.transform.SetParent(cart.transform, false);
                wheel.transform.localPosition = V(s * 0.48f, Handcart.WheelR, 0f);
            }
            var tray = cart.AddComponent<BoxCollider>();
            tray.center = V(0f, Handcart.FloorY + 0.09f, (Handcart.Back + Handcart.Front) * 0.5f);
            tray.size = V(Handcart.HalfWidth * 2f + 0.05f, 0.24f, Handcart.Front - Handcart.Back + 0.05f);
            return cart;
        }
    }
}
