using System;
using System.Collections.Generic;
using System.Linq;
using Offroad.Garage;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Building
{
    /// <summary>One thing somebody does to a build. Small, so it travels: the host does it, and everyone gets the result.</summary>
    [Serializable]
    public class BuildOp
    {
        /// <summary>
        /// Add: bolt a part on. TakeOff: take one off. Beam: tack a length of steel or timber on. Weld: weld every tacked
        /// piece for good. Move: drag the joint at part.position to part.end (every beam ending there follows). Whole: put
        /// the build back exactly as it was in `whole` (undo and redo on the drawing screen). Fix: mend broken joints that
        /// can be mended where you are (timber, bolts). Weld and Fix with `spot` do only the joints near part.position.
        /// Shift: take `part` off and put `swapTo` on in one go (the same part somewhere else or turned, or another part in its
        /// place); if the new one can't go there, nothing changes.
        /// </summary>
        public enum Kind { Add, TakeOff, Beam, Weld, Move, Whole, Fix, Bolt, Shift }
        public Kind kind;
        /// <summary>The part going on, the beam, or the one coming off (found by what and where it is, as numbering shifts).</summary>
        public PartPlacement part;
        /// <summary>The same beam (or joint) on the other side.</summary>
        public bool mirrored;
        /// <summary>You have a hoist, or a friend beside you to lift with.</summary>
        public bool help;
        /// <summary>Weld or Fix: only the joints near part.position (and its twin, mirrored), not all of them.</summary>
        public bool spot;
        /// <summary>Asked from the drawing screen, so it may be up on the lift.</summary>
        public bool board;
        /// <summary>For Whole: the build as it should be, as JSON.</summary>
        public string whole;
        /// <summary>For Shift: what goes on in place of `part` (same part id to move or turn it).</summary>
        public PartPlacement swapTo;
    }

    /// <summary>
    /// The room a build has: how far it may reach out to each side, front and back, and up. One of these per build spot,
    /// so the drawing screen, your hands and the host all agree where the edge is.
    /// </summary>
    [Serializable]
    public struct BuildLimits
    {
        public float halfWide, halfLong, top;

        /// <summary>The build stand: the hoist's beam makes room for longer machines.</summary>
        public static BuildLimits Stand(bool hoist) => new BuildLimits { halfWide = 1.5f, halfLong = hoist ? 3.25f : 2.5f, top = 2.25f };

        public bool Holds(Vector3 p) => Mathf.Abs(p.x) < halfWide + 0.01f && Mathf.Abs(p.z) < halfLong + 0.01f && p.y > 0.05f && p.y < top + 0.01f;
        public Vector3 Keep(Vector3 p) => new Vector3(Mathf.Clamp(p.x, -halfWide, halfWide), Mathf.Clamp(p.y, 0.1f, top), Mathf.Clamp(p.z, -halfLong, halfLong));
    }

    /// <summary>
    /// What fits where on a drawn machine, and what a change does to it. Nothing here knows about hands, screens or the
    /// network, so building by hand, the drawing screen and the host in co-op all go by the same rules. Everything is in
    /// the vehicle's own space: x right, y up from the ground, z forward.
    /// </summary>
    public static class BuildRules
    {
        public const float RailY = 0.5f, Grid = 0.25f, AngleStep = 15f, MinTube = 0.1f, MaxTube = 3.5f;
        /// <summary>Heavier than this takes two people, or a hoist.</summary>
        public const float OneManKg = 110f;
        /// <summary>How much of a welded beam you get back when you cut it out.</summary>
        public const float CutShare = 1f;   // cutting a weld gives all the steel back (the cost of welding is the rods)

        public static IEnumerable<PartPlacement> Own(Blueprint bp, PartKind kind) => bp.parts.Where(p => !PartIds.IsDolly(p.part) && PartCatalog.Get(p.part)?.kind == kind);
        public static bool Same(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-4f;
        /// <summary>The same piece: by its number when both have one, else by what and where it is.</summary>
        public static bool Same(PartPlacement a, PartPlacement b) => a.id > 0 && b.id > 0 ? a.id == b.id : a.part == b.part && Same(a.position, b.position) && (!a.IsTube || Same(a.end, b.end));
        public static Vector3 Mirror(Vector3 p) => new Vector3(-p.x, p.y, p.z);
        /// <summary>Whether a beam has another side to be copied to (one lying across the middle doesn't).</summary>
        public static bool HasTwin(Vector3 a, Vector3 b) => !(Same(Mirror(a), a) && Same(Mirror(b), b)) && !(Same(Mirror(a), b) && Same(Mirror(b), a));
        public static string NameOf(PartPlacement p) => p.IsTube ? $"{(p.IsWood ? "Timber" : "Steel tube")}, {p.Length:0.0} m" : PartCatalog.Get(p.part)?.name ?? p.part;

        // ------------------------------------------------------------------ what fits

        /// <summary>How this part goes on a drawn machine (see MountRules), or null if it doesn't.</summary>
        public static MountRule RuleOf(PartSpec s) => s == null || PartIds.IsDolly(s.id) || s.id == PartIds.TrailerAxle || s.id == PartIds.TrailerDeck ? null : MountRules.For(s.kind);
        public static MountRule RuleOf(PartPlacement p) => p.IsTube ? null : RuleOf(PartCatalog.Get(p.part));

        /// <summary>The things you can bolt to a drawn machine.</summary>
        public static bool Goes(PartSpec s) => RuleOf(s) != null;

        static bool OnATube(PartSpec s) => RuleOf(s)?.mount == Mount.OnBeam;

        /// <summary>The pieces on a build that go on this way (every axle, say).</summary>
        public static IEnumerable<PartPlacement> Mounted(Blueprint bp, Mount m) => bp.parts.Where(p => RuleOf(p)?.mount == m);

        /// <summary>The rails an axle here would clamp to.</summary>
        public static List<Vector3> Rails(Blueprint bp, float z)
        {
            var at = new List<Vector3>();
            foreach (var p in bp.parts)
            {
                if (!p.IsTube) continue;
                float z0 = Mathf.Min(p.position.z, p.end.z) - 0.02f, z1 = Mathf.Max(p.position.z, p.end.z) + 0.02f;
                if (z < z0 || z > z1 || Mathf.Abs(p.end.z - p.position.z) < 0.05f) continue;
                Vector3 c = Vector3.Lerp(p.position, p.end, Mathf.InverseLerp(p.position.z, p.end.z, z));
                if (c.y <= 1f && c.y >= 0.2f) at.Add(c);
            }
            return at;
        }

        /// <summary>An axle can hang here: a rail each side, or one beam down the middle (a spine) it clamps under.</summary>
        static bool BothSides(List<Vector3> rails) => rails.Exists(c => c.x < -0.15f) && rails.Exists(c => c.x > 0.15f) || rails.Exists(c => Mathf.Abs(c.x) <= 0.2f);

        public static bool AxleFits(Blueprint bp, float z, out string why, out List<Vector3> clamps)
        {
            clamps = Rails(bp, z);
            int most = MountRules.For(PartKind.Axle)?.most ?? 2;
            var axles = Mounted(bp, Mount.Rails).ToList();
            why = !BothSides(clamps) ? "An axle clamps under a beam running front to back: a rail each side, or one down the middle"
                : most > 0 && axles.Count >= most ? $"It already has {MountRules.For(PartKind.Axle)?.plain ?? "two axles"}"
                : axles.Any(a => Mathf.Abs(a.position.z - z) < 0.8f) ? "Too close to the other axle: keep them at least 0.8 m apart"
                : null;
            return why == null;
        }

        /// <summary>
        /// How wide an axle here is, and how high it hangs: it follows the frame. It reaches just past the outermost beam
        /// it clamps under (a narrow frame gets a narrow axle; a single middle beam gets a 1 m one), at that beam's height
        /// (a tall frame carries its axles higher). y is how far above or below the usual rail height it sits.
        /// </summary>
        public static void FitAxle(Blueprint bp, float z, out float y, out float track)
        {
            var clamps = Rails(bp, z);
            float reach = 0f, sumY = 0f;
            foreach (var c in clamps) { reach = Mathf.Max(reach, Mathf.Abs(c.x)); sumY += c.y; }
            track = Mathf.Clamp(2f * (reach + 0.15f), 1.0f, 1.8f);   // 0.5 m rails: the usual 1.3 m
            y = clamps.Count > 0 ? Mathf.Clamp(sumY / clamps.Count - RailY, -0.3f, 0.4f) : 0f;
            track = Mathf.Round(track / 0.05f) * 0.05f; y = Mathf.Round(y / 0.01f) * 0.01f;
        }

        /// <summary>An axle's width: fitted to its frame when it went on, or its catalogue width (a factory truck's).</summary>
        public static float Track(PartPlacement a) => PartCatalog.Get(a.part)?.axle?.single == true ? 0f : a.size > 0f ? a.size : PartCatalog.Get(a.part)?.axle?.track ?? 1.3f;

        /// <summary>Axle ends without a wheel on them.</summary>
        public static List<Vector3> FreeHubs(Blueprint bp)
        {
            var hubs = new List<Vector3>();
            var wheels = Mounted(bp, Mount.Hub).ToList();
            foreach (var a in Mounted(bp, Mount.Rails))
            {
                float half = Track(a) * 0.5f;
                bool single = PartCatalog.Get(a.part)?.axle?.single ?? false;
                foreach (float s in single ? new[] { 0f } : new[] { -1f, 1f })
                {
                    var hub = new Vector3(a.position.x + s * half, a.position.y, a.position.z);
                    if (!wheels.Any(w => (w.position - hub).sqrMagnitude < 0.01f)) hubs.Add(hub);
                }
            }
            return hubs;
        }


        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        /// <summary>Whether this part can go exactly here.</summary>
        public static bool Fits(Blueprint bp, string partId, Vector3 at, bool help, out string why) => Fits(bp, partId, at, 0, help, out why);

        /// <summary>The same, turned this many quarter turns about the vertical (only parts that bolt to a beam turn).</summary>
        public static bool Fits(Blueprint bp, string partId, Vector3 at, float yaw, bool help, out string why)
        {
            var s = PartCatalog.Get(partId);
            var rule = RuleOf(s);
            why = null;
            if (rule == null) { why = "That doesn't go on this"; return false; }
            if (s.massKg > OneManKg && !help) { why = $"{s.massKg:0} kg: that takes two people, or a hoist"; return false; }
            int have = Own(bp, s.kind).Count();
            switch (rule.mount)
            {
                case Mount.Rails: return AxleFits(bp, at.z, out why, out _);
                case Mount.Hub:
                    if (!FreeHubs(bp).Any(h => (h - at).sqrMagnitude < 0.04f)) why = $"{Cap(rule.called)} go on axle ends";
                    break;
                case Mount.OnAxle:
                    if (!Mounted(bp, Mount.Rails).Any(a => Mathf.Abs(a.position.z - at.z) < 0.05f)) why = $"{Cap(rule.called)} go on an axle";
                    else if (Own(bp, s.kind).Any(x => Mathf.Abs(x.position.z - at.z) < 0.3f)) why = $"That axle has {rule.called} already";
                    break;
                case Mount.OnBeam:
                    if (rule.most > 0 && have >= rule.most) why = $"It has {rule.plain} already";
                    else if (!bp.parts.Any(p => p.IsTube && Rests(s, p, at, yaw)) && DeckUnder(bp, s, at) == null) why = "It bolts onto a beam, or a bed or deck";
                    else if (Clash(bp, s, at, yaw) is PartSpec hit) why = $"There's no room: the {hit.name.ToLowerInvariant()} is in the way";
                    break;
            }
            if (why == null && rule.mount != Mount.OnBeam && rule.most > 0 && have >= rule.most) why = $"It has {rule.plain} already";
            return why == null;
        }

        /// <summary>Kinds that take up room on the frame: two of them can't be in the same space.</summary>
        static bool Bulky(PartKind k) => k == PartKind.Seat || k == PartKind.Engine || k == PartKind.Tank || k == PartKind.Winch || k == PartKind.Tool || k == PartKind.Hook;

        static Bounds BoxOf(PartSpec s, Vector3 at, Quaternion turn)
        {
            Vector3 h = s.massSize * 0.5f, e = Vector3.zero;
            for (int i = 0; i < 8; i++) { var c = turn * new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z); e = Vector3.Max(e, new Vector3(Mathf.Abs(c.x), Mathf.Abs(c.y), Mathf.Abs(c.z))); }
            return new Bounds(at + turn * s.massCenter, e * 2f);
        }

        /// <summary>The part already on that a new one at `at` would sit inside, or null. The one hard "no" besides nothing to hold it.</summary>
        public static PartSpec Clash(Blueprint bp, PartSpec s, Vector3 at, float yaw)
        {
            if (s == null || !Bulky(s.kind)) return null;
            var mine = BoxOf(s, at, Quaternion.Euler(0f, yaw, 0f));
            mine.Expand(-0.12f);   // touching, or a few cm of rough size, is fine: only real overlap counts
            foreach (var p in bp.parts)
            {
                if (p.IsTube) continue;
                var o = PartCatalog.Get(p.part);
                if (o == null || !Bulky(o.kind)) continue;
                if (mine.Intersects(BoxOf(o, p.position, Quaternion.Euler(p.turn)))) return o;
            }
            return null;
        }

        /// <summary>
        /// The bed or deck this part would stand on at `at` (its foot on the deck's top, inside its outline), or null.
        /// Anything that bolts to a beam can bolt to a deck instead: a seat on a flat bed, a tank on a trailer deck.
        /// </summary>
        public static PartPlacement DeckUnder(Blueprint bp, PartSpec s, Vector3 at)
        {
            if (s == null || s.kind == PartKind.Plate) return null;
            foreach (var p in bp.parts)
            {
                if (p.IsTube || !DeckTop(p, out float top, out Vector3 half, out Quaternion turn)) continue;
                Vector3 local = Quaternion.Inverse(turn) * (at - p.position);
                if (Mathf.Abs(at.y - top) < 0.06f && Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.z) return p;
            }
            return null;
        }

        /// <summary>A bed or deck's flat top: its height and half its size (in its own turn).</summary>
        public static bool DeckTop(PartPlacement p, out float top, out Vector3 half, out Quaternion turn)
        {
            top = 0f; half = default; turn = Quaternion.Euler(0f, Yaw(p.turn), 0f);
            var s = PartCatalog.Get(p.part);
            if (s == null || s.kind != PartKind.Plate) return false;
            top = p.position.y + s.massCenter.y + s.massSize.y * 0.5f;
            half = new Vector3(s.massSize.x * 0.5f, 0f, s.massSize.z * 0.5f);
            return true;
        }

        static float ToSegment(Vector3 p, Vector3 a, Vector3 b, out Vector3 on)
        {
            Vector3 ab = b - a;
            on = a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return (p - on).magnitude;
        }

        /// <summary>A part whose foot is here rests on this beam.</summary>
        static bool SitsOn(PartPlacement beam, Vector3 at) => ToSegment(at, beam.position, beam.end, out _) < beam.Diameter * 0.5f + 0.09f;

        /// <summary>
        /// A part of this kind put here rests on this beam: its foot is on it, or (for something wide, like a bed lying
        /// across two rails) the beam runs under it just below its foot.
        /// </summary>
        public static bool RestsOn(PartSpec s, PartPlacement beam, Vector3 at, float yaw = 0f) => Rests(s, beam, at, yaw);

        /// <summary>How far a placed part is turned about the vertical, in degrees.</summary>
        public static float Yaw(Vector3 turn) => turn.y;
        static bool Rests(PartSpec s, PartPlacement beam, Vector3 at, float yaw = 0f)
        {
            if (SitsOn(beam, at)) return true;
            if (s == null) return false;
            // Its footprint, turned with it (any angle): a beam point counts if it's under the part's own outline.
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f), back = Quaternion.Inverse(turn);
            float hx = Mathf.Abs(s.massSize.x) * 0.5f + 0.03f, hz = Mathf.Abs(s.massSize.z) * 0.5f + 0.03f;
            Vector3 c = at + turn * new Vector3(s.massCenter.x, 0f, s.massCenter.z);
            int n = Mathf.Clamp(Mathf.CeilToInt(beam.Length / 0.05f), 2, 80);
            for (int i = 0; i <= n; i++)
            {
                Vector3 q = Vector3.Lerp(beam.position, beam.end, i / (float)n);
                Vector3 local = back * new Vector3(q.x - c.x, 0f, q.z - c.z);
                if (Mathf.Abs(local.x) <= hx && Mathf.Abs(local.z) <= hz && Mathf.Abs(q.y + beam.Diameter * 0.5f - at.y) < 0.09f) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ where you're pointing

        static float Off(Ray r, Vector3 p) => Vector3.Dot(p - r.origin, r.direction) < 0f ? float.MaxValue : Vector3.Cross(r.direction, p - r.origin).magnitude;

        /// <summary>The closest point of a beam to where you look, and how far off that is.</summary>
        static float Along(Ray r, Vector3 a, Vector3 b, out Vector3 at)
        {
            at = a; float best = float.MaxValue; int bi = 0;
            int n = Mathf.Clamp(Mathf.CeilToInt((b - a).magnitude / 0.05f), 2, 80);
            for (int i = 0; i <= n; i++) { Vector3 q = Vector3.Lerp(a, b, i / (float)n); float d = Off(r, q); if (d < best) { best = d; at = q; bi = i; } }
            if (Fine)
            {
                // Narrow it down between the samples either side: exactly where you look, not the nearest 5 cm.
                float lo = Mathf.Max(0, bi - 1) / (float)n, hi = Mathf.Min(n, bi + 1) / (float)n;
                for (int k = 0; k < 24; k++)
                {
                    float m1 = Mathf.Lerp(lo, hi, 1f / 3f), m2 = Mathf.Lerp(lo, hi, 2f / 3f);
                    if (Off(r, Vector3.Lerp(a, b, m1)) < Off(r, Vector3.Lerp(a, b, m2))) hi = m2; else lo = m1;
                }
                Vector3 q = Vector3.Lerp(a, b, (lo + hi) * 0.5f); float d = Off(r, q);
                if (d <= best) { best = d; at = q; }
            }
            return best;
        }

        /// <summary>Set while you hold Shift on the build: parts and beams go exactly where you aim, no grid, no steps.</summary>
        public static bool Fine;
        static float Snap(float v, float step) => Fine ? v : Mathf.Round(v / step) * step;

        /// <summary>
        /// The place this part would go for somebody looking along `look`. False if they aren't looking at anywhere for it;
        /// true with a reason if they are but it won't go.
        /// </summary>
        public static bool Spot(Blueprint bp, string partId, Ray look, bool help, out Vector3 at, out string why) => Spot(bp, partId, look, 0, help, out at, out why);
        public static bool Spot(Blueprint bp, string partId, Ray look, float yaw, bool help, out Vector3 at, out string why) => Spot(bp, partId, look, yaw, help, out at, out _, out why);

        /// <summary>
        /// The same, and which way the part stands: `up` is its foot-to-top direction. Up on top of a beam, as before; but
        /// hung underneath when you look at a beam from below, and standing out sideways from an upright post.
        /// </summary>
        public static bool Spot(Blueprint bp, string partId, Ray look, float yaw, bool help, out Vector3 at, out Vector3 up, out string why)
        {
            at = default; why = null; up = Vector3.up;
            var s = PartCatalog.Get(partId);
            var rule = RuleOf(s);
            if (rule == null) return false;
            float best = float.MaxValue;
            if (rule.mount == Mount.Hub)
            {
                foreach (var h in FreeHubs(bp)) { float d = Off(look, h + Vector3.up * 0.3f); if (d < 0.6f && d < best) { best = d; at = h; } }
                if (best == float.MaxValue) return false;
            }
            else if (rule.mount == Mount.OnAxle)
            {
                foreach (var a in Mounted(bp, Mount.Rails)) { float d = Along(look, a.position + new Vector3(-0.6f, 0.3f, 0f), a.position + new Vector3(0.6f, 0.3f, 0f), out _); if (d < 0.5f && d < best) { best = d; at = new Vector3(0f, 0f, a.position.z); } }
                if (best == float.MaxValue) return false;
            }
            else
            {
                float lift = 0f; PartPlacement beam = null;
                foreach (var p in bp.parts)
                {
                    if (!p.IsTube) continue;
                    float d = Along(look, p.position, p.end, out var q);
                    if (d < 0.45f && d < best) { best = d; at = q; lift = p.Diameter * 0.5f; beam = p; }
                }
                // Or straight onto a bed or deck you look at, if that's nearer than the beam.
                bool onDeck = false;
                if (rule.mount == Mount.OnBeam && s.kind != PartKind.Plate)
                    foreach (var p in bp.parts)
                    {
                        if (p.IsTube || !DeckTop(p, out float top, out Vector3 half, out Quaternion turn) || Mathf.Abs(look.direction.y) < 0.05f) continue;
                        float t = (top - look.origin.y) / look.direction.y;
                        if (t <= 0f) continue;
                        Vector3 h = look.origin + look.direction * t;
                        Vector3 local = Quaternion.Inverse(turn) * (h - p.position);
                        if (Mathf.Abs(local.x) > half.x || Mathf.Abs(local.z) > half.z) continue;
                        float beamT = best < float.MaxValue ? Vector3.Dot(at - look.origin, look.direction) : float.MaxValue;
                        if (t < beamT || best > 0.15f) { best = 0f; at = new Vector3(Snap(h.x, 0.05f), top, Snap(h.z, 0.05f)); onDeck = true; lift = 0f; beam = null; }
                    }
                if (best == float.MaxValue) return false;
                if (rule.mount == Mount.Rails)
                {
                    float z = Snap(at.z, 0.05f);
                    foreach (var p in bp.parts) if (p.IsTube) foreach (float e in new[] { p.position.z, p.end.z }) if (Mathf.Abs(e - at.z) < 0.08f) z = e;
                    at = new Vector3(0f, 0f, z);
                }
                else
                {
                    at.y += lift;
                    if (onDeck) { Fits(bp, partId, at, yaw, help, out why); return true; }
                    if (rule.mount == Mount.OnBeam && beam != null && Lean(beam, at - Vector3.up * lift, look, out up))
                    {
                        at = at - Vector3.up * lift + up * lift;
                        Fits(bp, partId, at, yaw, help, out why);
                        return true;
                    }
                    if (!Fine && Mathf.Abs(at.x) < 0.15f) at.x = 0f;   // the middle pulls
                    at.z = Snap(at.z, 0.05f);
                }
            }
            Fits(bp, partId, at, yaw, help, out why);
            return true;
        }

        /// <summary>
        /// Which way a part bolted to this beam at `on` (a point on its middle line) stands, if not upright on top: out
        /// sideways from an upright post, towards you; or hung underneath, when you look at the beam from below it.
        /// </summary>
        static bool Lean(PartPlacement beam, Vector3 on, Ray look, out Vector3 up)
        {
            up = Vector3.up;
            Vector3 along = (beam.end - beam.position).normalized;
            Vector3 toYou = Vector3.ProjectOnPlane(look.origin - on, along);
            if (toYou.sqrMagnitude < 1e-4f) return false;
            toYou.Normalize();
            if (Mathf.Abs(along.y) > 0.7f)
            {
                // An upright post: the part stands out from the side you're on (square to the build unless Shift is held).
                Vector3 flat = new Vector3(toYou.x, 0f, toYou.z);
                if (flat.sqrMagnitude < 1e-4f) return false;
                flat.Normalize();
                if (!Fine) flat = Mathf.Abs(flat.x) > Mathf.Abs(flat.z) ? new Vector3(Mathf.Sign(flat.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(flat.z));
                up = Vector3.ProjectOnPlane(flat, along).normalized;
                return true;
            }
            if (toYou.y < -0.5f) { up = Vector3.down; return true; }   // under it
            return false;
        }

        /// <summary>The turn (degrees, as PartPlacement.turn) that stands a part along `up`, turned `yaw` about it.</summary>
        public static Vector3 TurnFor(Vector3 up, float yaw) => (up - Vector3.up).sqrMagnitude < 1e-6f ? new Vector3(0f, yaw, 0f) : (Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, yaw, 0f)).eulerAngles;

        /// <summary>
        /// Every place this part could go on the build right now (as many as `most`): what lights up while you hold it.
        /// On top of the beams every 25 cm, on beds and decks, on free axle ends, at the beam ends an axle can clamp to.
        /// </summary>
        public static List<Vector3> Spots(Blueprint bp, string partId, float yaw, bool help, int most = 60)
        {
            var list = new List<Vector3>();
            var s = PartCatalog.Get(partId);
            var rule = RuleOf(s);
            if (rule == null) return list;
            void Try(Vector3 at) { if (list.Count < most && !list.Exists(o => (o - at).sqrMagnitude < 0.01f) && Fits(bp, partId, at, yaw, help, out _)) list.Add(at); }
            switch (rule.mount)
            {
                case Mount.Hub: foreach (var h in FreeHubs(bp)) Try(h); break;
                case Mount.OnAxle: foreach (var a in Mounted(bp, Mount.Rails)) Try(new Vector3(0f, 0f, a.position.z)); break;
                case Mount.Rails:
                    foreach (var p in bp.parts)
                        if (p.IsTube) foreach (float z in new[] { p.position.z, p.end.z }) { FitAxle(bp, z, out float y, out _); Try(new Vector3(0f, y, z)); }
                    break;
                case Mount.OnBeam:
                    foreach (var p in bp.parts)
                    {
                        if (p.IsTube)
                        {
                            Vector3 along = p.end - p.position;
                            if (Mathf.Abs(along.normalized.y) > 0.7f) continue;   // (posts: look at one to see)
                            int n = Mathf.Max(1, Mathf.RoundToInt(along.magnitude / 0.25f));
                            for (int i = 0; i <= n; i++) Try(Vector3.Lerp(p.position, p.end, i / (float)n) + Vector3.up * p.Diameter * 0.5f);
                        }
                        else if (s.kind != PartKind.Plate && DeckTop(p, out float top, out _, out _)) Try(new Vector3(p.position.x, top, p.position.z));
                    }
                    break;
            }
            return list;
        }

        /// <summary>The piece a part put here is bolted onto: the beam its foot is on, the bed under it, or the axle a wheel is on.</summary>
        public static PartPlacement HostOf(Blueprint bp, PartPlacement x)
        {
            var s = PartCatalog.Get(x.part);
            var rule = RuleOf(s);
            if (rule == null) return null;
            switch (rule.mount)
            {
                case Mount.Hub:
                case Mount.OnAxle:
                    return Mounted(bp, Mount.Rails).Where(a => Mathf.Abs(a.position.z - x.position.z) < 0.1f).OrderBy(a => Mathf.Abs(a.position.z - x.position.z)).FirstOrDefault();
                case Mount.OnBeam:
                    var deck = DeckUnder(bp, s, x.position);
                    if (deck != null) return deck;
                    PartPlacement best = null; float bd = float.MaxValue;
                    foreach (var p in bp.parts)
                    {
                        if (!p.IsTube || !Rests(s, p, x.position, Yaw(x.turn))) continue;
                        float d = ToSegment(x.position, p.position, p.end, out _);
                        if (d < bd) { bd = d; best = p; }
                    }
                    return best;
            }
            return null;
        }

        /// <summary>The bolted-on thing you're looking at, or null.</summary>
        public static PartPlacement Pointed(Blueprint bp, Ray look)
        {
            PartPlacement best = null; float score = 1f;
            foreach (var p in bp.parts)
            {
                if (PartIds.IsDolly(p.part)) continue;
                float d;
                if (p.IsTube) d = Along(look, p.position, p.end, out _) / 0.12f;
                else
                {
                    var s = PartCatalog.Get(p.part);
                    if (s == null || s.kind == PartKind.Driveshaft) continue;
                    var m = RuleOf(s)?.mount;
                    Vector3 c = p.position + (m == Mount.Hub || m == Mount.Rails || m == Mount.OnAxle ? Vector3.up * 0.3f : s.massCenter);
                    d = Off(look, c) / 0.28f;
                }
                if (d < score) { score = d; best = p; }
            }
            return best;
        }

        // ------------------------------------------------------------------ beams

        /// <summary>The ends and middles of the beams there are, which new ones jump to.</summary>
        public static IEnumerable<Vector3> Joints(Blueprint bp)
        {
            foreach (var p in bp.parts) if (p.IsTube) { yield return p.position; yield return p.end; yield return (p.position + p.end) * 0.5f; }
        }


        /// <summary>
        /// Where a beam would start or end for somebody looking along `look`: on a joint if one is near, else on a beam,
        /// else in the air. With a start, the end is measured in whichever flat or upright plane you look at most squarely,
        /// and turns in steps of 15 degrees.
        /// </summary>
        public static bool BeamPoint(Blueprint bp, Ray look, Vector3? start, BuildLimits lim, out Vector3 at) => BeamPoint(bp, look, start, lim, 0f, out at);

        /// <summary>The same, with the jig's flat grid (where a beam starts in open air) raised this far above rail height.</summary>
        public static bool BeamPoint(Blueprint bp, Ray look, Vector3? start, BuildLimits lim, float raise, out Vector3 at)
        {
            at = default;
            float best = 0.13f; bool found = false;
            foreach (var j in Joints(bp))
            {
                if (start.HasValue && Same(j, start.Value)) continue;
                float d = Off(look, j);
                if (d < best) { best = d; at = j; found = true; }
            }
            if (found) return true;
            best = 0.08f;
            foreach (var p in bp.parts)
            {
                if (!p.IsTube) continue;
                if (start.HasValue && ToSegment(start.Value, p.position, p.end, out _) < 0.02f) continue;   // not back along the one it starts on
                float d = Along(look, p.position, p.end, out var q);
                if (d >= best) continue;
                best = d; found = true;
                float len = p.Length, t = Snap((q - p.position).magnitude, 0.05f);
                at = Vector3.Lerp(p.position, p.end, t / Mathf.Max(len, 0.01f));
            }
            if (found) return true;
            if (!start.HasValue)
            {
                // On the jig: a flat grid at rail height.
                float level = Mathf.Clamp(RailY + raise, RailY, lim.top);
                if (!OnPlane(look, Vector3.up * level, Vector3.up, out var flat)) return false;
                if (Mathf.Abs(flat.x) > lim.halfWide + 0.2f || Mathf.Abs(flat.z) > lim.halfLong + 0.2f) return false;
                at = lim.Keep(new Vector3(Snap(flat.x, Grid), level, Snap(flat.z, Grid)));
                return true;
            }
            Vector3 a = start.Value, dir = look.direction;
            // A little in favour of flat: most of a frame is.
            float fx = Mathf.Abs(dir.x), fy = Mathf.Abs(dir.y) * 1.5f, fz = Mathf.Abs(dir.z);
            Vector3 n = fy >= fx && fy >= fz ? Vector3.up : fx >= fz ? Vector3.right : Vector3.forward;
            if (!OnPlane(look, a, n, out var raw) || (raw - a).magnitude > MaxTube + 1.5f) return false;
            Vector3 u = n == Vector3.right ? Vector3.forward : Vector3.right, v = n == Vector3.up ? Vector3.forward : Vector3.up;
            float x = Vector3.Dot(raw - a, u), y = Vector3.Dot(raw - a, v), run = Mathf.Sqrt(x * x + y * y);
            if (run < 0.05f) return false;
            float ang = Snap(Mathf.Atan2(y, x) * Mathf.Rad2Deg, AngleStep) * Mathf.Deg2Rad;
            run = Mathf.Clamp(Snap(run, 0.05f), MinTube, MaxTube);
            at = lim.Keep(a + (u * Mathf.Cos(ang) + v * Mathf.Sin(ang)) * run);
            return true;
        }

        static bool OnPlane(Ray r, Vector3 point, Vector3 normal, out Vector3 at)
        {
            float d = Vector3.Dot(r.direction, normal);
            at = default;
            if (Mathf.Abs(d) < 1e-3f) return false;
            float t = Vector3.Dot(point - r.origin, normal) / d;
            if (t <= 0f) return false;
            at = r.origin + r.direction * t;
            return true;
        }

        /// <summary>Why this beam can't go on, or null. (What it costs is up to whoever is holding it.)</summary>
        public static string WhyNotBeam(Blueprint bp, Vector3 a, Vector3 b, BuildLimits lim)
        {
            float len = (b - a).magnitude;
            foreach (var p in new[] { a, b }) if (!lim.Holds(p)) return "That is off the stand";
            if (len < MinTube - 0.001f) return "Too short";
            if (len > MaxTube + 0.001f) return $"Too long: {MaxTube:0.0} m at most in one piece";
            return bp.parts.Any(p => p.IsTube && (Same(p.position, a) && Same(p.end, b) || Same(p.position, b) && Same(p.end, a))) ? "There's one there already" : null;
        }

        /// <summary>What a beam weighs, and so costs, with its twin if it has one.</summary>
        public static float BeamKg(Vector3 a, Vector3 b, float size, bool mirrored) => (b - a).magnitude * TubeSizes.KgPerMetre(size) * (mirrored && HasTwin(a, b) ? 2f : 1f);

        // ------------------------------------------------------------------ stretching

        /// <summary>
        /// The beams as they'd be with the joint at `from` dragged to `to`: every beam ending there follows, and with
        /// `mirrored` the twin joint on the other side moves to match. (index into bp.parts, new start, new end.)
        /// </summary>
        public static List<(int index, Vector3 a, Vector3 b)> Stretched(Blueprint bp, Vector3 from, Vector3 to, bool mirrored)
        {
            var moved = new List<(int, Vector3, Vector3)>();
            bool twin = mirrored && !Same(Mirror(from), from);
            for (int i = 0; i < bp.parts.Count; i++)
            {
                var p = bp.parts[i];
                if (!p.IsTube) continue;
                Vector3 a = p.position, b = p.end;
                bool hit = false;
                if (Same(a, from)) { a = to; hit = true; } else if (twin && Same(a, Mirror(from))) { a = Mirror(to); hit = true; }
                if (Same(b, from)) { b = to; hit = true; } else if (twin && Same(b, Mirror(from))) { b = Mirror(to); hit = true; }
                if (hit) moved.Add((i, a, b));
            }
            return moved;
        }

        /// <summary>Why that joint can't go there, or null. Also what the stretch costs in steel and timber (negative: you get some back).</summary>
        public static string WhyNotMove(Blueprint bp, Vector3 from, Vector3 to, bool mirrored, BuildLimits lim, out float steelKg, out float timberKg)
        {
            steelKg = 0f; timberKg = 0f;
            if (Same(from, to)) return "";
            var moved = Stretched(bp, from, to, mirrored);
            if (moved.Count == 0) return "No beam ends there";
            foreach (var (i, a, b) in moved)
            {
                var p = bp.parts[i];
                float len = (b - a).magnitude;
                if (!lim.Holds(a) || !lim.Holds(b)) return "That is off the stand";
                if (len < MinTube - 0.001f) return "Too short: a beam needs at least 10 cm";
                if (len > MaxTube + 0.001f) return $"Too long: {MaxTube:0.0} m at most in one piece";
                float kg = (len - p.Length) * TubeSizes.KgPerMetre(p.Diameter, p.IsWood);
                if (p.IsWood) timberKg += kg; else steelKg += kg;
            }
            return null;
        }

        // ------------------------------------------------------------------ taking apart

        /// <summary>What has to come off first, or null.</summary>
        public static string HeldBy(Blueprint bp, PartPlacement p)
        {
            var rule = RuleOf(p);
            if (rule != null)
            {
                // What it carries sits on the same axle line (wheels and springs on an axle).
                foreach (var k in rule.carries)
                    if (Own(bp, k).Any(x => Mathf.Abs(x.position.z - p.position.z) < 0.1f)) return $"Its {MountRules.For(k)?.called ?? "parts"} come off first";
                return null;
            }
            if (!p.IsTube) return null;
            var rest = new Blueprint { parts = bp.parts.Where(x => !Same(x, p)).ToList() };
            foreach (var a in Mounted(bp, Mount.Rails)) if (BothSides(Rails(bp, a.position.z)) && !BothSides(Rails(rest, a.position.z))) return "An axle hangs on this one";
            foreach (var x in rest.parts)
            {
                var xs = PartCatalog.Get(x.part);
                if (x.IsTube || !OnATube(xs) || !Rests(xs, p, x.position, Yaw(x.turn))) continue;
                if (!rest.parts.Any(t => t.IsTube && Rests(xs, t, x.position, Yaw(x.turn)))) return $"The {xs.name.ToLowerInvariant()} sits on this one";
            }
            return null;
        }

        /// <summary>Joints the welder can do: steel only tacked, or broken.</summary>
        public static int Tacked(Blueprint bp) => bp.joints.Count(j => Joinery.Weldable(bp, j));
        static bool Counts(PartPlacement p) => !PartIds.IsDolly(p.part) && p.part != PartIds.Driveshaft;

        /// <summary>The joints a spot op means: those near its point (and the twin point, mirrored), or all of them.</summary>
        static IEnumerable<BuildJoint> Meant(Blueprint bp, BuildOp op) => !op.spot ? bp.joints : bp.joints.Where(j =>
            (j.at - op.part.position).sqrMagnitude < 0.35f * 0.35f || op.mirrored && (j.at - Mirror(op.part.position)).sqrMagnitude < 0.35f * 0.35f);

        // ------------------------------------------------------------------ doing it

        /// <summary>
        /// Keep a build sensible after any change: the dolly goes once its own wheels are all on (and comes back if they
        /// come off), and a driveshaft runs from the engine whenever there is one. Returns what to say about it, if anything.
        /// </summary>
        public static string Tidy(Blueprint bp)
        {
            string say = null;
            bp.Stamp();
            Joinery.Rejoin(bp);
            bool complete = VehicleFactory.OwnGearComplete(bp), dolly = VehicleFactory.HasDolly(bp);
            // Off the dolly once its own wheels are on, and every piece is joined to the rest (the jig holds up the others).
            if (complete && dolly && Joinery.Loose(bp).Count == 0) { bp.parts.RemoveAll(p => PartIds.IsDolly(p.part)); say = "Off the dolly: it stands on its own wheels now"; }
            else if (!complete && !dolly) foreach (var p in Blueprints.Stand().parts) if (PartIds.IsDolly(p.part)) bp.parts.Add(p);
            bool engine = Own(bp, PartKind.Engine).Any(), shaft = bp.parts.Any(p => p.part == PartIds.Driveshaft);
            if (engine && !shaft) bp.parts.Add(new PartPlacement(PartIds.Driveshaft, Vector3.zero, 1f));
            if (!engine && shaft) bp.parts.RemoveAll(p => p.part == PartIds.Driveshaft);
            var purpose = Offroad.Building.BuildGuide.Purpose(bp);
            bool named = !string.IsNullOrEmpty(bp.displayName) && bp.displayName != "Build stand" && bp.displayName != "Buggy" && bp.displayName != "Trailer" && bp.displayName != "Machine";
            bp.displayName = named ? bp.displayName : purpose == Offroad.Building.BuildPurpose.Trailer && VehicleFactory.OwnGearComplete(bp) ? "Trailer" : purpose == Offroad.Building.BuildPurpose.Machine && engine ? "Machine" : engine && VehicleFactory.OwnGearComplete(bp) ? "Buggy" : "Build stand";
            return say;
        }

        /// <summary>Bolt one part on where the rules put it (an axle takes the frame's width, a wheel the nearest free hub).</summary>
        static bool Put(Blueprint bp, PartPlacement p, bool help, out string why)
        {
            if (!Fits(bp, p.part, p.position, Yaw(p.turn), help, out why)) return false;
            var put = new PartPlacement(p.part, p.position, p.condition) { turn = p.turn };
            var rule = RuleOf(PartCatalog.Get(p.part));
            // An axle takes the frame's width and height; a wheel goes exactly on the axle end it was put near.
            if (rule?.mount == Mount.Rails && !PartIds.IsDolly(p.part)) { FitAxle(bp, p.position.z, out float ay, out float track); put.position = new Vector3(0f, ay, p.position.z); put.size = PartCatalog.Get(p.part)?.axle?.single == true ? 0f : track; }
            if (rule?.mount == Mount.Hub) { var hubs = FreeHubs(bp); if (hubs.Count > 0) put.position = hubs.OrderBy(h => (h - p.position).sqrMagnitude).First(); }
            if (rule?.mount != Mount.Rails) { var host = HostOf(bp, put); if (host != null && host.id > 0) put.on = host.id; }
            bp.parts.Add(put);
            return true;
        }

        /// <summary>Make the change. False, and nothing changed, if it can't be (somebody else got there first, say).</summary>
        /// <param name="lim">The room this build has where it stands.</param>
        /// <param name="off">For taking off: the piece as it was, with its wear.</param>
        public static bool Do(Blueprint bp, BuildOp op, BuildLimits lim, out string why, out PartPlacement off)
        {
            why = null; off = null;
            var p = op.part;
            switch (op.kind)
            {
                case BuildOp.Kind.Add:
                    if (!Put(bp, p, op.help, out why)) return false;
                    break;
                case BuildOp.Kind.Shift:
                {
                    var to = op.swapTo;
                    if (to == null || string.IsNullOrEmpty(to.part)) { why = "Nothing to put there"; return false; }
                    var was = bp.parts.Find(x => Same(x, p));
                    if (was == null) { why = "It's gone already"; return false; }
                    why = HeldBy(bp, was);
                    if (why != null) return false;
                    int at = bp.parts.IndexOf(was);
                    bp.parts.RemoveAt(at);
                    var put = new PartPlacement(to.part, to.position, to.part == was.part ? was.condition : to.condition) { turn = to.turn };
                    if (!Put(bp, put, op.help, out why)) { bp.parts.Insert(at, was); return false; }
                    off = was;
                    break;
                }
                case BuildOp.Kind.Beam:
                {
                    why = WhyNotBeam(bp, p.position, p.end, lim);
                    bool twin = op.mirrored && HasTwin(p.position, p.end);
                    if (why == null && twin) why = WhyNotBeam(bp, Mirror(p.position), Mirror(p.end), lim);
                    if (why != null) return false;
                    string stuff = string.IsNullOrEmpty(p.material) ? (TubeSizes.IsWood(p.Diameter) ? TubeSizes.Timber : TubeSizes.Steel) : p.material;
                    bp.parts.Add(new PartPlacement(PartIds.Tube, p.position, 1f) { end = p.end, size = p.size, material = stuff });
                    if (twin) bp.parts.Add(new PartPlacement(PartIds.Tube, Mirror(p.position), 1f) { end = Mirror(p.end), size = p.size, material = stuff });
                    break;
                }
                case BuildOp.Kind.TakeOff:
                    off = bp.parts.Find(x => Same(x, p));
                    if (off == null) { why = "It's gone already"; return false; }
                    why = HeldBy(bp, off);
                    if (why != null) { off = null; return false; }
                    bp.parts.Remove(off);
                    break;
                case BuildOp.Kind.Weld:
                {
                    var those = Meant(bp, op).Where(j => Joinery.Weldable(bp, j)).ToList();
                    if (those.Count == 0) { why = op.spot ? "No steel joint to weld there" : "Nothing to weld"; return false; }
                    foreach (var j in those) j.kind = JointKind.Weld;
                    break;
                }
                case BuildOp.Kind.Fix:
                {
                    var those = Meant(bp, op).Where(j => Joinery.FieldFix(bp, j)).ToList();
                    if (those.Count == 0) { why = Meant(bp, op).Any(j => j.kind == JointKind.Broken) ? "That one needs the welder: back to the shop" : "Nothing's broken"; return false; }
                    foreach (var j in those) j.kind = JointKind.Bolt;   // timber: a board nailed over it; steel: a new bolt
                    break;
                }
                case BuildOp.Kind.Bolt:
                {
                    var those = Meant(bp, op).Where(j => Joinery.Boltable(bp, j)).ToList();
                    if (those.Count == 0) { why = "No tacked steel joint there to bolt"; return false; }
                    foreach (var j in those) j.kind = JointKind.Bolt;
                    break;
                }
                case BuildOp.Kind.Move:
                {
                    why = WhyNotMove(bp, p.position, p.end, op.mirrored, lim, out _, out _);
                    if (why != null) { if (why == "") why = "It's there already"; return false; }
                    foreach (var (i, a, b) in Stretched(bp, p.position, p.end, op.mirrored)) { bp.parts[i].position = a; bp.parts[i].end = b; }
                    break;
                }
                case BuildOp.Kind.Whole:
                {
                    Blueprint was = null;
                    if (!string.IsNullOrEmpty(op.whole)) try { was = Blueprint.FromJson(op.whole); } catch (ArgumentException) { }
                    if (was == null || was.parts == null) { why = "That isn't a build"; return false; }
                    bp.parts = was.parts;
                    bp.displayName = was.displayName;
                    bp.joints = was.joints;
                    bp.nextId = Mathf.Max(bp.nextId, was.nextId);   // numbers are never reused while the build lives
                    break;
                }
            }
            Tidy(bp);
            return true;
        }
    }
}
