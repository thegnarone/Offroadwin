using System.Collections.Generic;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.UI;
using Offroad.World;
using UnityEngine;

namespace Offroad.Tools
{
    /// <summary>
    /// What the tools look like: in your hand, in their slots, and lying in the world. Each is held at its origin,
    /// its handle running up along y and its working end facing forward.
    /// </summary>
    public static class ToolLooks
    {
        static Material wood, steel, edge, red, brass, black, skin;

        static void Mats()
        {
            if (wood != null) return;
            wood = Surfaces.Worn("Tool handle", new Color(0.6f, 0.4f, 0.2f), 0.3f, 0f, Surfaces.Bump.Grime, 0.5f);
            steel = Surfaces.Worn("Tool steel", new Color(0.32f, 0.33f, 0.35f), 0.45f, 0.8f, Surfaces.Bump.Grime, 0.5f);
            edge = Surfaces.Worn("Tool edge", new Color(0.75f, 0.76f, 0.78f), 0.7f, 0.9f, Surfaces.Bump.Grime, 0.2f);
            red = Surfaces.Worn("Tool red", new Color(0.7f, 0.12f, 0.08f), 0.4f, 0.1f, Surfaces.Bump.Grime, 0.4f);
            brass = Surfaces.Worn("Tool brass", new Color(0.72f, 0.55f, 0.22f), 0.55f, 0.85f, Surfaces.Bump.Grime, 0.3f);
            black = Surfaces.Worn("Tool black", new Color(0.05f, 0.05f, 0.05f), 0.3f, 0f, Surfaces.Bump.Grime, 0.4f);
            skin = Surfaces.Worn("Work gloves", new Color(0.72f, 0.52f, 0.28f), 0.15f, 0f, Surfaces.Bump.Grime, 0.6f);
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        public static GameObject Make(Tool t)
        {
            Mats();
            return ItemMesh.Make("Tool " + t, m =>
            {
                switch (t)
                {
                    case Tool.Hands:
                        // A pair of work gloves.
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float x = s * 0.1f;
                            m.Box(V(x, 0f, 0f), V(0.1f, 0.11f, 0.04f), skin, V(0f, 0f, s * -6f));
                            m.Cyl(V(x * 1.06f, -0.09f, 0f), 0.085f, 0.07f, red);
                            for (int i = 0; i < 4; i++) m.Cyl(V(x + (i - 1.5f) * 0.026f, 0.095f + 0.012f * (i == 1 || i == 2 ? 1 : 0), 0f), 0.024f, 0.1f, skin);
                            m.Cyl(V(x - s * 0.065f, 0.03f, 0f), 0.026f, 0.08f, skin, V(0f, 0f, s * 40f));
                        }
                        break;
                    case Tool.Wrench:
                        m.Box(V(0f, 0.05f, 0f), V(0.03f, 0.26f, 0.014f), edge);
                        for (int e = -1; e <= 1; e += 2)
                        {
                            float y = 0.05f + e * 0.15f;
                            m.Cyl(V(0f, y, 0f), 0.062f, 0.018f, edge, V(90f, 0f, 0f));
                            m.Box(V(-0.022f, y + e * 0.035f, 0f), V(0.018f, 0.04f, 0.018f), edge);
                            m.Box(V(0.022f, y + e * 0.035f, 0f), V(0.018f, 0.04f, 0.018f), edge);
                        }
                        break;
                    case Tool.Shovel:
                        m.Cyl(V(0f, 0.15f, 0f), 0.036f, 1.1f, wood);
                        m.Cyl(V(0f, -0.41f, 0f), 0.034f, 0.14f, wood, V(0f, 0f, 90f));
                        m.Cyl(V(0f, 0.72f, 0f), 0.044f, 0.14f, steel);
                        m.Box(V(0f, 0.88f, 0.01f), V(0.22f, 0.22f, 0.012f), steel, V(8f, 0f, 0f));
                        m.Box(V(-0.1f, 0.88f, 0.02f), V(0.012f, 0.22f, 0.04f), steel, V(8f, 0f, 0f));
                        m.Box(V(0.1f, 0.88f, 0.02f), V(0.012f, 0.22f, 0.04f), steel, V(8f, 0f, 0f));
                        m.Box(V(0f, 0.995f, 0.027f), V(0.155f, 0.155f, 0.01f), edge, V(8f, 0f, 45f));
                        break;
                    case Tool.Axe:
                        m.Cyl(V(0f, 0.22f, 0f), 0.036f, 0.82f, wood);
                        m.Cyl(V(0f, -0.18f, 0f), 0.046f, 0.05f, wood);
                        m.Box(V(0f, 0.57f, 0.015f), V(0.042f, 0.085f, 0.09f), steel);
                        m.Box(V(0f, 0.57f, 0.085f), V(0.026f, 0.12f, 0.07f), red);
                        m.Box(V(0f, 0.57f, 0.135f), V(0.012f, 0.165f, 0.04f), edge);
                        break;
                    case Tool.Pickaxe:
                        // One end a point, the other a sledge face: it splits rock and that's its whole job.
                        m.Cyl(V(0f, 0.22f, 0f), 0.04f, 0.84f, wood);
                        m.Box(V(0f, 0.6f, 0f), V(0.06f, 0.075f, 0.09f), steel);
                        m.Box(V(0f, 0.6f, -0.1f), V(0.075f, 0.085f, 0.11f), steel);
                        m.Box(V(0f, 0.6f, -0.158f), V(0.08f, 0.09f, 0.012f), edge);
                        m.Box(V(0f, 0.592f, 0.12f), V(0.038f, 0.045f, 0.17f), steel, V(8f, 0f, 0f));
                        m.Box(V(0f, 0.572f, 0.24f), V(0.022f, 0.026f, 0.1f), edge, V(14f, 0f, 0f));
                        break;
                    case Tool.ComeAlong:
                        // A ratchet body with a spool of yellow strap, a long lever, and a hook at each end.
                        m.Box(V(0f, 0.12f, 0f), V(0.09f, 0.16f, 0.06f), steel);
                        m.Cyl(V(0f, 0.12f, 0f), 0.055f, 0.08f, brass, V(0f, 0f, 90f));
                        m.Cyl(V(0f, 0.12f, 0f), 0.06f, 0.05f, red, V(0f, 0f, 90f));
                        m.Bar(V(0f, 0.12f, 0f), V(0f, 0.5f, 0.06f), 0.016f, steel);
                        m.Cyl(V(0f, 0.5f, 0.06f), 0.022f, 0.1f, black);
                        m.Bar(V(0f, 0.04f, 0f), V(0f, -0.08f, 0f), 0.012f, edge);
                        m.Box(V(0f, -0.11f, 0.02f), V(0.012f, 0.05f, 0.05f), edge);
                        m.Bar(V(0f, 0.2f, 0f), V(0f, 0.32f, -0.02f), 0.012f, edge);
                        m.Box(V(0f, 0.35f, -0.04f), V(0.012f, 0.05f, 0.05f), edge);
                        break;
                    default:
                        m.Cyl(V(0f, 0f, 0f), 0.034f, 0.2f, brass);
                        m.Cyl(V(-0.012f, 0.2f, 0f), 0.013f, 0.24f, brass);
                        m.Cyl(V(0.012f, 0.2f, 0f), 0.013f, 0.24f, brass);
                        m.Box(V(0f, 0.33f, 0.02f), V(0.045f, 0.04f, 0.06f), brass);
                        m.Cyl(V(0f, 0.325f, 0.07f), 0.024f, 0.07f, edge, V(90f, 0f, 0f));
                        m.Cyl(V(0f, 0.06f, 0.03f), 0.03f, 0.012f, red, V(90f, 0f, 0f));
                        m.Bar(V(-0.012f, -0.1f, 0f), V(-0.05f, -0.34f, -0.04f), 0.018f, red);
                        m.Bar(V(0.012f, -0.1f, 0f), V(0.03f, -0.35f, -0.05f), 0.018f, black);
                        break;
                }
            });
        }
    }

    /// <summary>
    /// A tool somebody left out there: walk up and press E. In co-op everyone can take one (it's only gone for
    /// whoever took it), so nobody is stuck without.
    /// </summary>
    public class ToolPickup : MonoBehaviour
    {
        public static readonly List<ToolPickup> All = new List<ToolPickup>();
        public Tool tool;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>Stuck in the ground (or a block) at `at`, leaning.</summary>
        public static ToolPickup Put(Tool t, Vector3 at, Quaternion rot)
        {
            var go = ToolLooks.Make(t);
            go.name = "Tool: " + Hotbar.NameOf(t);
            go.transform.SetPositionAndRotation(at, rot);
            ItemMesh.HideFarAway(go, 0.004f);
            var p = go.AddComponent<ToolPickup>();
            p.tool = t;
            return p;
        }

        public Vector3 Middle => transform.TransformPoint(Vector3.up * 0.3f);

        public static ToolPickup Near(Vector3 p, float reach)
        {
            ToolPickup best = null;
            foreach (var t in All)
            {
                if (Hotbar.Has(t.tool)) continue;
                float d = Vector3.Distance(p, t.Middle);
                if (d < reach) { reach = d; best = t; }
            }
            return best;
        }

        public void Take()
        {
            Hotbar.Give(tool);
            if (tool == Tool.Wrench) Notice.Show("The old toolbox: one wrench, a dried-up biro and a mouse nest. It's a start");
            Offroad.Audio.Sfx.At("pickup", transform.position, 0.5f);
            Destroy(gameObject);
        }

        /// <summary>Where they were left: a wrench on the bench, a shovel by the garage door, an axe in the chopping block, a pickaxe among the stones.</summary>
        public static void EnsureAll()
        {
            if (!VehicleSwitcher.ScratchStart || All.Count > 0) return;
            Vector3 On(float x, float z, float up) { var p = new Vector3(x, 0f, z); p.y = ScrapPiles.HeightAt(p) + up; return p; }
            Put(Tool.Wrench, new Vector3(804.75f, SandboxTown.Ground + 1.02f, 545.95f), Quaternion.Euler(0f, 35f, 0f) * Quaternion.Euler(90f, 0f, 0f));
            Put(Tool.Shovel, On(812.1f, 531.78f, 0.97f), Quaternion.Euler(193f, 0f, 0f));   // leaning on the garage wall
            Put(Tool.Axe, On(SandboxYard.Block.x, SandboxYard.Block.z, 0.745f) + Vector3.back * 0.454f, Quaternion.Euler(115f, 0f, 0f));   // the edge bites 5 cm into the block
            Put(Tool.Pickaxe, On(SandboxWorld.WoodX - 58f, SandboxWorld.WoodZ + 17f, 0.62f), Quaternion.Euler(165f, 70f, 8f));
            // The torch is a long way out: on the ground by the break in the crashed cargo plane (only the valley has it).
            var plane = new Vector3(ValleyLayout.Plane.x - 7.8f, 0f, ValleyLayout.Plane.y - 3.7f);
            if (Offroad.Terrain.DeformableTerrain.At(plane) != null) Put(Tool.Torch, On(plane.x, plane.z, 0.12f), Quaternion.Euler(80f, 40f, 0f));
        }
    }
}
