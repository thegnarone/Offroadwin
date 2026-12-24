using Offroad.Garage;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// The scrap dealer beside the parts shop in town: a weighbridge out front. Anything left lying on it (or riding
    /// on a truck or cart parked on it) is weighed and bought, and the cash is yours. Prices go by what it's made of:
    /// copper pays best, dirt hardly at all. A part that still works is worth more than its metal.
    /// </summary>
    public static class ScrapDealer
    {
        /// <summary>The scale: in front of the parts shop, by the street. The town never moves, so neither does it.</summary>
        public static readonly Rect Scale = Rect.MinMaxRect(731f, 505.6f, 739f, 513.2f);
        public static Vector3 ScaleCentre => new Vector3(Scale.center.x, SandboxLayout.Base, Scale.center.y);

        public static bool OnScale(Vector3 p) => Scale.Contains(new Vector2(p.x, p.z)) && p.y < SandboxLayout.Base + 4f && p.y > SandboxLayout.Base - 2f;

        public static float PerKg(MatKind m)
        {
            switch (m)
            {
                case MatKind.Copper: return 5f;
                case MatKind.Aluminium: return 1.2f;
                case MatKind.Steel: return 0.25f;
                case MatKind.Timber: return 0.2f;
                case MatKind.Plastic: return 0.15f;
                case MatKind.Rubber: return 0.1f;
                case MatKind.Logs: return 0.08f;
                case MatKind.Gravel: case MatKind.Sand: case MatKind.Rock: return 0.02f;
                default: return 0.01f;
            }
        }

        /// <summary>What the dealer pays for it; 0 for things he won't take (your tools).</summary>
        public static float Price(LoosePart lp)
        {
            if (lp == null || lp.Keep) return 0f;
            var bundle = Scrap.BundleMat(lp.partId);
            if (bundle.HasValue) return Round(lp.amount * PerKg(bundle.Value));
            if (lp.stockAs.HasValue) return Round((lp.Spec != null ? lp.Spec.massKg : 0f) * PerKg(lp.stockAs.Value));
            if (lp.Spec == null) return 0f;
            float sum = 0f;
            foreach (var (m, kg) in Scrap.Yield(lp.Spec, lp.condition)) sum += kg * PerKg(m);
            // A working part (not junk) sells as a part: worth more than what it's made of, more still in good shape.
            if (!Junk.Is(lp.partId)) sum *= 1.5f + lp.condition;
            return Round(Mathf.Max(sum, 0.5f));
        }

        static float Round(float d) => d < 10f ? Mathf.Round(d * 4f) / 4f : Mathf.Round(d);

        /// <summary>The weighbridge itself: a steel plate flush with the street, a hut and a board with the prices.</summary>
        public static void Build(Transform parent, Material plate, Material edge, Material hut, Material roof)
        {
            var g = new GameObject("Scrap dealer").transform;
            g.SetParent(parent, false);
            float y = SandboxLayout.Base;
            Piece(g, "Scale plate", new Vector3(Scale.center.x, y + 0.02f, Scale.center.y), new Vector3(Scale.width, 0.04f, Scale.height), plate, false);
            foreach (float s in new[] { -1f, 1f })
            {
                Piece(g, "Scale rim", new Vector3(Scale.center.x + s * (Scale.width * 0.5f + 0.06f), y + 0.03f, Scale.center.y), new Vector3(0.12f, 0.06f, Scale.height + 0.24f), edge, false);
                Piece(g, "Scale rim", new Vector3(Scale.center.x, y + 0.03f, Scale.center.y + s * (Scale.height * 0.5f + 0.06f)), new Vector3(Scale.width + 0.24f, 0.06f, 0.12f), edge, false);
            }
            // The weigh hut on the far side, out of the way of the plate.
            var hx = Scale.xMax + 1.6f; var hz = Scale.yMax - 1.4f;
            Piece(g, "Weigh hut", new Vector3(hx, y + 1.2f, hz), new Vector3(2.2f, 2.4f, 2.2f), hut, true);
            Piece(g, "Weigh hut roof", new Vector3(hx, y + 2.48f, hz), new Vector3(2.6f, 0.16f, 2.6f), roof, true);
            // Two posts for the sign behind the plate.
            foreach (float s in new[] { -1f, 1f }) Piece(g, "Sign post", new Vector3(Scale.center.x + s * 2.6f, y + 1.75f, Scale.yMax + 0.95f), new Vector3(0.14f, 3.5f, 0.14f), roof, true);
        }

        static GameObject Piece(Transform g, string name, Vector3 pos, Vector3 size, Material m, bool collide)
        {
            var o = GameObject.CreatePrimitive(PrimitiveType.Cube);
            o.name = name;
            o.transform.SetParent(g, false);
            o.transform.position = pos;
            o.transform.localScale = size;
            o.GetComponent<Renderer>().sharedMaterial = m;
            if (!collide) Object.Destroy(o.GetComponent<Collider>());
            return o;
        }
    }
}
