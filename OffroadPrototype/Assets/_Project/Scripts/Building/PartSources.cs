using System.Linq;
using Offroad.Crafting;
using Offroad.Garage;
using Offroad.Salvage;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Building
{
    /// <summary>
    /// Where to get a part a build still needs: on the shelf, lying in the garage, or made at the bench (the makeshift
    /// one, which you can always make). So "a seat" never leaves you wondering where seats come from.
    /// </summary>
    public static class PartSources
    {
        /// <summary>The makeshift part the bench makes for a need: the cheap one you can have on day one.</summary>
        public static string Makeshift(BuildNeed need, Blueprint bp)
        {
            if (need?.kind == null || need.id.StartsWith("attach ")) return null;   // it has the part: it just isn't joined on
            switch (need.kind.Value)
            {
                case PartKind.Axle:
                    bool steers = bp != null && BuildRules.Own(bp, PartKind.Axle).Any(a => PartCatalog.Get(a.part)?.axle?.steering ?? false);
                    return need.id == "driven axle" || steers ? PartIds.RodRearAxle : PartIds.RodFrontAxle;
                case PartKind.Wheel: return PartIds.WheelWood;
                case PartKind.Seat: return PartIds.PlankSeat;
                case PartKind.Engine: return PartIds.PumpEngine;
                case PartKind.Tank: return PartIds.TankSmall;
                case PartKind.Hook: return PartIds.TowTongue;
            }
            return null;
        }

        /// <summary>A part of this kind on the shelf (your parts bin), if there is one that would do.</summary>
        public static string OnShelf(BuildNeed need)
        {
            if (need?.kind == null || need.id.StartsWith("attach ")) return null;   // it has the part: it just isn't joined on
            return PartsBin.Ids().FirstOrDefault(id =>
            {
                var s = PartCatalog.Get(id);
                if (s == null || s.kind != need.kind.Value) return false;
                if (need.id == "driven axle") return s.axle != null && s.axle.driven;
                return true;
            });
        }

        /// <summary>A part of this kind lying loose near the stand (not in someone's hands), if there is one.</summary>
        public static LoosePart Lying(BuildNeed need, Vector3 near, float within = 25f)
        {
            if (need?.kind == null || need.id.StartsWith("attach ")) return null;   // it has the part: it just isn't joined on
            LoosePart best = null; float bestD = within * within;
            foreach (var lp in LoosePart.All)
            {
                if (lp == null || lp.Delivered || lp.HeldBy >= 0 || lp.Spec == null || lp.Spec.kind != need.kind.Value) continue;
                if (need.id == "driven axle" && (lp.Spec.axle == null || !lp.Spec.axle.driven)) continue;
                float d = (lp.Centre - near).sqrMagnitude;
                if (d < bestD) { bestD = d; best = lp; }
            }
            return best;
        }

        /// <summary>What to call it in a sentence: "a plank seat", "wooden wheels".</summary>
        public static string Called(string partId)
        {
            if (partId == PartIds.WheelWood) return "wooden wheels";
            string n = PartCatalog.Get(partId)?.name?.ToLowerInvariant() ?? "one";
            return ("aeiou".IndexOf(n[0]) >= 0 ? "an " : "a ") + n;
        }

        /// <summary>Parts the build stand can make on the spot from materials (the workbench's recipes for parts that go on a build).</summary>
        public static System.Collections.Generic.IEnumerable<string> Makeable =>
            Workbench.AllRecipes.Where(r => { var s = PartCatalog.Get(r.id); return s != null && MountRules.For(s.kind) != null; }).Select(r => r.id).Distinct();

        /// <summary>Every part the stand offers: what you have, then what it can make.</summary>
        public static System.Collections.Generic.List<string> Offered()
        {
            var ids = PartsBin.Ids().Where(i => { var s = PartCatalog.Get(i); return s != null && MountRules.For(s.kind) != null; }).ToList();
            foreach (var m in Makeable) if (!ids.Contains(m)) ids.Add(m);
            return ids;
        }

        /// <summary>Its cost in one line: "8 kg steel + 2 kg copper".</summary>
        public static string Cost(Recipe r) => string.Join(" + ", r.cost.Select(c => $"{c.kg:0} kg {MaterialStock.Name(c.mat).ToLowerInvariant()}"));

        /// <summary>Why you can't have one now, and where to get what's missing; null if you can.</summary>
        public static string Lacks(string id)
        {
            if (PartsBin.Count(id) > 0) return null;
            var r = RecipeFor(id);
            if (r == null) return $"None left. Salvage {Called(id)} from a wreck";
            string s = Workbench.Short(r);
            if (s == null) return null;
            var first = r.cost.FirstOrDefault(c => MaterialStock.Kg(c.mat) + 0.01f < c.kg).mat;
            return $"Short of {s}. " + Source(first);
        }

        /// <summary>Where a material comes from.</summary>
        public static string Source(MatKind m) => m switch
        {
            MatKind.Timber => "Timber: saw logs at the saw bench, or old planks",
            MatKind.Logs => "Logs: fell a tree with the axe",
            MatKind.Steel => "Steel: grind metal scrap",
            MatKind.Rubber => "Rubber: grind old tyres",
            MatKind.Copper => "Copper: grind motors and wire",
            MatKind.Aluminium => "Aluminium: grind engine parts",
            _ => "Grind scrap for it",
        };

        /// <summary>None in the bin: make one now from materials, straight onto the build. False (and nothing spent) if it can't be made.</summary>
        public static bool MakeOnTheSpot(string id)
        {
            if (PartsBin.Count(id) > 0) return true;
            var r = RecipeFor(id);
            if (r == null || Workbench.Short(r) != null) return false;
            if (!Workbench.Free) foreach (var (m, kg) in r.cost) MaterialStock.Take(m, kg);
            int n = id == PartIds.WheelWood ? 2 : 1;
            for (int i = 0; i < n; i++) PartsBin.Put(id, 1f);
            Debug.Log($"[Build] made {id} on the spot: {Cost(r)}");
            return true;
        }

        /// <summary>The bench recipe that makes this part, if any.</summary>
        public static Recipe RecipeFor(string partId) => partId == null ? null : Workbench.AllRecipes.FirstOrDefault(r => r.id == partId);

        /// <summary>
        /// One plain sentence: where the next one comes from. "One is on the shelf", "Make a plank seat at the bench
        /// (5 kg timber)", "Saw some timber first, then make wooden wheels at the bench".
        /// </summary>
        public static string Where(BuildNeed need, Blueprint bp, Vector3 near)
        {
            if (need == null || need.done) return null;
            if (need.id.StartsWith("attach ")) return need.how;
            if (need.kind == null) return need.category == BuildCategory.Frame ? (MaterialStock.Kg(MatKind.Timber) + MaterialStock.Kg(MatKind.Steel) < 3f ? "Beams need timber (saw logs) or steel (grind scrap)" : null) : null;
            string shelf = OnShelf(need);
            if (shelf != null) return $"You have one: {PartCatalog.Get(shelf).name.ToLowerInvariant()}, in the parts list";
            var lying = Lying(need, near);
            if (lying != null) return $"There's one lying in the garage: {lying.Spec.name.ToLowerInvariant()}";
            string id = Makeshift(need, bp);
            var r = RecipeFor(id);
            if (r == null) return "Salvage one from a wreck";
            string name = Called(id);
            var shortOf = r.cost.Where(c => !Workbench.Free && MaterialStock.Kg(c.mat) + 0.01f < c.kg).ToList();
            if (shortOf.Count == 0) return $"The build stand makes {name} as it goes on";
            string want = string.Join(" and ", shortOf.Select(c => $"{c.kg - MaterialStock.Kg(c.mat):0} kg more {MaterialStock.Name(c.mat).ToLowerInvariant()}"));
            return $"The build stand can make {name}: it needs {want}";
        }
    }
}
