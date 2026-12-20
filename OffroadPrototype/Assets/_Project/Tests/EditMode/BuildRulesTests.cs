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
            Assert.That(why, Is.EqualTo("It bolts onto a beam"));
            Must(bp, Add(PartIds.BucketSeat, new Vector3(0f, Y + 0.021f, 0f)));
            Assert.That(BuildRules.Fits(bp, PartIds.BucketSeat, new Vector3(0f, Y + 0.021f, 1.25f), false, out _), Is.False, "one seat");
            // A bed is wide: it lies across the two rails even where no crossbar is under its middle.
            Assert.That(BuildRules.Fits(bp, PartIds.LogBed, new Vector3(0f, Y + 0.021f, -0.7f), false, out why), Is.True, why);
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
            Assert.That(BuildRules.Tacked(bp), Is.EqualTo(5));
            Must(bp, new BuildOp { kind = BuildOp.Kind.Weld });
            Assert.That(BuildRules.Tacked(bp), Is.EqualTo(0));
            Assert.That(BuildRules.Do(bp, new BuildOp { kind = BuildOp.Kind.Weld }, Room, out var why, out _), Is.False);
            Assert.That(why, Is.EqualTo("Nothing to weld"));
            Must(bp, new BuildOp { kind = BuildOp.Kind.Whole, whole = before });
            Assert.That(BuildRules.Tacked(bp), Is.EqualTo(5), "back as it was: tacked");
            Assert.That(BuildRules.Do(bp, new BuildOp { kind = BuildOp.Kind.Whole, whole = "not a build" }, Room, out _, out _), Is.False);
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
