using System.Linq;
using NUnit.Framework;
using Offroad.Building;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Tests
{
    /// <summary>
    /// Joints on their own: found from the shape of the build, kept through changes and saves, tacked until welded,
    /// and in a hard knock the one working hardest gives first, dropping only what hung on it.
    /// </summary>
    public class JoineryTests
    {
        const float Y = BuildRules.RailY, Size = 0.042f;
        static readonly BuildLimits Room = BuildLimits.Stand(hoist: true);

        static BuildOp Beam(Vector3 a, Vector3 b, bool twin = false, float size = Size) =>
            new BuildOp { kind = BuildOp.Kind.Beam, part = new PartPlacement(PartIds.Tube, a, 1f) { end = b, size = size }, mirrored = twin };

        static void Must(Blueprint bp, BuildOp op) => Assert.That(BuildRules.Do(bp, op, Room, out var why, out _), Is.True, why);

        static Blueprint Ladder(float size = Size)
        {
            var bp = Blueprints.Stand();
            Must(bp, Beam(new Vector3(0.5f, Y, -1.25f), new Vector3(0.5f, Y, 1.25f), twin: true, size: size));
            foreach (float z in new[] { -1.25f, 0f, 1.25f }) Must(bp, Beam(new Vector3(-0.5f, Y, z), new Vector3(0.5f, Y, z), size: size));
            return bp;
        }

        [Test]
        public void ALadderHasAJointWhereverTwoBeamsMeet()
        {
            var bp = Ladder();
            Assert.That(bp.joints.Count, Is.EqualTo(6), "three crossbars, each end on a rail");
            Assert.That(bp.joints.All(j => j.kind == JointKind.Tack), Is.True, "new steel is tacked");
            Assert.That(Joinery.Loose(bp), Is.Empty, "all one piece");
            Assert.That(BuildRules.Tacked(bp), Is.EqualTo(6));
        }

        [Test]
        public void TimberIsBoltedAndCannotBeWelded()
        {
            var bp = Ladder(TubeSizes.All.First(d => TubeSizes.IsWood(d)));
            Assert.That(bp.joints.All(j => j.kind == JointKind.Bolt), Is.True);
            Assert.That(BuildRules.Tacked(bp), Is.Zero);
            Assert.That(BuildRules.Do(bp, new BuildOp { kind = BuildOp.Kind.Weld }, Room, out var why, out _), Is.False);
            Assert.That(why, Is.EqualTo("Nothing to weld"));
        }

        [Test]
        public void WeldingOneSpotLeavesTheRestTacked()
        {
            var bp = Ladder();
            Must(bp, new BuildOp { kind = BuildOp.Kind.Weld, spot = true, part = new PartPlacement(PartIds.Tube, new Vector3(0.5f, Y, 0f), 1f), mirrored = true });
            Assert.That(bp.joints.Count(j => j.kind == JointKind.Weld), Is.EqualTo(2), "both ends of the middle bar");
            Assert.That(BuildRules.Tacked(bp), Is.EqualTo(4));
            // Joints keep what they were when the build changes.
            Must(bp, Beam(new Vector3(-0.5f, Y, 0.6f), new Vector3(0.5f, Y, 0.6f)));
            Assert.That(bp.joints.Count(j => j.kind == JointKind.Weld), Is.EqualTo(2));
            Assert.That(bp.joints.Count, Is.EqualTo(8));
            // And a save keeps them.
            var back = Blueprint.FromJson(bp.ToJson());
            Assert.That(back.joints.Select(j => (j.a, j.b, j.kind)), Is.EquivalentTo(bp.joints.Select(j => (j.a, j.b, j.kind))));
        }

        [Test]
        public void AHardKnockBreaksTheWeakestAndDropsOnlyWhatHungOnIt()
        {
            var bp = Ladder();
            // A bar sticking up off the front crossbar, held by one tack, carrying a bar across its top: a flimsy hoop.
            Must(bp, Beam(new Vector3(0f, Y, 1.25f), new Vector3(0f, Y + 0.9f, 1.25f)));
            Must(bp, Beam(new Vector3(-0.4f, Y + 0.9f, 1.25f), new Vector3(0.4f, Y + 0.9f, 1.25f)));
            Assert.That(Joinery.Weakest(bp, 10f), Is.Null, "a bump breaks nothing");
            var worst = Joinery.Weakest(bp, 1000f);
            Assert.That(worst, Is.Not.Null);
            int beams = bp.parts.Count(p => p.IsTube);
            var fell = Joinery.Break(bp, worst.Value.joint);
            Assert.That(bp.parts.Count(p => p.IsTube), Is.EqualTo(beams - fell.Count));
            Assert.That(Joinery.Loose(bp), Is.Empty, "whatever is left is still one piece");
            Assert.That(worst.Value.falls.Count, Is.EqualTo(fell.Count));
            // Weld it all and the same knock breaks nothing.
            var bp2 = Ladder();
            Must(bp2, Beam(new Vector3(0f, Y, 1.25f), new Vector3(0f, Y + 0.9f, 1.25f)));
            Must(bp2, Beam(new Vector3(-0.4f, Y + 0.9f, 1.25f), new Vector3(0.4f, Y + 0.9f, 1.25f)));
            Must(bp2, new BuildOp { kind = BuildOp.Kind.Weld });
            Assert.That(Joinery.Weakest(bp2, 1000f), Is.Null);
        }

        [Test]
        public void BrokenTimberMendsInTheFieldBrokenSteelNeedsTheWelder()
        {
            var wood = Ladder(TubeSizes.All.First(d => TubeSizes.IsWood(d)));
            wood.joints[0].kind = JointKind.Broken;
            Assert.That(Joinery.FieldFix(wood, wood.joints[0]), Is.True);
            Must(wood, new BuildOp { kind = BuildOp.Kind.Fix });
            Assert.That(wood.joints.All(j => j.kind == JointKind.Bolt), Is.True, "an axe and a board");

            var steel = Ladder();
            steel.joints[0].was = JointKind.Tack; steel.joints[0].kind = JointKind.Broken;
            Assert.That(BuildRules.Do(steel, new BuildOp { kind = BuildOp.Kind.Fix }, Room, out var why, out _), Is.False);
            Assert.That(why, Is.EqualTo("That one needs the welder: back to the shop"));
            Must(steel, new BuildOp { kind = BuildOp.Kind.Weld });
            Assert.That(steel.joints[0].kind, Is.EqualTo(JointKind.Weld));
        }

        [Test]
        public void AnOldWeldedSaveComesBackWelded()
        {
            var bp = Ladder();
            Must(bp, new BuildOp { kind = BuildOp.Kind.Weld });
            bp.joints.Clear(); bp.version = 2;   // as saved before joints were kept
            var json = JsonUtility.ToJson(bp);
            var back = Blueprint.FromJson(json);
            Assert.That(back.joints.Count, Is.EqualTo(6));
            Assert.That(back.joints.All(j => j.kind == JointKind.Weld), Is.True);
        }

        [Test]
        public void BoltedSteelTakesANewBoltAnywhere()
        {
            var bp = Ladder();
            var at = new BuildOp { kind = BuildOp.Kind.Bolt, spot = true, part = new PartPlacement(PartIds.Tube, new Vector3(0.5f, Y, 0f), 1f), mirrored = true };
            Must(bp, at);
            var bolted = bp.joints.Where(j => j.kind == JointKind.Bolt).ToList();
            Assert.That(bolted.Count, Is.EqualTo(2));
            Assert.That(Joinery.Strength(bp, bolted[0]), Is.GreaterThan(Joinery.Strength(bp, bp.joints.First(j => j.kind == JointKind.Tack))), "a bolt beats a tack");
            // It breaks...
            Joinery.Break(bp, bolted[0]);
            var broke = bp.joints.First(j => j.kind == JointKind.Broken);
            Assert.That(broke.was, Is.EqualTo(JointKind.Bolt));
            // ...and a wrench and a bolt mend it where you are.
            Must(bp, new BuildOp { kind = BuildOp.Kind.Fix, spot = true, part = new PartPlacement(PartIds.Tube, broke.at, 1f) });
            Assert.That(bp.joints.Any(j => j.kind == JointKind.Broken), Is.False);
        }
    }
}
