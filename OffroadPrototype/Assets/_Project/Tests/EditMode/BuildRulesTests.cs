using System.Linq;
using NUnit.Framework;
using Offroad.Building;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Tests
{
    /// <summary>
    /// The building rulebook on its own, with no scene: what fits where, what has to come off first, and what each kind
    /// of change does. Building by hand, the drawing screen and the host in co-op all go through these same rules, so
    /// if these hold, all three agree.
    /// </summary>
    public class BuildRulesTests
    {
        const float Y = BuildRules.RailY, Size = 0.042f;
        static readonly BuildLimits Room = BuildLimits.Stand(hoist: true);

        static BuildOp Beam(Vector3 a, Vector3 b, bool twin = false) =>
            new BuildOp { kind = BuildOp.Kind.Beam, part = new PartPlacement(PartIds.Tube, a, 1f) { end = b, size = Size }, mirrored = twin };

        static BuildOp Add(string id, Vector3 at, bool help = false) => new BuildOp { kind = BuildOp.Kind.Add, part = new PartPlacement(id, at, 0.8f), help = help };

        static void Must(Blueprint bp, BuildOp op)
        {
            Assert.That(BuildRules.Do(bp, op, Room, out var why, out _), Is.True, why);
        }

        /// <summary>A plain ladder frame on the stand: two rails, three crossbars.</summary>
        static Blueprint Frame()
        {
            var bp = Blueprints.Stand();
            Must(bp, Beam(new Vector3(0.5f, Y, -1.25f), new Vector3(0.5f, Y, 1.25f), twin: true));
            foreach (float z in new[] { -1.25f, 0f, 1.25f }) Must(bp, Beam(new Vector3(-0.5f, Y, z), new Vector3(0.5f, Y, z)));
            return bp;
        }

        static int Beams(Blueprint bp) => bp.parts.Count(p => p.IsTube);
        static float Half(string axle) => PartCatalog.Get(axle).axle.track * 0.5f;

        [Test]
        public void AMirroredBeamPutsItsTwinOnTheOtherSide()
        {
            var bp = Blueprints.Stand();
            Must(bp, Beam(new Vector3(0.5f, Y, -1f), new Vector3(0.5f, Y, 1f), twin: true));
            Assert.That(Beams(bp), Is.EqualTo(2));
            Assert.That(bp.parts.Any(p => p.IsTube && BuildRules.Same(p.position, new Vector3(-0.5f, Y, -1f))), Is.True);
            // One across the middle is its own twin: only one goes on.
            Must(bp, Beam(new Vector3(-0.5f, Y, 0f), new Vector3(0.5f, Y, 0f), twin: true));
            Assert.That(Beams(bp), Is.EqualTo(3));
        }

        [Test]
        public void BeamsKeepToTheRoomTheStandHas()
        {
            var bp = Blueprints.Stand();
            Vector3 a = new Vector3(0.5f, Y, 0f), b = new Vector3(0.5f, Y, 3f);
            Assert.That(BuildRules.WhyNotBeam(bp, a, b, BuildLimits.Stand(hoist: false)), Is.EqualTo("That is off the stand"));
            Assert.That(BuildRules.WhyNotBeam(bp, a, b, BuildLimits.Stand(hoist: true)), Is.Null, "the hoist's beam makes room");
            Assert.That(BuildRules.WhyNotBeam(bp, a, a + Vector3.forward * 0.05f, Room), Is.EqualTo("Too short"));
            Must(bp, Beam(a, b));
            Assert.That(BuildRules.Do(bp, Beam(b, a), Room, out var why, out _), Is.False);
            Assert.That(why, Is.EqualTo("There's one there already"));
        }

        [Test]
        public void APartRemembersWhatItWasBoltedTo()
        {
            var bp = Frame();
            Must(bp, Add(PartIds.BucketSeat, new Vector3(0f, Y + 0.021f, 0f)));
            var seat = bp.parts.Last(p => p.part == PartIds.BucketSeat);
            var bar = bp.ById(seat.on);
            Assert.That(bar, Is.Not.Null, "it knows its beam");
            Assert.That(bar.IsTube && Mathf.Abs(bar.position.z) < 0.01f && Mathf.Abs(bar.end.z) < 0.01f, Is.True, "the middle crossbar");
            Joinery.Rejoin(bp);
            Assert.That(bp.joints.Any(j => j.Has(seat.id) && j.Has(bar.id)), Is.True, "and that join is one of the build's joints");
            // Saved and loaded, it still knows.
            var back = Blueprint.FromJson(bp.ToJson());
            Assert.That(back.parts.Last(p => p.part == PartIds.BucketSeat).on, Is.EqualTo(bar.id));
        }

        [Test]
        public void EverySpotItCanGoLightsUp()
        {
            var bp = Frame();
            var seats = BuildRules.Spots(bp, PartIds.BucketSeat, 0f, false);
            Assert.That(seats.Count, Is.GreaterThan(10), "all along the beams");
            foreach (var at in seats) Assert.That(BuildRules.Fits(bp, PartIds.BucketSeat, at, false, out var why), Is.True, why);
            Assert.That(BuildRules.Spots(bp, PartIds.MicroWheel, 0f, false), Is.Empty, "no axle: nowhere for a wheel");
            Must(bp, Add(PartIds.MicroFrontAxle, new Vector3(0f, 0f, 0.85f)));
            Assert.That(BuildRules.Spots(bp, PartIds.MicroWheel, 0f, false).Count, Is.EqualTo(2), "its two ends");
            Assert.That(BuildRules.Spots(bp, PartIds.MicroRearAxle, 0f, false).Count, Is.GreaterThan(0), "axles at the beam ends");
        }

        [Test]
        public void PartsHangUnderABeamOrStandOutFromAPost()
        {
            var bp = Frame();
            Must(bp, Beam(new Vector3(0.5f, Y, 1.25f), new Vector3(0.5f, Y + 1f, 1.25f)));   // an upright post at the front corner
            // From below the middle crossbar: it hangs underneath.
            var look = new Ray(new Vector3(0f, Y - 0.6f, -0.8f), (new Vector3(0.2f, Y, 0f) - new Vector3(0f, Y - 0.6f, -0.8f)).normalized);
            Assert.That(BuildRules.Spot(bp, PartIds.TankSmall, look, 0f, false, out var at, out var up, out var why), Is.True);
            Assert.That(up.y, Is.LessThan(-0.9f), "hung underneath");
            Assert.That(at.y, Is.LessThan(Y), "below the beam");
            Assert.That(why, Is.Null, why);
            // From the side of the post: it stands out sideways, towards you.
            var side = new Ray(new Vector3(1.6f, Y + 0.6f, 1.25f), Vector3.left);
            Assert.That(BuildRules.Spot(bp, PartIds.TankSmall, side, 0f, false, out at, out up, out why), Is.True);
            Assert.That(up.x, Is.GreaterThan(0.9f), "out from the post, your side");
            Assert.That(why, Is.Null, why);
            var op = new BuildOp { kind = BuildOp.Kind.Add, part = new PartPlacement(PartIds.TankSmall, at, 0.8f) { turn = BuildRules.TurnFor(up, 0f) } };
            Must(bp, op);
            var tank = bp.parts.Last(p => p.part == PartIds.TankSmall);
            Assert.That(bp.ById(tank.on)?.IsTube, Is.True, "bolted to the post");
            Assert.That((Quaternion.Euler(tank.turn) * Vector3.up).x, Is.GreaterThan(0.9f), "turned on its side");
            // Looking down at a beam, as ever: on top.
            var down = new Ray(new Vector3(0.2f, Y + 1.2f, 0f), Vector3.down);
            Assert.That(BuildRules.Spot(bp, PartIds.TankSmall, down, 0f, false, out at, out up, out _), Is.True);
            Assert.That(up, Is.EqualTo(Vector3.up));
        }

        [Test]
        public void AnAxleTakesItsFramesWidthAndHeight()
        {
            // A narrow frame, 0.5 m across: the axle reaches just past its rails, not a truck's 1.3 m.
            var bp = Blueprints.Stand();
            Must(bp, Beam(new Vector3(0.25f, Y, -1.25f), new Vector3(0.25f, Y, 1.25f), twin: true));
            Must(bp, Add(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.9f)));
            var axle = bp.parts.Last(p => p.part == PartIds.RodRearAxle);
            Assert.That(BuildRules.Track(axle), Is.EqualTo(1.0f).Within(0.01f), "0.5 m frame: a 1 m axle (the narrowest)");
            // Wheels go on its ends, even put a little off.
            Must(bp, Add(PartIds.WheelWood, new Vector3(-0.47f, 0f, -0.9f)));
            Assert.That(bp.parts.Last().position.x, Is.EqualTo(-0.5f).Within(0.01f), "snapped to the axle end");
            // A wide, tall frame: a wide axle, hung higher.
            var wide = Blueprints.Stand();
            Must(wide, Beam(new Vector3(0.7f, Y + 0.2f, -1.25f), new Vector3(0.7f, Y + 0.2f, 1.25f), twin: true));
            Must(wide, Add(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.9f)));
            var w = wide.parts.Last(p => p.part == PartIds.RodRearAxle);
            Assert.That(BuildRules.Track(w), Is.EqualTo(1.7f).Within(0.01f));
            Assert.That(w.position.y, Is.EqualTo(0.2f).Within(0.01f), "20 cm higher rails: the axle hangs 20 cm higher");
        }

        [Test]
        public void AForkTakesOneWheelAndMakesATrike()
        {
            var bp = Blueprints.Stand();
            Must(bp, Beam(new Vector3(0f, Y, 0f), new Vector3(0f, Y, 1.25f)));   // a spine to the front
            Must(bp, Beam(new Vector3(0.4f, Y, -1.25f), new Vector3(0.4f, Y, 0f), twin: true));
            Must(bp, Beam(new Vector3(-0.4f, Y, 0f), new Vector3(0.4f, Y, 0f)));
            Must(bp, Add(PartIds.Fork, new Vector3(0f, 0f, 1.0f)));
            Must(bp, Add(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.9f)));
            Assert.That(BuildRules.FreeHubs(bp).Count(h => Mathf.Abs(h.z - 1.0f) < 0.01f), Is.EqualTo(1), "a fork has one hub");
            foreach (var h in BuildRules.FreeHubs(bp).ToList()) Must(bp, Add(PartIds.WheelWood, h));
            Assert.That(VehicleFactory.OwnGearComplete(bp), Is.True, "three wheels: it stands");
        }

        [Test]
        public void ShiftPlacesExactlyWhereYouAim()
        {
            var bp = Frame();
            var rail = bp.parts.First(p => p.IsTube && Mathf.Abs(p.position.x - p.end.x) < 0.01f && p.position.x > 0.2f);
            var look = new Ray(new Vector3(rail.position.x, Y + 2f, 0.123f), Vector3.down);
            Assert.That(BuildRules.Spot(bp, PartIds.TankSmall, look, 0f, false, out var snapped, out _), Is.True);
            Assert.That(snapped.z, Is.EqualTo(0.1f).Within(0.001f), "snaps to 5 cm");
            try
            {
                BuildRules.Fine = true;
                Assert.That(BuildRules.Spot(bp, PartIds.TankSmall, look, 0f, false, out var exact, out _), Is.True);
                Assert.That(exact.z, Is.EqualTo(0.123f).Within(0.002f), "Shift: exactly where you look");
            }
            finally { BuildRules.Fine = false; }
        }

        [Test]
        public void PartsBoltOntoABedAsWellAsBeams()
        {
            var bp = Frame();
            Must(bp, Add(PartIds.LogBed, new Vector3(0f, Y + 0.021f, -0.7f)));
            var bed = bp.parts.Last();
            Assert.That(BuildRules.DeckTop(bed, out float top, out _, out _), Is.True);
            var tank = PartCatalog.Get(PartIds.TankSmall);
            var on = new Vector3(0.2f, top, -0.7f);
            Assert.That(BuildRules.DeckUnder(bp, tank, on), Is.EqualTo(bed));
            Assert.That(BuildRules.Fits(bp, tank.id, on, false, out var why), Is.True, why);
            Assert.That(BuildRules.Fits(bp, tank.id, on + Vector3.up * 0.4f, false, out _), Is.False, "not in the air over it");
            Must(bp, Add(tank.id, on));
            Assert.That(Joinery.Loose(bp), Is.Empty, "the tank is joined through the bed");
        }

        [Test]
        public void AnAxleCanHangUnderOneBeamDownTheMiddle()
        {
            var bp = Blueprints.Stand();
            Must(bp, Beam(new Vector3(0f, Y, -1.25f), new Vector3(0f, Y, 1.25f)));
            Assert.That(BuildRules.Fits(bp, PartIds.RodFrontAxle, new Vector3(0f, 0f, 0.9f), false, out var why), Is.True, why);
        }

        [Test]
        public void AnAxleClampsToARailOnEachSide()
        {
            var bp = Blueprints.Stand();
            Must(bp, Beam(new Vector3(0.5f, Y, -1.25f), new Vector3(0.5f, Y, 1.25f)));
            Assert.That(BuildRules.Fits(bp, PartIds.MicroFrontAxle, new Vector3(0f, 0f, 0.85f), false, out var why), Is.False, "one rail isn't enough");
            Must(bp, Beam(new Vector3(-0.5f, Y, -1.25f), new Vector3(-0.5f, Y, 1.25f)));
            Must(bp, Add(PartIds.MicroFrontAxle, new Vector3(0f, 0f, 0.85f)));
            Assert.That(BuildRules.Fits(bp, PartIds.MicroRearAxle, new Vector3(0f, 0f, 0.3f), false, out why), Is.False);
            Assert.That(why, Does.Contain("Too close"));
        }

        [Test]
        public void WheelsGoOnAxleEndsAndSeatsSitOnABeam()
        {
            var bp = Frame();
            float h = Half(PartIds.MicroFrontAxle);
            Assert.That(BuildRules.Fits(bp, PartIds.MicroWheel, new Vector3(h, 0f, 0.85f), false, out _), Is.False, "no axle yet");
            Must(bp, Add(PartIds.MicroFrontAxle, new Vector3(0f, 0f, 0.85f)));
            Must(bp, Add(PartIds.MicroWheel, new Vector3(h, 0f, 0.85f)));
            Assert.That(BuildRules.Fits(bp, PartIds.MicroWheel, new Vector3(h, 0f, 0.85f), false, out _), Is.False, "that hub is taken");
            Assert.That(BuildRules.Fits(bp, PartIds.BucketSeat, new Vector3(0f, 1.4f, 0f), false, out var why), Is.False, "in mid air");
            Assert.That(why, Is.EqualTo("It bolts onto a beam, or a bed or deck"));
            Must(bp, Add(PartIds.BucketSeat, new Vector3(0f, Y + 0.021f, 0f)));
            Must(bp, Add(PartIds.BucketSeat, new Vector3(0f, Y + 0.021f, 1.25f)));   // a second seat, for a friend
            Assert.That(BuildRules.Fits(bp, PartIds.BucketSeat, new Vector3(0f, Y + 0.021f, -1.25f), false, out _), Is.False, "two seats at most");
            // A bed is wide: it lies across the two rails even where no crossbar is under its middle.
            Assert.That(BuildRules.Fits(bp, PartIds.LogBed, new Vector3(0f, Y + 0.021f, -0.7f), false, out why), Is.True, why);
        }

        [Test]
        public void ATurnedPartsFootprintTurnsWithIt()
        {
            var bp = Frame();
            var bed = PartCatalog.Get(PartIds.LogBed);
            Assume.That(bed.massSize.x, Is.Not.EqualTo(bed.massSize.z).Within(0.05f), "a bed longer one way than the other");
            // Find a spot between the crossbars where it reaches the rails one way round but not the other.
            Vector3 at = new Vector3(0f, Y + 0.021f, -0.62f);
            bool straight = BuildRules.Fits(bp, bed.id, at, 0, false, out _), turned = BuildRules.Fits(bp, bed.id, at, 90f, false, out _);
            Debug.Log($"[Turn] bed {bed.massSize}: straight {straight}, turned {turned}");
            Assert.That(BuildRules.Fits(bp, bed.id, at, 45f, false, out _) || !straight, Is.True, "at an angle between the two, it still rests on the beams it did");
            var op = Add(bed.id, at); op.part.turn = new Vector3(0f, 90f, 0f);
            if (turned) { Must(bp, op); Assert.That(bp.parts.Last().turn.y, Is.EqualTo(90f), "kept on the build"); }
            else Assert.That(BuildRules.Do(bp, op, Room, out _, out _), Is.False, "the rules check it turned");
        }

        [Test]
        public void ABeamCanStartAboveTheRails()
        {
            var bp = Blueprints.Stand();
            var look = new Ray(new Vector3(0.3f, 3f, 0.2f), Vector3.down);
            Assert.That(BuildRules.BeamPoint(bp, look, null, Room, out var low), Is.True);
            Assert.That(low.y, Is.EqualTo(Y).Within(1e-4f));
            Assert.That(BuildRules.BeamPoint(bp, look, null, Room, 0.5f, out var high), Is.True);
            Assert.That(high.y, Is.EqualTo(Y + 0.5f).Within(1e-4f));
            Assert.That(BuildRules.BeamPoint(bp, look, null, Room, 9f, out var top), Is.True);
            Assert.That(top.y, Is.LessThanOrEqualTo(Room.top + 1e-4f), "no higher than the stand has room");
        }

        [Test]
        public void HeavyPartsTakeTwoPeopleOrAHoist()
        {
            var heavy = PartCatalog.All.FirstOrDefault(s => BuildRules.Goes(s) && s.kind == PartKind.Engine && s.massKg > BuildRules.OneManKg);
            Assume.That(heavy, Is.Not.Null, "there is a heavy engine to try");
            var bp = Frame();
            var at = new Vector3(0f, Y + 0.021f, -1.25f);
            Assert.That(BuildRules.Fits(bp, heavy.id, at, false, out var why), Is.False);
            Assert.That(why, Does.Contain("two people"));
            Assert.That(BuildRules.Fits(bp, heavy.id, at, true, out _), Is.True);
        }

        [Test]
        public void WhatHoldsSomethingUpComesOffLast()
        {
            var bp = Frame();
            float h = Half(PartIds.MicroFrontAxle);
            Must(bp, Add(PartIds.MicroFrontAxle, new Vector3(0f, 0f, 0.85f)));
            Must(bp, Add(PartIds.MicroWheel, new Vector3(h, 0f, 0.85f)));
            var rail = bp.parts.First(p => p.IsTube && p.position.x > 0.4f && p.end.x > 0.4f);
            var axle = bp.parts.First(p => p.part == PartIds.MicroFrontAxle);
            Assert.That(BuildRules.Do(bp, new BuildOp { kind = BuildOp.Kind.TakeOff, part = rail }, Room, out var why, out var off), Is.False);
            Assert.That(why, Is.EqualTo("An axle hangs on this one"));
            Assert.That(off, Is.Null, "nothing came off");
            Assert.That(BuildRules.Do(bp, new BuildOp { kind = BuildOp.Kind.TakeOff, part = axle }, Room, out why, out _), Is.False);
            Assert.That(why, Is.EqualTo("Its wheels come off first"));
            var wheel = bp.parts.First(p => p.part == PartIds.MicroWheel);
            Assert.That(BuildRules.Do(bp, new BuildOp { kind = BuildOp.Kind.TakeOff, part = wheel }, Room, out _, out off), Is.True);
            Assert.That(off.condition, Is.EqualTo(0.8f).Within(1e-4f), "you get it back as worn as it went on");
        }

        [Test]
        public void StretchingAJointTakesEveryBeamThatEndsThere()
        {
            var bp = Frame();
            Vector3 from = new Vector3(0.5f, Y, 1.25f), to = new Vector3(0.5f, Y, 1.5f);
            Assert.That(BuildRules.WhyNotMove(bp, from, to, true, Room, out float steel, out float timber), Is.Null);
            Assert.That(steel, Is.GreaterThan(0f), "longer costs steel");
            Assert.That(timber, Is.EqualTo(0f));
            Must(bp, new BuildOp { kind = BuildOp.Kind.Move, part = new PartPlacement(PartIds.Tube, from, 1f) { end = to }, mirrored = true });
            // Both rails grew, and the front crossbar's ends went with them.
            Assert.That(bp.parts.Count(p => p.IsTube && Mathf.Abs(p.Length - 2.75f) < 1e-3f), Is.EqualTo(2));
            Assert.That(bp.parts.Any(p => p.IsTube && BuildRules.Same(p.position, new Vector3(-0.5f, Y, 1.5f)) && BuildRules.Same(p.end, to)), Is.True);
            // Squash a rail to nothing: no.
            Assert.That(BuildRules.WhyNotMove(bp, to, new Vector3(0.5f, Y, -1.25f), true, Room, out _, out _), Does.StartWith("Too short"));
            Assert.That(BuildRules.WhyNotMove(bp, new Vector3(0.9f, 1.9f, 0f), to, true, Room, out _, out _), Is.EqualTo("No beam ends there"));
        }

        [Test]
        public void WeldingFixesEverythingAndWholePutsABuildBack()
        {
            var bp = Frame();
            string before = bp.ToJson();
            Assert.That(BuildRules.Tacked(bp), Is.EqualTo(6), "a joint at each end of each crossbar");
            Must(bp, new BuildOp { kind = BuildOp.Kind.Weld });
            Assert.That(BuildRules.Tacked(bp), Is.EqualTo(0));
            Assert.That(BuildRules.Do(bp, new BuildOp { kind = BuildOp.Kind.Weld }, Room, out var why, out _), Is.False);
            Assert.That(why, Is.EqualTo("Nothing to weld"));
            Must(bp, new BuildOp { kind = BuildOp.Kind.Whole, whole = before });
            Assert.That(BuildRules.Tacked(bp), Is.EqualTo(6), "back as it was: tacked");
            Assert.That(BuildRules.Do(bp, new BuildOp { kind = BuildOp.Kind.Whole, whole = "not a build" }, Room, out _, out _), Is.False);
        }

        [Test]
        public void ANewKindOfPartIsOneLine()
        {
            // Take the tow tongue rule away and hooks do not go on drawn machines... until one rule says they bolt to a beam, two at most.
            var real = MountRules.For(PartKind.Hook);
            MountRules.Set(PartKind.Hook, null);
            var hook = PartCatalog.All.First(s => s.kind == PartKind.Hook);
            var bp = Frame();
            var at = new Vector3(0f, Y + 0.021f, 1.25f);
            Assert.That(BuildRules.Goes(hook), Is.False);
            MountRules.Set(PartKind.Hook, new MountRule { mount = Mount.OnBeam, most = 2, called = "hooks", plain = "two hooks", heading = "hooks", madeOf = new[] { (Offroad.Garage.MatKind.Copper, 1f) } });
            try
            {
                Assert.That(BuildRules.Goes(hook), Is.True);
                Must(bp, Add(hook.id, at));
                Must(bp, Add(hook.id, at + Vector3.back * 2.5f));
                Assert.That(BuildRules.Fits(bp, hook.id, new Vector3(0f, Y + 0.021f, 0f), false, out var why), Is.False);
                Assert.That(why, Is.EqualTo("It has two hooks already"));
                Assert.That(BuildRules.Fits(bp, hook.id, new Vector3(0f, 1.6f, 0f), false, out _), Is.False, "still has to sit on a beam");
                Assert.That(Offroad.Garage.Scrap.MadeOf(hook)[0].mat, Is.EqualTo(Offroad.Garage.MatKind.Copper), "the grinder reads the same rule");
                Assert.That(MountRules.Kinds.Last(), Is.EqualTo(PartKind.Hook), "and the drawing screen lists it");
            }
            finally { MountRules.Set(PartKind.Hook, null); }
            try { Assert.That(BuildRules.Goes(hook), Is.False); }
            finally { MountRules.Set(PartKind.Hook, real); }
        }

        [Test]
        public void TheDollyGoesOnceItsOwnWheelsAreOn()
        {
            var bp = Frame();
            Assert.That(bp.parts.Any(p => PartIds.IsDolly(p.part)), Is.True);
            foreach (var (axle, z) in new[] { (PartIds.MicroFrontAxle, 0.85f), (PartIds.MicroRearAxle, -0.85f) })
            {
                Must(bp, Add(axle, new Vector3(0f, 0f, z)));
                foreach (float s in new[] { -1f, 1f }) Must(bp, Add(PartIds.MicroWheel, new Vector3(s * Half(axle), 0f, z)));
            }
            Assert.That(bp.parts.Any(p => PartIds.IsDolly(p.part)), Is.False, "off the dolly");
            var wheel = bp.parts.First(p => p.part == PartIds.MicroWheel);
            Must(bp, new BuildOp { kind = BuildOp.Kind.TakeOff, part = wheel });
            Assert.That(bp.parts.Any(p => PartIds.IsDolly(p.part)), Is.True, "back on it");
        }
    }
}
