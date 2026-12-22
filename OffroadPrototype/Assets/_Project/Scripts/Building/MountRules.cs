using System.Collections.Generic;
using Offroad.Garage;
using Offroad.Vehicle.Parts;

namespace Offroad.Building
{
    /// <summary>How a kind of part goes onto a drawn machine.</summary>
    public enum Mount
    {
        /// <summary>Clamps across two rails running front to back (an axle).</summary>
        Rails,
        /// <summary>Goes on a free axle end (a wheel).</summary>
        Hub,
        /// <summary>Goes on an axle (springs and shocks).</summary>
        OnAxle,
        /// <summary>Bolts onto any beam, or lies across several (a seat, an engine, a bed).</summary>
        OnBeam,
    }

    /// <summary>
    /// Everything the building rules need to know about one kind of part, in one place. A new kind of part that goes
    /// on like an existing one needs only a new line in <see cref="MountRules"/>: the rules, the drawing screen, your
    /// hands and the grinder all read it from here.
    /// </summary>
    public class MountRule
    {
        public Mount mount;
        /// <summary>How many one machine takes (0: as many as there are places for).</summary>
        public int most;
        /// <summary>Several of them: "wheels".</summary>
        public string called;
        /// <summary>One of them, in a sentence: "a seat". With `most` over 1, how many is too many: "four tanks".</summary>
        public string plain;
        /// <summary>Its heading in the drawing screen's parts list.</summary>
        public string heading;
        /// <summary>A machine drives without one.</summary>
        public bool optional;
        /// <summary>Kinds that sit on this one and have to come off first.</summary>
        public PartKind[] carries = new PartKind[0];
        /// <summary>What grinding one gives back, share by share (a part can say otherwise for itself).</summary>
        public (MatKind mat, float share)[] madeOf = { (MatKind.Steel, 1f) };
    }

    public static class MountRules
    {
        static readonly Dictionary<PartKind, MountRule> rules = new Dictionary<PartKind, MountRule>
        {
            [PartKind.Axle] = new MountRule { mount = Mount.Rails, most = 4, called = "axles", plain = "four axles", heading = "RUNNING GEAR  ·  axles", carries = new[] { PartKind.Wheel, PartKind.Springs } },
            [PartKind.Wheel] = new MountRule { mount = Mount.Hub, called = "wheels", plain = "a wheel", heading = "wheels", madeOf = new[] { (MatKind.Rubber, 0.5f), (MatKind.Steel, 0.5f) } },
            [PartKind.Springs] = new MountRule { mount = Mount.OnAxle, called = "springs", plain = "springs", heading = "springs and shocks (optional)", optional = true, madeOf = new[] { (MatKind.Steel, 0.9f), (MatKind.Rubber, 0.1f) } },
            [PartKind.Seat] = new MountRule { mount = Mount.OnBeam, called = "seats", most = 2, plain = "two seats", heading = "DRIVER AND POWER  ·  seats", madeOf = new[] { (MatKind.Steel, 0.4f), (MatKind.Plastic, 0.4f), (MatKind.Rubber, 0.2f) } },
            [PartKind.Engine] = new MountRule { mount = Mount.OnBeam, called = "engines", most = 1, plain = "an engine", heading = "engines", madeOf = new[] { (MatKind.Steel, 0.65f), (MatKind.Aluminium, 0.2f), (MatKind.Copper, 0.1f), (MatKind.Plastic, 0.05f) } },
            [PartKind.Tank] = new MountRule { mount = Mount.OnBeam, called = "tanks", most = 4, plain = "four tanks", heading = "fuel tanks", optional = true },
            [PartKind.Winch] = new MountRule { mount = Mount.OnBeam, called = "winches", most = 1, plain = "a winch", heading = "EXTRAS  ·  winches (optional)", optional = true, madeOf = new[] { (MatKind.Steel, 0.75f), (MatKind.Copper, 0.2f), (MatKind.Plastic, 0.05f) } },
            [PartKind.Plate] = new MountRule { mount = Mount.OnBeam, called = "beds", most = 1, plain = "a bed", heading = "beds for loads (optional)", optional = true },
            [PartKind.Tool] = new MountRule { mount = Mount.OnBeam, called = "anchor posts", most = 1, plain = "an anchor post", heading = "anchor post: holds it still (optional)", optional = true },
            [PartKind.Hook] = new MountRule { mount = Mount.OnBeam, called = "hitches", most = 1, plain = "a tow tongue or hook", heading = "tow tongue or hook (optional)", optional = true },
        };

        /// <summary>How this kind goes on, or null if it doesn't go on a drawn machine.</summary>
        public static MountRule For(PartKind kind) => rules.TryGetValue(kind, out var r) ? r : null;

        /// <summary>Kinds that go on, in the order the drawing screen lists them.</summary>
        public static IEnumerable<PartKind> Kinds => order;
        static readonly List<PartKind> order = new List<PartKind>(rules.Keys);

        /// <summary>Add (or replace) the rule for a kind: a whole new kind of part is one call, or one line above.</summary>
        public static void Set(PartKind kind, MountRule rule)
        {
            if (rule == null) { rules.Remove(kind); order.Remove(kind); return; }
            if (!rules.ContainsKey(kind)) order.Add(kind);
            rules[kind] = rule;
        }
    }
}
