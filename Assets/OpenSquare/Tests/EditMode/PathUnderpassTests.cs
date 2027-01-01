using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Foot and cycle paths dipping under roads and railways (#1679).</summary>
    public class PathUnderpassTests
    {
        const float Grade = 0.08f, Piece = 8f;

        static List<(float s, float height)> Bends(float length, float start, float end, params PathUnderpass.Under[] under)
        {
            var bends = new List<(float s, float height)>();
            bool dips = PathUnderpass.Bends(under, length, start, end, Grade, Piece, bends);
            Assert.That(dips, Is.EqualTo(bends.Count > 0));
            return bends;
        }

        static PathUnderpass.Under Road(float s, float level, float reach = 5f) => new PathUnderpass.Under { S = s, Reach = reach, Level = level };

        static void KeepsRules(List<(float s, float height)> bends, float length, float start, float end)
        {
            float s0 = 0f, h0 = start;
            for (int i = 0; i <= bends.Count; i++)
            {
                (float s, float h) = i < bends.Count ? bends[i] : (length, end);
                Assert.That(s - s0, Is.GreaterThanOrEqualTo(Piece - 0.01f), "piece " + i);
                Assert.That(Math.Abs(h - h0) / (s - s0), Is.LessThanOrEqualTo(Grade + 1e-3f), "grade of piece " + i);
                (s0, h0) = (s, h);
            }
        }

        [Test]
        public void APathDipsUnderAStreetAndComesUpAgain()
        {
            List<(float s, float height)> bends = Bends(200f, 10f, 10f, Road(100f, 6f));
            Assert.That(bends.Count, Is.EqualTo(4));
            Assert.That(bends[0].s, Is.EqualTo(45f).Within(0.1f), "4 m down at 8 % takes 50 m");
            Assert.That(TunnelDive.HeightAt(bends, 100f, 10f, 10f, 200f), Is.EqualTo(6f).Within(0.01f));
            KeepsRules(bends, 200f, 10f, 10f);
        }

        [Test]
        public void ASlopingPathKeepsToTheGrade()
        {
            List<(float s, float height)> bends = Bends(300f, 10f, 16f, Road(150f, 9f));
            Assert.That(bends.Count, Is.EqualTo(4));
            KeepsRules(bends, 300f, 10f, 16f);
        }

        [Test]
        public void ARampFromThePathsOwnEndHasNoBendAtItsTop()
        {
            List<(float s, float height)> bends = Bends(110f, 10f, 10f, Road(55f, 6f, 4f));
            Assert.That(bends.Count, Is.EqualTo(2));
            KeepsRules(bends, 110f, 10f, 10f);
        }

        [Test]
        public void TooShortAPathStaysAsDrawn() => Assert.That(Bends(80f, 10f, 10f, Road(40f, 6f)), Is.Empty);

        [Test]
        public void ADeepPathNeedsNoDip() => Assert.That(Bends(200f, 2f, 2f, Road(100f, 6f)), Is.Empty);

        [Test]
        public void TwoStreetsCloseTogetherArePassedInOneDip()
        {
            List<(float s, float height)> bends = Bends(300f, 10f, 10f, Road(130f, 6f), Road(160f, 5.5f));
            Assert.That(bends.Count, Is.EqualTo(4));
            KeepsRules(bends, 300f, 10f, 10f);
            Assert.That(TunnelDive.HeightAt(bends, 130f, 10f, 10f, 300f), Is.EqualTo(5.5f).Within(0.01f));
        }

        [Test]
        public void NightClosingRunsOverMidnight()
        {
            Assert.That(NightClosing.TryParse("22:30", out int from) && NightClosing.TryParse("6", out int to) && from == 1350 && to == 360, Is.True);
            Assert.That(NightClosing.IsShut(1350, 360, 1349), Is.False);
            Assert.That(NightClosing.IsShut(1350, 360, 1350), Is.True);
            Assert.That(NightClosing.IsShut(1350, 360, 0), Is.True);
            Assert.That(NightClosing.IsShut(1350, 360, 360), Is.False);
            Assert.That(NightClosing.IsShut(60, 300, 200), Is.True);
            Assert.That(NightClosing.IsShut(60, 60, 60), Is.False);
            Assert.That(NightClosing.TryParse("24:00", out _) || NightClosing.TryParse("-1", out _) || NightClosing.TryParse("5:60", out _), Is.False);
        }

        [Test]
        public void AnUnderpassIsShallowCheapAndLit()
        {
            // 40 m of box 4 m wide a hand under a street, in soil.
            var route = new List<System.Numerics.Vector3>();
            float depth = TunnelDesigner.TunnelFrom(TunnelLineProfiles.PathCover, (shape, ground) => TunnelLineProfiles.Path(2f, 2f, shape, 20f));
            Assert.That(depth, Is.LessThan(5f));
            for (int x = 0; x <= 20; x += 4) route.Add(new System.Numerics.Vector3(x, -depth - 0.1f, 0f));
            TunnelDesign d = TunnelDesigner.Design(route, (shape, ground) => TunnelLineProfiles.Path(2f, 2f, shape, 20f), null, rail: false, twoWayBore: true,
                hardShoulder: false, new StandInGround(), (x, z) => 0f, (x, z) => float.NaN, use: TunnelUse.FootCycle);
            Assert.That(d.Problem, Is.Null);
            Assert.That(d.Method, Is.EqualTo(DigMethod.CutAndCover));
            Assert.That(d.Equipment.LitInside, Is.True);
            Assert.That(d.Equipment.JetFanPairs + d.Equipment.ExitShafts + d.Equipment.LayBys, Is.Zero);
            TestContext.WriteLine($"depth {depth}, cost {d.CostCents / 100} (equipment {d.Equipment.CostCents / 100}), days {d.Days}");
            Assert.That(d.CostCents, Is.LessThan(300_000_000), "under three million euros");
        }

        [Test]
        public void TwoStreetsFarApartGetADipEach()
        {
            List<(float s, float height)> bends = Bends(500f, 10f, 10f, Road(120f, 6f), Road(380f, 6f));
            Assert.That(bends.Count, Is.EqualTo(8));
            KeepsRules(bends, 500f, 10f, 10f);
            Assert.That(TunnelDive.HeightAt(bends, 250f, 10f, 10f, 500f), Is.EqualTo(10f).Within(0.01f));
        }
    }
}
