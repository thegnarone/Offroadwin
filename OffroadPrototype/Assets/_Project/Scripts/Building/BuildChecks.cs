using System;
using System.Collections.Generic;
using System.Linq;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Building
{
    /// <summary>The parts list's tabs. They only change what the list shows first: any part goes on any build.</summary>
    public enum BuildTab { Vehicle, Trailer, Machine, All }

    /// <summary>One line of a tab's "Needed to work" list.</summary>
    public class BuildCheck
    {
        public string id, label, what;
        /// <summary>What to do about it now, in one plain line (null when done).</summary>
        public string how;
        /// <summary>"2 of 4", for counting ones.</summary>
        public string count;
        public bool done;
        /// <summary>Beams (the frame line), not a part.</summary>
        public bool frame;
        /// <summary>Which parts tick it.</summary>
        public Func<PartSpec, bool> takes = _ => false;
    }

    /// <summary>
    /// What a build needs to work, tab by tab, by what it can do and never by its shape: something steers, something
    /// drives, wheels on every axle end and enough to stand on, a seat, power, fuel. A trike, six wheels, steering at
    /// the back, an engine off to one side and a lopsided frame all count. No order: any line, any time. Worked out
    /// from the blueprint alone, so every PC agrees.
    /// </summary>
    public static class BuildChecks
    {
        public static string Name(BuildTab t) => t.ToString();

        static bool Steers(PartSpec s) => s?.axle != null && s.axle.steering;
        static bool Drives(PartSpec s) => s?.axle != null && s.axle.driven;

        public static List<BuildCheck> For(Blueprint bp, BuildTab tab)
        {
            var list = new List<BuildCheck>();
            if (tab == BuildTab.All || bp == null) return list;
            var axles = BuildRules.Own(bp, PartKind.Axle).Select(a => PartCatalog.Get(a.part)).Where(s => s != null).ToList();
            int ends = axles.Sum(s => s.axle?.single == true ? 1 : 2);
            int wheels = BuildRules.Own(bp, PartKind.Wheel).Count();
            bool Has(PartKind k) => BuildRules.Own(bp, k).Any();
            BuildCheck Part(string id, string label, string what, string how, bool done, Func<PartSpec, bool> takes) =>
                new BuildCheck { id = id, label = label, what = what, how = done ? null : how, done = done, takes = takes };

            // The frame: some beams, all joined up. Its shape is yours.
            int beams = bp.parts.Count(p => p.IsTube);
            bool loose = Joinery.Loose(bp).Any(p => p.IsTube);
            list.Add(new BuildCheck
            {
                id = "frame", label = "Frame", what = "Holds everything together", frame = true, done = beams >= 2 && !loose,
                how = beams == 0 ? "Draw beams on the stand: drag from dot to dot" : loose ? "A beam is hanging loose: join it to the rest" : "Draw another beam joined to the first",
            });

            BuildCheck Wheels(int least)
            {
                int want = Mathf.Max(ends, least);
                var c = Part("wheels", "Wheels", "Go on the axle ends. Enough to stand on", ends == 0 ? "Wheels go on axle ends: put an axle on first" : wheels < ends ? "Put a wheel on each axle end" : $"It needs {want} wheels to stand: add another axle",
                    wheels >= want && wheels >= ends, s => s.kind == PartKind.Wheel);
                c.count = $"{Mathf.Min(wheels, want)} of {want}";
                return c;
            }

            switch (tab)
            {
                case BuildTab.Vehicle:
                    list.Add(Part("steers", "Steering", "Turns the wheels when you steer. Front, back, or a fork", "Put on an axle that steers, or a steering fork", axles.Any(Steers), s => s.kind == PartKind.Axle && Steers(s)));
                    list.Add(Part("drives", "Drive", "The engine turns it to push you along", "Put on an axle the engine can turn", axles.Any(Drives), s => s.kind == PartKind.Axle && Drives(s)));
                    list.Add(Wheels(3));
                    list.Add(Part("seat", "Seat", "You drive from here", "Bolt a seat on", Has(PartKind.Seat), s => s.kind == PartKind.Seat));
                    list.Add(Part("engine", "Engine", "Its chain turns the drive axle", "Bolt an engine on", Has(PartKind.Engine), s => s.kind == PartKind.Engine));
                    if (FuelSystem.Needed) list.Add(Part("tank", "Fuel tank", "Feeds the engine through a hose", "Bolt a fuel tank on", Has(PartKind.Tank), s => s.kind == PartKind.Tank));
                    break;
                case BuildTab.Trailer:
                    list.Add(Part("axle", "Axle", "Carries the wheels. One is enough", "Put an axle under it, a little behind the middle", axles.Count > 0, s => s.kind == PartKind.Axle));
                    list.Add(Wheels(2));
                    list.Add(Part("tow", "Tow tongue", "Hooks onto the vehicle that pulls it", "Put a tow tongue on the front", BuildRules.Own(bp, PartKind.Hook).Any(p => p.part == PartIds.TowTongue), s => s.id == PartIds.TowTongue));
                    break;
                case BuildTab.Machine:
                    list.Add(Part("anchor", "Anchor post", "Spikes into the ground so a pull can't drag it", "Bolt an anchor post on", Has(PartKind.Tool), s => s.kind == PartKind.Tool));
                    list.Add(Part("winch", "Winch", "Does the work: reels the rope in", "Bolt a winch on", Has(PartKind.Winch), s => s.kind == PartKind.Winch));
                    list.Add(Part("engine", "Engine", "Its chain turns the winch", "Bolt an engine on", Has(PartKind.Engine), s => s.kind == PartKind.Engine));
                    if (FuelSystem.Needed) list.Add(Part("tank", "Fuel tank", "Feeds the engine through a hose", "Bolt a fuel tank on", Has(PartKind.Tank), s => s.kind == PartKind.Tank));
                    list.Add(Part("seat", "Seat", "You run the winch from here", "Bolt a seat on", Has(PartKind.Seat), s => s.kind == PartKind.Seat));
                    break;
            }
            // Anything sitting on its own, not joined to the rest: a warning line, so it can't be missed (never a block).
            foreach (var p in Joinery.Loose(bp).Where(p => !p.IsTube))
            {
                var s = PartCatalog.Get(p.part);
                if (s == null) continue;
                list.Add(new BuildCheck { id = "attach " + p.id, label = s.name + " isn't joined on", what = "It needs to touch a beam to be part of the build", how = "Move it onto a beam, or take it off", done = false });
            }
            return list;
        }

        /// <summary>Kinds shown under Extras on a tab: everything else that goes on, most useful first.</summary>
        public static PartKind[] Extras(BuildTab tab) => tab switch
        {
            BuildTab.Vehicle => new[] { PartKind.Plate, PartKind.Winch, PartKind.Hook, PartKind.Springs, PartKind.Tool, PartKind.Tank, PartKind.Seat },
            BuildTab.Trailer => new[] { PartKind.Plate, PartKind.Springs, PartKind.Winch, PartKind.Tool },
            BuildTab.Machine => new[] { PartKind.Plate, PartKind.Axle, PartKind.Wheel, PartKind.Hook },
            _ => new PartKind[0],
        };

        /// <summary>Works now, on this tab's list.</summary>
        public static bool Works(Blueprint bp, BuildTab tab) => For(bp, tab).All(c => c.done);

        /// <summary>The tab a build most looks like (what the list opens on): never a limit.</summary>
        public static BuildTab Guess(Blueprint bp) => BuildGuide.Purpose(bp) switch
        {
            BuildPurpose.Trailer => BuildTab.Trailer,
            BuildPurpose.Machine => BuildTab.Machine,
            _ => BuildTab.Vehicle,
        };
    }
}
