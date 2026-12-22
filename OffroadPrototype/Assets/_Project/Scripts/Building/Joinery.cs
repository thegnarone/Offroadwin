using System.Collections.Generic;
using System.Linq;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Building
{
    /// <summary>
    /// The joints of a drawn build: where its pieces meet, how each is held (bolted, tacked, welded, broken), what is
    /// joined to the running gear, and how hard each joint is working. Pure rules, like BuildRules: no scene, no network.
    ///
    /// Joints come from the shape of the build. Wherever two pieces touch there is a joint, so they can never disagree
    /// with what you see; what each one is (tacked, welded...) is remembered from before when the build changes. New
    /// steel-to-steel joints are tacked; anything with timber or a bolt-on part is bolted.
    ///
    /// Strength: every joint carries a share of the pieces it holds, plus everything that would come away with it if
    /// it let go. In a knock that load is multiplied by how hard the knock was. The joint working hardest for its
    /// strength is the one that fails, and whatever then hangs on nothing falls off.
    /// </summary>
    public static class Joinery
    {
        /// <summary>Newtons each kind of joint holds when sound. Bolt-on parts get bigger bolts the heavier they are.</summary>
        public const float TackN = 3500f, BoltSteelN = 8000f, BoltTimberN = 5000f, WeldN = 20000f, PartBoltPerKg = 60f;
        /// <summary>How hard a knock the stress view shows (m/s2): a hard landing.</summary>
        public const float ViewKnock = 75f;
        /// <summary>Dial: 1 = normal, higher = every joint holds better.</summary>
        public static float Hold = 1f;

        static float Gap(PartPlacement a, PartPlacement b) => a.Diameter * 0.5f + b.Diameter * 0.5f + 0.03f;

        static float ToSegment(Vector3 p, Vector3 a, Vector3 b, out Vector3 on)
        {
            Vector3 ab = b - a;
            on = a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return (p - on).magnitude;
        }

        /// <summary>Which pieces touch, and where: the joints this build has by its shape (all new, kind not yet decided).</summary>
        public static List<BuildJoint> Find(Blueprint bp)
        {
            var found = new List<BuildJoint>();
            var tubes = bp.parts.Where(p => p.IsTube).ToList();
            void Add(PartPlacement a, PartPlacement b, Vector3 at)
            {
                if (a.id == b.id || found.Any(j => j.Has(a.id) && j.Has(b.id))) return;
                found.Add(new BuildJoint { a = Mathf.Min(a.id, b.id), b = Mathf.Max(a.id, b.id), at = at });
            }
            // Beams meet where an end of one touches the other.
            for (int i = 0; i < tubes.Count; i++)
                for (int k = i + 1; k < tubes.Count; k++)
                {
                    PartPlacement p = tubes[i], q = tubes[k];
                    float gap = Gap(p, q);
                    foreach (var e in new[] { p.position, p.end }) if (ToSegment(e, q.position, q.end, out _) < gap) { Add(p, q, e); goto next; }
                    foreach (var e in new[] { q.position, q.end }) if (ToSegment(e, p.position, p.end, out _) < gap) { Add(p, q, e); goto next; }
                    next:;
                }
            var axles = BuildRules.Mounted(bp, Mount.Rails).ToList();
            foreach (var x in bp.parts)
            {
                var rule = BuildRules.RuleOf(x);
                if (rule == null) continue;
                switch (rule.mount)
                {
                    case Mount.Rails:
                        // Clamped to each rail it crosses.
                        foreach (var c in BuildRules.Rails(bp, x.position.z))
                            foreach (var t in tubes) if (ToSegment(c, t.position, t.end, out _) < t.Diameter * 0.5f + 0.03f) { Add(x, t, c); break; }
                        break;
                    case Mount.Hub:
                    case Mount.OnAxle:
                        foreach (var a in axles) if (Mathf.Abs(a.position.z - x.position.z) < 0.1f) { Add(x, a, x.position); break; }
                        break;
                    case Mount.OnBeam:
                        var s = PartCatalog.Get(x.part);
                        foreach (var t in tubes)
                            if (BuildRules.RestsOn(s, t, x.position, BuildRules.Yaw(x.turn))) { ToSegment(x.position, t.position, t.end, out var on); Add(x, t, on); }
                        var deck = BuildRules.DeckUnder(bp, s, x.position);   // or bolted down to a bed or deck
                        if (deck != null) Add(x, deck, x.position);
                        break;
                }
            }
            // And whatever each part was bolted onto when it went on: that join is kept, whatever angle it's at.
            foreach (var x in bp.parts)
            {
                if (x.on <= 0 || BuildRules.RuleOf(x) == null) continue;
                var host = bp.ById(x.on);
                if (host != null) Add(x, host, x.position);
            }
            return found;
        }

        static bool Steel(PartPlacement p) => p != null && p.IsTube && !p.IsWood;

        /// <summary>A joint kind in a few plain words.</summary>
        public static string Called(JointKind k) => k switch { JointKind.Weld => "welded", JointKind.Tack => "tacked", JointKind.Bolt => "bolted", _ => "broken" };

        /// <summary>
        /// Work out the joints again after a change, keeping what each one was (welded stays welded, broken stays broken
        /// until fixed). Also marks each beam welded if any of its joints is, as cutting it out wastes metal then.
        /// </summary>
        public static void Rejoin(Blueprint bp)
        {
            if (!bp.parts.Exists(p => p.IsTube)) { bp.joints.Clear(); return; }
            var was = bp.joints;
            bool fresh = was.Count == 0;
            var now = Find(bp);
            foreach (var j in now)
            {
                var old = was.Find(o => o.a == j.a && o.b == j.b);
                PartPlacement a = bp.ById(j.a), b = bp.ById(j.b);
                bool steel = Steel(a) && Steel(b);
                if (old != null) j.kind = old.kind;
                // From a save made before joints were kept: welded pieces were welded all round.
                else if (fresh && steel && a.welded && b.welded) j.kind = JointKind.Weld;
                else j.kind = steel ? JointKind.Tack : JointKind.Bolt;
                if (!steel && j.kind == JointKind.Tack) j.kind = JointKind.Bolt;
            }
            bp.joints = now;
            // (From an old save, a welded beam with no steel to weld to stays welded: cutting it out still wastes metal.)
            foreach (var p in bp.parts) if (p.IsTube) p.welded = now.Any(j => j.Has(p.id) && j.kind == JointKind.Weld) || fresh && p.welded && !now.Any(j => j.Has(p.id) && Steel(bp.ById(j.Other(p.id))));
        }

        // ------------------------------------------------------------------ what's joined to what

        static float Kg(PartPlacement p) => p.IsTube ? p.TubeKg : PartCatalog.Get(p.part)?.massKg ?? 0f;

        /// <summary>The pieces that matter for joining: beams and bolt-on parts (not the dolly, the driveshaft or a factory frame).</summary>
        static bool Counts(PartPlacement p) => p.IsTube || BuildRules.RuleOf(p) != null;

        /// <summary>
        /// The pieces joined together (through joints that hold, leaving out `skip`) into the biggest one piece: the
        /// machine. Anything not in it is loose, even an axle sitting on its own: two axles that are each on their own
        /// don't make a machine.
        /// </summary>
        public static HashSet<int> Joined(Blueprint bp, BuildJoint skip = null)
        {
            var best = new HashSet<int>();
            var all = new HashSet<int>();
            foreach (var p in bp.parts.Where(Counts).OrderBy(p => p.IsTube ? 1 : 0).ThenBy(p => p.id))
            {
                if (all.Contains(p.id)) continue;
                var seen = new HashSet<int> { p.id };
                var todo = new Stack<int>(); todo.Push(p.id);
                while (todo.Count > 0)
                {
                    int id = todo.Pop();
                    foreach (var j in bp.joints)
                    {
                        if (j == skip || !j.Holds || !j.Has(id)) continue;
                        int o = j.Other(id);
                        if (seen.Add(o)) todo.Push(o);
                    }
                }
                all.UnionWith(seen);
                // The biggest piece wins; on a tie, the one with the running gear in it.
                bool gear = seen.Any(i => BuildRules.RuleOf(bp.ById(i))?.mount == Mount.Rails);
                bool bestGear = best.Any(i => BuildRules.RuleOf(bp.ById(i))?.mount == Mount.Rails);
                if (seen.Count > best.Count || seen.Count == best.Count && gear && !bestGear) best = seen;
            }
            return best;
        }

        /// <summary>Pieces not joined to the rest yet (or any more).</summary>
        public static List<PartPlacement> Loose(Blueprint bp)
        {
            var joined = Joined(bp);
            return bp.parts.Where(p => Counts(p) && !joined.Contains(p.id)).ToList();
        }

        /// <summary>Running gear: what may never fall off a moving machine (it'd be left with three wheels).</summary>
        static bool Gear(PartPlacement p) { var m = BuildRules.RuleOf(p)?.mount; return m == Mount.Rails || m == Mount.Hub || m == Mount.OnAxle; }

        /// <summary>Newtons this joint holds as it is now.</summary>
        public static float Strength(Blueprint bp, BuildJoint j)
        {
            PartPlacement a = bp.ById(j.a), b = bp.ById(j.b);
            if (a == null || b == null || !j.Holds) return 0f;
            float n;
            var part = !a.IsTube ? a : !b.IsTube ? b : null;
            if (part != null) n = BoltSteelN + PartBoltPerKg * Kg(part);
            else n = j.kind == JointKind.Weld ? WeldN : j.kind == JointKind.Tack ? TackN : a.IsWood || b.IsWood ? BoltTimberN : BoltSteelN;
            // Worn pieces hold less: down to half for junk.
            float worn = 0.5f + 0.5f * Mathf.Min(Cond(a), Cond(b));
            return n * worn * Mathf.Max(Hold, 0.05f);
        }

        static float Cond(PartPlacement p) => p.condition < 0f ? 0.7f : Mathf.Clamp01(p.condition);

        /// <summary>One joint's work: kilograms it holds up (times the knock gives newtons), and what would come away with it.</summary>
        public struct Load
        {
            public BuildJoint joint;
            public float kg, strength;
            /// <summary>Pieces that would fall if it let go (nothing, when something else holds them too).</summary>
            public List<int> falls;
            /// <summary>It can let go: what would fall is all beams (never the running gear or a bolt-on part).</summary>
            public bool canFail;
            /// <summary>How hard it's working, for a knock of this many m/s2: 1 = at its limit.</summary>
            public float Ratio(float knock) => strength <= 0f ? float.PositiveInfinity : kg * knock / strength;
        }

        /// <summary>Every holding joint's load: its share of the two pieces it joins, plus all that hangs from it alone.</summary>
        public static List<Load> Loads(Blueprint bp)
        {
            var list = new List<Load>();
            // How many joints each piece hangs on, and for each beam how many joints to the frame and running gear.
            var counts = new Dictionary<int, int>();
            var frameJoints = new Dictionary<int, int>();
            foreach (var j in bp.joints)
            {
                if (!j.Holds) continue;
                counts[j.a] = counts.GetValueOrDefault(j.a) + 1; counts[j.b] = counts.GetValueOrDefault(j.b) + 1;
                PartPlacement a = bp.ById(j.a), b = bp.ById(j.b);
                if (a == null || b == null) continue;
                if (a.IsTube && (b.IsTube || Gear(b))) frameJoints[j.a] = frameJoints.GetValueOrDefault(j.a) + 1;
                if (b.IsTube && (a.IsTube || Gear(a))) frameJoints[j.b] = frameJoints.GetValueOrDefault(j.b) + 1;
            }
            // What each beam carries: itself, and its share of every part bolted to it (an engine on a crossbar
            // loads the crossbar's ends). The running gear holds the frame up, so it isn't carried.
            var carried = new Dictionary<int, float>();
            foreach (var p in bp.parts) if (p.IsTube) carried[p.id] = Kg(p);
            foreach (var j in bp.joints)
            {
                if (!j.Holds) continue;
                PartPlacement a = bp.ById(j.a), b = bp.ById(j.b);
                if (a == null || b == null || a.IsTube == b.IsTube) continue;
                var tube = a.IsTube ? a : b; var part = a.IsTube ? b : a;
                if (Gear(part)) continue;
                carried[tube.id] += Kg(part) / Mathf.Max(1, counts.GetValueOrDefault(part.id));
            }
            float Share(PartPlacement p) => p.IsTube ? carried[p.id] / Mathf.Max(1, frameJoints.GetValueOrDefault(p.id))
                                          : Gear(p) ? 0f : Kg(p) / Mathf.Max(1, counts.GetValueOrDefault(p.id));
            var joined = Joined(bp);
            foreach (var j in bp.joints)
            {
                if (!j.Holds) continue;
                PartPlacement a = bp.ById(j.a), b = bp.ById(j.b);
                if (a == null || b == null) continue;
                var still = Joined(bp, j);
                var falls = joined.Where(id => !still.Contains(id)).ToList();
                // A beam to a part carries only the part; between beams, each side's share.
                float kg = a.IsTube && b.IsTube ? Share(a) + Share(b) : a.IsTube ? Share(b) : Share(a);
                foreach (var id in falls) { var p = bp.ById(id); if (p != null) kg += p.IsTube ? carried[p.id] : Kg(p); }
                bool canFail = falls.All(id => bp.ById(id)?.IsTube ?? true) && !Gear(a) && !Gear(b) && (a.IsTube || b.IsTube);
                list.Add(new Load { joint = j, kg = kg, strength = Strength(bp, j), falls = falls, canFail = canFail });
            }
            return list;
        }

        /// <summary>The joint that gives in a knock this hard, or null if they all hold.</summary>
        public static Load? Weakest(Blueprint bp, float knock)
        {
            Load? worst = null; float most = 1f;
            foreach (var l in Loads(bp))
            {
                if (!l.canFail) continue;
                float r = l.Ratio(knock);
                if (r > most) { most = r; worst = l; }
            }
            return worst;
        }

        /// <summary>
        /// A joint lets go: it's marked broken, and the beams that hung on it alone come off (returned, as they were).
        /// The build is otherwise untouched.
        /// </summary>
        public static List<PartPlacement> Break(Blueprint bp, BuildJoint j)
        {
            var mine = bp.joints.Find(x => x.a == j.a && x.b == j.b);
            if (mine == null) return new List<PartPlacement>();
            var fell = Loose(bp.WithBroken(mine)).Where(p => p.IsTube).ToList();
            foreach (var p in fell) bp.parts.Remove(p);
            bp.joints.RemoveAll(x => fell.Exists(p => x.Has(p.id)));
            foreach (var p in bp.parts) if (p.IsTube) p.welded = bp.joints.Any(x => x.Has(p.id) && x.kind == JointKind.Weld);
            return fell;
        }

        /// <summary>Joints that need the welder: tacked steel, and broken steel joints.</summary>
        public static bool Weldable(Blueprint bp, BuildJoint j)
        {
            if (j.kind != JointKind.Tack && j.kind != JointKind.Broken) return false;
            PartPlacement a = bp.ById(j.a), b = bp.ById(j.b);
            return Steel(a) && Steel(b);
        }

        /// <summary>Broken joints you can fix where you are: timber (an axe and a board), or a bolt (a wrench and a new bolt).</summary>
        public static bool FieldFix(Blueprint bp, BuildJoint j) => j.kind == JointKind.Broken && (j.was == JointKind.Bolt || Wooden(bp, j));

        /// <summary>Timber in it: mended with an axe and a board.</summary>
        public static bool Wooden(Blueprint bp, BuildJoint j) => bp.ById(j.a)?.IsWood == true || bp.ById(j.b)?.IsWood == true;

        /// <summary>Tacked steel you could bolt instead (a wrench and a bolt): stronger than a tack, weaker than a weld, and mendable anywhere.</summary>
        public static bool Boltable(Blueprint bp, BuildJoint j) => j.kind == JointKind.Tack && Steel(bp.ById(j.a)) && Steel(bp.ById(j.b));

        static Blueprint WithBroken(this Blueprint bp, BuildJoint j) { if (j.kind != JointKind.Broken) j.was = j.kind; j.kind = JointKind.Broken; return bp; }
    }
}
