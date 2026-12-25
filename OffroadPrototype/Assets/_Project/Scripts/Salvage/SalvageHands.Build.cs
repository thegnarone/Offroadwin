using System.Linq;
using System.Collections.Generic;
using Offroad.Audio;
using Offroad.Building;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Tools;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// Building with your hands. Carry a part up to a machine and it shows, see-through, where it would go: hold the
    /// button to bolt it there. Take a length of steel or timber off the rack, click where it starts and where it ends.
    /// With nothing in your hands, hold the button on anything that's on there to take it off.
    /// What's allowed is BuildRules; who makes the change is LiveBuild.
    /// </summary>
    public partial class SalvageHands
    {
        const float BoltSeconds = 1.3f, CutSeconds = 3f, WorkReach = 3.1f;

        // A part in your hands and the place for it.
        PickupTruck buildOn;
        Vector3 buildAt, buildUp = Vector3.up; string buildWhy; float buildYaw;
        bool snapped;
        // Something on a machine that you could take off.
        PickupTruck offFrom; PartPlacement offPart; string offWhy;
        // A joint you could work on: bolt a tack (wrench), a new bolt in a broken one (wrench), a board over broken timber (axe).
        BuildJoint offJoint; BuildOp.Kind jointDo; string jointSay;
        /// <summary>Timber a board over a split joint takes.</summary>
        public const float BoardKg = 2f;
        // Either way: how far along the bolting is.
        float turning, boltClick; bool buildWas, waiting;

        // A length in your hands.
        public bool Beaming { get; private set; }
        int beamSize = 1;
        bool beamMirror = true, secondWas;
        Vector3? beamStart;
        PickupTruck beamOn;
        Vector3 beamAt; bool beamSeen; string beamWhy;
        /// <summary>How far above rail height a beam starts when it starts in open air (scroll), and the scroll not yet used.</summary>
        float beamRaise, raiseScroll;

        GameObject partGhost, beamGhost, twinGhost, startDot, inHand; string partGhostId;

        /// <summary>Tests: what is aimed at.</summary>
        public bool BuildSnapped => snapped;
        public string BuildWhy => buildWhy;
        public bool BeamSeen => beamSeen;
        public Vector3 BeamAt => beamAt;
        public Vector3? BeamStart => beamStart;
        public PartPlacement TakingOff => offPart;
        public BuildJoint AtJoint => offJoint;

        /// <summary>On foot beside a build with something to do there: the camera comes in over your shoulder.</summary>
        public static bool AtABuild { get; private set; }
        float lookedNear;

        static bool Beside(Vector3 spot, OnFootPlayer me)
        {
            Vector3 d = spot - me.transform.position;
            return d.x * d.x + d.z * d.z < 2.2f * 2.2f && Mathf.Abs(d.y) < 3f;
        }

        void NoteBuild(OnFootPlayer me)
        {
            if (Time.time < lookedNear && Time.time > lookedNear - 1f) return;
            lookedNear = Time.time + 0.2f;
            float near = AtABuild ? 4.2f : 3.4f;   // (doesn't flick in and out at the edge)
            AtABuild = false;
            if (me == null) return;
            if (Beside(LiveBuild.Rack, me) || Beside(LiveBuild.Shelf, me) || Beside(LiveBuild.Welder, me)) { AtABuild = true; return; }
            if (!HasWrench || Carrying != null && (Carrying.IsBundle || Carrying.DragOnly || !BuildRules.Goes(PartCatalog.Get(Carrying.partId)))) return;
            foreach (var t in LiveBuild.Builds)
                if ((t.transform.position - me.transform.position).sqrMagnitude < near * near && LiveBuild.Busy(t) == null) { AtABuild = true; return; }
        }

        static bool HasWrench => Hotbar.Has(Tool.Wrench);

        static Ray LocalLook(Camera cam, PickupTruck t)
        {
            var tr = t.transform;
            return new Ray(tr.InverseTransformPoint(cam.transform.position), tr.InverseTransformDirection(cam.transform.forward));
        }

        /// <summary>In reach, and in front of you rather than between you and the camera.</summary>
        static bool Reachable(OnFootPlayer me, Camera cam, Vector3 world, float reach)
        {
            Vector3 body = me.transform.position + Vector3.up;
            Vector3 flat = world - body; flat.y *= 0.5f;
            return flat.magnitude < reach && Vector3.Dot(world - body, cam.transform.forward) > -0.6f;
        }

        static bool LiftingHelp(OnFootPlayer me) => LiveBuild.Hoist && LoosePart.InDropZone(me.transform.position) || LiveBuild.FriendsNear(me.transform.position) > 0;

        void AimBuild(OnFootPlayer me)
        {
            snapped = false; beamSeen = false; OnFootPlayer.NoSprint = false; BuildRules.Fine = false;
            var wasPart = offPart; var wasJoint = offJoint; offPart = null; offFrom = null; offWhy = null; offJoint = null; jointSay = null;
            var cam = Camera.main;
            if (cam == null || waiting) { HideBuildGhosts(); HideSpots(); return; }
            if (Beaming) AimBeam(me, cam);
            else if (Carrying != null) AimPart(me, cam);
            else if (aimPart == null && aimWreck == null && aimTool == null && aimThing == null && aimSpot == null) AimOff(me, cam);
            OnFootPlayer.NoSprint = BuildRules.Fine && (snapped || Beaming); BuildRules.Fine = false;   // only while aiming: the host's own build checks always snap
            if (wasPart != null && (offPart == null || !BuildRules.Same(wasPart, offPart))) turning = 0f;
            if (wasJoint != null && (offJoint == null || offJoint.a != wasJoint.a || offJoint.b != wasJoint.b)) turning = 0f;
            if (snapped && Carrying != null && (passOn != buildOn || Time.time > passAgain)) PassThrough(Carrying, buildOn);
            ShowBuildGhosts();
            ShowSpots(me);
        }

        PickupTruck passOn; float passAgain;

        /// <summary>What you are holding up to a build doesn't shove the build away. (Null: it does again.)</summary>
        void PassThrough(LoosePart lp, PickupTruck on)
        {
            if (lp == null) { passOn = null; return; }
            var mine = lp.GetComponentsInChildren<Collider>();
            if (passOn != null && passOn != on) Pair(mine, passOn, false);
            passOn = on;
            passAgain = Time.time + 0.5f;   // (again now and then: a friend's change gives the build new colliders)
            if (on != null) Pair(mine, on, true);
        }

        static void Pair(Collider[] mine, PickupTruck t, bool ignore)
        {
            foreach (var c in t.GetComponentsInChildren<Collider>())
                if (c != null) foreach (var m in mine) if (m != null && m != c) Physics.IgnoreCollision(m, c, ignore);
        }

        void AimPart(OnFootPlayer me, Camera cam)
        {
            if (pushing != null || Carrying.DragOnly || Carrying.IsBundle || Junk.Is(Carrying.partId) || !BuildRules.Goes(PartCatalog.Get(Carrying.partId))) return;
            BuildRules.Fine = InputReader.Instance != null && InputReader.Instance.Sprint;
            foreach (var t in LiveBuild.Builds)
            {
                if ((t.transform.position - me.transform.position).sqrMagnitude > 36f) continue;
                var bp = BlueprintOf(t);
                float yaw = BuildRules.RuleOf(PartCatalog.Get(Carrying.partId))?.mount == Mount.OnBeam ? Turns * TurnStep : 0f;
                if (bp == null || !BuildRules.Spot(bp, Carrying.partId, LocalLook(cam, t), yaw, LiftingHelp(me), out var at, out var up, out var why)) continue;
                if (!Reachable(me, cam, t.transform.TransformPoint(at), WorkReach)) continue;
                snapped = true; buildOn = t; buildAt = at; buildYaw = yaw; buildUp = up;
                buildWhy = LiveBuild.Busy(t) ?? why;
                HasSpot = false; TooHigh = false;
                return;
            }
        }

        void AimOff(OnFootPlayer me, Camera cam)
        {
            var bar = Hotbar.Instance;
            if (bar == null || bar.Current != Tool.Hands && bar.Current != Tool.Wrench && bar.Current != Tool.Axe) return;
            foreach (var t in LiveBuild.Builds)
            {
                if ((t.transform.position - me.transform.position).sqrMagnitude > 36f) continue;
                var bp = BlueprintOf(t);
                if (bp == null) continue;
                if (AimJoint(me, cam, t, bp, bar.Current)) return;
                if (bar.Current == Tool.Axe) continue;
                var p = BuildRules.Pointed(bp, LocalLook(cam, t));
                if (p == null) continue;
                Vector3 mid = p.IsTube ? (p.position + p.end) * 0.5f : p.position;
                if (!Reachable(me, cam, t.transform.TransformPoint(mid), WorkReach + (p.IsTube ? p.Length * 0.5f : 0f))) continue;
                offFrom = t; offPart = p;
                offWhy = LiveBuild.Busy(t) ?? BuildRules.HeldBy(bp, p);
                return;
            }
        }

        /// <summary>
        /// Looking right at a joint that something can be done to (or that's broken): what, with the tool in your hand.
        /// Field work: a wrench bolts tacked steel or puts a new bolt in a broken bolted joint; an axe and a board mend
        /// split timber. Broken tacks and welds need the welder in the shop.
        /// </summary>
        bool AimJoint(OnFootPlayer me, Camera cam, PickupTruck t, Blueprint bp, Tool tool)
        {
            var look = LocalLook(cam, t);
            BuildJoint best = null; float near = 0.14f;
            foreach (var j in bp.joints)
            {
                bool broken = j.kind == JointKind.Broken;
                if (!broken && !(tool == Tool.Wrench && Joinery.Boltable(bp, j))) continue;
                Vector3 to = j.at - look.origin;
                float along = Vector3.Dot(to, look.direction);
                if (along < 0f) continue;
                float d = (to - look.direction * along).magnitude;
                if (d < near && Reachable(me, cam, t.transform.TransformPoint(j.at), WorkReach)) { near = d; best = j; }
            }
            if (best == null) return false;
            offFrom = t; offJoint = best;
            string where = $"{BuildRules.NameOf(bp.ById(best.a))} to {BuildRules.NameOf(bp.ById(best.b)).ToLowerInvariant()}";
            string busy = LiveBuild.Busy(t);
            if (best.kind != JointKind.Broken) { jointDo = BuildOp.Kind.Bolt; jointSay = $"{where}, tacked"; offWhy = busy; return true; }
            jointDo = BuildOp.Kind.Fix;
            bool wood = Joinery.Wooden(bp, best);
            jointSay = $"{where}, {(wood ? "split" : "broken")}";
            if (!Joinery.FieldFix(bp, best)) offWhy = "Broken weld: weld it back at the shop";
            else if (wood && tool != Tool.Axe) offWhy = "Take your axe and a board to it";
            else if (wood && MaterialStock.Kg(MatKind.Timber) < BoardKg) offWhy = $"Needs a board: {BoardKg:0} kg of timber";
            else if (!wood && tool != Tool.Wrench) offWhy = "A new bolt goes in with the wrench";
            else offWhy = busy;
            return true;
        }

        void AimBeam(OnFootPlayer me, Camera cam)
        {
            PickupTruck near = null; float best = 5.5f;
            BuildRules.Fine = InputReader.Instance != null && InputReader.Instance.Sprint;
            foreach (var t in LiveBuild.Builds)
            {
                float d = Vector3.Distance(t.transform.position, me.transform.position);
                if (d < best) { best = d; near = t; }
            }
            if (near != beamOn) { beamOn = near; beamStart = null; }
            if (near == null) return;
            var bp = BlueprintOf(near);
            if (bp == null || !BuildRules.BeamPoint(bp, LocalLook(cam, near), beamStart, LiveBuild.Limits, beamRaise, out beamAt)) return;
            if (!Reachable(me, cam, near.transform.TransformPoint(beamAt), beamStart.HasValue ? 5f : 4f)) return;
            beamSeen = true;
            beamWhy = LiveBuild.Busy(near);
            if (beamWhy != null || !beamStart.HasValue) return;
            beamWhy = BuildRules.WhyNotBeam(bp, beamStart.Value, beamAt, LiveBuild.Limits);
            float size = TubeSizes.All[beamSize], kg = BuildRules.BeamKg(beamStart.Value, beamAt, size, beamMirror);
            var mat = TubeSizes.MatOf(size);
            if (beamWhy == null && MaterialStock.Kg(mat) + 0.001f < kg)
                beamWhy = $"Needs {kg:0.0} kg of {MaterialStock.Name(mat).ToLowerInvariant()}, you have {MaterialStock.Kg(mat):0.0} ({(mat == MatKind.Timber ? "saw logs at the workbench" : "grind scrap")} for more)";
        }

        // The blueprint is read from text: keep the last one read for each machine.
        static readonly Dictionary<PickupTruck, (string json, Blueprint bp)> read = new Dictionary<PickupTruck, (string, Blueprint)>();
        static Blueprint BlueprintOf(PickupTruck t)
        {
            var asm = t.GetComponent<VehicleAssembly>();
            if (asm == null || string.IsNullOrEmpty(asm.blueprintJson)) return null;
            if (read.TryGetValue(t, out var was) && ReferenceEquals(was.json, asm.blueprintJson)) return was.bp;
            if (read.Count > 24) read.Clear();
            var bp = asm.Blueprint;
            read[t] = (asm.blueprintJson, bp);
            return bp;
        }

        // ------------------------------------------------------------------ doing it

        /// <summary>Building work for this frame. True if the buttons were used here.</summary>
        bool BuildUpdate(OnFootPlayer me, InputReader input, float dt)
        {
            bool press = input.Primary && !buildWas, second = input.Secondary && !secondWas;
            buildWas = input.Primary; secondWas = input.Secondary;
            if (Beaming) { BeamUpdate(me, input, press, second); return true; }
            if (snapped) primaryWas = input.Primary;   // looking away with the button still down isn't a click
            if (waiting) return true;
            if (offJoint != null && Carrying == null) return JointUpdate(input, press, dt);
            bool on = snapped && Carrying != null, off = offPart != null && Carrying == null;
            if (!on && !off) { turning = 0f; return false; }
            if (!input.Primary) { turning = 0f; return false; }   // (letting go of something grabbed is dealt with elsewhere)
            string why = on ? buildWhy : offWhy;
            if (why == null && !HasWrench) why = "You need a wrench for that. Try the toolbox on the bench";
            if (why != null) { if (press) Notice.Show(why); turning = 0f; return true; }
            if (off && !press && turning <= 0f) return true;   // held since before you looked here
            working = true;
            bool cut = off && offPart.IsTube && offPart.welded;
            float speed = cut ? 1f : BoltTuning.Speed(Offroad.Crafting.Workbench.BestTool);
            turning += dt * speed / (cut ? CutSeconds : BoltSeconds);
            Vector3 at = (on ? buildOn : offFrom).transform.TransformPoint(on ? buildAt : offPart.IsTube ? (offPart.position + offPart.end) * 0.5f : offPart.position + Vector3.up * 0.3f);
            if ((boltClick -= dt) <= 0f)
            {
                boltClick = cut ? 0.12f : 0.14f / speed;
                if (cut) { JoinFx.Sparks(at, Vector3.up, 7, Random.Range(1, 99999)); Sfx.At("clink", at, 0.35f, Random.Range(1.4f, 1.9f), 4f); }
                else Sfx.At("ratchet", at, 0.6f, 1f, 3f);
            }
            if (turning < 1f) return true;
            turning = 0f;
            if (on) BoltOn(me, at); else TakeOff(at);
            return true;
        }


        /// <summary>Holding the button on a joint: a wrench turning a bolt in, or an axe knocking a board over a split.</summary>
        bool JointUpdate(InputReader input, bool press, float dt)
        {
            if (!input.Primary) { turning = 0f; return false; }
            if (offWhy != null) { if (press) Notice.Show(offWhy); turning = 0f; return true; }
            if (!press && turning <= 0f) return true;   // held since before you looked here
            working = true;
            bool wood = jointDo == BuildOp.Kind.Fix && Joinery.Wooden(BlueprintOf(offFrom), offJoint);
            float speed = wood ? 1f : BoltTuning.Speed(Offroad.Crafting.Workbench.BestTool);
            turning += dt * speed / (wood ? CutSeconds : BoltSeconds);
            Vector3 at = offFrom.transform.TransformPoint(offJoint.at);
            if ((boltClick -= dt) <= 0f)
            {
                boltClick = wood ? 0.45f : 0.14f / speed;
                if (wood) { Sfx.At("chop", at, 0.5f, Random.Range(1.2f, 1.4f), 4f); Wilderness.Chips.Burst(at, Wilderness.Chips.Wood, 3, 1.5f); }
                else Sfx.At("ratchet", at, 0.6f, 1f, 3f);
            }
            if (turning < 1f) return true;
            turning = 0f;
            var t = offFrom; var j = offJoint; var kind = jointDo;
            if (wood && !MaterialStock.Take(MatKind.Timber, BoardKg)) { Notice.Show($"Needs a board: {BoardKg:0} kg of timber"); return true; }
            waiting = true;
            LiveBuild.Ask(t, new BuildOp { kind = kind, spot = true, part = new PartPlacement(PartIds.Tube, j.at, 1f) }, (ok, why, _) =>
            {
                waiting = false;
                if (!ok) { if (wood) MaterialStock.Add(MatKind.Timber, BoardKg); if (why != null) Notice.Show(why); return; }
                Sfx.At("clink", at, 0.7f, 0.9f, 3f);
                Notice.Show(kind == BuildOp.Kind.Bolt ? "Bolted: stronger than a tack, and a wrench mends it anywhere" : wood ? "A board over the split: it'll hold" : "A new bolt in: it'll hold");
            });
            return true;
        }
        void BoltOn(OnFootPlayer me, Vector3 at)
        {
            var lp = Carrying; var t = buildOn;
            waiting = true;
            // The part in your hands is right where the bolted-on copy appears. Left solid, the two overlap for a moment
            // and the physics shoves the whole machine aside (it was up to 20 cm per part). So it goes ghost while it's fitted.
            var held = lp != null ? lp.GetComponentsInChildren<Collider>() : new Collider[0];
            var wasOn = new bool[held.Length];
            for (int i = 0; i < held.Length; i++) { wasOn[i] = held[i].enabled; held[i].enabled = false; }
            LiveBuild.Ask(t, new BuildOp { kind = BuildOp.Kind.Add, part = new PartPlacement(lp.partId, buildAt, lp.condition) { turn = BuildRules.TurnFor(buildUp, buildYaw) }, help = LiftingHelp(me) }, (ok, why, _) =>
            {
                waiting = false;
                if (!ok) { for (int i = 0; i < held.Length; i++) if (held[i] != null) held[i].enabled = wasOn[i]; Notice.Show(why); return; }
                string name = lp != null && lp.Spec != null ? lp.Spec.name : "It";
                if (lp != null)
                {
                    if (Carrying == lp) { Ignore(lp, false); Carrying = null; HasSpot = false; HideMarker(); OnFootPlayer.SpeedScale = 1f; }
                    lp.Consume();
                }
                grabbed = false;
                Sfx.At("clunk", at, 0.8f, Random.Range(0.92f, 1.08f), 3f);
                JoinFx.Sparks(at, Vector3.up, 12, Random.Range(1, 99999));
                var bp = t != null ? BlueprintOf(t) : null;
                bool rolls = bp != null && VehicleFactory.OwnGearComplete(bp);
                Notice.Show($"{name} is on" + (rolls ? ". It stands on its own wheels now" : ""));
            });
        }

        void TakeOff(Vector3 at)
        {
            var t = offFrom; var p = offPart;
            waiting = true;
            LiveBuild.Ask(t, new BuildOp { kind = BuildOp.Kind.TakeOff, part = p }, (ok, why, off) =>
            {
                waiting = false;
                if (!ok || off == null) { if (why != null) Notice.Show(why); return; }
                Sfx.At("clink", at, 0.7f, 0.9f, 3f);
                if (off.IsTube)
                {
                    var mat = off.Mat;
                    float kg = off.TubeKg * (off.welded ? BuildRules.CutShare : 1f);
                    MaterialStock.Add(mat, kg);
                    string what = MaterialStock.Name(mat).ToLowerInvariant();
                    Notice.Show(off.welded ? $"Cut out: {kg:0.0} kg of {what} back on the rack (weld it again with rods)" : $"Off: {kg:0.0} kg of {what} back on the rack");
                }
                else Receive(off.part, off.condition, at);
            });
        }

        /// <summary>A part off a shelf or off a machine, into your hands (or at your feet if they're full).</summary>
        public LoosePart Receive(string partId, float condition, Vector3 at)
        {
            condition = Mathf.Clamp01(condition < 0f ? 0.7f : condition);
            var me = Me;
            if (me != null) at = me.transform.position + me.transform.forward * 0.9f + Vector3.up * 0.7f;
            var lp = LoosePart.Spawn(partId, condition, PartLooks.Make(partId, condition), at, Quaternion.identity);
            Offroad.Crafting.Crafted.Tell(lp);
            if (Carrying == null && me != null) PickUp(lp);
            return lp;
        }

        // ------------------------------------------------------------------ beams

        public void TakeBeam()
        {
            if (Carrying != null) return;
            if (!HasWrench) { Notice.Show("You need a wrench to build anything. Try the toolbox on the bench"); return; }
            Beaming = true; beamStart = null; beamOn = null;
            buildWas = true;   // the press that took it doesn't count
            // Start with something there is stock for.
            if (MaterialStock.Kg(TubeSizes.MatOf(TubeSizes.All[beamSize])) < 1f)
                for (int i = 0; i < TubeSizes.All.Length; i++) if (MaterialStock.Kg(TubeSizes.MatOf(TubeSizes.All[i])) >= 1f) { beamSize = i == 0 ? 1 : i; break; }
            Sfx.At("pickup", LiveBuild.Rack + Vector3.up, 0.6f, 0.8f, 3f);
            Notice.Show("Take it to the stand and click where it starts, then where it ends");
        }

        public void PutBeamAway()
        {
            if (!Beaming) return;
            Beaming = false; beamStart = null; beamOn = null; beamSeen = false;
            HideBuildGhosts();
            if (inHand != null) inHand.SetActive(false);
        }

        /// <summary>Which size of steel or timber you're holding (an index into TubeSizes).</summary>
        public void PickBeam(int size, bool mirror) { beamSize = Mathf.Clamp(size, 0, TubeSizes.All.Length - 1); beamMirror = mirror; }

        void BeamUpdate(OnFootPlayer me, InputReader input, bool press, bool second)
        {
            // Timber or steel; every size is a workshop tool.
            if (input.TurnPressed) { beamSize = GarageBuilder.Workshop ? (beamSize + 1) % TubeSizes.All.Length : TubeSizes.IsWood(TubeSizes.All[beamSize]) ? GarageBuilder.SteelSize : GarageBuilder.WoodSize; Sfx.At("clink", me.transform.position + Vector3.up, 0.3f, 1.2f, 2f); }
            if (!beamStart.HasValue && input.Zoom != 0f)
            {
                // Scroll: raise or lower where a beam starts in open air, 5 cm a notch.
                raiseScroll += input.Zoom;
                int notches = (int)raiseScroll; raiseScroll -= notches;
                if (notches != 0) { beamRaise = Mathf.Clamp(beamRaise + notches * 0.05f, 0f, LiveBuild.Limits.top - BuildRules.RailY); Sfx.At("clink", me.transform.position + Vector3.up, 0.2f, 1.6f, 2f); }
            }
            if (input.FillMaterialPressed) { beamMirror = !beamMirror; Notice.Show(beamMirror ? "Both sides: what you put on one side goes on the other too" : "One side only"); }
            if (second) { if (beamStart.HasValue) beamStart = null; else { PutBeamAway(); return; } }
            if (Vector3.Distance(me.transform.position, LiveBuild.Rack) > 22f) { PutBeamAway(); Notice.Show("You put the length back on the rack"); return; }
            if (!press || waiting || !beamSeen) return;
            if (beamWhy != null) { Notice.Show(beamWhy); return; }
            if (!beamStart.HasValue) { beamStart = beamAt; Sfx.At("clink", beamOn.transform.TransformPoint(beamAt), 0.5f, 1.3f, 3f); return; }
            Vector3 a = beamStart.Value, b = beamAt; var t = beamOn; bool twin = beamMirror;
            float size = TubeSizes.All[beamSize], kg = BuildRules.BeamKg(a, b, size, twin);
            var mat = TubeSizes.MatOf(size);
            if (!MaterialStock.Take(mat, kg)) return;
            waiting = true;
            LiveBuild.Ask(t, new BuildOp { kind = BuildOp.Kind.Beam, part = new PartPlacement(PartIds.Tube, a, 1f) { end = b, size = size }, mirrored = twin }, (ok, why, _) =>
            {
                waiting = false;
                if (!ok) { MaterialStock.Add(mat, kg); Notice.Show(why); return; }
                if (Beaming && beamOn == t) beamStart = b;   // the next one carries on from here
                if (t == null) return;
                bool both = twin && BuildRules.HasTwin(a, b);
                foreach (var j in both ? new[] { a, b, BuildRules.Mirror(a), BuildRules.Mirror(b) } : new[] { a, b }) JoinFx.Sparks(t.transform.TransformPoint(j), Vector3.up, 9, Random.Range(1, 99999));
                Sfx.At(TubeSizes.IsWood(size) ? "thud" : "clunk", t.transform.TransformPoint(b), 0.7f, Random.Range(0.95f, 1.15f), 3f);
                Notice.Show($"Tacked on: {(both ? "two, " : "")}{(b - a).magnitude:0.00} m, {kg:0.0} kg");
            });
        }

        // ------------------------------------------------------------------ what you see

        // ------------------------------------------------------------------ where it can go: every spot lights up

        readonly List<GameObject> spotDots = new List<GameObject>();
        List<Vector3> spotsNow = new List<Vector3>();
        PickupTruck spotsOn; string spotsFor; float spotsAgain;

        /// <summary>While you carry a part near a build, a small light on every place it would bolt on.</summary>
        void ShowSpots(OnFootPlayer me)
        {
            string id = Carrying != null && !Carrying.DragOnly && !Carrying.IsBundle && !Junk.Is(Carrying.partId) && BuildRules.Goes(PartCatalog.Get(Carrying.partId)) ? Carrying.partId : null;
            PickupTruck near = null;
            if (id != null && me != null)
                foreach (var t in LiveBuild.Builds)
                    if (t != null && (t.transform.position - me.transform.position).sqrMagnitude < 36f && (near == null || (t.transform.position - me.transform.position).sqrMagnitude < (near.transform.position - me.transform.position).sqrMagnitude)) near = t;
            if (near == null) { HideSpots(); if (passOn != null && Carrying != null && !snapped) PassThrough(Carrying, null); return; }
            if (passOn != near && Carrying != null) PassThrough(Carrying, near);   // (what you carry up to it doesn't shove it before it snaps)
            if (near != spotsOn || id != spotsFor || Time.time > spotsAgain)
            {
                spotsOn = near; spotsFor = id; spotsAgain = Time.time + 0.4f;
                var bp = BlueprintOf(near);
                float yaw = BuildRules.RuleOf(PartCatalog.Get(id))?.mount == Mount.OnBeam ? Turns * TurnStep : 0f;
                spotsNow = bp != null ? BuildRules.Spots(bp, id, yaw, LiftingHelp(me)) : new List<Vector3>();
            }
            while (spotDots.Count < spotsNow.Count)
            {
                var d = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                d.name = "Spot it can go";
                DestroyImmediate(d.GetComponent<Collider>());
                d.transform.localScale = Vector3.one * 0.07f;
                Tint(d, true);
                spotDots.Add(d);
            }
            for (int i = 0; i < spotDots.Count; i++)
            {
                bool on = i < spotsNow.Count;
                spotDots[i].SetActive(on);
                if (on) spotDots[i].transform.position = spotsOn.transform.TransformPoint(spotsNow[i]) + spotsOn.transform.up * 0.04f;
            }
        }

        void HideSpots() { foreach (var d in spotDots) if (d != null) d.SetActive(false); spotsOn = null; }

        /// <summary>How many places light up for the part in your hands (tests).</summary>
        public int SpotsShown => spotDots.Count(d => d != null && d.activeSelf);

        void HideBuildGhosts()
        {
            if (partGhost != null) partGhost.SetActive(false);
            if (beamGhost != null) beamGhost.SetActive(false);
            if (twinGhost != null) twinGhost.SetActive(false);
            if (startDot != null) startDot.SetActive(false);
            HideSpots();
        }

        void ShowBuildGhosts()
        {
            // The part, where it would go.
            if (snapped && Carrying != null)
            {
                if (partGhost == null || partGhostId != Carrying.partId)
                {
                    if (partGhost != null) Destroy(partGhost);
                    partGhost = PartLooks.Make(partGhostId = Carrying.partId, 1f);
                    partGhost.name = "Build ghost";
                    foreach (var c in partGhost.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
                    if (partGhost.TryGetComponent<LODGroup>(out var lod)) DestroyImmediate(lod);
                }
                partGhost.SetActive(true);
                partGhost.transform.SetPositionAndRotation(buildOn.transform.TransformPoint(buildAt), buildOn.transform.rotation * Quaternion.Euler(BuildRules.TurnFor(buildUp, buildYaw)));
                Tint(partGhost, buildWhy == null);
            }
            else if (partGhost != null) partGhost.SetActive(false);

            bool beam = Beaming && beamSeen && beamStart.HasValue;
            BeamGhost(ref beamGhost, beam, beam ? beamStart.Value : default, beamAt);
            bool twin = beam && beamMirror && BuildRules.HasTwin(beamStart.Value, beamAt);
            BeamGhost(ref twinGhost, twin, twin ? BuildRules.Mirror(beamStart.Value) : default, BuildRules.Mirror(beamAt));
            bool dot = Beaming && beamSeen;
            if (dot && startDot == null)
            {
                startDot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                startDot.name = "Beam point";
                DestroyImmediate(startDot.GetComponent<Collider>());
            }
            if (startDot != null) startDot.SetActive(dot);
            if (dot)
            {
                startDot.transform.position = beamOn.transform.TransformPoint(beamAt);
                startDot.transform.localScale = Vector3.one * (TubeSizes.All[beamSize] * 1.2f + 0.05f);
                Tint(startDot, beamWhy == null);
            }
            ShowInHand();
        }

        void BeamGhost(ref GameObject g, bool show, Vector3 a, Vector3 b)
        {
            if (!show || (b - a).sqrMagnitude < 1e-4f) { if (g != null) g.SetActive(false); return; }
            bool wood = TubeSizes.IsWood(TubeSizes.All[beamSize]);
            string kind = wood ? "Beam ghost, square" : "Beam ghost, round";
            if (g != null && g.name != kind) { Destroy(g); g = null; }
            if (g == null)
            {
                g = GameObject.CreatePrimitive(wood ? PrimitiveType.Cube : PrimitiveType.Cylinder);
                g.name = kind;
                DestroyImmediate(g.GetComponent<Collider>());
            }
            g.SetActive(true);
            Vector3 wa = beamOn.transform.TransformPoint(a), wb = beamOn.transform.TransformPoint(b), d = wb - wa;
            float dia = TubeSizes.All[beamSize] * 1.15f;
            g.transform.SetPositionAndRotation((wa + wb) * 0.5f, Quaternion.FromToRotation(Vector3.up, d.normalized));
            g.transform.localScale = new Vector3(dia, d.magnitude * (wood ? 1f : 0.5f), dia);
            Tint(g, beamWhy == null);
        }

        static void Tint(GameObject g, bool good)
        {
            var mat = GarageBuilder.GhostMaterial(good);
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r.sharedMaterial == mat) continue;
                var all = r.sharedMaterials; System.Array.Fill(all, mat); r.sharedMaterials = all;
            }
        }

        /// <summary>The length you're carrying, across your body.</summary>
        void ShowInHand()
        {
            var me = Me;
            bool show = Beaming && me != null;
            if (inHand == null)
            {
                if (!show) return;
                inHand = GameObject.CreatePrimitive(PrimitiveType.Cube);
                inHand.name = "Length in hand";
                DestroyImmediate(inHand.GetComponent<Collider>());
            }
            inHand.SetActive(show);
            if (!show) return;
            float d = TubeSizes.All[beamSize];
            inHand.GetComponent<Renderer>().sharedMaterial = TubeSizes.IsWood(d) ? PartShapes.Sawn : PartMaterials.Steel;
            inHand.transform.SetPositionAndRotation(me.transform.position + me.transform.forward * 0.36f + Vector3.up * 1.02f, me.transform.rotation * Quaternion.Euler(0f, 78f, 4f));
            inHand.transform.localScale = new Vector3(d, d, 1.7f);
        }

        /// <summary>The line about building, if that's what you're doing, and how far along it is (-1 = not started).</summary>
        string BuildText(Camera cam, out float bar)
        {
            bar = turning > 0f ? turning : -1f;
            string button = InputReader.Button("left click", "RB", "R"), click = InputReader.Button("Click", "RB", "R");
            string use = InputReader.Button("E", "B", "A"), turnKey = InputReader.Button("R", "Y", "X");
            if (Beaming)
            {
                var mat = TubeSizes.MatOf(TubeSizes.All[beamSize]);
                string size = GarageBuilder.Workshop ? TubeSizes.Names[beamSize] : MaterialStock.Name(mat);
                string keys = !GarageBuilder.Workshop ? $"{turnKey}  timber or steel.   Shift  any length and angle.   {InputReader.Button("Right click", "LB", "L")}  {(beamStart.HasValue ? "start again" : "put it back")}"
                    : $"{turnKey}  size ({size}).   {InputReader.Button("G", "D-pad right", "G")}  both sides {(beamMirror ? "on" : "off")}.   {InputReader.Button("Right click", "LB", "L")}  {(beamStart.HasValue ? "start again" : "put it back")}" + (beamStart.HasValue ? "" : $".   {LiftHint}  start height {(beamRaise > 0f ? $"+{beamRaise:0.00} m" : "on the rails")}");
                if (beamOn != null && cam != null && Event.current.type == EventType.Repaint)
                {
                    var bp = BlueprintOf(beamOn);
                    if (bp != null) foreach (var j in BuildRules.Joints(bp)) JointDot(cam, beamOn.transform.TransformPoint(j));
                }
                if (!beamSeen) return $"{size},  {MaterialStock.Kg(mat):0} kg of {MaterialStock.Name(mat).ToLowerInvariant()} on the rack.   Look at the build stand\n{keys}";
                if (!beamStart.HasValue) return $"{beamWhy ?? $"{click}: it starts here"}\n{keys}";
                float len = (beamAt - beamStart.Value).magnitude, kg = BuildRules.BeamKg(beamStart.Value, beamAt, TubeSizes.All[beamSize], beamMirror);
                return $"{beamWhy ?? $"{click}: {len:0.00} m, {kg:0.0} of {MaterialStock.Kg(mat):0} kg"}\n{keys}";
            }
            if (snapped && Carrying != null)
                return $"{Carrying.Spec?.name} ({VehiclePart.Describe(Carrying.condition)})\n" + (buildWhy ?? (HasWrench ? $"Hold {button}: bolt it on here.   {use}  put it down" + (BuildRules.RuleOf(Carrying.Spec)?.mount == Mount.OnBeam ? $".   {turnKey}  turn it.   Shift  no snapping" : "") : "You need a wrench to bolt it on"));
            if (offJoint != null && Carrying == null && offFrom != null)
            {
                if (cam != null) Dot(cam, offFrom.transform.TransformPoint(offJoint.at));
                string doing = jointDo == BuildOp.Kind.Bolt ? "bolt it (stronger than a tack, and mends anywhere)" : Joinery.Wooden(BlueprintOf(offFrom), offJoint) ? $"knock a board over it ({BoardKg:0} kg of timber)" : "put a new bolt in";
                return $"{jointSay}\n" + (offWhy ?? $"Hold {button}: {doing}");
            }
            if (offPart != null && Carrying == null && HasWrench)
            {
                if (cam != null) Dot(cam, offFrom.transform.TransformPoint(offPart.IsTube ? (offPart.position + offPart.end) * 0.5f : offPart.position + Vector3.up * 0.3f));
                string what = offPart.IsTube ? offPart.welded ? "cut it out (the steel goes back on the rack)" : "take it off" : "unbolt it";
                var sw = VehicleSwitcher.Instance;
                bool getIn = sw != null && sw.InReach == offFrom && !VehicleFactory.RunsOnDolly(BlueprintOf(offFrom));
                return $"{BuildRules.NameOf(offPart)}{(offPart.IsTube ? offPart.welded ? ", welded" : ", tacked" : "")}\n" + (offWhy ?? $"Hold {button}: {what}") + (getIn ? $".   {use}  get in" : "");
            }
            return null;
        }

        static void JointDot(Camera cam, Vector3 at)
        {
            Vector3 s = cam.WorldToScreenPoint(at);
            if (s.z <= 0f) return;
            // Screen pixels to the UI's own units (which count down from the top).
            float x = s.x / Screen.width * Ui.W, y = (1f - s.y / Screen.height) * Ui.H;
            GUI.color = new Color(1f, 0.78f, 0.25f, 0.85f);
            GUI.DrawTexture(new Rect(x - 4f, y - 4f, 8f, 8f), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
