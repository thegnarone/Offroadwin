using NUnit.Framework;
using Offroad.Soil;
using Offroad.Terrain;
using UnityEngine;

namespace Offroad.Tests
{
    public class SoilAndGroundTests
    {
        static SoilParams Mud => new SoilParams { n = 0.15f, kc = 2.5f, kphi = 150f, cohesion = 25f, frictionAngle = 12f * Mathf.Deg2Rad, shearK = 0.03f, treadBite = 1.5f };
        static SoilParams Firm => new SoilParams { n = 0.2f, kc = 16.43f, kphi = 1724.69f, cohesion = 68.95f, frictionAngle = 20f * Mathf.Deg2Rad, shearK = 0.02f, treadBite = 1.3f };

        [Test]
        public void PickupTyreSinksSeveralCentimetresInDeepMud()
        {
            float z = SoilModel.Sinkage(Mud, 6f, 0.407f, 0.275f, 300f);
            Assert.That(z, Is.InRange(0.04f, 0.12f));
        }

        [Test]
        public void PickupTyreBarelySinksOnFirmDirt()
        {
            float z = SoilModel.Sinkage(Firm, 6f, 0.407f, 0.275f, 300f);
            Assert.That(z, Is.LessThan(0.01f));
        }

        [Test]
        public void WiderTyreSinksLess()
        {
            float narrow = SoilModel.Sinkage(Mud, 6f, 0.407f, 0.22f, 300f);
            float wide = SoilModel.Sinkage(Mud, 6f, 0.407f, 0.40f, 300f);
            Assert.That(wide, Is.LessThan(narrow));
        }

        [Test]
        public void MudNeedsMoreSlipThanFirmGroundForGrip()
        {
            float mud = SoilModel.SlipFactor(0.1f, 0.25f, 0.03f);
            float firm = SoilModel.SlipFactor(0.1f, 0.25f, 0.005f);
            Assert.That(firm, Is.GreaterThan(mud));
            Assert.That(SoilModel.SlipFactor(1f, 0.25f, 0.03f), Is.GreaterThan(mud));
            Assert.That(SoilModel.SlipFactor(1f, 0.25f, 0.03f), Is.LessThan(1f));
        }

        [Test]
        public void MudDragIsBigFirmDragIsSmall()
        {
            float zMud = SoilModel.Sinkage(Mud, 6f, 0.407f, 0.275f, 300f);
            float zFirm = SoilModel.Sinkage(Firm, 6f, 0.407f, 0.275f, 300f);
            float mud = SoilModel.CompactionResistance(Mud, 0.275f, zMud);
            float firm = SoilModel.CompactionResistance(Firm, 0.275f, zFirm);
            Assert.That(mud, Is.GreaterThan(0.6f)); // > 10% of the load
            Assert.That(firm, Is.LessThan(0.1f));
        }

        static GroundGrid FlatGrid()
        {
            var g = new GroundGrid(65, 8f, Vector2.zero, 32, 2);
            for (int i = 0; i < g.Height.Length; i++) { g.Height[i] = 10f; g.Hardpan[i] = 9.5f; }
            for (int i = 0; i < g.Alpha.Length; i += 2) g.Alpha[i] = 255;
            return g;
        }

        static TerrainStamp Rut(float amount, float limit, float side) => new TerrainStamp
        {
            Kind = StampKind.Rut, Center = new Vector3(4f, 10f, 4f), Forward = Vector2.up,
            Length = 0.5f, Width = 0.3f, Amount = amount, Limit = limit, SideFraction = side, SoilLayer = -1,
        };

        [Test]
        public void RutStopsSinkingOncePackedToTheLimit()
        {
            var g = FlatGrid();
            for (int i = 0; i < 20; i++) g.Apply(Rut(0.02f, 0.08f, 0f));
            Assert.That(g.SampleHeight(4f, 4f), Is.EqualTo(9.92f).Within(0.002f));
        }

        [Test]
        public void RutNeverCutsThroughTheFirmBase()
        {
            var g = FlatGrid();
            for (int i = 0; i < 50; i++) g.Apply(Rut(0.05f, 5f, 0f));
            Assert.That(g.SampleHeight(4f, 4f), Is.EqualTo(9.5f).Within(0.002f));
        }

        [Test]
        public void DisplacedSoilKeepsItsVolumeInTheBerms()
        {
            var g = FlatGrid();
            float before = Sum(g.Height);
            g.Apply(Rut(0.06f, 0.06f, 1f));
            Assert.That(Sum(g.Height), Is.EqualTo(before).Within(0.001f));
            Assert.That(g.HeightsDirty, Is.True);
        }

        [Test]
        public void SameStampsGiveSameGround()
        {
            var a = FlatGrid(); var b = FlatGrid();
            var stamps = new[] { Rut(0.03f, 0.1f, 0.5f), new TerrainStamp { Kind = StampKind.Dig, Center = new Vector3(3, 0, 5), Width = 1.2f, Amount = 0.2f, SoilLayer = -1 } };
            foreach (var s in stamps) { a.Apply(s); b.Apply(s); }
            CollectionAssert.AreEqual(a.Height, b.Height);
        }

        static float Sum(float[] v) { double s = 0; foreach (var x in v) s += x; return (float)s; }
    }
}
