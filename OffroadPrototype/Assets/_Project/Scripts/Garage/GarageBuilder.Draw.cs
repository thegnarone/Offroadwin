using System.Collections.Generic;
using System.Linq;
using Offroad.Audio;
using Offroad.Building;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// Draw-to-build on the garage stand. You draw the frame with steel tube on a grid (top view for the floor,
    /// side view to go up), then snap the running gear onto it: axles clamp where they cross the rails, wheels go
    /// on the axle ends, a seat and an engine bolt onto any tube. Everything you place is a real part on the real
    /// machine, so what you see on the stand is what drives off it.
    ///
    /// Helpers keep it easy: tube ends and middles glow as snap spots, angles snap to 15 degrees, the grid to
    /// 25 cm, and mirror (on by default) draws the other side for you. Ctrl turns snapping off for fine work.
    /// </summary>
    public partial class GarageBuilder
    {
        /// <summary>What you draw or place with. The part tools all work alike, by the held part's mount rule; Part is any kind without a tool of its own.</summary>
        public enum DrawTool { Tube, Axle, Wheel, Springs, Seat, Engine, Erase, Stretch, Winch, Bed, Tank, Part }
        public enum DrawView { Free, Top, Side }

        /// <summary>The stand (or a machine started on it) is up: the draw builder is in charge, not the slot panel.</summary>
        public bool DrawMode => open && onLift != null && IsDrawn(onLift);

        /// <summary>Machines built on the stand are drawn; trucks that came out of a factory use the part slots.</summary>
        public static bool IsDrawn(PickupTruck v) => IsStand(v);

        // Height of the first grid level (where rails go), a level step, the grid and the angle snap.
        public const float RailY = 0.5f, LevelStep = 0.25f, GridStep = 0.25f, AngleStep = 15f;
        const float MinTube = BuildRules.MinTube, MaxTube = BuildRules.MaxTube, SnapPx = 16f;
        // The room the build has (the same edge your hands find): wider front to back once there is a hoist.
        static BuildLimits Lim => LiveBuild.Limits;
        static float GridHalfX => Lim.halfWide;
        static float GridFront => Lim.halfLong;
        static float GridBack => -Lim.halfLong;
        static float GridTop => Lim.top;

        DrawTool dTool = DrawTool.Tube;

        static readonly Dictionary<PartKind, DrawTool> toolOf = new Dictionary<PartKind, DrawTool>
        {
            [PartKind.Axle] = DrawTool.Axle, [PartKind.Wheel] = DrawTool.Wheel, [PartKind.Springs] = DrawTool.Springs, [PartKind.Seat] = DrawTool.Seat,
            [PartKind.Engine] = DrawTool.Engine, [PartKind.Winch] = DrawTool.Winch, [PartKind.Plate] = DrawTool.Bed, [PartKind.Tank] = DrawTool.Tank,
        };
        static DrawTool ToolFor(PartKind k) => toolOf.TryGetValue(k, out var t) ? t : DrawTool.Part;
        bool PartTool => dTool != DrawTool.Tube && dTool != DrawTool.Erase && dTool != DrawTool.Stretch;
        /// <summary>How the part in hand goes on (from its mount rule), or null when you hold no part.</summary>
        Mount? HoldMount
        {
            get
            {
                if (!PartTool) return null;
                var s = dPart != null ? PartCatalog.Get(dPart) : null;
                PartKind? k = s != null ? s.kind : toolOf.Where(kv => kv.Value == dTool).Select(kv => (PartKind?)kv.Key).FirstOrDefault();
                return k.HasValue ? MountRules.For(k.Value)?.mount : null;
            }
        }
        string dPart;
        int tubeSize = 1;
        bool mirror = true;
        int level;
        float sideX = 0.5f;
        DrawView view = DrawView.Free;
        float tYaw = 215f, tPitch = 38f, tDist = 6.5f;

        // Drawing a tube: where it starts, and what the mouse is on now.
        bool hasStart, pressStarted, dDragging, orbiting;
        Vector3 startPt, hoverPt;
        bool hoverValid, hoverSnapped;
        string hoverWhy;
        Vector2 pressPos, rPressPos;
        int hoverIndex = -1;      // the tube or part the mouse is over (erase / info)
        float flashT;
        readonly List<(Vector3 local, float born)> flashes = new List<(Vector3, float)>();

        GameObject gridRoot, ghostA, ghostB, drawLook;
        string drawLookId;
        int gridKey = int.MinValue;

        // ------------------------------------------------------------------ the plane you draw on

        /// <summary>The height you draw at: where the beam you're drawing started (so a beam from a raised joint stays up there), else the rails.</summary>
        float PlaneY => hasStart && !goingUp ? startPt.y : RailY + level * LevelStep;
        /// <summary>Drawing straight up from a joint (its arrow was pulled), and the mouse is on that joint's arrow.</summary>
        bool goingUp, hoverUp;
        const float UpTip = 0.4f;

        /// <summary>Going up from `a`: the height the mouse points at, straight above it, on a wall facing the camera.</summary>
        bool UpFrom(Camera cam, Vector2 guiMouse, Vector3 a, out Vector3 local)
        {
            local = a;
            var ray = cam.ScreenPointToRay(new Vector3(guiMouse.x, Screen.height - guiMouse.y, 0f));
            Vector3 o = ToLocal(ray.origin), d = onLift.transform.InverseTransformDirection(ray.direction);
            Vector3 n = new Vector3(d.x, 0f, d.z);
            if (n.sqrMagnitude < 1e-6f) return false;
            n.Normalize();
            float den = Vector3.Dot(d, n);
            if (Mathf.Abs(den) < 1e-4f) return false;
            float t = Vector3.Dot(a - o, n) / den;
            if (t <= 0f) return false;
            float y = (o + d * t).y;
            y = Mathf.Round(y / GridStep) * GridStep;
            local = new Vector3(a.x, Mathf.Clamp(y, a.y + GridStep, GridTop), a.z);
            return true;
        }

        Vector3 ToWorld(Vector3 local) => onLift.transform.TransformPoint(local);
        Vector3 ToLocal(Vector3 world) => onLift.transform.InverseTransformPoint(world);

        /// <summary>The mouse on the drawing plane (top/free: flat at the level; side: upright through sideX).</summary>
        bool MouseOnPlane(Camera cam, Vector2 guiMouse, out Vector3 local)
        {
            local = Vector3.zero;
            var ray = cam.ScreenPointToRay(new Vector3(guiMouse.x, Screen.height - guiMouse.y, 0f));
            Vector3 o = ToLocal(ray.origin), d = onLift.transform.InverseTransformDirection(ray.direction);
            if (view == DrawView.Side)
            {
                if (Mathf.Abs(d.x) < 1e-4f) return false;
                float t = (sideX - o.x) / d.x;
                if (t <= 0f) return false;
                local = o + d * t;
                local.x = sideX;
            }
            else
            {
                if (Mathf.Abs(d.y) < 1e-4f) return false;
                float t = (PlaneY - o.y) / d.y;
                if (t <= 0f) return false;
                local = o + d * t;
                local.y = PlaneY;
            }
            local.x = Mathf.Clamp(local.x, -GridHalfX, GridHalfX);
            local.z = Mathf.Clamp(local.z, GridBack, GridFront);
            local.y = Mathf.Clamp(local.y, 0.1f, GridTop);
            return true;
        }

        Vector2 Screen2(Camera cam, Vector3 local)
        {
            Vector3 s = cam.WorldToScreenPoint(ToWorld(local));
            return s.z <= 0f ? new Vector2(-9999f, -9999f) : new Vector2(s.x, Screen.height - s.y);
        }

        /// <summary>Arrows only once there's a bit of frame to build up from.</summary>
        bool ShowUpArrows => bp.parts.Count(p => p.IsTube) >= 2;

        /// <summary>The mouse is on the tip of a joint's up arrow (nearer the tip than the joint itself).</summary>
        bool UpArrowUnder(Camera cam, Vector2 m, out Vector3 foot)
        {
            foot = default;
            if (!ShowUpArrows) return false;
            float best = 13f; bool found = false;
            foreach (var s in BuildRules.Joints(bp))
            {
                if (s.y + UpTip > GridTop) continue;
                Vector2 tip = Screen2(cam, s + Vector3.up * UpTip), at = Screen2(cam, s);
                float d = Vector2.Distance(tip, m);
                if (d < best && d < Vector2.Distance(at, m)) { best = d; foot = s; found = true; }
            }
            return found;
        }

        bool NearestSpot(Camera cam, Vector2 m, out Vector3 spot)
        {
            spot = default;
            float best = SnapPx;
            bool found = false;
            foreach (var s in BuildRules.Joints(bp))
            {
                float d = Vector2.Distance(Screen2(cam, s), m);
                if (d < best) { best = d; spot = s; found = true; }
            }
            return found;
        }

        Vector3 GridSnap(Vector3 p)
        {
            if (view == DrawView.Side) { p.z = Mathf.Round(p.z / GridStep) * GridStep; p.y = Mathf.Max(0.1f, Mathf.Round(p.y / GridStep) * GridStep); }
            else { p.x = Mathf.Round(p.x / GridStep) * GridStep; p.z = Mathf.Round(p.z / GridStep) * GridStep; }
            return p;
        }

        /// <summary>The end of a tube from `a` towards the mouse: angle snapped to 15 degrees, length to 5 cm, onto the grid when close.</summary>
        Vector3 AngleSnap(Vector3 a, Vector3 raw)
        {
            Vector3 g = GridSnap(raw);
            bool side = view == DrawView.Side;
            Vector2 d = side ? new Vector2(raw.z - a.z, raw.y - a.y) : new Vector2(raw.x - a.x, raw.z - a.z);
            float len = d.magnitude;
            if (len < 0.02f) return g;
            float ang = Mathf.Round(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg / AngleStep) * AngleStep * Mathf.Deg2Rad;
            len = Mathf.Max(0.05f, Mathf.Round(len / 0.05f) * 0.05f);
            Vector2 s = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * len;
            Vector3 p = side ? new Vector3(raw.x, a.y + s.y, a.z + s.x) : new Vector3(a.x + s.x, raw.y, a.z + s.y);
            return (p - g).magnitude < 0.06f ? g : p;
        }

        static Vector3 Mirror(Vector3 p) => BuildRules.Mirror(p);

        // ------------------------------------------------------------------ what the build has

        IEnumerable<PartPlacement> Own(PartKind kind) => BuildRules.Own(bp, kind);

        float SteelUsed => bp.parts.Where(p => p.IsTube && !p.IsWood).Sum(p => p.TubeKg);
        float TubeMetres => bp.parts.Where(p => p.IsTube).Sum(p => p.Length);

        /// <summary>The build's own weight and balance point, from its parts (not the dolly).</summary>
        void Balance(out float mass, out Vector3 com)
        {
            mass = 0f; Vector3 m = Vector3.zero;
            foreach (var p in bp.parts)
            {
                if (PartIds.IsDolly(p.part)) continue;
                var s = PartCatalog.Get(p.part);
                if (s == null) continue;
                float kg = p.IsTube ? p.TubeKg : s.massKg;
                Vector3 c = p.IsTube ? (p.position + p.end) * 0.5f : p.position + s.massCenter;
                mass += kg; m += kg * c;
            }
            com = mass > 0f ? m / mass : Vector3.zero;
        }

        // What fits where is BuildRules' business, the same as when building by hand: these just ask it about this build.
        bool AxleFits(float z, out string why, out List<Vector3> clamps) => BuildRules.AxleFits(bp, z, out why, out clamps);
        List<Vector3> FreeHubs() => BuildRules.FreeHubs(Ruling);

        // Moving a part already on: it stays bolted where it is until you put it down somewhere it fits (one step, so
        // nothing is lost and Esc leaves it be). Where it may go is judged as if it were already off.
        PartPlacement moving;
        Blueprint without;
        Blueprint Ruling => moving != null && without != null ? without : bp;

        /// <summary>Pick up a part that's on to put it somewhere else.</summary>
        public bool StartMove(int index)
        {
            if (index < 0 || index >= bp.parts.Count) return false;
            var p = bp.parts[index];
            var spec = PartCatalog.Get(p.part);
            if (p.IsTube) { Notice.Show("Beams move with Stretch (R): drag an end"); return false; }
            if (spec == null || PartIds.IsDolly(p.part) || spec.kind == PartKind.Driveshaft) return false;
            string held = BuildRules.HeldBy(bp, p);
            if (held != null) { Notice.Show(held); return false; }
            SetDrawTool(ToolFor(spec.kind), p.part);
            moving = p;
            without = bp.Copy();
            without.parts.RemoveAll(x => BuildRules.Same(x, p));
            Vector3 up = Quaternion.Euler(p.turn) * Vector3.up;
            dStand = up.y < -0.7f ? 1 : Mathf.Abs(up.x) > 0.7f ? 2 : 0;
            dTurns = 0;
            Notice.Show($"Moving the {spec.name.ToLowerInvariant()}: click where it goes (Esc leaves it where it was)");
            return true;
        }

        public bool Moving => moving != null;
        void StopMoving() { moving = null; without = null; }

        /// <summary>The part on the build under the mouse that the part in hand could swap with (same kind, not the same part).</summary>
        PartPlacement SwapTarget()
        {
            if (dPart == null || hoverIndex < 0 || hoverIndex >= bp.parts.Count) return null;
            var p = bp.parts[hoverIndex];
            if (p.IsTube || p.part == dPart) return null;
            var a = PartCatalog.Get(p.part); var b = PartCatalog.Get(dPart);
            return a != null && b != null && a.kind == b.kind ? p : null;
        }

        /// <summary>
        /// In one step: take `old` off and put `newId` on at `at` (moving or turning it if it's the same part, swapping
        /// if not: the new one comes out of the bin and the old one goes back in).
        /// </summary>
        public bool ShiftTo(PartPlacement old, string newId, Vector3 at, Vector3 turn)
        {
            var spec = PartCatalog.Get(newId);
            var oldSpec = PartCatalog.Get(old.part);
            if (spec == null || oldSpec == null) return false;
            bool swap = newId != old.part;
            if (swap && PartsBin.Count(newId) == 0) { Notice.Show("None of those in the bin"); return false; }
            var op = new BuildOp { kind = BuildOp.Kind.Shift, part = old, swapTo = new PartPlacement(newId, at, 1f) { turn = turn }, help = Help };
            string what = swap ? $"swap in the {spec.name}" : $"move the {spec.name}";
            System.Func<bool> pay = null; System.Action refund = null;
            if (swap) { pay = () => { op.swapTo.condition = PartsBin.Take(newId); return true; }; refund = () => PartsBin.Put(newId, op.swapTo.condition); }
            return AskBoard(what, op, pay, refund, off =>
            {
                if (swap && off != null) PartsBin.Put(off.part, Mathf.Max(0f, off.condition));
                Joined(swap ? $"{spec.name} on, the {oldSpec.name.ToLowerInvariant()} is back in the bin" : $"{spec.name} moved", new[] { at });
            });
        }

        /// <summary>Turn a part that's on a quarter turn where it sits.</summary>
        public bool TurnInPlace(int index)
        {
            if (index < 0 || index >= bp.parts.Count) return false;
            var p = bp.parts[index];
            var spec = PartCatalog.Get(p.part);
            if (p.IsTube || spec == null) return false;
            if (BuildRules.RuleOf(spec)?.mount != Mount.OnBeam) { Notice.Show($"The {spec.name.ToLowerInvariant()} only goes on one way"); return false; }
            Vector3 e = (Quaternion.Euler(p.turn) * Quaternion.Euler(0f, 90f, 0f)).eulerAngles;
            Vector3 turn = new Vector3(Mathf.Round(e.x / 90f) * 90f % 360f, Mathf.Round(e.y / 90f) * 90f % 360f, Mathf.Round(e.z / 90f) * 90f % 360f);
            return ShiftTo(p, p.part, p.position, turn);
        }

        /// <summary>The closest point on any tube to the mouse (for seats and engines), sitting on top of the tube.</summary>
        bool PointOnTube(Camera cam, Vector2 m, out Vector3 at)
        {
            at = default;
            float best = 28f;
            bool found = false;
            foreach (var p in bp.parts)
            {
                if (!p.IsTube) continue;
                for (int i = 0; i <= 20; i++)
                {
                    Vector3 q = Vector3.Lerp(p.position, p.end, i / 20f);
                    float d = Vector2.Distance(Screen2(cam, q), m);
                    if (d < best) { best = d; at = q + Vector3.up * p.Diameter * 0.5f; found = true; tubeR = p.Diameter * 0.5f; }
                }
            }
            if (found && Mathf.Abs(at.x) < 0.15f) at.x = 0f;   // centre line pulls
            if (found) { at.z = Mathf.Round(at.z / 0.05f) * 0.05f; }
            return found;
        }

        /// <summary>The part (or tube) under the mouse, as its place in the blueprint.</summary>
        int PlacementUnder(Camera cam, Vector2 m)
        {
            int best = -1; float bestD = 14f;
            for (int i = 0; i < bp.parts.Count; i++)
            {
                var p = bp.parts[i];
                if (PartIds.IsDolly(p.part)) continue;
                float d;
                if (p.IsTube)
                {
                    Vector2 a = Screen2(cam, p.position), b = Screen2(cam, p.end);
                    d = DistToSegment(m, a, b);
                }
                else
                {
                    var s = PartCatalog.Get(p.part);
                    if (s == null || s.kind == PartKind.Driveshaft) continue;
                    Vector3 c = p.position + (s.kind == PartKind.Wheel || s.kind == PartKind.Axle ? Vector3.up * 0.3f : s.massCenter);
                    d = Vector2.Distance(Screen2(cam, c), m) - 10f;
                }
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude < 1e-4f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        // ------------------------------------------------------------------ changes
        //
        // The drawing screen changes a build exactly as hands do: it asks LiveBuild with a BuildOp, and BuildRules
        // decides. What it costs (steel off the rack, a part out of the bin) is paid here first and handed back if the
        // answer is no. In co-op the host answers, so a friend can draw on the machine you're bolting things onto.

        /// <summary>Somebody to lift heavy parts with: a hoist, or a friend standing by.</summary>
        bool Help => LiveBuild.Hoist || (onLift != null && LiveBuild.FriendsNear(onLift.transform.position) > 0);

        /// <summary>
        /// Remember the build for undo, pay, and ask for the change. `done` hears the piece that came off (if one did)
        /// once the change is made. False if it was refused; true if it was made, or is on its way to the host.
        /// </summary>
        bool AskBoard(string what, BuildOp op, System.Func<bool> pay, System.Action refund, System.Action<PartPlacement> done)
        {
            var t = onLift;
            if (t == null) return false;
            Remember(what);
            var step = undoSteps[undoSteps.Count - 1];
            if (pay != null && !pay()) { undoSteps.Remove(step); return false; }
            op.board = true;
            bool answered = false, made = false;
            LiveBuild.Ask(t, op, (ok, why, off) =>
            {
                answered = true; made = ok;
                if (!ok) { refund?.Invoke(); undoSteps.Remove(step); if (!string.IsNullOrEmpty(why)) Notice.Show(why); }
                if (t != null && onLift == t) Reload();
                if (ok) done?.Invoke(off);
            });
            return !answered || made;
        }

        /// <summary>Read the build again from the machine (after any change, ours or somebody else's).</summary>
        void Reload()
        {
            bp = LoadBlueprint(onLift);
            slots = BuildSlots.For(bp);
            seenJson = onLift.GetComponent<VehicleAssembly>()?.blueprintJson;
            buildVersion++;
        }
        string seenJson;

        /// <summary>Somebody else (bolting on by hand, or drawing on another screen) changed what's on the lift.</summary>
        void FollowOthers()
        {
            var asm = onLift != null ? onLift.GetComponent<VehicleAssembly>() : null;
            if (asm != null && !ReferenceEquals(asm.blueprintJson, seenJson)) Reload();
        }

        /// <summary>The sparks, the clunk and the wobble of something going on.</summary>
        void Joined(string say, IEnumerable<Vector3> joins)
        {
            if (onLift == null) return;
            Notice.Show(say);
            foreach (var j in joins)
            {
                flashes.Add((j, Time.unscaledTime));
                JoinFx.Sparks(ToWorld(j), Vector3.up, 10, flashes.Count);
            }
            Sfx.At("clunk", onLift.transform.position + Vector3.up, 0.7f, Random.Range(0.92f, 1.08f), 3f);
            var asm = onLift.GetComponent<VehicleAssembly>();
            if (asm != null && asm.parts.Count > 0) Wobble.On(asm.parts[asm.parts.Count - 1].transform);
        }

        public bool DrawTube(Vector3 a, Vector3 b) => AddTube(a, b, out _);
        /// <summary>Choose what to draw with (an index into TubeSizes).</summary>
        public void PickTube(int size) { tubeSize = Mathf.Clamp(size, 0, TubeSizes.All.Length - 1); youChose = true; }

        bool TubeOk(Vector3 a, Vector3 b, out string why)
        {
            float size = TubeSizes.All[tubeSize], kg = BuildRules.BeamKg(a, b, size, mirror);
            var mat = TubeSizes.MatOf(size);
            why = BuildRules.WhyNotBeam(bp, a, b, Lim);
            if (why == null && mirror && BuildRules.HasTwin(a, b)) why = BuildRules.WhyNotBeam(bp, Mirror(a), Mirror(b), Lim);
            if (why == null && MaterialStock.Kg(mat) < kg)
                why = $"Not enough {MaterialStock.Name(mat).ToLowerInvariant()}: needs {kg:0.0} kg, you have {MaterialStock.Kg(mat):0.0} kg ({(mat == MatKind.Timber ? "saw logs at the workbench" : "grind scrap")} for more)";
            return why == null;
        }

        bool AddTube(Vector3 a, Vector3 b, out string why)
        {
            BeamFromStock(a, b);
            if (!TubeOk(a, b, out why)) { Notice.Show(why); return false; }
            float size = TubeSizes.All[tubeSize], kg = BuildRules.BeamKg(a, b, size, mirror);
            var mat = TubeSizes.MatOf(size);
            bool both = mirror && BuildRules.HasTwin(a, b);
            var op = new BuildOp { kind = BuildOp.Kind.Beam, part = new PartPlacement(PartIds.Tube, a, 1f) { end = b, size = size }, mirrored = mirror };
            return AskBoard(TubeSizes.IsWood(size) ? "timber" : "tube", op, () => MaterialStock.Take(mat, kg), () => MaterialStock.Add(mat, kg),
                _ => Joined($"{(TubeSizes.IsWood(size) ? "Timber" : "Steel beam")} on: {(b - a).magnitude:0.00} m, {kg:0.0} kg of {MaterialStock.Name(mat).ToLowerInvariant()}",
                    both ? new[] { a, b, Mirror(a), Mirror(b) } : new[] { a, b }));
        }

        /// <summary>Bolt a part from the bin at a spot (and its mirror twin, for wheels).</summary>
        public bool AddPart(string id, Vector3 at)
        {
            var spec = PartCatalog.Get(id);
            if (spec == null) return false;
            if (PartsBin.Count(id) == 0 && PartSources.Lacks(id) != null) { Notice.Show(PartSources.Lacks(id)); return false; }
            int quarters = BuildRules.RuleOf(spec)?.mount == Mount.OnBeam ? dTurns : 0;
            if (!BuildRules.Fits(bp, id, at, quarters * 90f, Help, out var why)) { Notice.Show(why); return false; }
            // None in the bin: made on the spot from materials, now that it's sure to go on.
            bool made = PartsBin.Count(id) == 0;
            if (made && !PartSources.MakeOnTheSpot(id)) { Notice.Show(PartSources.Lacks(id) ?? "Can't make one of those"); return false; }
            bool rolled = VehicleFactory.HasDolly(bp);
            var turn = BuildRules.RuleOf(spec)?.mount == Mount.OnBeam ? BuildRules.TurnFor(StandUp(at), quarters * 90f) : new Vector3(0f, quarters * 90f, 0f);
            var op = new BuildOp { kind = BuildOp.Kind.Add, part = new PartPlacement(id, at, 1f) { turn = turn }, help = Help };
            return AskBoard(spec.name, op, () => { op.part.condition = PartsBin.Take(id); return true; }, () => PartsBin.Put(id, op.part.condition), _ =>
            {
                Joined((made ? $"Made a {spec.name.ToLowerInvariant()} ({PartSources.Cost(PartSources.RecipeFor(id))}) and bolted it on" : $"{spec.name} bolted on") + (rolled && !VehicleFactory.HasDolly(bp) ? ". Off the dolly: it stands on its own wheels now" : ""), new[] { at });
                var twin = Mirror(at);
                if (mirror && spec.kind == PartKind.Wheel && (PartsBin.Count(id) > 0 || PartSources.Lacks(id) == null) && FreeHubs().Any(h => (h - twin).sqrMagnitude < 0.01f)) AddPart(id, twin);
            });
        }

        public bool RemoveAt(int index)
        {
            if (index < 0 || index >= bp.parts.Count) return false;
            var p = bp.parts[index];
            var spec = PartCatalog.Get(p.part);
            string held = BuildRules.HeldBy(bp, p);
            if (held != null) { Notice.Show(held); return false; }
            return AskBoard("take off " + (spec?.name ?? p.part), new BuildOp { kind = BuildOp.Kind.TakeOff, part = p }, null, null, off =>
            {
                if (off == null || onLift == null) return;
                if (off.IsTube)
                {
                    var mat = off.Mat;
                    float kg = off.TubeKg * (off.welded ? BuildRules.CutShare : 1f);
                    MaterialStock.Add(mat, kg);
                    Notice.Show(off.welded ? $"Cut out: {kg:0.0} kg of {MaterialStock.Name(mat).ToLowerInvariant()} back on the rack (weld it again with rods)"
                        : off.IsWood ? "Timber off: back on the pile" : "Steel beam off: the steel goes back on the rack");
                }
                else
                {
                    if (spec != null && spec.kind != PartKind.Driveshaft) PartsBin.Put(off.part, Mathf.Max(0f, off.condition));
                    Notice.Show($"{spec?.name} off, back in the bin");
                }
                Sfx.At("clink", onLift.transform.position + Vector3.up, 0.6f, 0.9f, 3f);
            });
        }

        // ------------------------------------------------------------------ input

        public void SetView(DrawView v) => DrawSetView(v);

        /// <summary>Development pictures: pretend the mouse is here, and (optionally) a tube is being drawn from `start`.</summary>
        public static Vector2? FakeMouse;
        public void ShotPose(Vector3 mouseAtLocal, Vector3? start)
        {
            var cam = Camera.main;
            FakeMouse = cam != null ? Screen2(cam, mouseAtLocal) : (Vector2?)null;
            hasStart = start.HasValue; if (start.HasValue) startPt = start.Value;
        }

        /// <summary>Development pictures: show a beam being pulled straight up from `foot`, the mouse at `mouseAtLocal`.</summary>
        public void ShotUp(Vector3 foot, Vector3 mouseAtLocal)
        {
            var cam = Camera.main;
            FakeMouse = cam != null ? Screen2(cam, mouseAtLocal) : (Vector2?)null;
            hasStart = true; startPt = foot; goingUp = true;
        }

        /// <summary>Development pictures: show a joint being stretched from `from` to `to`.</summary>
        public void ShotStretch(Vector3 from, Vector3 to)
        {
            dTool = DrawTool.Stretch; stretching = true; stretchFrom = from; stretchTo = to;
            var cam = Camera.main;
            FakeMouse = cam != null ? Screen2(cam, to) : (Vector2?)null;
        }

        void DrawSetView(DrawView v)
        {
            view = v;
            if (v == DrawView.Top) { tYaw = 0f; tPitch = 90f; tDist = 6.5f; }
            else if (v == DrawView.Side) { tYaw = -90f; tPitch = 3f; tDist = 6f; }
            else { tYaw = 215f; tPitch = 32f; tDist = 5.4f; }
            pan = Vector3.zero;
        }

        public void SetDrawTool(DrawTool t, string part = null)
        {
            dTool = t; dPart = part; hasStart = false; stretching = false;
            StopMoving();
        }

        void DrawKeys(Event e)
        {
            if (e.type != EventType.KeyDown || Typing) return;
            switch (e.keyCode)
            {
                case KeyCode.M: mirror = !mirror; Notice.Show(mirror ? "Mirror on: you draw one side, the other side copies" : "Mirror off"); e.Use(); break;
                case KeyCode.Tab: tubeSize = (tubeSize + 1) % TubeSizes.All.Length; e.Use(); break;
                case KeyCode.Escape: if (chosenPart != null) chosenPart = null; else if (hasStart) hasStart = false; else { if (moving != null) Notice.Show("Left where it was"); SetDrawTool(DrawTool.Tube); } e.Use(); break;
                case KeyCode.X: if (hoverIndex >= 0 && !PartTool) StartMove(hoverIndex); e.Use(); break;
                case KeyCode.Delete: case KeyCode.Backspace: if (hoverIndex >= 0) RemoveAt(hoverIndex); e.Use(); break;
                case KeyCode.T: TestDrive(); e.Use(); break;
                case KeyCode.R: SetDrawTool(dTool == DrawTool.Stretch ? DrawTool.Tube : DrawTool.Stretch); e.Use(); break;
                case KeyCode.F:
                    if (HoldMount == Mount.OnBeam) { dTurns = (dTurns + 1) % 4; e.Use(); }
                    else if (!PartTool && hoverIndex >= 0 && !bp.parts[hoverIndex].IsTube) { TurnInPlace(hoverIndex); e.Use(); }
                    break;
                case KeyCode.G: if (HoldMount == Mount.OnBeam) { dStand = (dStand + 1) % 3; Notice.Show($"The part goes {StandNames[dStand]} (G to change)"); e.Use(); } break;
                case KeyCode.V: stressView = !stressView; Notice.Show(stressView ? "Stress view: how hard each joint works in a hard landing. Green is easy, red gives first" : "Stress view off"); e.Use(); break;
            }
        }

        void DrawMouse(Event e, Camera cam, bool overUi)
        {
            if (UndoKeys(e)) return;
            DrawKeys(e);
            if (e.type == EventType.ScrollWheel && !overUi) { tDist = Mathf.Clamp(tDist + e.delta.y * 0.3f, 2.5f, 14f); e.Use(); return; }

            // Right button: drag to turn the view, click to take off what's under the mouse (or stop drawing).
            if (e.type == EventType.MouseDown && e.button == 1 && !overUi) { rPressPos = e.mousePosition; orbiting = false; e.Use(); return; }
            if (e.type == EventType.MouseDrag && e.button == 1)
            {
                if (!orbiting && Vector2.Distance(e.mousePosition, rPressPos) > 6f) { orbiting = true; if (view != DrawView.Free) view = DrawView.Free; }
                if (orbiting) { tYaw += e.delta.x * 0.3f; tPitch = Mathf.Clamp(tPitch + e.delta.y * 0.25f, 2f, 89f); }
                e.Use(); return;
            }
            if (e.type == EventType.MouseUp && e.button == 1)
            {
                if (!orbiting)
                {
                    if (hasStart) hasStart = false;
                    else if (hoverIndex >= 0) RemoveAt(hoverIndex);
                }
                orbiting = false; e.Use(); return;
            }
            // Middle button: slide the view.
            if (e.type == EventType.MouseDrag && e.button == 2)
            {
                Quaternion r = Quaternion.Euler(tPitch, tYaw, 0f);
                pan += (r * Vector3.left * e.delta.x + r * Vector3.up * e.delta.y) * tDist * 0.0015f;
                e.Use(); return;
            }

            if (StretchMouse(e, cam, overUi)) return;
            if (overUi) return;
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                pressPos = e.mousePosition;
                dDragging = false;
                if (dTool == DrawTool.Tube)
                {
                    if (PressOnPart(e)) { e.Use(); return; }
                    pressStarted = !hasStart && hoverValid;
                    if (pressStarted) { hasStart = true; startPt = hoverPt; goingUp = hoverUp; }
                }
                e.Use(); return;
            }
            if (e.type == EventType.MouseDrag && e.button == 0) { if (Vector2.Distance(e.mousePosition, pressPos) > 8f) dDragging = true; DragPart(e); e.Use(); return; }
            if (e.type == EventType.MouseUp && e.button == 0)
            {
                e.Use();
                if (ReleasePart()) return;
                if (dTool == DrawTool.Erase) { if (hoverIndex >= 0) RemoveAt(hoverIndex); return; }
                if (dTool != DrawTool.Tube) { PlaceHovered(); return; }
                if (!hasStart) return;
                if (pressStarted && !dDragging) return;   // first click of click-click: wait for the second
                Vector3 a = startPt, b = hoverPt;
                if ((b - a).sqrMagnitude < MinTube * MinTube) { if (dDragging) hasStart = false; return; }
                bool placed = AddTube(a, b, out _);
                // Click-click chains on from the end; a drag lays one tube and lets go.
                hasStart = placed && !dDragging;
                goingUp = false;   // from the top of an upright, carry on across at that height
                if (hasStart) startPt = b;
            }
        }

        void PlaceHovered()
        {
            // Holding a part from the bin over one of the same kind that's on: swap them.
            var under = moving == null ? SwapTarget() : null;
            if (under != null) { ShiftTo(under, dPart, under.position, under.turn); return; }
            if (!hoverValid) { if (hoverWhy != null) Notice.Show(hoverWhy); return; }
            if (moving != null && dPart != null)
            {
                Vector3 at = HoldMount == Mount.Rails ? new Vector3(0f, 0f, hoverPt.z) : hoverPt;
                var spec = PartCatalog.Get(dPart);
                var turn = BuildRules.RuleOf(spec)?.mount == Mount.OnBeam ? BuildRules.TurnFor(StandUp(at), dTurns * 90f) : moving.turn;
                var old = moving;
                string id = dPart;
                StopMoving();
                SetDrawTool(DrawTool.Tube);
                ShiftTo(old, id, at, turn);
                return;
            }
            if (HoldMount == Mount.Rails)
            {
                if (dPart == null) return;
                AddPart(dPart, new Vector3(0f, 0f, hoverPt.z));
            }
            else if (dPart != null) AddPart(dPart, hoverPt);
        }

        /// <summary>The part in hand would go here as far as pointing goes: now the rules have their say (the same ones your hands follow).</summary>
        void Ruled(Vector3 at)
        {
            if (hoverValid && dPart != null && !BuildRules.Fits(Ruling, dPart, at, HoldMount == Mount.OnBeam ? dTurns * 90f : 0f, Help, out hoverWhy)) hoverValid = false;
        }

        /// <summary>Where the part in hand would go, found the way its mount rule says (rails, an axle end, an axle, a beam).</summary>
        void PartHover(Camera cam, Vector2 m)
        {
            var mount = HoldMount;
            if (dPart == null) hoverWhy = "Pick one from the bin";
            if (SnapToSuggestion(cam, m)) return;
            switch (mount)
            {
                case Mount.Rails:
                {
                    if (!MouseOnPlane(cam, m, out var raw)) return;
                    float z = Mathf.Round(raw.z / 0.05f) * 0.05f;
                    foreach (var p in bp.parts.Where(p => p.IsTube)) foreach (float ez in new[] { p.position.z, p.end.z }) if (Mathf.Abs(ez - raw.z) < 0.08f) z = ez;
                    hoverPt = new Vector3(0f, RailY, z);
                    hoverValid = dPart != null;
                    Ruled(new Vector3(0f, 0f, z));
                    break;
                }
                case Mount.Hub:
                {
                    var hubs = FreeHubs();
                    float best = 60f;
                    foreach (var h in hubs) { float d = Vector2.Distance(Screen2(cam, h + Vector3.up * 0.3f), m); if (d < best) { best = d; hoverPt = h; hoverValid = true; } }
                    if (!hoverValid) hoverWhy = hubs.Count == 0 ? "These go on axle ends: put an axle on first" : "Point at a glowing axle end";
                    Ruled(hoverPt);
                    break;
                }
                case Mount.OnAxle:
                {
                    float best = 60f;
                    foreach (var a in BuildRules.Mounted(Ruling, Mount.Rails))
                    {
                        float d = Vector2.Distance(Screen2(cam, a.position + Vector3.up * 0.3f), m);
                        if (d < best) { best = d; hoverPt = new Vector3(0f, 0f, a.position.z); hoverValid = true; }
                    }
                    if (!hoverValid) hoverWhy = "These go on an axle: point at one";
                    Ruled(hoverPt);
                    break;
                }
                case Mount.OnBeam:
                {
                    if (!PointOnTube(cam, m, out hoverPt)) { hoverWhy = "Bolts onto a beam: point at one"; return; }
                    if (dStand != 0) hoverPt += (StandUp(hoverPt) - Vector3.up) * tubeR;   // under the beam, or against its side
                    hoverValid = dPart != null;
                    Ruled(hoverPt);
                    break;
                }
            }
        }

        /// <summary>Works out what the mouse is on for the current tool, and whether it would fit there.</summary>
        void DrawHover(Camera cam, Vector2 m, bool overUi)
        {
            hoverValid = false; hoverSnapped = false; hoverWhy = null; hoverIndex = -1;
            if (overUi || orbiting) return;
            hoverIndex = PlacementUnder(cam, m);
            switch (dTool)
            {
                case DrawTool.Tube:
                {
                    hoverIndex = hasStart ? -1 : hoverIndex;
                    hoverUp = false;
                    if (!hasStart) goingUp = false;
                    if (hasStart && goingUp)
                    {
                        // Pulling an arrow up from a joint: the beam stands straight up from it.
                        if (!UpFrom(cam, m, startPt, out hoverPt)) return;
                        hoverValid = TubeOk(startPt, hoverPt, out hoverWhy);
                        break;
                    }
                    if (!hasStart && UpArrowUnder(cam, m, out var foot)) { hoverPt = foot; hoverUp = true; hoverSnapped = true; hoverValid = true; break; }
                    bool free = Event.current != null && (Event.current.control || Event.current.command);
                    if (NearestSpot(cam, m, out var spot) && !free) { hoverPt = spot; hoverSnapped = true; }
                    else if (MouseOnPlane(cam, m, out var raw)) hoverPt = free ? raw : hasStart ? AngleSnap(startPt, raw) : GridSnap(raw);
                    else return;
                    hoverValid = !hasStart || TubeOk(startPt, hoverPt, out hoverWhy);
                    break;
                }
                case DrawTool.Axle: case DrawTool.Wheel: case DrawTool.Springs: case DrawTool.Seat: case DrawTool.Engine:
                case DrawTool.Winch: case DrawTool.Bed: case DrawTool.Tank: case DrawTool.Part:
                    PartHover(cam, m);
                    break;
                case DrawTool.Stretch:
                    hoverValid = NearestEnd(cam, m, out hoverPt);
                    hoverIndex = -1;
                    break;
                case DrawTool.Erase:
                    hoverValid = hoverIndex >= 0;
                    break;
            }
        }

        // ------------------------------------------------------------------ the world-side look: grid, ghosts, camera

        void DrawLateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || onLift == null) return;
            FollowOthers();
            PartIcons.Warm(cam);
            yaw = Mathf.LerpAngle(yaw, tYaw, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 10f));
            pitch = Mathf.Lerp(pitch, tPitch, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 10f));
            dist = Mathf.Lerp(dist, tDist, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 10f));
            Vector3 centre = onLift.transform.position + Vector3.up * 0.7f + pan;
            Quaternion r = Quaternion.Euler(pitch, yaw, 0f);
            cam.transform.SetPositionAndRotation(centre - r * Vector3.forward * dist, r);
            // Top and side are flat plans (no perspective), for drawing true lengths and angles. The near plane cuts
            // away anything between you and the machine: the roof from above, a lift post from the side.
            if (!camSaved) { camSaved = true; savedNear = cam.nearClipPlane; savedOrtho = cam.orthographic; }
            cam.orthographic = view != DrawView.Free;
            cam.orthographicSize = dist * 0.36f;
            cam.nearClipPlane = Mathf.Max(0.1f, dist - (view == DrawView.Free ? 2.4f : 1.9f));
            UpdateWorkLight();
            UpdateGrid();
            UpdateDrawGhosts();
            UpdateStretchGhosts();
        }

        bool camSaved; float savedNear; bool savedOrtho;
        GameObject workLight;

        void RestoreCamera()
        {
            var cam = Camera.main;
            if (camSaved && cam != null) { cam.nearClipPlane = savedNear; cam.orthographic = savedOrtho; }
            camSaved = false;
            if (workLight != null) Destroy(workLight);
            workLight = null;
        }

        /// <summary>A bright lamp over the stand while you build, so the frame reads clearly in the dim garage.</summary>
        void UpdateWorkLight()
        {
            if (workLight != null) { workLight.transform.position = onLift.transform.position + new Vector3(-0.6f, 2.6f, -0.8f); return; }
            workLight = new GameObject("Build work light");
            var l = workLight.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.95f, 0.88f);
            l.range = 9f;
            l.shadows = LightShadows.None;
            l.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
            l.intensity = 9000f;
            workLight.transform.position = onLift.transform.position + new Vector3(-0.6f, 2.6f, -0.8f);
        }

        static Material lineMat, lineMatBright, lineMatCentre;
        static Material Unlit(Color c)
        {
            var sh = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color");
            var m = new Material(sh);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }

        static Material lineFaint;

        /// <summary>
        /// The drawing grid: quiet thin lines every 25 cm, a little stronger every metre, and the centre line (where
        /// mirror reflects) in muted amber. While you're fitting parts rather than drawing, only the metre lines stay,
        /// fainter still, so the build itself is what you see.
        /// </summary>
        void UpdateGrid()
        {
            bool drawing = dTool == DrawTool.Tube || dTool == DrawTool.Stretch;
            int key = (int)view * 1000 + (view == DrawView.Side ? Mathf.RoundToInt(sideX * 100f) : level) + (mirror ? 500 : 0) + (drawing ? 0 : 100000) + Mathf.RoundToInt(GridFront * 4f) * 1000000;
            if (gridRoot != null && gridKey == key && gridRoot.transform.parent == onLift.transform) return;
            if (gridRoot != null) Destroy(gridRoot);
            gridKey = key;
            lineMat ??= Unlit(Pal.GridMinor);
            lineMatBright ??= Unlit(Pal.GridMajor);
            lineMatCentre ??= Unlit(Pal.Centre);
            lineFaint ??= Unlit(Pal.GridFaint);
            gridRoot = new GameObject("Build grid");
            gridRoot.transform.SetParent(onLift.transform, false);
            const float t = 0.005f;
            Material Pick(float along, bool centre)
            {
                bool major = Mathf.Abs(along - Mathf.Round(along)) < 0.01f;
                if (!drawing) return major ? lineFaint : null;
                if (centre && mirror) return lineMatCentre;
                return major ? lineMatBright : lineMat;
            }
            if (view == DrawView.Side)
            {
                for (float z = GridBack; z <= GridFront + 0.01f; z += GridStep)
                    Line(new Vector3(sideX, GridTop * 0.5f + 0.05f, z), new Vector3(t, GridTop - 0.1f, t), Pick(z, false));
                for (float y = GridStep; y <= GridTop + 0.01f; y += GridStep)
                    Line(new Vector3(sideX, y, (GridFront + GridBack) * 0.5f), new Vector3(t, t, GridFront - GridBack), Mathf.Abs(y - RailY) < 0.01f && drawing ? lineMatBright : Pick(y, false));
            }
            else
            {
                float y = PlaneY;
                for (float x = -GridHalfX; x <= GridHalfX + 0.01f; x += GridStep)
                {
                    bool centre = Mathf.Abs(x) < 0.01f;
                    Line(new Vector3(x, y, (GridFront + GridBack) * 0.5f), new Vector3(centre && mirror && drawing ? t * 2f : t, t, GridFront - GridBack), Pick(x, centre));
                }
                for (float z = GridBack; z <= GridFront + 0.01f; z += GridStep)
                    Line(new Vector3(0f, y, z), new Vector3(GridHalfX * 2f, t, t), Pick(z, false));
            }
        }


        void Line(Vector3 local, Vector3 size, Material m)
        {
            if (m == null) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(gridRoot.transform, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void UpdateDrawGhosts()
        {
            bool tube = dTool == DrawTool.Tube && hasStart && !orbiting;
            Material mat = MakeGhostCached(hoverValid);
            SetTubeGhost(ref ghostA, tube, startPt, hoverPt, mat);
            SetTubeGhost(ref ghostB, tube && mirror && BuildRules.HasTwin(startPt, hoverPt), Mirror(startPt), Mirror(hoverPt), mat);

            string lookId = PartTool ? dPart : null;
            bool showLook = lookId != null && (hoverValid || hoverWhy != null) && !orbiting && hoverPt != Vector3.zero || lookId != null && HoldMount == Mount.Hub && hoverValid;
            if (drawLook != null && (drawLookId != lookId || !showLook)) { Destroy(drawLook); drawLook = null; }
            if (showLook && drawLook == null)
            {
                drawLook = PartLooks.Make(lookId, 1f);
                foreach (var c in drawLook.GetComponentsInChildren<Collider>()) Destroy(c);
                drawLookId = lookId;
            }
            if (drawLook != null)
            {
                Vector3 at = HoldMount == Mount.Rails ? new Vector3(0f, 0f, hoverPt.z) : hoverPt;
                drawLook.transform.SetPositionAndRotation(ToWorld(at), onLift.transform.rotation * Quaternion.Euler(HoldMount == Mount.OnBeam ? BuildRules.TurnFor(StandUp(at), dTurns * 90f) : Vector3.zero));
                foreach (var rr in drawLook.GetComponentsInChildren<Renderer>()) { var all = rr.sharedMaterials; System.Array.Fill(all, mat); rr.sharedMaterials = all; rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            }
        }

        /// <summary>See-through green (it fits) or red (it does not).</summary>
        public static Material GhostMaterial(bool ok) => MakeGhostCached(ok);
        static Material ghostOk, ghostNo;
        static Material MakeGhostCached(bool ok) => ok ? (ghostOk ??= MakeGhost(new Color(0.3f, 1f, 0.45f, 0.45f))) : (ghostNo ??= MakeGhost(new Color(1f, 0.3f, 0.25f, 0.45f)));

        void SetTubeGhost(ref GameObject g, bool show, Vector3 a, Vector3 b, Material mat)
        {
            if (!show || (b - a).sqrMagnitude < 1e-4f) { if (g != null) g.SetActive(false); return; }
            if (g == null)
            {
                g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                g.name = "Tube ghost";
                Destroy(g.GetComponent<Collider>());
                g.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            g.SetActive(true);
            g.GetComponent<MeshRenderer>().sharedMaterial = mat;
            Vector3 wa = ToWorld(a), wb = ToWorld(b), d = wb - wa;
            float dia = TubeSizes.All[tubeSize] * 1.3f;
            g.transform.SetPositionAndRotation((wa + wb) * 0.5f, Quaternion.FromToRotation(Vector3.up, d.normalized));
            g.transform.localScale = new Vector3(dia, d.magnitude * 0.5f, dia);
        }

        void DrawCleanup()
        {
            RestoreCamera();
            StretchCleanup();
            if (gridRoot != null) Destroy(gridRoot);
            if (ghostA != null) Destroy(ghostA);
            if (ghostB != null) Destroy(ghostB);
            if (drawLook != null) Destroy(drawLook);
            gridRoot = ghostA = ghostB = drawLook = null;
            hasStart = false;
            flashes.Clear();
        }

        // ------------------------------------------------------------------ screen

        const float DBinW = 384f, DTopBarH = 74f, DBottomH = 58f;
        /// <summary>The right-hand panel (numbers and keys) is a workshop tool: gone in the simple screen.</summary>
        static float DInfoW => workshop ? 270f : 0f;

        /// <summary>
        /// Workshop tools: views, grid levels, mirror, stress, stretching, beam sizes, the machine's numbers and the
        /// key list. Off, the screen is six groups, a next-step line and four buttons. Remembered on this PC.
        /// </summary>
        public static bool Workshop { get => workshop; set { workshopState = value ? 1 : 0; PlayerPrefs.SetInt("Offroad.Workshop", workshopState); } }
        static int workshopState = -1;
        static bool workshop { get { if (workshopState < 0) workshopState = PlayerPrefs.GetInt("Offroad.Workshop", 0); return workshopState == 1; } }

        bool DrawOverUi(Vector2 m) => !HidePanels && (OverCard(m) || m.x < DBinW + 12f || m.y < DTopBarH + 8f || m.y > Screen.height - DBottomH - 10f);

        void DrawModeGui()
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (stepText == null) { stepText = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, wordWrap = true }; stepText.normal.textColor = new Color(0.95f, 0.97f, 1f); }
            if (stepBadge == null) { stepBadge = new GUIStyle(pickedBox) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter }; stepBadge.normal.textColor = Color.white; }
            Event e = Event.current;
            Vector2 m = FakeMouse ?? e.mousePosition;
            bool overUi = DrawOverUi(m);
            if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag || e.type == EventType.Repaint || e.type == EventType.MouseDown || e.type == EventType.MouseUp)
                DrawHover(cam, m, overUi);
            DrawWorldMarks(cam);
            StretchMarks(cam, m);
            if (!HidePanels)
            {
                DrawTopBar();
                DrawDrawer();
                DrawBottomBar();
                DrawPartCard();
            }
            DrawMouse(e, cam, overUi);
            DrawCursorTag(cam, m, overUi);
            if (Notice.Visible) GUI.Box(new Rect(Screen.width * 0.5f - 300, DTopBarH + 10f, 600, 30), Notice.Text, panel);
        }


        // ------------------------------------------------------------------ joints and the stress view

        bool stressView;
        /// <summary>Quarter turns for a part that bolts to a beam (F).</summary>
        int dTurns;
        /// <summary>How the part in hand stands on its beam: 0 upright on top, 1 hung underneath, 2 on its side, facing out.</summary>
        public int dStand;
        float tubeR;
        static readonly string[] StandNames = { "upright on top", "hung underneath", "on its side, facing out" };
        /// <summary>The way the part in hand points (foot to top) when bolted at `at`.</summary>
        Vector3 StandUp(Vector3 at) => dStand == 1 ? Vector3.down : dStand == 2 ? new Vector3(at.x < -0.01f ? -1f : 1f, 0f, 0f) : Vector3.up;
        /// <summary>Showing how hard each joint works (V).</summary>
        public bool StressView { get => stressView; set => stressView = value; }
        List<Joinery.Load> loads = new List<Joinery.Load>();
        float loadsAt = -1f;

        /// <summary>How hard each joint works, worked out a few times a second (not every frame).</summary>
        List<Joinery.Load> Loads()
        {
            if (Time.unscaledTime - loadsAt > 0.25f || Time.unscaledTime < loadsAt) { loadsAt = Time.unscaledTime; loads = Joinery.Loads(bp); }
            return loads;
        }

        static Color KindColour(JointKind k) => k switch
        {
            JointKind.Weld => new Color(0.95f, 0.95f, 1f, 0.95f),
            JointKind.Tack => new Color(1f, 0.62f, 0.2f, 0.95f),
            JointKind.Bolt => new Color(0.55f, 0.75f, 0.95f, 0.95f),
            _ => new Color(1f, 0.2f, 0.2f, 1f),
        };

        /// <summary>Green (easy) through yellow to red (gives first), for how hard a joint works.</summary>
        static Color StressColour(float r) => r < 0.5f ? Color.Lerp(new Color(0.3f, 0.9f, 0.45f), new Color(1f, 0.9f, 0.3f), r / 0.5f)
                                             : Color.Lerp(new Color(1f, 0.9f, 0.3f), new Color(1f, 0.2f, 0.2f), Mathf.Clamp01((r - 0.5f) / 0.5f));

        /// <summary>Every joint as a small mark in its kind's colour; in the stress view, a bigger one by how hard it works.</summary>
        void DrawJointMarks(Camera cam, Texture glowTex)
        {
            if (bp.joints.Count == 0) return;
            if (!stressView)
            {
                foreach (var j in bp.joints)
                {
                    // The simple screen shows only what's broken; joint kinds are a workshop tool.
                    if (!workshop && !jointsView && j.kind != JointKind.Broken) continue;
                    Vector2 p = Screen2(cam, j.at);
                    float r = j.kind == JointKind.Broken ? 9f : jointsView ? 8f : 4f;
                    GUI.color = KindColour(j.kind);
                    GUI.DrawTexture(new Rect(p.x - r, p.y - r, r * 2f, r * 2f), glowTex);
                }
                return;
            }
            Joinery.Load? worst = null;
            foreach (var l in Loads())
            {
                float ratio = l.Ratio(Joinery.ViewKnock);
                Vector2 p = Screen2(cam, l.joint.at);
                float r = Mathf.Lerp(6f, 16f, Mathf.Clamp01(ratio));
                GUI.color = StressColour(ratio);
                GUI.DrawTexture(new Rect(p.x - r, p.y - r, r * 2f, r * 2f), glowTex);
                if (l.canFail && (worst == null || ratio > worst.Value.Ratio(Joinery.ViewKnock))) worst = l;
            }
            foreach (var j in bp.joints) if (j.kind == JointKind.Broken) { Vector2 p = Screen2(cam, j.at); GUI.color = KindColour(j.kind); GUI.DrawTexture(new Rect(p.x - 9f, p.y - 9f, 18f, 18f), glowTex); }
            GUI.color = Color.white;
            if (worst != null)
            {
                var w = worst.Value;
                Vector2 p = Screen2(cam, w.joint.at);
                float pct = w.Ratio(Joinery.ViewKnock) * 100f;
                string fix = w.joint.kind == JointKind.Tack ? "weld or bolt it" : w.joint.kind == JointKind.Bolt ? "weld it, or brace what hangs on it" : "brace what hangs on it";
                GUI.Box(new Rect(p.x + 10f, p.y - 14f, 372f, 46f), GUIContent.none, panel);
                GUI.Label(new Rect(p.x + 16f, p.y - 10f, 360f, 40f), $"Weakest: {Joinery.Called(w.joint.kind)}, {pct:0}% of its strength in a hard landing\n" + (pct > 100f ? $"It'll give: {fix}" : "It holds"), rowSmall);
            }
        }
        void DrawWorldMarks(Camera cam)
        {
            if (Event.current.type != EventType.Repaint) return;
            var glowTex = Glow;
            DrawJointMarks(cam, glowTex);
            DrawBalance(cam, glowTex);
            if (PartTool) DrawSuggestion(cam, glowTex);
            // Snap spots: tube ends and middles, the one under the mouse bigger.
            if (dTool == DrawTool.Tube && !StretchActive)
                foreach (var s in BuildRules.Joints(bp))
                {
                    Vector2 p = Screen2(cam, s);
                    bool hot = hoverSnapped && (s - hoverPt).sqrMagnitude < 1e-4f;
                    float r = hot ? 12f : 6f;
                    GUI.color = hot ? Pal.Good : Pal.Snap;
                    GUI.DrawTexture(new Rect(p.x - r, p.y - r, r * 2f, r * 2f), glowTex);
                }
            // Up arrows on the joints: pull one up to build upwards.
            if (dTool == DrawTool.Tube && !hasStart && !StretchActive && ShowUpArrows)
                foreach (var s in BuildRules.Joints(bp))
                {
                    Vector2 a = Screen2(cam, s), b = Screen2(cam, s + Vector3.up * UpTip);
                    if (Vector2.Distance(a, FakeMouse ?? Event.current.mousePosition) > 150f) continue;   // only the arrows near the mouse: no forest of them
                    bool hot = hoverUp && (s - hoverPt).sqrMagnitude < 1e-4f;
                    GUI.color = hot ? Pal.Good : new Color(Pal.Snap.r, Pal.Snap.g, Pal.Snap.b, 0.75f);
                    for (int i = 1; i < 5; i++) { Vector2 q = Vector2.Lerp(a, b, i / 5f); GUI.DrawTexture(new Rect(q.x - 2.5f, q.y - 2.5f, 5f, 5f), glowTex); }
                    float r = hot ? 11f : 7f;
                    GUI.DrawTexture(new Rect(b.x - r, b.y - r, r * 2f, r * 2f), glowTex);
                }
            // Where a new tube would start.
            if (dTool == DrawTool.Tube && !orbiting && !StretchActive)
            {
                Vector2 p = Screen2(cam, hasStart ? startPt : hoverPt);
                GUI.color = Pal.Start;
                GUI.DrawTexture(new Rect(p.x - 8f, p.y - 8f, 16f, 16f), glowTex);
            }
            // Axle clamp spots, free hubs, axles taking springs.
            if (HoldMount == Mount.Rails && hoverPt != Vector3.zero)
            {
                AxleFits(hoverPt.z, out _, out var clamps);
                foreach (var c in clamps)
                {
                    Vector2 p = Screen2(cam, c);
                    GUI.color = hoverValid ? Pal.Good : Pal.Bad;
                    GUI.DrawTexture(new Rect(p.x - 11f, p.y - 11f, 22f, 22f), glowTex);
                }
            }
            if (HoldMount == Mount.Hub)
                foreach (var h in FreeHubs())
                {
                    Vector2 p = Screen2(cam, h + Vector3.up * 0.3f);
                    float pulse = 12f + 3f * Mathf.Sin(Time.unscaledTime * 6f);
                    GUI.color = (h - hoverPt).sqrMagnitude < 1e-4f && hoverValid ? Pal.Good : Pal.Target;
                    GUI.DrawTexture(new Rect(p.x - pulse, p.y - pulse, pulse * 2f, pulse * 2f), glowTex);
                }
            // The part or tube under the mouse, for taking off.
            if (hoverIndex >= 0 && (dTool == DrawTool.Erase || !hasStart) && !stretching)
            {
                var p = bp.parts[hoverIndex];
                if (p.IsTube)
                {
                    for (int i = 0; i <= 10; i++)
                    {
                        Vector2 s = Screen2(cam, Vector3.Lerp(p.position, p.end, i / 10f));
                        GUI.color = dTool == DrawTool.Erase ? Pal.Bad : Pal.Hover;
                        GUI.DrawTexture(new Rect(s.x - 7f, s.y - 7f, 14f, 14f), glowTex);
                    }
                }
            }
            // Joins flash for a moment when something goes on.
            for (int i = flashes.Count - 1; i >= 0; i--)
            {
                float age = Time.unscaledTime - flashes[i].born;
                if (age > 0.6f) { flashes.RemoveAt(i); continue; }
                Vector2 p = Screen2(cam, flashes[i].local);
                float r = 10f + age * 70f;
                GUI.color = new Color(Pal.Flash.r, Pal.Flash.g, Pal.Flash.b, 1f - age / 0.6f);
                GUI.DrawTexture(new Rect(p.x - r, p.y - r, r * 2f, r * 2f), glowTex);
            }
            GUI.color = Color.white;
        }

        void DrawCursorTag(Camera cam, Vector2 m, bool overUi)
        {
            if (overUi || orbiting || stretching) return;
            string text = null; bool good = hoverValid;
            if (dTool == DrawTool.Tube && hasStart)
            {
                float len = (hoverPt - startPt).magnitude;
                float kg = len * TubeSizes.KgPerMetre(TubeSizes.All[tubeSize]) * (mirror && BuildRules.HasTwin(startPt, hoverPt) ? 2f : 1f);
                text = hoverWhy ?? $"{len:0.00} m   {kg:0.0} kg {MaterialStock.Name(TubeSizes.MatOf(TubeSizes.All[tubeSize])).ToLowerInvariant()}" + (mirror && BuildRules.HasTwin(startPt, hoverPt) ? "  (x2 mirrored)" : "");
            }
            else if (dTool == DrawTool.Tube && hoverSnapped && !stretching && TubeEnds().Any(s => Same(s, hoverPt)))
            { text = "Drag: new beam from here     Shift+drag: stretch this end"; good = true; }
            else if (hoverIndex >= 0 && (dTool == DrawTool.Erase || dTool == DrawTool.Tube))
            {
                var p = bp.parts[hoverIndex];
                text = p.IsTube ? $"{(p.IsWood ? "Timber" : "Steel beam")} {p.Length:0.00} m, {TubeSizes.Names[TubeSizes.IndexOf(p.Diameter)]}   right-click: take off"
                    : $"{PartCatalog.Get(p.part)?.name}   right-click: take off   X: move   F: turn";
                good = true;
            }
            else if (dTool == DrawTool.Stretch) text = stretching ? null : hoverValid ? "Drag this end to stretch the beam (or move the joint)" : "Point at a beam end";
            else if (dTool != DrawTool.Tube && moving == null && SwapTarget() is PartPlacement sw) { text = $"Click to swap: the {PartCatalog.Get(sw.part)?.name.ToLowerInvariant()} goes back in the bin"; good = true; }
            else if (dTool != DrawTool.Tube) text = hoverValid ? (moving != null ? "Click to put it here   Esc: leave it where it was" : "Click to bolt it on") : hoverWhy;
            if (string.IsNullOrEmpty(text)) return;
            var style = good ? tagGood : tagBad;
            var size = style.CalcSize(new GUIContent(text));
            float x = Mathf.Min(m.x + 18f, Screen.width - size.x - 16f);
            GUI.Box(new Rect(x, m.y + 16f, size.x + 12f, 24f), text, style);
        }

        /// <summary>
        /// The one thing to do next (from <see cref="BuildGuide"/>, worded for this screen), which group it's in, and
        /// the tool (and kind of part) it needs.
        /// </summary>
        string NextStep(out bool done, out int step, out DrawTool tool, out PartKind? kind)
        {
            var need = BuildGuide.Next(bp);
            done = need == null; kind = need?.kind; tool = kind.HasValue ? ToolFor(kind.Value) : DrawTool.Tube;
            step = need != null ? (int)need.category + 1 : 6;
            if (need == null) { tool = dTool; return "Ready! Press T to test drive it off the stand. Or keep going: extras, a roll hoop, or the workshop tools."; }
            return need.id switch
            {
                "rails" when !bp.parts.Any(p => p.IsTube) => "Lay a rail: press on the grid and drag from back to front, then let go. Mirror lays the other side too.",
                "rails" => "Rails run front to back, at least 1 m long, one each side of the yellow centre line.",
                "crossbars" => "Join the rails: drag from a glowing spot on one rail straight across to the other.",
                "front axle" => "Put on the front axle: click across the rails near the front.",
                "rear axle" => "Now the rear axle: click across the rails near the back. The gap is your wheelbase.",
                "wheels" => "Wheels: click each glowing axle end.",
                "seat" => "A seat: click a bar across to bolt it on.",
                "engine" => "An engine: click a bar across (near the back balances best).",
                "tank" => "A fuel tank: click a beam to bolt it on. Then pour some petrol in from a jerry can.",
                _ => need.how + ".",
            };
        }

        /// <summary>The one standard size of each that the simple screen lays.</summary>
        public const int SteelSize = 1, WoodSize = 3;

        void DrawTopBar()
        {
            float x0 = DBinW + 20f, w = Screen.width - DBinW - 32f;
            GUI.Box(new Rect(x0, 8f, w, DTopBarH - 8f), GUIContent.none, panel);
            // The tab you're on, then one thing it still needs (any of them, in any order), in big plain words.
            var tab = listTab == BuildTab.All ? BuildChecks.Guess(bp) : listTab;
            var todo = BuildChecks.For(bp, tab).FirstOrDefault(c => !c.done);
            bool done = todo == null;
            string next = done ? $"It works as {(tab == BuildTab.Vehicle ? "a vehicle" : tab == BuildTab.Trailer ? "a trailer" : "a machine")}. Press T to try it, or keep building: nothing here is finished until you say so." : todo.label + ": " + todo.how + ".";
            var badge = new Rect(x0 + 10f, 16f, 92f, DTopBarH - 24f);
            GUI.Box(badge, done ? "WORKS" : tab.ToString().ToUpperInvariant(), done ? tagGood : stepBadge);
            GUI.Label(new Rect(x0 + 114f, 12f, w - 130f, 22f), $"BUILD  ·  {(onLift.displayName == "Build stand" ? (bp.parts.Exists(p => p.IsTube) ? "so far it looks like " + BuildGuide.Called(BuildGuide.Purpose(bp)) : "starting from nothing") : onLift.displayName)}", head);
            // Long steps get a smaller font rather than a cut-off second line.
            var stepRect = new Rect(x0 + 114f, 30f, w - 130f, DTopBarH - 34f);
            int full = stepText.fontSize;
            while (stepText.fontSize > 12 && stepText.CalcHeight(new GUIContent(next), stepRect.width) > stepRect.height) stepText.fontSize--;
            GUI.Label(stepRect, next, stepText);
            stepText.fontSize = full;
            // A joint that will give in a hard landing: one plain line under the bar (the stress view shows which).
            if (!stressView && Time.unscaledTime - weakAt > 0.5f) { weakAt = Time.unscaledTime; var wk = Joinery.Weakest(bp, Joinery.ViewKnock); weakLine = wk.HasValue && wk.Value.Ratio(Joinery.ViewKnock) > 1f ? (wk.Value.joint.kind == JointKind.Tack ? "A tacked joint will give in a hard landing: weld or bolt it (V shows which)" : "A joint will give in a hard landing: brace what hangs on it (V shows which)") : null; }
            if (weakLine != null && !Notice.Visible) GUI.Box(new Rect(x0 + w * 0.5f - 300f, DTopBarH + 6f, 600f, 28f), weakLine, tagBad);
        }

        float weakAt = -1f;
        string weakLine;
        GUIStyle stepText, stepBadge;

        void DrawInfoPanel()
        {
            float x = Screen.width - DInfoW - 8f;
            Rect r = new Rect(x, 8f, DInfoW, Screen.height - DBottomH - 24f);
            GUI.Box(r, GUIContent.none, panel);
            float y = 14f;
            GUI.Label(new Rect(x + 12f, y, DInfoW - 20f, 22f), "THE MACHINE", title); y += 28f;

            Balance(out float mass, out Vector3 com);
            var axles = Own(PartKind.Axle).OrderByDescending(a => a.position.z).ToList();
            float wb = axles.Count >= 2 ? axles[0].position.z - axles[axles.Count - 1].position.z : 0f;
            float track = axles.Count > 0 ? PartCatalog.Get(axles[0].part)?.axle?.track ?? 0f : 0f;
            string balance = axles.Count >= 2 && wb > 0.1f
                ? $"{Mathf.Clamp01((com.z - axles[1].position.z) / wb) * 100f:0}% on the front"
                : mass > 0f ? $"{com.z:+0.00;-0.00} m fwd" : "-";
            void Stat(string k, string v) { GUI.Label(new Rect(x + 12f, y, 130f, 20f), k, dim); GUI.Label(new Rect(x + 130f, y, DInfoW - 136f, 20f), v, keyVal); y += 21f; }
            Stat("Weight", mass > 0f ? $"{mass:0} kg" : "-");
            Stat("Balance", balance);
            Stat("Centre height", mass > 0f ? $"{com.y:0.00} m" : "-");
            Stat("Wheelbase", wb > 0f ? $"{wb:0.00} m" : "-");
            Stat("Track", track > 0f ? $"{track:0.00} m" : "-");
            Stat("Beams", $"{bp.parts.Count(p => p.IsTube)} pieces, {TubeMetres:0.0} m");
            Stat("Steel in it", $"{SteelUsed:0.0} kg");
            y += 10f;

            GUI.Label(new Rect(x + 12f, y, DInfoW - 20f, 22f), "TO DRIVE IT NEEDS", title); y += 26f;
            bool steering = Own(PartKind.Axle).Any(a => PartCatalog.Get(a.part)?.axle?.steering ?? false);
            foreach (var n in BuildGuide.Needs(bp))
            {
                GUI.Label(new Rect(x + 12f, y, 24f, 20f), n.done ? "✓" : "○", n.done ? hint : dim);
                GUI.Label(new Rect(x + 34f, y, DInfoW - 40f, 20f), n.label, n.done ? keyVal : dim);
                y += 21f;
            }
            if (Own(PartKind.Axle).Count() == 2 && !steering) { GUI.Label(new Rect(x + 12f, y, DInfoW - 20f, 36f), "Heads up: neither axle steers. It'll only go straight.", warn); y += 38f; }
            if (Own(PartKind.Axle).Count() == 2 && axles[0].part != PartIds.MicroFrontAxle && steering) { GUI.Label(new Rect(x + 12f, y, DInfoW - 20f, 36f), "The steering axle is at the back: it'll steer like a forklift.", warn); y += 38f; }

            y += 8f;
            // Only the keys that do something right now: what's in hand first, then the view, then the rest.
            bool part = PartTool, moving = Moving, overPart = hoverIndex >= 0 && hoverIndex < bp.parts.Count;
            GUI.Label(new Rect(x + 12f, y, DInfoW - 20f, 22f), moving ? "MOVING A PART" : part ? "PART IN HAND" : dTool == DrawTool.Stretch ? "STRETCHING" : "BEAM IN HAND", head); y += 22f;
            var rows = keyRowsBuf; rows.Clear();
            if (moving) { rows.Add(("Click", "put it down here")); rows.Add(("Esc", "leave it where it was")); }
            else if (part)
            {
                rows.Add(("Click", "bolt it on where it shows green"));
                rows.Add(("Click a part", "swap it for this one"));
                if (HoldMount == Mount.OnBeam) { rows.Add(("F", "turn it")); rows.Add(("G", $"how it sits: {StandNames[dStand]}")); }
                rows.Add(("Esc", "back to beams"));
            }
            else if (dTool == DrawTool.Stretch) { rows.Add(("Drag an end", "make the beam longer or shorter")); rows.Add(("R / Esc", "back to laying beams")); }
            else
            {
                rows.Add(("Drag", "lay a beam (or click, click to chain)"));
                rows.Add(("Tab", "beam size"));
                rows.Add(("M", mirror ? "mirror is on" : "mirror is off"));
                rows.Add(("R", "stretch a beam"));
                rows.Add(("Ctrl", "hold for no snapping"));
            }
            if (!moving && overPart)
            {
                rows.Add(("X", "move this part"));
                if (!bp.parts[hoverIndex].IsTube) rows.Add(("F", "turn this part"));
                rows.Add(("Right-click", "take it off"));
            }
            KeyRows("", rows, x, ref y);
            rows.Clear();
            rows.Add(("Arrow", "pull a dot's arrow up to build up"));
            rows.Add(("Right drag", "turn the view"));
            rows.Add(("Middle drag", "slide the view"));
            rows.Add(("Wheel", "zoom"));
            KeyRows("VIEW", rows, x, ref y);
            rows.Clear();
            rows.Add(("V", stressView ? "stress view is on" : "stress view"));
            rows.Add(("Ctrl+Z / Y", "undo / redo"));
            KeyRows("ANY TIME", rows, x, ref y);
            GUI.Label(new Rect(x + 12f, y + 2f, DInfoW - 20f, 34f), "Dots: orange tacked, blue bolted, white welded, red broken", rowSmall);
        }

        readonly List<(string key, string what)> keyRowsBuf = new List<(string key, string what)>();
        GUIStyle keyChip;
        /// <summary>A little heading, then one row per key: the key in a chip on the left, what it does beside it.</summary>
        void KeyRows(string heading, List<(string key, string what)> rows, float x, ref float y)
        {
            if (keyChip == null)
            {
                keyChip = new GUIStyle(GUI.skin.box) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(4, 4, 1, 1) };
                keyChip.normal.textColor = new Color(0.95f, 0.85f, 0.55f);
            }
            if (heading.Length > 0) { y += 6f; GUI.Label(new Rect(x + 12f, y, DInfoW - 20f, 18f), heading, dim); y += 18f; }
            foreach (var (key, what) in rows)
            {
                float kw = Mathf.Clamp(keyChip.CalcSize(new GUIContent(key)).x + 4f, 26f, 92f);
                GUI.Box(new Rect(x + 12f, y + 1f, kw, 18f), key, keyChip);
                GUI.Label(new Rect(x + 18f + kw, y, DInfoW - 30f - kw, 20f), what, rowSmall);
                y += 21f;
            }
        }

        /// <summary>What the try-it button says: a trailer gets taken out, a machine set down to work, anything else test-driven.</summary>
        string TryLabel => !DrawMode || bp == null ? "T  Test drive" : BuildGuide.Purpose(bp) switch { BuildPurpose.Trailer => "T  Take it out", BuildPurpose.Machine => "T  Set it to work", _ => "T  Test drive" };
        GUIStyle rowFit;

        void DrawBottomBar()
        {
            float w = Screen.width - DBinW - 32f;
            Rect r = new Rect(DBinW + 20f, Screen.height - DBottomH - 6f, w, DBottomH);
            GUI.Box(r, GUIContent.none, panel);
            float x = r.x + 10f, y = r.y + 9f, h = 40f;
            bool Btn(string label, float bw, bool on = false) { bool c = GUI.Button(new Rect(x, y, bw, h), label, on ? chosen : button); x += bw + 6f; return c; }
            // One bar for everyone: undo and redo, both sides, the strength view, the workshop extras, then try it and done.
            if (Btn("Undo", 64f)) Undo();
            if (Btn("Redo", 64f)) Redo();
            x += 6f;
            if (Btn(mirror ? "M  Both sides: on" : "M  Both sides: off", 160f, mirror)) { mirror = !mirror; Notice.Show(mirror ? "Both sides: you build one side and the other side copies" : "Both sides off: one side at a time"); }
            if (Btn("V  Strength", 110f, stressView)) stressView = !stressView;
            if (Btn("Connections", 120f, jointsView)) { jointsView = !jointsView; if (jointsView) Notice.Show("Connections: orange tacked, blue bolted, white welded, red broken"); }
            if (Btn("Balance", 90f, balanceView)) balanceView = !balanceView;
            if (Btn("Workshop", 96f, workshop)) Workshop = !workshop;
            float right = r.xMax - 10f - 150f - 6f - 110f;
            if (right - x > 160f) GUI.Label(new Rect(x + 8f, y + 2f, right - x - 14f, h), "Right drag: turn    Wheel: zoom\nPull a dot's arrow up to build up", rowSmall);
            x = right;
            if (Btn(TryLabel, 150f)) TestDrive();
            if (Btn($"{LeaveBtn}  Done", 110f)) Done();
        }
    }
}
