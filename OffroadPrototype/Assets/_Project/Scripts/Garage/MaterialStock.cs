using System.Collections.Generic;
using System.Linq;
using Offroad.Vehicle.Parts;

namespace Offroad.Garage
{
    /// <summary>The raw materials of the game. Only some are made yet (by the grinder); the rest come later.</summary>
    public enum MatKind { Dirt, Gravel, Sand, Rock, Logs, Steel, Aluminium, Rubber, Copper, Plastic, Timber }

    /// <summary>
    /// Raw materials you own, in kilograms: what bundles turn into when they reach the garage, and what the
    /// bench will craft from later. Lives on this PC, like the parts bin.
    /// </summary>
    public static class MaterialStock
    {
        static Dictionary<MatKind, float> kg = new Dictionary<MatKind, float>();

        public static float Kg(MatKind m) => kg.TryGetValue(m, out var v) ? v : 0f;
        public static void Add(MatKind m, float amount) { if (amount > 0f) kg[m] = Kg(m) + amount; }

        /// <summary>Spend `amount` kg if there is that much. False (and nothing spent) if not.</summary>
        public static bool Take(MatKind m, float amount)
        {
            if (Kg(m) + 0.001f < amount) return false;
            kg[m] = Kg(m) - amount;
            return true;
        }

        /// <summary>"Steel 42 kg · Rubber 8 kg", or "none yet".</summary>
        public static string Summary()
        {
            var have = kg.Where(p => p.Value >= 0.5f).OrderBy(p => (int)p.Key).Select(p => $"{Name(p.Key)} {p.Value:0} kg").ToList();
            return have.Count == 0 ? "none yet" : string.Join("  ·  ", have);
        }

        public static string Name(MatKind m) => m == MatKind.Aluminium ? "Aluminium" : m.ToString();

        public static Dictionary<MatKind, float> Snapshot() => new Dictionary<MatKind, float>(kg);
        public static void Restore(Dictionary<MatKind, float> s) => kg = new Dictionary<MatKind, float>(s);
        public static void Reset() => kg = new Dictionary<MatKind, float>();
    }

    /// <summary>
    /// What a part is made of, and what grinding it gives back. Rough shares by kind of part (an engine is
    /// mostly iron with an alloy head and copper wiring; a wheel is a steel rim and a rubber tyre). A part in
    /// good shape gives back more: junk has rust, cracks and missing bits.
    /// </summary>
    public static class Scrap
    {
        /// <summary>Materials that come out of the grinder as bundles you carry. The rest go straight into stock.</summary>
        public static readonly MatKind[] Bundled = { MatKind.Steel, MatKind.Rubber, MatKind.Copper, MatKind.Gravel };
        /// <summary>Most a single bundle holds.</summary>
        public const float MaxBundleKg = 15f;

        public static (MatKind mat, float share)[] MadeOf(PartSpec s)
        {
            if (s == null) return new (MatKind, float)[0];
            if (s.made != null) return s.made;
            if (s.id == PartIds.PlankBed || s.id == PartIds.WheelWood) return new[] { (MatKind.Timber, 0.92f), (MatKind.Steel, 0.08f) };
            if (s.id == PartIds.Counterweight) return new[] { (MatKind.Rock, 0.9f), (MatKind.Steel, 0.1f) };
            switch (s.kind)
            {
                case PartKind.Wheel: return new[] { (MatKind.Rubber, 0.5f), (MatKind.Steel, 0.5f) };
                case PartKind.Engine: return new[] { (MatKind.Steel, 0.65f), (MatKind.Aluminium, 0.2f), (MatKind.Copper, 0.1f), (MatKind.Plastic, 0.05f) };
                case PartKind.Winch: return new[] { (MatKind.Steel, 0.75f), (MatKind.Copper, 0.2f), (MatKind.Plastic, 0.05f) };
                case PartKind.Seat: return new[] { (MatKind.Steel, 0.4f), (MatKind.Plastic, 0.4f), (MatKind.Rubber, 0.2f) };
                case PartKind.Skin: return new[] { (MatKind.Steel, 0.85f), (MatKind.Plastic, 0.15f) };
                case PartKind.Plate: return s.id == PartIds.TrailerDeck ? new[] { (MatKind.Logs, 0.8f), (MatKind.Steel, 0.2f) } : new[] { (MatKind.Steel, 1f) };
                case PartKind.Tank: return new[] { (MatKind.Steel, 1f) };
                case PartKind.Springs: return new[] { (MatKind.Steel, 0.9f), (MatKind.Rubber, 0.1f) };
                default: return new[] { (MatKind.Steel, 1f) };
            }
        }

        /// <summary>How much of a part's weight comes back: 50% from junk up to 90% from one like new.</summary>
        public static float Recovery(float condition) => 0.5f + 0.4f * UnityEngine.Mathf.Clamp01(condition < 0f ? 0.6f : condition);

        /// <summary>Kilograms of each material that grinding this part gives.</summary>
        public static List<(MatKind mat, float kg)> Yield(PartSpec s, float condition)
        {
            var list = new List<(MatKind, float)>();
            if (s == null) return list;
            float total = s.massKg * Recovery(condition);
            foreach (var (m, share) in MadeOf(s))
                if (total * share >= 0.5f) list.Add((m, total * share));
            return list;
        }

        /// <summary>"12 kg steel, 3 kg copper": what grinding it gives.</summary>
        public static string YieldText(PartSpec s, float condition, float keep = 1f) => string.Join(", ", Yield(s, condition).Select(y => $"{y.kg * keep:0} kg {MaterialStock.Name(y.mat).ToLowerInvariant()}"));

        /// <summary>Splits an amount into bundles of at most MaxBundleKg, as even as possible.</summary>
        public static List<float> Bundles(float kg)
        {
            var list = new List<float>();
            if (kg < 0.5f) return list;
            int n = UnityEngine.Mathf.CeilToInt(kg / MaxBundleKg - 0.001f);
            for (int i = 0; i < n; i++) list.Add(kg / n);
            return list;
        }

        public static bool IsBundled(MatKind m) => System.Array.IndexOf(Bundled, m) >= 0;

        public static string BundleId(MatKind m) => "bundle." + m.ToString().ToLowerInvariant();

        public static bool IsBundle(string partId) => partId != null && partId.StartsWith("bundle.");

        public static MatKind? BundleMat(string partId)
        {
            if (!IsBundle(partId)) return null;
            foreach (MatKind m in System.Enum.GetValues(typeof(MatKind)))
                if (BundleId(m) == partId) return m;
            return null;
        }
    }
}
