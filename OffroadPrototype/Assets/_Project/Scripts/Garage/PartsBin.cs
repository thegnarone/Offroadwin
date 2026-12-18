using System.Collections.Generic;
using System.Linq;
using Offroad.Vehicle.Parts;

namespace Offroad.Garage
{
    /// <summary>
    /// The loose parts you own: what the garage's parts bin shows. Each part keeps its own wear, so a
    /// tired engine you pull out is still tired when it goes back in. For now every player starts with
    /// the same handful of parts and the bin lives on their own PC; salvage and a shared pool come later.
    /// </summary>
    public static class PartsBin
    {
        static Dictionary<string, List<float>> items;

        static Dictionary<string, List<float>> Items
        {
            get
            {
                if (items == null) { items = new Dictionary<string, List<float>>(); FillStarter(); }
                return items;
            }
        }

        static void FillStarter()
        {
            Put(PartIds.WheelAllTerrain, 0.8f, 4);
            Put(PartIds.WheelMud, 0.65f, 4);
            Put(PartIds.EngineRattler, 0.7f);
            Put(PartIds.SpringsLift, 0.75f, 2);
            Put(PartIds.SpringsHeavy, 0.85f, 2);
            Put(PartIds.Counterweight, 1f, 2);
            Put(PartIds.AnchorPost, 0.9f);
            // Enough to draw and drive a first machine on the garage stand.
            Put(PartIds.MicroFrontAxle, 0.75f);
            Put(PartIds.MicroRearAxle, 0.75f);
            Put(PartIds.MicroWheel, 0.7f, 4);
            Put(PartIds.MicroEngine, 0.7f);
            Put(PartIds.BucketSeat, 0.8f);
            if (MaterialStock.Kg(MatKind.Steel) < 1f) MaterialStock.Add(MatKind.Steel, 60f);
        }

        public static int Count(string id) => Items.TryGetValue(id, out var l) ? l.Count : 0;

        /// <summary>The wear of the best one in the bin (the one Take would give you), or -1.</summary>
        public static float Best(string id) => Items.TryGetValue(id, out var l) && l.Count > 0 ? l.Max() : -1f;

        public static void Put(string id, float condition, int n = 1)
        {
            if (Offroad.Vehicle.Parts.PartIds.IsDolly(id)) return;   // garage equipment: back on the rack, not in the bin
            if (!Items.TryGetValue(id, out var l)) Items[id] = l = new List<float>();
            for (int i = 0; i < n; i++) l.Add(condition < 0f ? 0.7f : condition);
        }

        /// <summary>Takes one (the one in best shape) and returns its wear, or -1 if there is none.</summary>
        public static float Take(string id)
        {
            if (!Items.TryGetValue(id, out var l) || l.Count == 0) return -1f;
            int best = 0;
            for (int i = 1; i < l.Count; i++) if (l[i] > l[best]) best = i;
            float c = l[best];
            l.RemoveAt(best);
            return c;
        }

        /// <summary>Part ids with at least one in the bin, grouped by kind.</summary>
        public static List<string> Ids() => Items.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key)
            .OrderBy(id => (int)(PartCatalog.Get(id)?.kind ?? PartKind.Skin)).ThenBy(id => id).ToList();

        public static Dictionary<string, List<float>> Snapshot() => Items.ToDictionary(kv => kv.Key, kv => new List<float>(kv.Value));
        public static void Restore(Dictionary<string, List<float>> snap) => items = snap.ToDictionary(kv => kv.Key, kv => new List<float>(kv.Value));

        /// <summary>Tests: back to the starting parts.</summary>
        public static void ResetToStarter() { items = null; }
    }
}
