using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The modelled pieces flood walls, retaining walls, levees and quays are drawn with (issue #890, <see cref="WallPieces"/>).</summary>
    public class WallPiecesTests
    {
        static readonly Func<float, float, float> Flat = (x, z) => 0f;

        static WaterWall Wall(WallKind kind, float top, params (float x, float z)[] points) => new WaterWall
        {
            Kind = kind,
            Xs = points.Select(p => p.x).ToArray(),
            Zs = points.Select(p => p.z).ToArray(),
            TopY = top,
            FootY = float.NaN,
            HighSideLeft = true,
        };

        static List<WallPiece> Lay(WaterWall w, Func<float, float, float> ground = null)
        {
            var pieces = new List<WallPiece>();
            WallPieces.Layout(w, ground ?? Flat, pieces);
            return pieces;
        }

        static List<WallPiece> Of(List<WallPiece> pieces, WallPieceKind kind) => pieces.Where(p => p.Kind == kind).ToList();

        /// <summary>The difference of two angles, radians, in [0, π].</summary>
        static float Turn(float a, float b)
        {
            float d = (float)Math.IEEERemainder(a - b, 2 * Math.PI);
            return Math.Abs(d);
        }

        [Test]
        public void AStraightFloodWallIsAPieceAMetreStretchedToItsCrest()
        {
            List<WallPiece> pieces = Lay(Wall(WallKind.FloodWall, 2f, (0, 0), (10, 0)));
            List<WallPiece> body = Of(pieces, WallPieceKind.Body), coping = Of(pieces, WallPieceKind.Coping);
            Assert.That(body.Count, Is.EqualTo(10));
            Assert.That(coping.Count, Is.EqualTo(10));
            for (int k = 0; k < 10; k++)
            {
                Assert.That(body[k].X, Is.EqualTo(k + 0.5f).Within(1e-4));
                Assert.That(body[k].Z, Is.EqualTo(0f).Within(1e-4));
                Assert.That(Turn(body[k].Yaw, (float)Math.PI / 2), Is.LessThan(1e-4), "along +X, east");
                Assert.That(body[k].ScaleZ, Is.EqualTo(1f).Within(1e-4));
                Assert.That(body[k].ScaleX, Is.EqualTo(1f));
                // From below the ground to just under the coping, which tops out at the crest.
                Assert.That(body[k].Y, Is.EqualTo(-WallPieces.SinkM).Within(1e-4));
                Assert.That(body[k].Y + body[k].ScaleY, Is.EqualTo(2f - WallPieces.UnderCopingM).Within(1e-4));
                Assert.That(coping[k].Y, Is.EqualTo(2f).Within(1e-4));
                Assert.That(coping[k].ScaleY, Is.EqualTo(1f), "the coping is not stretched");
            }

            // It ends on a pier at each end.
            List<WallPiece> piers = Of(pieces, WallPieceKind.Pier);
            Assert.That(piers.Count, Is.EqualTo(2));
            Assert.That(piers.Select(p => (float)Math.Round(p.X, 3)), Is.EquivalentTo(new[] { 0f, 10f }));
            Assert.That(Of(pieces, WallPieceKind.PierCap).Count, Is.EqualTo(2));
        }

        [Test]
        public void AStretchIsCutIntoTheNearestWholeNumberOfPieces()
        {
            List<WallPiece> body = Of(Lay(Wall(WallKind.FloodWall, 2f, (0, 0), (0, 10.4f))), WallPieceKind.Body);
            Assert.That(body.Count, Is.EqualTo(10));
            Assert.That(body.All(p => Math.Abs(p.ScaleZ - 1.04f) < 1e-4), "stretched along the line to fill it");
            Assert.That(body.Sum(p => p.ScaleZ), Is.EqualTo(10.4f).Within(1e-3));
            Assert.That(body.All(p => Turn(p.Yaw, 0f) < 1e-4), "along +Z, north");

            List<WallPiece> shortOne = Of(Lay(Wall(WallKind.FloodWall, 2f, (0, 0), (0, 0.6f))), WallPieceKind.Body);
            Assert.That(shortOne.Count, Is.EqualTo(1));
            Assert.That(shortOne[0].ScaleZ, Is.EqualTo(0.6f).Within(1e-4));
        }

        [Test]
        public void EachPieceStandsOnTheLowestGroundUnderIt()
        {
            // Ground rising 1 in 10 along the line; the crest level at 5 m.
            List<WallPiece> body = Of(Lay(Wall(WallKind.FloodWall, 5f, (0, 0), (20, 0)), (x, z) => x * 0.1f), WallPieceKind.Body);
            foreach (WallPiece p in body)
            {
                float low = (p.X - 0.5f) * 0.1f;
                Assert.That(p.Y, Is.EqualTo(low - WallPieces.SinkM).Within(1e-4), "from its lower end");
                Assert.That(p.Y + p.ScaleY, Is.EqualTo(5f - WallPieces.UnderCopingM).Within(1e-4), "to the crest, wherever the ground is");
            }

            Assert.That(body[0].ScaleY, Is.GreaterThan(body[19].ScaleY), "taller where the ground is low");
        }

        [Test]
        public void CrestsAtEachPointAreFollowedBetweenThem()
        {
            WaterWall w = Wall(WallKind.Retaining, 0f, (0, 0), (10, 0));
            w.Tops = new[] { 2f, 4f };
            List<WallPiece> coping = Of(Lay(w), WallPieceKind.Coping);
            Assert.That(coping.Count, Is.EqualTo(10));
            for (int k = 0; k < 10; k++) Assert.That(coping[k].Y, Is.EqualTo(2f + 0.2f * (k + 0.5f)).Within(1e-4));
        }

        [Test]
        public void ARetainingWallFacesItsLowSide()
        {
            WaterWall left = Wall(WallKind.Retaining, 3f, (0, 0), (10, 0));
            WaterWall right = Wall(WallKind.Retaining, 3f, (0, 0), (10, 0));
            right.HighSideLeft = false;
            List<WallPiece> a = Of(Lay(left), WallPieceKind.Body), b = Of(Lay(right), WallPieceKind.Body);
            Assert.That(Turn(a[0].Yaw, (float)Math.PI / 2), Is.LessThan(1e-4), "its ground on the left: along the line");
            Assert.That(Turn(b[0].Yaw, -(float)Math.PI / 2), Is.LessThan(1e-4), "its ground on the right: turned half round");
        }

        [Test]
        public void ARetainingWallReachesDownToItsFoot()
        {
            // The high side (left, +Z of a line running east) at 3 m, the low side's foot at 0.
            WaterWall w = Wall(WallKind.Retaining, 3f, (0, 0), (10, 0));
            w.FootY = 0f;
            List<WallPiece> body = Of(Lay(w, (x, z) => z > 0f ? 3f : 0f), WallPieceKind.Body);
            Assert.That(body.All(p => Math.Abs(p.Y - (0f - WallPieces.SinkM)) < 1e-4));

            // With no foot it finds the low side's ground.
            w.FootY = float.NaN;
            body = Of(Lay(w, (x, z) => z > -0.01f ? 3f : 1f), WallPieceKind.Body);
            Assert.That(body.All(p => Math.Abs(p.Y - (1f - WallPieces.SinkM)) < 1e-4));
        }

        [Test]
        public void SheetPilesHaveNoPiersAndTheirOwnModels()
        {
            WaterWall w = Wall(WallKind.Retaining, 3f, (0, 0), (10, 0));
            w.Type = RetainingType.SheetPile;
            List<WallPiece> pieces = Lay(w);
            Assert.That(Of(pieces, WallPieceKind.Pier), Is.Empty);
            Assert.That(WallPieces.ModelOf(WallKind.Retaining, RetainingType.SheetPile, WallPieceKind.Body), Is.EqualTo("retaining-wall-sheet-pile"));
            Assert.That(WallPieces.ModelOf(WallKind.Retaining, RetainingType.SheetPile, WallPieceKind.Coping), Is.EqualTo("sheet-pile-capping"));
            Assert.That(WallPieces.ModelOf(WallKind.Retaining, RetainingType.Gravity, WallPieceKind.Body), Is.EqualTo("retaining-wall-gravity"));
            Assert.That(WallPieces.ModelOf(WallKind.Retaining, RetainingType.Cantilever, WallPieceKind.Body), Is.EqualTo("retaining-wall"));
        }

        [Test]
        public void EveryPieceAWallIsDrawnWithHasAModel()
        {
            foreach (WallKind kind in new[] { WallKind.Retaining, WallKind.FloodWall, WallKind.Levee, WallKind.Quay })
            {
                foreach (RetainingType type in new[] { RetainingType.Gravity, RetainingType.Cantilever, RetainingType.SheetPile })
                {
                    WaterWall w = Wall(kind, 4f, (0, 0), (60, 0), (60, 60));
                    w.Type = type;
                    w.FootY = kind == WallKind.Quay ? -6f : float.NaN;
                    if (kind == WallKind.FloodWall || kind == WallKind.Levee) w.Gates.Add(new WallGate { Along = 30f, WidthM = 10f, Closed = true });
                    var kinds = new HashSet<WallPieceKind>(WallPieces.KindsOf(kind, type));
                    foreach (WallPiece p in Lay(w))
                    {
                        Assert.That(kinds, Does.Contain(p.Kind), $"{kind} {type}: {p.Kind} is listed");
                        Assert.That(WallPieces.ModelOf(kind, type, p.Kind), Is.Not.Empty);
                        Assert.That(float.IsNaN(p.X) || float.IsNaN(p.Y) || float.IsNaN(p.Z) || float.IsNaN(p.Yaw), Is.False);
                        Assert.That(p.ScaleX > 0f && p.ScaleY > 0f && p.ScaleZ > 0f, $"{kind} {p.Kind}: scaled by {p.ScaleX}, {p.ScaleY}, {p.ScaleZ}");
                    }
                }
            }
        }

        [Test]
        public void ABendIsFilledByAFanOfPieces()
        {
            // A right angle: east, then north. Bends of up to 15° take one piece.
            List<WallPiece> pieces = Lay(Wall(WallKind.FloodWall, 2f, (0, 0), (10, 0), (10, 10)));
            List<WallPiece> atCorner = Of(pieces, WallPieceKind.Body).Where(p => Math.Abs(p.X - 10f) < 1e-4 && Math.Abs(p.Z) < 1e-4).ToList();
            Assert.That(atCorner.Count, Is.EqualTo(6), "90° in steps of at most 15°");
            Assert.That(Of(pieces, WallPieceKind.Body).Count, Is.EqualTo(20 + 6));
            // Turned evenly between the two headings, east (90°) to north (0°).
            float[] yaws = atCorner.Select(p => p.Yaw * 180f / (float)Math.PI).OrderBy(y => y).ToArray();
            Assert.That(yaws.First(), Is.EqualTo(7.5f).Within(1e-3));
            Assert.That(yaws.Last(), Is.EqualTo(82.5f).Within(1e-3));
            // Each as long as it must be to close the fan at the coping's reach.
            Assert.That(atCorner.All(p => p.ScaleZ > 2f * WallPieces.CopingReachM * Math.Tan(7.5 * Math.PI / 180)), Is.True);

            List<WallPiece> straight = Lay(Wall(WallKind.FloodWall, 2f, (0, 0), (10, 0), (20, 0)));
            Assert.That(Of(straight, WallPieceKind.Body).Count, Is.EqualTo(20), "no fan where the line runs on straight");
        }

        [Test]
        public void ALeveeIsACrestAndTwoSidesThatKeepTheirSlope()
        {
            WaterWall w = Wall(WallKind.Levee, 4f, (0, 0), (20, 0));
            List<WallPiece> pieces = Lay(w);
            List<WallPiece> crest = Of(pieces, WallPieceKind.LeveeCrest).Where(p => p.X > 0.1f && p.X < 19.9f).ToList();
            Assert.That(crest.Count, Is.EqualTo(20));
            Assert.That(crest.All(p => Math.Abs(p.Y - 4f) < 1e-4 && p.ScaleY == 1f));

            List<WallPiece> sides = Of(pieces, WallPieceKind.LeveeSlope).Where(p => p.X > 0.1f && p.X < 19.9f && Math.Abs(Math.Abs(p.Z) - 1.5f) < 1e-3).ToList();
            Assert.That(sides.Count, Is.EqualTo(40), "a side either way of each crest piece");
            foreach (WallPiece s in sides)
            {
                Assert.That(s.ScaleX, Is.EqualTo(4f).Within(1e-4), "as far out as it is high, times the model's 1 in 3");
                Assert.That(s.ScaleY, Is.EqualTo(4f).Within(1e-4));
                Assert.That(s.Y, Is.EqualTo(0f).Within(1e-4), "from the ground");
                Assert.That(s.Y + s.ScaleY, Is.EqualTo(4f).Within(1e-4), "to the crest");
            }

            // The left (north, +Z) side runs along the line; the right one is turned half round.
            Assert.That(sides.Where(s => s.Z > 0).All(s => Turn(s.Yaw, (float)Math.PI / 2) < 1e-4));
            Assert.That(sides.Where(s => s.Z < 0).All(s => Turn(s.Yaw, -(float)Math.PI / 2) < 1e-4));
        }

        [Test]
        public void ALeveeSideReachesTheLowerGroundAtItsToe()
        {
            // Ground falling away to the south (-Z): the right side reaches further down.
            List<WallPiece> sides = Of(Lay(Wall(WallKind.Levee, 4f, (0, 0), (20, 0)), (x, z) => z < 0f ? z * 0.1f : 0f), WallPieceKind.LeveeSlope)
                .Where(p => p.X > 5f && p.X < 15f).ToList();
            WallPiece north = sides.First(s => Math.Abs(s.Z - 1.5f) < 1e-3), south = sides.First(s => Math.Abs(s.Z + 1.5f) < 1e-3);
            Assert.That(north.ScaleY, Is.EqualTo(4f).Within(1e-4));
            Assert.That(south.ScaleY, Is.GreaterThan(4.5f));
            Assert.That(south.Y + south.ScaleY, Is.EqualTo(4f).Within(1e-4), "still to the crest");
        }

        [Test]
        public void ALeveesEndsAreRoundedOff()
        {
            List<WallPiece> pieces = Lay(Wall(WallKind.Levee, 3f, (0, 0), (20, 0)));
            int fan = (int)Math.Ceiling(180f / WallPieces.FanStepDegrees);
            Assert.That(Of(pieces, WallPieceKind.LeveeCrest).Count, Is.EqualTo(20 + 2 * fan));
            Assert.That(Of(pieces, WallPieceKind.LeveeSlope).Count, Is.EqualTo(40 + 2 * fan), "one side each in the ends' fans");
            // The start's fan faces west, away from the levee: its sides' origins lie at or behind the end.
            List<WallPiece> start = Of(pieces, WallPieceKind.LeveeSlope).Where(p => p.X < 0.01f && Math.Abs(p.Z) < 1.51f && p.X > -1.51f).ToList();
            Assert.That(start.Count, Is.EqualTo(fan));
            Assert.That(Of(pieces, WallPieceKind.Pier), Is.Empty, "a levee has no piers but at its gates");
        }

        [Test]
        public void AQuayHasItsBollardsAndFendersBetweenThem()
        {
            WaterWall w = Wall(WallKind.Quay, 3f, (0, 0), (100, 0));
            w.FootY = -8f;
            w.HighSideLeft = false;
            w.Bollards = (int)(100f / WaterworksDesign.BollardSpacingM) + 1;
            List<WallPiece> pieces = Lay(w);
            List<WallPiece> bollards = Of(pieces, WallPieceKind.CopingBollard), fenders = Of(pieces, WallPieceKind.CopingFender);
            Assert.That(bollards.Count, Is.EqualTo(w.Bollards), "the simulation's count");
            Assert.That(bollards.Select(b => (float)Math.Round(b.X - 0.5f)), Is.EqualTo(new[] { 0f, 20f, 40f, 60f, 80f, 99f }));
            Assert.That(fenders.Select(f => (float)Math.Round(f.X - 0.5f)), Is.EqualTo(new[] { 10f, 30f, 50f, 70f, 90f }));
            Assert.That(Of(pieces, WallPieceKind.Coping).Count + bollards.Count + fenders.Count, Is.EqualTo(100));
            // The face from below the dredged bed; turned so its land is on the right.
            List<WallPiece> body = Of(pieces, WallPieceKind.Body);
            Assert.That(body.All(p => Math.Abs(p.Y - (-8f - WallPieces.SinkM)) < 1e-4));
            Assert.That(body.All(p => Turn(p.Yaw, -(float)Math.PI / 2) < 1e-4));
            Assert.That(Of(pieces, WallPieceKind.Pier), Is.Empty);
        }

        [Test]
        public void AGateIsTwoPiersASillAndItsLeafWhenClosed()
        {
            WaterWall w = Wall(WallKind.FloodWall, 2f, (0, 0), (40, 0));
            w.Gates.Add(new WallGate { Along = 20f, WidthM = 10f, Closed = false });
            List<WallPiece> open = Lay(w);
            Assert.That(Of(open, WallPieceKind.Body).Count, Is.EqualTo(30), "no wall across the opening");
            Assert.That(Of(open, WallPieceKind.Body).Any(p => p.X > 15f && p.X < 25f), Is.False);
            Assert.That(Of(open, WallPieceKind.Pier).Select(p => (float)Math.Round(p.X, 3)).OrderBy(x => x), Is.EqualTo(new[] { 0f, 15f, 25f, 40f }));
            Assert.That(Of(open, WallPieceKind.GateSill).Count, Is.EqualTo(10));
            Assert.That(Of(open, WallPieceKind.GateLeaf), Is.Empty, "an open gate's leaf is down");

            w.Gates[0].Closed = true;
            List<WallPiece> leaves = Of(Lay(w), WallPieceKind.GateLeaf);
            Assert.That(leaves.Count, Is.EqualTo(10));
            Assert.That(leaves.All(p => Math.Abs(p.Y) < 1e-4 && Math.Abs(p.ScaleY - 2f) < 1e-4), "from the sill to the crest");
        }

        [Test]
        public void ABreachIsLeftOpen()
        {
            WaterWall w = Wall(WallKind.Levee, 3f, (0, 0), (100, 0));
            w.BreachAlong = 50f;
            w.BreachWidthM = WaterworksDesign.LeveeBreachWidthM;
            List<WallPiece> pieces = Lay(w);
            Assert.That(pieces.Any(p => p.Kind == WallPieceKind.LeveeCrest && p.X > 30.01f && p.X < 69.99f), Is.False, "no crest in the 40 m gap");
            // The gap's sides slope down into it, as the rounded ends do: their sides start within the crest's half-width of the edge.
            Assert.That(pieces.Any(p => p.X > 31.51f && p.X < 68.49f), Is.False);
            int fan = (int)Math.Ceiling(180f / WallPieces.FanStepDegrees);
            Assert.That(Of(pieces, WallPieceKind.LeveeCrest).Count, Is.EqualTo(60 + 4 * fan), "both of the gap's sides rounded off, as the ends are");
        }

        [Test]
        public void ADegenerateLineDrawsNothing()
        {
            Assert.That(Lay(Wall(WallKind.FloodWall, 2f, (5, 5))), Is.Empty);
            Assert.That(Lay(Wall(WallKind.FloodWall, 2f, (5, 5), (5, 5))), Is.Empty);
            // A repeated point in the middle is skipped, not a bend.
            List<WallPiece> pieces = Lay(Wall(WallKind.FloodWall, 2f, (0, 0), (5, 0), (5, 0), (10, 0)));
            Assert.That(Of(pieces, WallPieceKind.Body).Count, Is.EqualTo(10));
        }
    }
}
