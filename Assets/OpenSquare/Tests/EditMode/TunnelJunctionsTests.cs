using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The chamber round a junction below ground (#1153): none where tubes run
    /// straight on, otherwise one cavern or box enclosing every arm's tube up to
    /// where the tubes part, each tube stopping inside it; and its price. True
    /// scale, metres.
    /// </summary>
    public class TunnelJunctionsTests
    {
        /// <summary>A tube 12 m wide and 8 m high, its centre 3 m over the road, going off at <paramref name="degrees"/> from +x.</summary>
        static ChamberArm Arm(float degrees, float halfWidth = 6f, bool fromSurface = false, float maxReach = 0f)
        {
            double r = degrees * Math.PI / 180.0;
            return new ChamberArm
            {
                Direction = new Vector2((float)Math.Cos(r), (float)Math.Sin(r)),
                HalfWidth = halfWidth,
                Height = 8f,
                CentreAbove = 3f,
                MaxReach = maxReach,
                FromSurface = fromSurface,
            };
        }

        static readonly Vector3 Node = new Vector3(100f, -20f, 50f);

        /// <summary>Whether every corner of each arm's tube, from the node to its reach, lies inside the chamber.</summary>
        static void AssertEnclosesTubes(JunctionChamber chamber, IReadOnlyList<ChamberArm> arms)
        {
            var at = new Vector2(Node.X, Node.Z);
            for (int i = 0; i < arms.Count; i++)
            {
                Vector2 d = arms[i].Direction, side = new Vector2(d.Y, -d.X) * arms[i].HalfWidth;
                foreach (Vector2 p in new[] { at + side, at - side, at + d * chamber.Reach[i] + side, at + d * chamber.Reach[i] - side })
                {
                    Assert.That(chamber.Covers(p, 0.01f), Is.True, $"arm {i}: {p} inside the chamber");
                }
            }
        }

        [Test]
        public void TubesRunningStraightOnNeedNoChamber()
        {
            JunctionChamber chamber = TunnelJunctions.Plan(Node, new[] { Arm(0f), Arm(180f) });
            Assert.That(chamber.Exists, Is.False, "a straight tunnel leaves nothing at its node");
            Assert.That(chamber.Reach, Is.EqualTo(new[] { 0f, 0f }));

            Assert.That(TunnelJunctions.Plan(Node, new[] { Arm(0f), Arm(170f) }).Exists, Is.False, "a gentle bend runs on");
            Assert.That(TunnelJunctions.Plan(Node, new[] { Arm(0f) }).Exists, Is.False, "one tunnel ending is no junction");
        }

        [Test]
        public void ABendAtRightAnglesIsEnclosedWhereItsTubesOverlap()
        {
            var arms = new[] { Arm(0f), Arm(90f) };
            JunctionChamber chamber = TunnelJunctions.Plan(Node, arms);
            Assert.That(chamber.Exists, Is.True);
            Assert.That(chamber.Kind, Is.EqualTo(ChamberKind.Cavern), "bored arms meet in a mined cavern");

            // At right angles each tube clears the other one half-width out, plus the margin.
            Assert.That(chamber.Reach[0], Is.EqualTo(6f + TunnelJunctions.Margin).Within(1e-3f));
            Assert.That(chamber.Reach[1], Is.EqualTo(6f + TunnelJunctions.Margin).Within(1e-3f));
            AssertEnclosesTubes(chamber, arms);
            Assert.That(chamber.PlanArea, Is.LessThan(15f * 15f), "no bigger than the corner it encloses");

            // Floor at the tubes' floor; a cavern's crown rises over the tubes' tops.
            Assert.That(chamber.Floor, Is.EqualTo(Node.Y + 3f - 4f).Within(1e-3f));
            Assert.That(chamber.Roof, Is.GreaterThan(Node.Y + 3f + 4f));
            Assert.That(chamber.Roof, Is.LessThanOrEqualTo(Node.Y + 3f + 4f + TunnelJunctions.MaxCrownRise + 1e-3f));
        }

        [Test]
        public void ANarrowForkReachesFurtherOutToWhereItsTubesPart()
        {
            var narrow = new[] { Arm(0f), Arm(15f) };
            var wide = new[] { Arm(0f), Arm(60f) };
            JunctionChamber a = TunnelJunctions.Plan(Node, narrow), b = TunnelJunctions.Plan(Node, wide);
            Assert.That(a.Reach[0], Is.GreaterThan(b.Reach[0] * 2f), "the narrower the angle, the longer the tubes lie side by side");
            AssertEnclosesTubes(a, narrow);
            AssertEnclosesTubes(b, wide);

            // Where the tubes part, they no longer overlap: tube 1's near edge at its reach is clear of tube 0.
            Vector2 d1 = narrow[1].Direction, n1 = new Vector2(d1.Y, -d1.X);
            Vector2 edge = d1 * a.Reach[1] + n1 * 6f;   // the edge towards arm 0 (below it, at -z)
            Assert.That(Math.Abs(edge.Y), Is.GreaterThanOrEqualTo(6f - 1e-3f), "clear of tube 0, 6 m either side of the x axis");
        }

        [Test]
        public void AJunctionOfThreeOrFourTubesIsOneChamberRoundAllOfThem()
        {
            var tee = new[] { Arm(0f), Arm(90f), Arm(180f) };
            JunctionChamber t = TunnelJunctions.Plan(Node, tee);
            Assert.That(t.Exists, Is.True, "a straight tunnel with a branch");
            AssertEnclosesTubes(t, tee);

            var cross = new[] { Arm(0f), Arm(90f), Arm(180f), Arm(270f) };
            JunctionChamber x = TunnelJunctions.Plan(Node, cross);
            AssertEnclosesTubes(x, cross);
            Assert.That(x.Length, Is.EqualTo(2f * (6f + TunnelJunctions.Margin)).Within(0.01f));
            Assert.That(x.Width, Is.EqualTo(2f * (6f + TunnelJunctions.Margin)).Within(0.01f));
        }

        [Test]
        public void ACutAndCoverArmMakesItABoxWithAFlatRoof()
        {
            JunctionChamber box = TunnelJunctions.Plan(Node, new[] { Arm(0f, fromSurface: true), Arm(90f) });
            Assert.That(box.Kind, Is.EqualTo(ChamberKind.Box));
            Assert.That(box.Roof, Is.EqualTo(Node.Y + 3f + 4f).Within(1e-3f));
        }

        [Test]
        public void TheChamberNeverReachesPastItsArmsLimit()
        {
            JunctionChamber chamber = TunnelJunctions.Plan(Node, new[] { Arm(0f, maxReach: 5f), Arm(10f, maxReach: 5f) });
            Assert.That(chamber.Reach[0], Is.EqualTo(5f).Within(1e-4f), "a short stretch: two chambers on it never meet");
            Assert.That(chamber.Reach[1], Is.EqualTo(5f).Within(1e-4f));
        }

        [Test]
        public void ItsEnvelopeIsALevelBoxNamedAsAChamber()
        {
            JunctionChamber chamber = TunnelJunctions.Plan(Node, new[] { Arm(0f), Arm(90f) });
            UndergroundVolume v = chamber.Volume(UndergroundKind.Tunnel, 42);
            Assert.That(v.Owner.Id, Is.EqualTo(42));
            Assert.That(TunnelJunctions.IsChamber(v.Owner.Detail, out ChamberKind kind), Is.True);
            Assert.That(kind, Is.EqualTo(ChamberKind.Cavern));
            Assert.That(TunnelWorks.IsWork(v.Owner.Detail, out _), Is.False, "not one of the safety works");
            Assert.That(TunnelJunctions.IsChamber(0, out _), Is.False, "a bore is not a chamber");
            Assert.That(TunnelJunctions.IsChamber(TunnelWorks.Detail, out _), Is.False);
            Assert.That(v.Top, Is.EqualTo(chamber.Roof).Within(1e-3f));
            Assert.That(v.Bottom, Is.EqualTo(chamber.Floor).Within(1e-3f));
            Assert.That(v.Length, Is.EqualTo(chamber.Length).Within(1e-3f));
            Assert.That(v.HalfWidth * 2f, Is.EqualTo(chamber.Width).Within(1e-3f));
        }

        [Test]
        public void TheChamberIsPricedForWhatItDigsBeyondTheTubes()
        {
            var rates = new DigRates();
            var rules = new TunnelRules();
            var arms = new[] { Arm(0f), Arm(90f) };
            JunctionChamber cavern = TunnelJunctions.Plan(Node, arms);
            ChamberPrice inRock = TunnelJunctions.Price(cavern, arms, DigClass.HardRock, 25f, default, rates, rules);
            ChamberPrice inSoil = TunnelJunctions.Price(cavern, arms, DigClass.Soil, 25f, default, rates, rules);
            Assert.That(inRock.CostCents, Is.GreaterThan(0));
            Assert.That(inRock.EquipmentCents, Is.GreaterThan(0), "lit and fitted out like the tunnel");
            Assert.That(inRock.Days, Is.GreaterThan(0));
            // 13 x 13 m round two tubes 12 m wide, each 7 m long, overlapping 6 x 6 m at the corner: 37 m² beyond them.
            Assert.That(cavern.PlanArea, Is.EqualTo(169f).Within(0.01f));
            Assert.That(inRock.Spoil, Is.EqualTo(37f * (cavern.Roof - cavern.Floor)).Within(0.5f * (cavern.Roof - cavern.Floor)),
                "the cavern's volume beyond the tubes");
            Assert.That(inSoil.CostCents, Is.GreaterThan(0), "mined in soil too, at a bored tunnel's rate");

            // A box is dug from the surface: the deeper, the more spoil.
            JunctionChamber box = TunnelJunctions.Plan(Node, new[] { Arm(0f, fromSurface: true), Arm(90f, fromSurface: true) });
            ChamberPrice shallow = TunnelJunctions.Price(box, arms, DigClass.Soil, 12f, default, rates, rules);
            ChamberPrice deep = TunnelJunctions.Price(box, arms, DigClass.Soil, 20f, default, rates, rules);
            Assert.That(deep.Spoil, Is.GreaterThan(shallow.Spoil));
            Assert.That(deep.CostCents, Is.GreaterThan(shallow.CostCents));

            // A chamber already there is priced only for what it grows by.
            ChamberPrice again = TunnelJunctions.Price(cavern, arms, DigClass.HardRock, 25f, cavern, rates, rules);
            Assert.That(again.CostCents, Is.EqualTo(0));
            Assert.That(TunnelJunctions.Price(default, arms, DigClass.HardRock, 25f, default, rates, rules).CostCents, Is.EqualTo(0), "no chamber, no price");
        }

        [Test]
        public void TheSmallestRectangleRoundAPolygonLiesAlongOneOfItsSides()
        {
            // A 10 x 4 rectangle turned 30 degrees.
            double r = 30.0 * Math.PI / 180.0;
            var u = new Vector2((float)Math.Cos(r), (float)Math.Sin(r));
            var v = new Vector2(-u.Y, u.X);
            var points = new List<Vector2> { u * 5f + v * 2f, u * 5f - v * 2f, -u * 5f + v * 2f, -u * 5f - v * 2f, Vector2.Zero };
            List<Vector2> hull = TunnelJunctions.ConvexHull(points);
            Assert.That(hull.Count, Is.EqualTo(4), "the centre is inside");
            TunnelJunctions.Enclose(hull, out Vector2 centre, out Vector2 forward, out float length, out float width);
            Assert.That(length, Is.EqualTo(10f).Within(1e-3f));
            Assert.That(width, Is.EqualTo(4f).Within(1e-3f));
            Assert.That(Math.Abs(Vector2.Dot(forward, u)), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(centre.Length(), Is.LessThan(1e-3f));
        }
    }
}
