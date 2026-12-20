using System.Collections.Generic;
using Offroad.Garage;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// The scrap that isn't a vehicle part: sheet steel, old tyres, oil drums, car doors, farm junk. Each is a
    /// real thing you can pick up, haul and grind for what it's made of. Left on the PARTS IN pad it gets
    /// broken up by hand, which wastes some: the grinder gets more out of it.
    /// </summary>
    public static class Junk
    {
        public const string Sheet = "junk.sheet", Tyre = "junk.tyre", TractorTyre = "junk.tractor_tyre", Drum = "junk.drum", Door = "junk.door", Hood = "junk.hood",
            Radiator = "junk.radiator", Battery = "junk.battery", Gearbox = "junk.gearbox", Exhaust = "junk.exhaust", Wire = "junk.wire", Plough = "junk.plough",
            MilkCan = "junk.milkcan", JerryCan = "junk.jerrycan", Planks = "junk.planks", Washer = "junk.washer", Motor = "junk.motor", Sign = "junk.sign", Pipe = "junk.pipe";

        /// <summary>Breaking something up by hand gets this much of what the grinder would.</summary>
        public const float ByHand = 0.4f;

        public static bool Is(string id) => id != null && id.StartsWith("junk.");
        /// <summary>Long flat things: in a heap they lean on the rest of it.</summary>
        public static bool Leans(string id) => id == Sheet || id == Door || id == Hood || id == Planks || id == Sign || id == Exhaust || id == Pipe || ValleySalvage.IsSteel(id);

        public static bool Round(string id) => id == Tyre || id == TractorTyre || id == Drum || id == MilkCan || id == Wire;

        // What turns up together.
        public static readonly string[] Cars = { Tyre, Gearbox, Drum, Door, Sheet, Hood, Tyre, Radiator, Exhaust, Battery, Sheet, JerryCan };
        public static readonly string[] Farm = { TractorTyre, Drum, Plough, Planks, Sheet, MilkCan, Planks, Wire, MilkCan, Sheet, Wire, JerryCan };
        public static readonly string[] House = { Washer, Motor, Tyre, Planks, Sheet, Sign, Pipe, Drum, Pipe, Planks, Battery, JerryCan };
        public static readonly string[] Works = { TractorTyre, Drum, Motor, ValleySalvage.SteelBeam, Sheet, Drum, ValleySalvage.SteelTube, Sheet, Wire, Gearbox, Sign, JerryCan };
        public static readonly string[][] Themes = { Cars, Farm, House, Works };

        static (MatKind, float)[] Of(params (MatKind, float)[] m) => m;

        public static IEnumerable<PartSpec> Specs()
        {
            PartSpec S(string id, string name, float kg, params (MatKind, float)[] made) => new PartSpec
            {
                id = id, name = name, kind = PartKind.Junk, massKg = kg, made = made,
                job = "Scrap: grind it for what it's made of.",
            };
            yield return S(Sheet, "Rusty steel sheet", 14f, (MatKind.Steel, 1f));
            yield return S(Tyre, "Old tyre", 9f, (MatKind.Rubber, 0.85f), (MatKind.Steel, 0.15f));
            yield return S(TractorTyre, "Tractor tyre", 58f, (MatKind.Rubber, 0.85f), (MatKind.Steel, 0.15f));
            yield return S(Drum, "Oil drum", 18f, (MatKind.Steel, 1f));
            yield return S(Door, "Car door", 22f, (MatKind.Steel, 0.85f), (MatKind.Plastic, 0.15f));
            yield return S(Hood, "Car hood", 16f, (MatKind.Steel, 1f));
            yield return S(Radiator, "Radiator", 8f, (MatKind.Copper, 0.6f), (MatKind.Aluminium, 0.3f), (MatKind.Plastic, 0.1f));
            yield return S(Battery, "Car battery", 15f, (MatKind.Copper, 0.25f), (MatKind.Plastic, 0.2f), (MatKind.Steel, 0.15f));
            yield return S(Gearbox, "Cracked gearbox", 36f, (MatKind.Steel, 0.6f), (MatKind.Aluminium, 0.4f));
            yield return S(Exhaust, "Exhaust pipe", 9f, (MatKind.Steel, 1f));
            yield return S(Wire, "Roll of fence wire", 9f, (MatKind.Steel, 1f));
            yield return S(Plough, "Plough blade", 26f, (MatKind.Steel, 1f));
            yield return S(MilkCan, "Milk can", 8f, (MatKind.Aluminium, 1f));
            yield return S(JerryCan, "Jerry can", 4f, (MatKind.Steel, 1f));
            yield return S(Planks, "Old planks", 12f, (MatKind.Timber, 1f));
            yield return S(Washer, "Washing machine", 52f, (MatKind.Steel, 0.7f), (MatKind.Copper, 0.1f), (MatKind.Plastic, 0.2f));
            yield return S(Motor, "Electric motor", 19f, (MatKind.Steel, 0.55f), (MatKind.Copper, 0.35f), (MatKind.Aluminium, 0.1f));
            yield return S(Sign, "Road sign", 5f, (MatKind.Aluminium, 1f));
            yield return S(Pipe, "Copper pipe", 5f, (MatKind.Copper, 1f));
        }

        // ------------------------------------------------------------------ looks

        static Material[] paints;
        static Material sheet, wood, alloy, copper, enamel, galv;
        static Material Worn(string n, Color c, float smooth, float metal, float bump) => Surfaces.Worn(n, c, smooth, metal, Surfaces.Bump.Grime, bump);

        static void Materials()
        {
            if (sheet != null) return;
            sheet = Surfaces.Worn("Scrap sheet", new Color(0.45f, 0.3f, 0.2f), 0.15f, 0.3f, Surfaces.Bump.Corrugated, 0.9f);
            wood = Worn("Scrap wood", new Color(0.43f, 0.33f, 0.22f), 0.1f, 0f, 1f);
            alloy = Worn("Scrap alloy", new Color(0.58f, 0.58f, 0.56f), 0.4f, 0.7f, 0.6f);
            copper = Worn("Scrap copper", new Color(0.66f, 0.36f, 0.2f), 0.5f, 0.8f, 0.5f);
            enamel = Worn("Scrap enamel", new Color(0.78f, 0.77f, 0.7f), 0.5f, 0f, 0.5f);
            galv = Worn("Scrap wire", new Color(0.42f, 0.38f, 0.34f), 0.3f, 0.5f, 0.5f);
            paints = new[]
            {
                Worn("Scrap paint blue", new Color(0.18f, 0.3f, 0.42f), 0.3f, 0.1f, 0.7f), Worn("Scrap paint red", new Color(0.5f, 0.15f, 0.1f), 0.3f, 0.1f, 0.7f),
                Worn("Scrap paint green", new Color(0.2f, 0.34f, 0.2f), 0.3f, 0.1f, 0.7f), Worn("Scrap paint cream", new Color(0.66f, 0.6f, 0.46f), 0.3f, 0.1f, 0.7f),
            };
        }

        public static Material Wood { get { Materials(); return wood; } }
        public static Material Painted(int variant) { Materials(); return paints[variant & 3]; }

        /// <summary>The item, with its middle over the origin and its bottom at y 0. `variant` picks the paint.</summary>
        public static GameObject Look(string id, int variant)
        {
            Materials();
            variant &= 3;
            var paint = paints[variant];
            var g = ItemMesh.Make($"{id} {variant}", m => Draw(m, id, paint));
            switch (id)
            {
                case Tyre: ItemMesh.RoundCollider(g, new Vector3(0f, 0.1f, 0f), 0.33f, 0.2f); break;
                case TractorTyre: ItemMesh.RoundCollider(g, new Vector3(0f, 0.2f, 0f), 0.7f, 0.4f); break;
                case Drum: ItemMesh.RoundCollider(g, new Vector3(0f, 0.43f, 0f), 0.29f, 0.86f); break;
                case MilkCan: ItemMesh.RoundCollider(g, new Vector3(0f, 0.34f, 0f), 0.18f, 0.68f); break;
                case Wire: ItemMesh.RoundCollider(g, new Vector3(0f, 0.1f, 0f), 0.32f, 0.2f); break;
                default:
                    var b = g.GetComponent<MeshFilter>().sharedMesh.bounds;
                    var c = g.AddComponent<BoxCollider>();
                    c.center = b.center; c.size = Vector3.Max(b.size, Vector3.one * 0.05f);
                    break;
            }
            return g;
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        static Vector2 P(float r, float y) => new Vector2(r, y);

        static void Draw(ItemMesh m, string id, Material paint)
        {
            var rust = PartMaterials.Rust; var black = PartMaterials.Black; var metal = PartMaterials.Metal;
            switch (id)
            {
                case Sheet:
                    m.Box(V(0f, 0.02f, 0f), V(0.95f, 0.015f, 1.5f), sheet);
                    for (int i = -3; i <= 3; i++) m.Box(V(i * 0.14f, 0.028f, 0f), V(0.045f, 0.025f, 1.5f), sheet);
                    m.Box(V(0.36f, 0.032f, 0.6f), V(0.2f, 0.02f, 0.34f), rust, V(0f, 9f, 4f));
                    break;
                case Tyre: m.Tyre(V(0f, 0.1f, 0f), 0.33f, 0.2f, 0.19f, 44, 0.008f, PartMaterials.Rubber, flat: true); break;
                case TractorTyre: m.Tyre(V(0f, 0.2f, 0f), 0.72f, 0.4f, 0.36f, 24, 0.05f, PartMaterials.Rubber, flat: true); break;
                case Drum:
                    m.Turned(V(0f, 0f, 0f), paint, default, P(0f, 0.02f), P(0.27f, 0.02f), P(0.27f, 0f), P(0.29f, 0f), P(0.285f, 0.28f), P(0.3f, 0.29f), P(0.285f, 0.3f), P(0.285f, 0.56f), P(0.3f, 0.57f),
                             P(0.285f, 0.58f), P(0.29f, 0.86f), P(0.27f, 0.86f), P(0.27f, 0.835f), P(0f, 0.835f));
                    m.Cyl(V(0.17f, 0.845f, 0f), 0.06f, 0.03f, rust); m.Cyl(V(-0.18f, 0.845f, 0.05f), 0.035f, 0.02f, rust);
                    m.Box(V(0f, 0.16f, 0.275f), V(0.22f, 0.2f, 0.03f), rust);
                    break;
                case Door:
                    m.Box(V(0f, 0.05f, -0.22f), V(1.05f, 0.09f, 0.62f), paint);
                    m.Box(V(0f, 0.1f, -0.22f), V(0.9f, 0.03f, 0.46f), black);
                    m.Box(V(0.36f, 0.003f, -0.02f), V(0.16f, 0.02f, 0.04f), metal);
                    m.Bar(V(-0.5f, 0.05f, 0.08f), V(-0.22f, 0.05f, 0.52f), 0.05f, paint); m.Bar(V(-0.22f, 0.05f, 0.52f), V(0.46f, 0.05f, 0.52f), 0.05f, paint);
                    m.Bar(V(0.46f, 0.05f, 0.52f), V(0.5f, 0.05f, 0.08f), 0.05f, paint);
                    m.Cyl(V(-0.1f, 0.14f, -0.12f), 0.05f, 0.05f, black); m.Box(V(-0.1f, 0.16f, -0.18f), V(0.025f, 0.02f, 0.15f), black);
                    break;
                case Hood:
                    m.Box(V(0f, 0.03f, 0f), V(1.35f, 0.025f, 0.95f), paint);
                    m.Box(V(0f, 0.05f, -0.1f), V(0.5f, 0.03f, 0.7f), paint);
                    m.Box(V(0f, 0.015f, 0.46f), V(1.35f, 0.05f, 0.03f), paint); m.Box(V(0.66f, 0.015f, 0f), V(0.03f, 0.05f, 0.95f), paint); m.Box(V(-0.66f, 0.015f, 0f), V(0.03f, 0.05f, 0.95f), paint);
                    m.Box(V(0.42f, 0.045f, 0.25f), V(0.35f, 0.008f, 0.3f), rust, V(0f, 14f, 0f));
                    break;
                case Radiator:
                    m.Box(V(0f, 0.05f, 0f), V(0.5f, 0.05f, 0.42f), copper);
                    for (int i = 0; i < 12; i++) m.Box(V(-0.23f + i * 0.042f, 0.05f, 0f), V(0.012f, 0.066f, 0.42f), metal);
                    m.Box(V(0f, 0.05f, 0.25f), V(0.56f, 0.1f, 0.09f), black); m.Box(V(0f, 0.05f, -0.25f), V(0.56f, 0.1f, 0.09f), black);
                    m.Cyl(V(0.18f, 0.06f, 0.31f), 0.05f, 0.09f, metal, V(90f, 0f, 0f)); m.Cyl(V(-0.18f, 0.06f, -0.31f), 0.05f, 0.09f, metal, V(90f, 0f, 0f));
                    break;
                case Battery:
                    m.Box(V(0f, 0.09f, 0f), V(0.26f, 0.18f, 0.17f), black); m.Box(V(0f, 0.19f, 0f), V(0.27f, 0.03f, 0.18f), paint);
                    m.Cyl(V(0.09f, 0.22f, 0.04f), 0.03f, 0.04f, metal); m.Cyl(V(-0.09f, 0.22f, 0.04f), 0.03f, 0.04f, metal);
                    break;
                case Gearbox:
                    m.Turned(V(0f, 0.19f, -0.26f), alloy, V(90f, 0f, 0f), P(0f, 0f), P(0.19f, 0f), P(0.19f, 0.03f), P(0.12f, 0.2f), P(0f, 0.2f));
                    m.Box(V(0f, 0.16f, 0.1f), V(0.24f, 0.26f, 0.34f), alloy); m.Box(V(0f, 0.3f, 0.1f), V(0.18f, 0.03f, 0.22f), metal);
                    for (int i = 0; i < 4; i++) m.Box(V(0f, 0.16f, -0.02f + i * 0.085f), V(0.265f, 0.285f, 0.014f), alloy);
                    m.Cyl(V(0f, 0.17f, 0.37f), 0.13f, 0.24f, alloy, V(90f, 0f, 0f)); m.Cyl(V(0f, 0.17f, 0.52f), 0.07f, 0.1f, metal, V(90f, 0f, 0f));
                    m.Bar(V(0f, 0.31f, 0.12f), V(0.04f, 0.5f, 0.02f), 0.02f, metal); m.Turned(V(0.04f, 0.48f, 0.02f), black, default, P(0f, 0f), P(0.025f, 0.015f), P(0.025f, 0.04f), P(0f, 0.055f));
                    break;
                case Exhaust:
                    m.Bar(V(0f, 0.08f, -0.8f), V(0f, 0.08f, 0.2f), 0.05f, rust); m.Bar(V(0f, 0.08f, 0.2f), V(0.14f, 0.1f, 0.42f), 0.05f, rust); m.Bar(V(0.14f, 0.1f, 0.42f), V(0.14f, 0.1f, 0.85f), 0.05f, rust);
                    m.Cyl(V(0f, 0.09f, -0.35f), 0.17f, 0.45f, rust, V(90f, 0f, 0f)); m.Cyl(V(0.14f, 0.1f, 0.83f), 0.065f, 0.08f, metal, V(90f, 0f, 0f));
                    break;
                case Wire:
                    for (int i = 0; i < 3; i++) m.Coil(V(0f, 0f, 0f), 0.22f + i * 0.04f, 0.018f, 6f, 0.19f, galv, V(0f, i * 70f, 0f));
                    m.Bar(V(0.28f, 0.16f, 0.06f), V(0.42f, 0.02f, 0.28f), 0.012f, galv);
                    foreach (float a in new[] { 0f, 120f, 240f }) m.Box(Quaternion.Euler(0f, a, 0f) * V(0f, 0.1f, 0.26f), V(0.03f, 0.21f, 0.13f), rust, V(0f, a, 0f));
                    break;
                case Plough:
                    m.Bar(V(0f, 0.34f, -0.6f), V(0f, 0.36f, 0.5f), 0.08f, paint);
                    foreach (float z in new[] { -0.35f, 0.25f })
                    {
                        m.Box(V(0f, 0.22f, z), V(0.05f, 0.3f, 0.07f), paint);
                        m.Box(V(0.07f, 0.13f, z + 0.08f), V(0.025f, 0.24f, 0.42f), metal, V(0f, 24f, 28f)); m.Box(V(0f, 0.03f, z + 0.14f), V(0.24f, 0.03f, 0.2f), rust, V(8f, 45f, 0f));
                    }
                    break;
                case MilkCan:
                    m.Turned(default, alloy, default, P(0f, 0f), P(0.17f, 0f), P(0.18f, 0.03f), P(0.17f, 0.06f), P(0.17f, 0.42f), P(0.1f, 0.54f), P(0.1f, 0.6f), P(0.14f, 0.63f), P(0.14f, 0.66f), P(0f, 0.68f));
                    foreach (float s in new[] { -1f, 1f }) { m.Bar(V(s * 0.11f, 0.56f, 0f), V(s * 0.21f, 0.5f, 0f), 0.02f, alloy); m.Bar(V(s * 0.21f, 0.5f, 0f), V(s * 0.175f, 0.38f, 0f), 0.02f, alloy); }
                    break;
                case JerryCan:
                    m.Box(V(0f, 0.2f, 0f), V(0.16f, 0.4f, 0.32f), paint); m.Box(V(0f, 0.2f, 0f), V(0.175f, 0.03f, 0.335f), paint);
                    foreach (float s in new[] { -1f, 1f }) m.Box(V(s * 0.08f, 0.2f, 0f), V(0.015f, 0.03f, 0.4f), rust, V(50f, 0f, 0f));
                    foreach (float x in new[] { -0.05f, 0f, 0.05f }) m.Bar(V(x, 0.45f, -0.12f), V(x, 0.45f, 0.05f), 0.018f, paint);
                    m.Cyl(V(0f, 0.43f, 0.12f), 0.06f, 0.07f, metal, V(25f, 0f, 0f));
                    break;
                case Planks:
                    for (int i = 0; i < 4; i++) m.Box(V((i % 2) * 0.17f - 0.08f + (i / 2) * 0.03f, 0.02f + (i / 2) * 0.037f, (i * 37 % 5) * 0.05f - 0.1f), V(0.15f, 0.034f, 1.9f - (i * 3 % 4) * 0.14f), wood, V(0f, (i * 7 % 5) * 1.6f - 3f, 0f));
                    break;
                case Washer:
                    m.Box(V(0f, 0.41f, 0f), V(0.6f, 0.8f, 0.54f), enamel); m.Box(V(0f, 0.825f, 0f), V(0.62f, 0.03f, 0.56f), enamel); m.Box(V(0f, 0.74f, 0.272f), V(0.56f, 0.1f, 0.02f), metal);
                    m.Turned(V(0f, 0.4f, 0.26f), metal, V(90f, 0f, 0f), P(0f, 0f), P(0.2f, 0f), P(0.2f, 0.04f), P(0.15f, 0.05f), P(0f, 0.05f)); m.Cyl(V(0f, 0.4f, 0.31f), 0.28f, 0.015f, PartMaterials.Glass, V(90f, 0f, 0f));
                    m.Cyl(V(0.2f, 0.74f, 0.29f), 0.07f, 0.04f, black, V(90f, 0f, 0f)); m.Box(V(-0.24f, 0.12f, 0.272f), V(0.12f, 0.2f, 0.006f), rust);
                    break;
                case Motor:
                    m.Cyl(V(0f, 0.16f, 0f), 0.24f, 0.32f, paint, V(90f, 0f, 0f));
                    for (int i = 0; i < 16; i++) m.Box(V(0f, 0.16f, 0f) + Quaternion.Euler(0f, 0f, i * 22.5f) * V(0f, 0.125f, 0f), V(0.012f, 0.035f, 0.28f), paint, V(0f, 0f, i * 22.5f));
                    m.Cyl(V(0f, 0.16f, 0.175f), 0.2f, 0.04f, metal, V(90f, 0f, 0f)); m.Cyl(V(0f, 0.16f, 0.24f), 0.04f, 0.12f, metal, V(90f, 0f, 0f)); m.Cyl(V(0f, 0.16f, -0.18f), 0.22f, 0.05f, black, V(90f, 0f, 0f));
                    m.Box(V(0f, 0.01f, 0f), V(0.26f, 0.02f, 0.2f), metal); m.Box(V(0f, 0.05f, 0f), V(0.14f, 0.08f, 0.16f), metal); m.Box(V(0.1f, 0.27f, 0f), V(0.1f, 0.08f, 0.12f), black, V(0f, 0f, -35f));
                    break;
                case Sign:
                    m.Bar(V(0f, 0.035f, -1.0f), V(0f, 0.035f, 0.95f), 0.05f, PartMaterials.Steel);
                    m.Box(V(0f, 0.068f, 0.65f), V(0.55f, 0.012f, 0.55f), PartMaterials.Spring, V(0f, 45f, 0f)); m.Box(V(0f, 0.075f, 0.65f), V(0.06f, 0.008f, 0.34f), black);
                    break;
                case Pipe:
                    for (int i = 0; i < 4; i++) m.Bar(V(i * 0.045f - 0.07f, 0.02f, -0.8f + i * 0.06f), V(i * 0.045f - 0.06f, 0.02f, 0.75f - i * 0.05f), 0.035f, copper);
                    m.Bar(V(-0.06f, 0.02f, 0.75f), V(-0.22f, 0.02f, 0.8f), 0.035f, copper);
                    m.Box(V(0f, 0.025f, 0.2f), V(0.2f, 0.05f, 0.03f), galv);
                    break;
            }
        }
    }
}
