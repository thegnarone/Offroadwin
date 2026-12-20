using System.Linq;
using NUnit.Framework;
using Offroad.Building;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Tests
{
    /// <summary>
    /// How a build is written down: every piece has its own number for as long as it's on, beams say what they're made
    /// of, and saves from before all that still load.
    /// </summary>
    public class BlueprintTests
    {
        /// <summary>A build as saved before parts were numbered: no version, no ids, material only by size.</summary>
        const string OldSave = "{\"name\":\"Stand 1\",\"displayName\":\"Build stand\",\"parts\":[" +
            "{\"part\":\"tube.steel\",\"position\":{\"x\":0.5,\"y\":0.5,\"z\":-1.0},\"condition\":1.0,\"end\":{\"x\":0.5,\"y\":0.5,\"z\":1.0},\"size\":0.042,\"welded\":true}," +
            "{\"part\":\"tube.steel\",\"position\":{\"x\":-0.5,\"y\":0.5,\"z\":0.0},\"condition\":1.0,\"end\":{\"x\":0.5,\"y\":0.5,\"z\":0.0},\"size\":0.08,\"welded\":false}]}";

        [Test]
        public void AnOldSaveLoadsWithNumbersAndMaterials()
        {
            var bp = Blueprint.FromJson(OldSave);
            Assert.That(bp.version, Is.EqualTo(Blueprint.Current));
            Assert.That(bp.parts.Select(p => p.id), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(bp.nextId, Is.EqualTo(3));
            Assert.That(bp.parts[0].material, Is.EqualTo(TubeSizes.Steel));
            Assert.That(bp.parts[1].material, Is.EqualTo(TubeSizes.Timber), "80 mm was always timber");
            Assert.That(bp.parts[0].welded, Is.True, "and nothing else is lost");
            Assert.That(bp.parts[0].turn, Is.EqualTo(Vector3.zero));
            // Saved again and loaded again, it reads the same.
            Assert.That(Blueprint.FromJson(bp.ToJson()).ToJson(), Is.EqualTo(bp.ToJson()));
        }

        [Test]
        public void NumbersAreNeverReusedWhileTheBuildLives()
        {
            var bp = Blueprints.Stand().Stamp();
            int count = bp.parts.Count;
            Assert.That(bp.parts.Select(p => p.id).Distinct().Count(), Is.EqualTo(count));
            var room = BuildLimits.Stand(true);
            var op = new BuildOp { kind = BuildOp.Kind.Beam, part = new PartPlacement(PartIds.Tube, new Vector3(0.5f, 0.5f, -1f), 1f) { end = new Vector3(0.5f, 0.5f, 1f), size = 0.042f } };
            Assert.That(BuildRules.Do(bp, op, room, out _, out _), Is.True);
            bp.Stamp();
            int beam = bp.parts.Last().id;
            Assert.That(BuildRules.Do(bp, new BuildOp { kind = BuildOp.Kind.TakeOff, part = bp.ById(beam) }, room, out _, out _), Is.True);
            Assert.That(BuildRules.Do(bp, op, room, out _, out _), Is.True);
            bp.Stamp();
            Assert.That(bp.parts.Last().id, Is.GreaterThan(beam), "the new beam gets a new number");
            // A part copied in with a number already used (the dolly coming back, say) gets a fresh one.
            bp.parts.Add(new PartPlacement(PartIds.DollyAxle, Vector3.zero, 1f) { id = bp.parts[0].id });
            bp.Stamp();
            Assert.That(bp.parts.Select(p => p.id).Distinct().Count(), Is.EqualTo(bp.parts.Count));
        }

        [Test]
        public void TwoPiecesInTheSamePlaceAreStillTwoPieces()
        {
            var bp = new Blueprint();
            bp.Add(PartIds.TankSmall, new Vector3(0f, 0.6f, 0f), 0.9f).Add(PartIds.TankSmall, new Vector3(0f, 0.6f, 0f), 0.2f).Stamp();
            Assert.That(BuildRules.Same(bp.parts[0], bp.parts[1]), Is.False, "told apart by their numbers");
            var copy = Blueprint.FromJson(bp.ToJson());
            Assert.That(BuildRules.Same(copy.parts[1], bp.parts[1]), Is.True);
            Assert.That(copy.ById(bp.parts[1].id).condition, Is.EqualTo(0.2f).Within(1e-4f));
        }

        [Test]
        public void ABeamKeepsWhatItIsMadeOf()
        {
            var steel = new PartPlacement(PartIds.Tube, Vector3.zero, 1f) { end = Vector3.forward, size = 0.08f, material = TubeSizes.Steel };
            Assert.That(steel.IsWood, Is.False, "it says steel, whatever its size");
            Assert.That(steel.Mat, Is.EqualTo(Offroad.Garage.MatKind.Steel));
            var timber = new PartPlacement(PartIds.Tube, Vector3.zero, 1f) { end = Vector3.forward, size = 0.08f };
            Assert.That(timber.IsWood, Is.True, "no word on it: the size says");
            Assert.That(steel.TubeKg, Is.Not.EqualTo(timber.TubeKg).Within(0.01f));
        }
    }
}
