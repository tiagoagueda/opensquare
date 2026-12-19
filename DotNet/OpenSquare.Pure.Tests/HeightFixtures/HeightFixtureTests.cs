using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Osm;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests.HeightFixtures
{
    /// <summary>
    /// The heights planned for a real clip's motorways (<see cref="HeightFixture"/>, issue #1254), from the surface model
    /// the game reads. steep-a1-alverca is the A1 at Alverca, where the wave 2 run of #1238 built its worst piece over its
    /// grade: way 22940976, a motorway link, at 174 %, and way 23687487, the motorway beside it, at 108 %. Both meet the
    /// start of a bridge of OSM layer 2 (way 402757936) on the ground; the bridge's end stood about 17 m up, the pieces on
    /// the ground ended on the ground, and the last of them jumped to the bridge. The plan's climb to the bridge is now on
    /// the pieces themselves, between their ends as well as at them.
    /// </summary>
    public class HeightFixtureTests
    {
        const string Alverca = "steep-a1-alverca";
        const long Link = 22940976, Motorway = 23687487, Bridge = 402757936;

        static HeightFixture s_Alverca;

        static HeightFixture Fixture => s_Alverca ??= new HeightFixture(Alverca);

        static List<OsmStreetPiece> PiecesOf(long way) => Fixture.Streets.Pieces.Where(p => p.WayId == way).ToList();

        static double Run(ImportHeightPlan.Bed bed, int k) =>
            Math.Sqrt((bed.X[k] - bed.X[k - 1]) * (bed.X[k] - bed.X[k - 1]) + (bed.Z[k] - bed.Z[k - 1]) * (bed.Z[k] - bed.Z[k - 1]));

        /// <summary>Where the bridge starts on the ground: the motorway's last piece's end.</summary>
        static NVector2 BridgeStart()
        {
            List<OsmStreetPiece> motorway = PiecesOf(Motorway);
            Assume.That(motorway, Is.Not.Empty, "the clip has the motorway");
            NVector2 end = motorway[motorway.Count - 1].D;
            Assume.That(PiecesOf(Bridge).Any(p => NVector2.Distance(p.A, end) < 0.5f || NVector2.Distance(p.D, end) < 0.5f), Is.True,
                "the bridge starts where the motorway ends");
            return end;
        }

        [Test]
        public void TheWorstPiecesClimbToTheBridgeWithinTheirGradeBetweenTheirEnds()
        {
            HeightFixture f = Fixture;
            NVector2 start = BridgeStart();
            Assert.That(f.Plan.TryGet(start.X, start.Y, out double top), Is.True);
            Assert.That(top - f.Ground(start.X, start.Y), Is.GreaterThan(6.0), "the bridge starts well up, over the railway and the links under it");

            double share = f.Rules.GradeShare;
            foreach (long way in new[] { Link, Motorway })
            {
                foreach (OsmStreetPiece piece in PiecesOf(way))
                {
                    Assert.That(ImportHeightPlan.GroundRoad(piece), Is.True, $"way {way} is on the ground");
                    ImportHeightPlan.Bed bed = f.Plan.Beds.Single(b => b.Piece == piece);
                    double grade = f.MaxGrade(piece) * share;
                    for (int k = 1; k < bed.Count; k++)
                    {
                        Assert.That(Math.Abs(bed.Height[k] - bed.Height[k - 1]), Is.LessThanOrEqualTo(grade * Run(bed, k) + 1e-6),
                            $"way {way} at ({bed.X[k]:0}, {bed.Z[k]:0}) climbs within its grade");
                    }

                    Assert.That(f.Plan.TryGet(piece.A.X, piece.A.Y, out double a), Is.True);
                    Assert.That(f.Plan.TryGet(piece.D.X, piece.D.Y, out double d), Is.True);
                    Assert.That(bed.Height[0], Is.EqualTo(a).Within(1e-9));
                    Assert.That(bed.Height[bed.Count - 1], Is.EqualTo(d).Within(1e-9));
                }
            }
        }

        [Test]
        public void TheGroundIsGradedUpToTheBridgeAndNoFurther()
        {
            HeightFixture f = Fixture;
            NVector2 start = BridgeStart();
            foreach (long way in new[] { Link, Motorway })
            {
                OsmStreetPiece last = PiecesOf(way).Single(p => NVector2.Distance(p.D, start) < 0.5f);
                ImportHeightPlan.Bed bed = f.Plan.Beds.Single(b => b.Piece == last);
                List<(int From, int To)> runs = ImportHeightPlan.GradedRuns(bed, f.Rules);
                Assert.That(runs, Is.Not.Empty, $"way {way}'s last piece stands off the surface model: its ground is graded to it");
                Assert.That(runs[runs.Count - 1].To, Is.EqualTo(bed.Count - 1), $"up to the bridge's start, which is the plan's, not the ground's (way {way})");
            }

            List<ImportHeightPlan.Pad> pads = f.Plan.Pads.Where(p => Math.Abs(p.X - start.X) < 0.5 && Math.Abs(p.Z - start.Y) < 0.5).ToList();
            Assert.That(pads, Has.Count.EqualTo(1), "one pad where the bridge starts");
            Assert.That(pads[0].Abutment, Is.True, "it stops at the bridge's start: no mound under the deck");
        }

        [Test]
        public void NoPieceIsPlannedAFifthSteeperThanItsGrade()
        {
            // Wave 2 built 35 pieces in the boxes at 20 % or steeper. A piece on the ground may follow ground steeper than its
            // grade (by at most a few metres of cutting), but none is planned near 20 % end to end.
            HeightFixture f = Fixture;
            int planned = 0;
            foreach (OsmStreetPiece piece in f.Streets.Pieces)
            {
                if (!ImportHeightPlan.Planned(piece)) continue;
                if (!f.Plan.TryGet(piece.A.X, piece.A.Y, out double a) || !f.Plan.TryGet(piece.D.X, piece.D.Y, out double d)) continue;   // a join in mid-bridge
                double length = piece.EndAlong - piece.StartAlong;
                if (length < 1.0) continue;
                planned++;
                Assert.That(Math.Abs(d - a) / length, Is.LessThan(0.2), $"way {piece.WayId} from ({piece.A.X:0}, {piece.A.Y:0}) to ({piece.D.X:0}, {piece.D.Y:0})");
            }

            Assert.That(planned, Is.GreaterThan(50), "the clip's pieces are planned");
        }
    }
}
