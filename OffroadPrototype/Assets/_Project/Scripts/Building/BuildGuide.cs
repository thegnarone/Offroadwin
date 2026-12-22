using System.Collections.Generic;
using System.Linq;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Building
{
    /// <summary>The six groups a build is made of, in the order it usually goes together.</summary>
    public enum BuildCategory { Frame, Axles, Wheels, Seat, Engine, Extras }

    /// <summary>What a build turns out to be, read from its parts (you never pick): it only changes what the hints suggest.</summary>
    public enum BuildPurpose { Vehicle, Trailer, Machine }

    /// <summary>One thing a build needs before it drives.</summary>
    public class BuildNeed
    {
        /// <summary>Stable name, so each screen can word it its own way: "rails", "crossbars", "front axle"...</summary>
        public string id;
        public BuildCategory category;
        /// <summary>For a checklist: "Two axles".</summary>
        public string label;
        /// <summary>What to do, in a plain sentence that suits any screen.</summary>
        public string how;
        public bool done;
        /// <summary>The kind of part it wants, if it is a part (null for beams).</summary>
        public PartKind? kind;
    }

    /// <summary>
    /// The one place that says what a build still needs to drive, and what to do next. The drawing screen, building
    /// by hand and the first-steps card all read it, so they always agree. Worked out from the blueprint alone, so
    /// every player's PC gets the same answer.
    /// </summary>
    public static class BuildGuide
    {
        public static readonly BuildCategory[] Categories = { BuildCategory.Frame, BuildCategory.Axles, BuildCategory.Wheels, BuildCategory.Seat, BuildCategory.Engine, BuildCategory.Extras };

        public static string Name(BuildCategory c) => c switch
        {
            BuildCategory.Frame => "Frame",
            BuildCategory.Axles => "Axles",
            BuildCategory.Wheels => "Wheels",
            BuildCategory.Seat => "Seat",
            BuildCategory.Engine => "Engine",
            _ => "Extras",
        };

        /// <summary>Which group a kind of part belongs to.</summary>
        public static BuildCategory Of(PartKind k) => k switch
        {
            PartKind.Axle or PartKind.Springs => BuildCategory.Axles,
            PartKind.Wheel => BuildCategory.Wheels,
            PartKind.Seat => BuildCategory.Seat,
            PartKind.Engine or PartKind.Tank => BuildCategory.Engine,
            _ => BuildCategory.Extras,
        };

        /// <summary>Kinds in a group, in the order they go on.</summary>
        public static IEnumerable<PartKind> KindsIn(BuildCategory c) => MountRules.Kinds.Where(k => Of(k) == c);

        /// <summary>
        /// What the parts say it is. A tow tongue and no engine or seat: a trailer. A winch (or other tool) and no axles:
        /// a machine that stays put. Anything else: a vehicle, which is where most builds start.
        /// </summary>
        public static BuildPurpose Purpose(Blueprint bp)
        {
            if (bp == null) return BuildPurpose.Vehicle;
            bool tongue = BuildRules.Own(bp, PartKind.Hook).Any(p => p.part == PartIds.TowTongue);
            bool engine = BuildRules.Own(bp, PartKind.Engine).Any(), seat = BuildRules.Own(bp, PartKind.Seat).Any();
            if (tongue && !engine && !seat) return BuildPurpose.Trailer;
            bool tool = BuildRules.Own(bp, PartKind.Winch).Any() || BuildRules.Own(bp, PartKind.Tool).Any();
            if (tool && !BuildRules.Own(bp, PartKind.Axle).Any() && !BuildRules.Own(bp, PartKind.Wheel).Any()) return BuildPurpose.Machine;
            return BuildPurpose.Vehicle;
        }

        public static string Called(BuildPurpose p) => p == BuildPurpose.Trailer ? "a trailer" : p == BuildPurpose.Machine ? "a machine" : "a vehicle";

        /// <summary>A rail each side, running front to back.</summary>
        public static bool HasRails(Blueprint bp, out bool left, out bool right)
        {
            left = bp.parts.Any(p => p.IsTube && p.position.x < -0.15f && p.end.x < -0.15f && Mathf.Abs(p.end.z - p.position.z) > 1f);
            right = bp.parts.Any(p => p.IsTube && p.position.x > 0.15f && p.end.x > 0.15f && Mathf.Abs(p.end.z - p.position.z) > 1f);
            return left && right;
        }

        /// <summary>
        /// A friendly tip about how it's built, never a rule: an open end on the frame (a rail end with no bar across it)
        /// lets it twist. Null when there's nothing worth saying.
        /// </summary>
        public static string Advice(Blueprint bp)
        {
            if (bp == null) return null;
            var tubes = bp.parts.Where(p => p.IsTube).ToList();
            if (tubes.Count < 2) return null;
            foreach (var r in tubes.Where(t => Mathf.Abs(t.end.z - t.position.z) > 0.8f))
                foreach (var e in new[] { r.position, r.end })
                {
                    bool joined = tubes.Any(o => o != r && Mathf.Abs(o.end.x - o.position.x) > 0.3f && ToSeg(e, o.position, o.end) < 0.12f);
                    if (!joined) return "Tip: one end of the frame is open. A bar across it stops it twisting";
                }
            return null;
        }

        static float ToSeg(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            return (p - (a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f)))).magnitude;
        }

        /// <summary>A frame is done when it has rails each side, bars across, nothing hanging loose, and an axle has somewhere to go.</summary>
        public static bool FrameDone(Blueprint bp)
        {
            if (bp == null || !HasRails(bp, out _, out _) || bp.parts.Count(p => p.IsTube) < 4) return false;
            if (Joinery.Loose(bp).Any(p => p.IsTube)) return false;
            return BuildRules.Own(bp, PartKind.Axle).Any() || BuildRules.AxleFits(bp, 0.8f, out _, out _) || BuildRules.AxleFits(bp, -0.8f, out _, out _);
        }

        /// <summary>Everything a build needs to drive, in order, done or not. Extras never block.</summary>
        public static List<BuildNeed> Needs(Blueprint bp)
        {
            var list = new List<BuildNeed>();
            void Add(string id, BuildCategory c, string label, string how, bool done, PartKind? kind = null) =>
                list.Add(new BuildNeed { id = id, category = c, label = label, how = how, done = done, kind = kind });
            if (bp == null) return list;

            int beams = bp.parts.Count(p => p.IsTube);
            bool rails = HasRails(bp, out bool left, out bool right);
            bool loose = Joinery.Loose(bp).Any(p => p.IsTube);
            var purpose = Purpose(bp);
            bool bars = rails && beams >= 4 && !loose;
            bool frame = purpose == BuildPurpose.Machine ? bars : FrameDone(bp);
            Add("rails", BuildCategory.Frame, "Two rails", left || right ? "Lay the other rail, front to back on the other side" : "Lay two rails, front to back, one each side", rails);
            Add("crossbars", BuildCategory.Frame, "Bars across", "Join the rails with bars across", bars);
            if (bars && !frame) Add("axle room", BuildCategory.Frame, "Room for axles", "Make the rails longer: an axle needs room near each end", false);

            // Running gear: anything that rolls. A machine that stays put needs none.
            int axles = BuildRules.Own(bp, PartKind.Axle).Count();
            if (purpose != BuildPurpose.Machine)
            {
                // A trailer can make do with one axle (it rests on its tongue); anything else wants two or more.
                bool oneWillDo = purpose == BuildPurpose.Trailer;
                Add("front axle", BuildCategory.Axles, oneWillDo ? "An axle" : "Front axle", oneWillDo ? "Put an axle under the frame, a little behind the middle" : "Put an axle across the rails near the front", axles >= 1, PartKind.Axle);
                if (!oneWillDo) Add("rear axle", BuildCategory.Axles, "Rear axle", "Put another axle across the rails near the back", axles >= 2, PartKind.Axle);
                int ends = BuildRules.Own(bp, PartKind.Axle).Sum(a => PartCatalog.Get(a.part)?.axle?.single == true ? 1 : 2);
                int wheels = BuildRules.Own(bp, PartKind.Wheel).Count(), want = ends + Mathf.Max(0, (oneWillDo ? 1 : 2) - axles) * 2;
                Add("wheels", BuildCategory.Wheels, $"Wheels ({Mathf.Min(wheels, want)} of {want})", "Put a wheel on each axle end", wheels >= want, PartKind.Wheel);
            }
            // A trailer is done once it rolls: a truck does the rest. A vehicle needs a driver and power; a machine just power.
            bool engine = BuildRules.Own(bp, PartKind.Engine).Any();
            if (purpose == BuildPurpose.Vehicle)
            {
                Add("seat", BuildCategory.Seat, "A seat", "Bolt a seat on a bar across", BuildRules.Own(bp, PartKind.Seat).Any(), PartKind.Seat);
                Add("engine", BuildCategory.Engine, "An engine", "Bolt an engine on a bar across (near the back balances best)", engine, PartKind.Engine);
                bool driven = BuildRules.Own(bp, PartKind.Axle).Any(a => PartCatalog.Get(a.part)?.axle?.driven ?? false);
                if (engine && axles >= 2 && !driven) Add("driven axle", BuildCategory.Axles, "A driven axle", "Neither axle is driven: swap one for an axle the engine can turn", false, PartKind.Axle);
            }
            if (purpose == BuildPurpose.Machine)
            {
                Add("seat", BuildCategory.Seat, "A seat", "Bolt a seat on: you work the winch from it", BuildRules.Own(bp, PartKind.Seat).Any(), PartKind.Seat);
                Add("engine", BuildCategory.Engine, "An engine", "Bolt an engine on to drive the winch", engine, PartKind.Engine);
                Add("winch", BuildCategory.Extras, "A winch", "Bolt a winch on: it is what this machine does", BuildRules.Own(bp, PartKind.Winch).Any(), PartKind.Winch);
                Add("anchor", BuildCategory.Extras, "An anchor post", "Bolt an anchor post on: it spikes the ground so a pull can't drag it", BuildRules.Own(bp, PartKind.Tool).Any(), PartKind.Tool);
            }
            if (FuelSystem.Needed && purpose != BuildPurpose.Trailer) Add("tank", BuildCategory.Engine, "A fuel tank", "Bolt a fuel tank on, then pour petrol in", BuildRules.Own(bp, PartKind.Tank).Any(), PartKind.Tank);
            // Anything sitting on its own, not joined to the rest: first on the list for its group, named, so it can't be missed.
            foreach (var p in Joinery.Loose(bp).Where(p => !p.IsTube))
            {
                var s = PartCatalog.Get(p.part);
                if (s != null) list.Insert(0, new BuildNeed { id = "attach " + p.id, category = Of(s.kind), label = s.name + " attached", how = $"The {s.name.ToLowerInvariant()} isn't attached to the rest: take it off (right-click) and put it on a beam", done = false, kind = s.kind });
            }
            return list;
        }

        /// <summary>The first thing still to do, or null when it's ready to drive.</summary>
        public static BuildNeed Next(Blueprint bp) => Needs(bp).FirstOrDefault(n => !n.done);

        public enum State { Todo, Done, Waiting, Optional }

        /// <summary>
        /// How a group stands: Done (all its needs met), Todo (something to do now), Waiting (it needs an earlier
        /// group first, see <see cref="WaitsFor"/>) or Optional (extras).
        /// </summary>
        public static State StateOf(Blueprint bp, BuildCategory c, List<BuildNeed> needs = null)
        {
            if (c == BuildCategory.Extras) return State.Optional;
            needs ??= Needs(bp);
            var mine = needs.Where(n => n.category == c).ToList();
            if (mine.Count == 0) return c == BuildCategory.Frame ? State.Done : State.Optional;   // a trailer needs no seat: not a tick, just optional
            if (mine.All(n => n.done)) return State.Done;
            return WaitsFor(bp, c, needs) != null ? State.Waiting : State.Todo;
        }

        /// <summary>Why a group can't start yet ("Build the frame first"), or null. Only real dependencies: an axle needs rails, a wheel needs an axle.</summary>
        public static string WaitsFor(Blueprint bp, BuildCategory c, List<BuildNeed> needs = null)
        {
            needs ??= Needs(bp);
            bool frame = FrameDone(bp);
            bool axle = BuildRules.Own(bp, PartKind.Axle).Any();
            bool beams = bp.parts.Any(p => p.IsTube);
            return c switch
            {
                BuildCategory.Axles when !bp.parts.Any(p => p.IsTube && Mathf.Abs(p.end.z - p.position.z) > 0.5f) => "Needs a beam running front to back",
                BuildCategory.Wheels when !axle => "Needs an axle first",
                BuildCategory.Seat or BuildCategory.Engine or BuildCategory.Extras when !beams => "Needs some beams first",
                _ => null,
            };
        }

        /// <summary>The build in the garage that's furthest along (the one with the most parts), or null.</summary>
        public static Blueprint MainBuild()
        {
            Blueprint best = null; int most = -1;
            foreach (var t in LiveBuild.Builds)
            {
                var bp = t != null && t.TryGetComponent(out VehicleAssembly a) ? a.Blueprint : null;
                if (bp != null && bp.parts.Count > most) { most = bp.parts.Count; best = bp; }
            }
            return best;
        }

        /// <summary>The checklist in one line: "Still needs: rear axle, four wheels, a seat".</summary>
        public static string StillNeeds(Blueprint bp)
        {
            var left = Needs(bp).Where(n => !n.done).Select(n => n.label.ToLowerInvariant()).ToList();
            if (left.Count > 0) return "Still needs: " + string.Join(", ", left);
            var p = Purpose(bp);
            return p == BuildPurpose.Trailer ? "Ready to tow: back a truck up to its tongue" : p == BuildPurpose.Machine ? "Ready to run" : "Ready to drive";
        }
    }
}
