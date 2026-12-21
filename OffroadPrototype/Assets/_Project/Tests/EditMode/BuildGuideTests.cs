using System.Linq;
using NUnit.Framework;
using Offroad.Building;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Tests
{
    /// <summary>
    /// The one guide every building screen reads: it walks a build from bare trestles to ready, group by group,
    /// and says why a group can't start yet.
    /// </summary>
    public class BuildGuideTests
    {
        const float Y = BuildRules.RailY;
        static readonly BuildLimits Room = BuildLimits.Stand(hoist: true);

        static BuildOp Beam(Vector3 a, Vector3 b, bool twin = false) =>
            new BuildOp { kind = BuildOp.Kind.Beam, part = new PartPlacement(PartIds.Tube, a, 1f) { end = b, size = 0.042f }, mirrored = twin };
        static BuildOp Add(string id, Vector3 at) => new BuildOp { kind = BuildOp.Kind.Add, part = new PartPlacement(id, at, 0.8f) };
        static void Must(Blueprint bp, BuildOp op) => Assert.That(BuildRules.Do(bp, op, Room, out var why, out _), Is.True, why);
        static float Half(string axle) => PartCatalog.Get(axle).axle.track * 0.5f;

        [Test]
        public void ItWalksABuildFromBareTrestlesToReady()
        {
            bool fuel = FuelSystem.Needed;
            FuelSystem.Needed = false;
            try
            {
                var bp = Blueprints.Stand();
                Assert.That(BuildGuide.Next(bp).id, Is.EqualTo("rails"));
                Assert.That(BuildGuide.StateOf(bp, BuildCategory.Frame), Is.EqualTo(BuildGuide.State.Todo));
                Assert.That(BuildGuide.StateOf(bp, BuildCategory.Axles), Is.EqualTo(BuildGuide.State.Waiting));
                Assert.That(BuildGuide.WaitsFor(bp, BuildCategory.Wheels), Does.Contain("axle"));
                Assert.That(BuildGuide.StateOf(bp, BuildCategory.Extras), Is.EqualTo(BuildGuide.State.Optional));

                Must(bp, Beam(new Vector3(0.5f, Y, -1.25f), new Vector3(0.5f, Y, 1.25f), twin: true));
                Assert.That(BuildGuide.Next(bp).id, Is.EqualTo("crossbars"));
                foreach (float z in new[] { -1.25f, 0f, 1.25f }) Must(bp, Beam(new Vector3(-0.5f, Y, z), new Vector3(0.5f, Y, z)));
                Assert.That(BuildGuide.FrameDone(bp), Is.True);
                Assert.That(BuildGuide.StateOf(bp, BuildCategory.Frame), Is.EqualTo(BuildGuide.State.Done));
                Assert.That(BuildGuide.Next(bp).id, Is.EqualTo("front axle"));
                Assert.That(BuildGuide.Next(bp).kind, Is.EqualTo(PartKind.Axle));

                float h = Half(PartIds.MicroFrontAxle);
                Must(bp, Add(PartIds.MicroFrontAxle, new Vector3(0f, 0f, 0.85f)));
                Must(bp, Add(PartIds.MicroRearAxle, new Vector3(0f, 0f, -0.85f)));
                Assert.That(BuildGuide.Next(bp).id, Is.EqualTo("wheels"));
                foreach (float z in new[] { 0.85f, -0.85f }) foreach (float x in new[] { h, -h }) Must(bp, Add(PartIds.MicroWheel, new Vector3(x, 0f, z)));
                Assert.That(BuildGuide.Next(bp).id, Is.EqualTo("seat"));
                Must(bp, Add(PartIds.BucketSeat, new Vector3(0f, Y + 0.021f, 0f)));
                Assert.That(BuildGuide.Next(bp).id, Is.EqualTo("engine"));
                Assert.That(BuildGuide.StillNeeds(bp), Is.EqualTo("Still needs: an engine"));
            }
            finally { FuelSystem.Needed = fuel; }
        }

        [Test]
        public void ALooseBeamMeansTheFrameIsNotDone()
        {
            var bp = Blueprints.Stand();
            Must(bp, Beam(new Vector3(0.5f, Y, -1.25f), new Vector3(0.5f, Y, 1.25f), twin: true));
            foreach (float z in new[] { -1.25f, 1.25f }) Must(bp, Beam(new Vector3(-0.5f, Y, z), new Vector3(0.5f, Y, z)));
            Assert.That(BuildGuide.FrameDone(bp), Is.True);
            Must(bp, Beam(new Vector3(-1.2f, Y + 0.5f, 0f), new Vector3(-1.2f, Y + 0.5f, 0.8f)));
            Assert.That(BuildGuide.FrameDone(bp), Is.False, "a beam on its own in the air");
            Assert.That(BuildGuide.Next(bp).id, Is.EqualTo("crossbars"));
        }

        [Test]
        public void EveryNeedHasAMakeshiftPartAtTheBench()
        {
            var bp = Blueprints.Stand();
            foreach (var kind in new[] { PartKind.Axle, PartKind.Wheel, PartKind.Seat, PartKind.Engine, PartKind.Tank })
            {
                var need = new BuildNeed { id = kind.ToString(), kind = kind };
                string id = PartSources.Makeshift(need, bp);
                Assert.That(PartCatalog.Get(id)?.kind, Is.EqualTo(kind), $"{kind}: {id}");
                Assert.That(PartSources.RecipeFor(id), Is.Not.Null, $"the bench makes {id}");
            }
            Assert.That(PartCatalog.Get(PartIds.PumpEngine).massKg, Is.LessThan(80f), "light enough to lift on alone");
            Assert.That(PartCatalog.Get(PartIds.RodRearAxle).axle.driven, Is.True);
            Assert.That(PartCatalog.Get(PartIds.RodFrontAxle).axle.steering, Is.True);
            Assert.That(PartSources.Called(PartIds.PlankSeat), Is.EqualTo("a plank seat"));
        }

        [Test]
        public void EveryKindHasAGroup()
        {
            foreach (var k in MountRules.Kinds) Assert.That(BuildGuide.KindsIn(BuildGuide.Of(k)), Does.Contain(k));
            Assert.That(BuildGuide.Of(PartKind.Winch), Is.EqualTo(BuildCategory.Extras));
            Assert.That(BuildGuide.Of(PartKind.Springs), Is.EqualTo(BuildCategory.Axles));
        }
    }
}
