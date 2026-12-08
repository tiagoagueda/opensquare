using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The modelled pieces flood walls, retaining walls, levees, quays and walled canals are drawn with (issue #890, <see cref="WallPieces"/>).</summary>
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

        /// <summary>
        /// Where a piece's near or far end is, on the map, <paramref name="x"/>
        /// metres right of its origin: the model's end at z = ±0.5 (a taper's
        /// far end at 0.5 + μ x), scaled, then sheared by <see cref="WallPiece.Shear"/>.
        /// </summary>
        static (float x, float z) End(WallPiece p, float x, bool far)
        {
            float mu = p.Model.EndsWith("-taper-plus") ? WallPieces.TaperSkew : p.Model.EndsWith("-taper-minus") ? -WallPieces.TaperSkew : 0f;
            float z = far ? p.ScaleZ * 0.5f + (p.Shear + p.ScaleZ * mu / p.ScaleX) * x : -p.ScaleZ * 0.5f + p.Shear * x;
            float s = (float)Math.Sin(p.Yaw), c = (float)Math.Cos(p.Yaw);
            return (p.X + c * x + s * z, p.Z - s * x + c * z);
        }

        static float Apart((float x, float z) a, (float x, float z) b) => (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));

        /// <summary>How many pieces have no other piece starting just where they end, across their whole width: a strand with no gap or overlap has one (its last).</summary>
        static int Unmatched(List<WallPiece> pieces) =>
            pieces.Count(p => !pieces.Any(q => !q.Equals(p)
                && Apart(End(p, -1f, true), End(q, -1f, false)) < 2e-3f && Apart(End(p, 1f, true), End(q, 1f, false)) < 2e-3f));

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
                    List<string> models = WallPieces.ModelsOf(kind, type);
                    foreach (WallPiece p in Lay(w))
                    {
                        Assert.That(models, Does.Contain(p.Model), $"{kind} {type}: {p.Kind}'s model is listed");
                        Assert.That(WallPieces.AllModels(), Does.Contain(p.Model));
                        Assert.That(float.IsNaN(p.X) || float.IsNaN(p.Y) || float.IsNaN(p.Z) || float.IsNaN(p.Yaw), Is.False);
                        Assert.That(p.ScaleX > 0f && p.ScaleY > 0f && p.ScaleZ > 0f, $"{kind} {p.Kind}: scaled by {p.ScaleX}, {p.ScaleY}, {p.ScaleZ}");
                    }
                }
            }
        }

        [Test]
        public void ABendIsMitredWithNoGapOrOverlap()
        {
            // A right angle: east, then north. Each side's pieces are sheared to meet on the bend's bisector.
            List<WallPiece> pieces = Lay(Wall(WallKind.FloodWall, 2f, (0, 0), (10, 0), (10, 10)));
            List<WallPiece> body = Of(pieces, WallPieceKind.Body);
            Assert.That(body.All(p => Turn(p.Yaw, (float)Math.PI / 2) < 1e-4 || Turn(p.Yaw, 0f) < 1e-4), "no fan: every piece runs along its stretch");
            Assert.That(Unmatched(body), Is.EqualTo(1), "each piece ends where the next begins, across its width");
            Assert.That(Unmatched(Of(pieces, WallPieceKind.Coping)), Is.EqualTo(1));

            // The two pieces at the bend: sheared by tan 45° and meeting on the bisector, (10 + r, -r) r metres to the right.
            WallPiece last = body.Where(p => Turn(p.Yaw, (float)Math.PI / 2) < 1e-4).OrderBy(p => p.X).Last();
            WallPiece next = body.Where(p => Turn(p.Yaw, 0f) < 1e-4).OrderBy(p => p.Z).First();
            Assert.That(last.Shear, Is.EqualTo(1f).Within(1e-4));
            Assert.That(next.Shear, Is.EqualTo(-1f).Within(1e-4));
            foreach (float r in new[] { -0.25f, 0.25f })
            {
                (float x, float z) a = End(last, r, true), b = End(next, r, false);
                Assert.That(a.x, Is.EqualTo(10f + r).Within(1e-3));
                Assert.That(a.z, Is.EqualTo(-r).Within(1e-3));
                Assert.That(Apart(a, b), Is.LessThan(1e-3));
            }

            // Square at the line's ends; one taper on each stretch takes the slant from 0 to the bend's.
            Assert.That(body.OrderBy(p => p.X + p.Z).First().Shear, Is.EqualTo(0f));
            Assert.That(body.Count(p => p.Model.Contains("-taper-")), Is.EqualTo(2));
            Assert.That(body.Where(p => p.Model.Contains("-taper-")).All(p => Math.Abs(p.ScaleZ - 1f / WallPieces.TaperSkew) < 1e-3), "a quarter metre of slant a metre: 4 m to turn by 1");

            List<WallPiece> straight = Lay(Wall(WallKind.FloodWall, 2f, (0, 0), (10, 0), (20, 0)));
            Assert.That(Of(straight, WallPieceKind.Body).Count, Is.EqualTo(20));
            Assert.That(straight.All(p => p.Shear == 0f && !p.Model.Contains("-taper-")), "nothing to mitre where the line runs on straight");
        }

        [Test]
        public void BendsBothWaysAndWallsTurnedHalfRoundMitreToo()
        {
            // East, north-east, then north: a stretch with a bend at each end; a retaining wall with its ground on the right (turned half round).
            (float, float)[] line = { (0, 0), (30, 0), (50, 20), (50, 50) };
            WaterWall wall = Wall(WallKind.Retaining, 3f, line);
            wall.HighSideLeft = false;
            List<WallPiece> pieces = Lay(wall);
            Assert.That(Unmatched(Of(pieces, WallPieceKind.Body)), Is.EqualTo(1));
            Assert.That(Unmatched(Of(pieces, WallPieceKind.Coping)), Is.EqualTo(1));

            // The levee's three strands, its sides 1.5 m out and stretched 3 m across.
            List<WallPiece> levee = Lay(Wall(WallKind.Levee, 3f, line));
            float[] headings = { (float)Math.PI / 2, (float)Math.PI / 4, 0f };
            bool AlongTheLine(WallPiece p) => headings.Any(h => Turn(p.Yaw, h) < 1e-3 || Turn(p.Yaw, h + (float)Math.PI) < 1e-3);
            Assert.That(Unmatched(Of(levee, WallPieceKind.LeveeCrest).Where(AlongTheLine).ToList()), Is.EqualTo(1));
            List<WallPiece> sides = Of(levee, WallPieceKind.LeveeSlope).Where(AlongTheLine).ToList();
            Assert.That(sides.All(p => Math.Abs(p.ScaleX - 3f) < 1e-4));
            Assert.That(Unmatched(sides), Is.EqualTo(2), "two sides, each one strand");
        }

        [Test]
        public void ABendTooSharpToMitreIsHiddenByAPier()
        {
            // East, then back west-south-west: a 160° turn, past the 150° a mitre takes.
            float a = 160f * (float)Math.PI / 180f;
            (float, float) end = (20f + 20f * (float)Math.Sin(Math.PI / 2 + a), 20f * (float)Math.Cos(Math.PI / 2 + a));
            List<WallPiece> pieces = Lay(Wall(WallKind.FloodWall, 2f, (0, 0), (20, 0), end));
            List<WallPiece> body = Of(pieces, WallPieceKind.Body);
            Assert.That(body.All(p => p.Shear == 0f && !p.Model.Contains("-taper-")), "square ends, no mitre");
            List<WallPiece> piers = Of(pieces, WallPieceKind.Pier).Where(p => Math.Abs(p.X - 20f) < 1e-3 && Math.Abs(p.Z) < 1e-3).ToList();
            Assert.That(piers.Count, Is.EqualTo(1), "a pier over the bend");
            Assert.That(piers[0].Model, Is.EqualTo("wall-pier"));
            Assert.That(Of(pieces, WallPieceKind.PierCap).Count, Is.EqualTo(3), "the bend's and the two ends'");
            // The runs stop short of the bend, every corner of their ends inside the pier.
            float halfPier = piers[0].ScaleX * WallPieces.PierM * 0.5f;
            foreach (WallPiece p in body)
            {
                foreach (bool far in new[] { false, true })
                {
                    foreach (float x in new[] { -0.32f, 0.32f })
                    {
                        (float x, float z) c = End(p, x, far);
                        float d = Apart(c, (20f, 0f));
                        Assert.That(d < halfPier + 1e-3f || d > 1.2f, $"a corner {d:0.00} m from the bend is outside the pier ({halfPier:0.00})");
                    }
                }
            }

            Assert.That(body.Max(p => End(p, 0f, true).x * (Turn(p.Yaw, (float)Math.PI / 2) < 1e-3 ? 1f : 0f)), Is.EqualTo(20f - 0.45f).Within(1e-3));

            // A quay has a masonry pier; a levee is fanned round the outside of the bend instead.
            WaterWall quay = Wall(WallKind.Quay, 2f, (0, 0), (20, 0), end);
            quay.FootY = -5f;
            List<WallPiece> quayPieces = Lay(quay);
            Assert.That(Of(quayPieces, WallPieceKind.Pier).Select(p => p.Model), Is.EqualTo(new[] { "wall-pier-masonry" }), "a dressed-stone pier to match the masonry");
            Assert.That(Of(quayPieces, WallPieceKind.PierCap).Select(p => p.Model), Is.EqualTo(new[] { "wall-pier-masonry-cap" }));
            WaterWall sheet = Wall(WallKind.Retaining, 2f, (0, 0), (20, 0), end);
            sheet.Type = RetainingType.SheetPile;
            Assert.That(Of(Lay(sheet), WallPieceKind.Pier).Select(p => p.Model), Is.EqualTo(new[] { "wall-pier" }), "sheet piles take the concrete one");
            WaterWall gravity = Wall(WallKind.Retaining, 2f, (0, 0), (20, 0));
            gravity.Type = RetainingType.Gravity;
            Assert.That(Of(Lay(gravity), WallPieceKind.Pier).All(p => p.Model == "wall-pier-masonry"), "a masonry wall ends on masonry piers too");
            List<WallPiece> levee = Lay(Wall(WallKind.Levee, 2f, (0, 0), (40, 0), (40f + 40f * (float)Math.Sin(Math.PI / 2 + a), 40f * (float)Math.Cos(Math.PI / 2 + a))));
            Assert.That(Of(levee, WallPieceKind.Pier), Is.Empty);
            int fan = (int)Math.Ceiling(160f / WallPieces.FanStepDegrees - 1e-3);
            Assert.That(Of(levee, WallPieceKind.LeveeCrest).Count(p => Math.Abs(p.X - 40f) < 1e-3 && Math.Abs(p.Z) < 1e-3), Is.EqualTo(fan), "the bend's fan of crest pieces");
        }

        [Test]
        public void AShortStretchThatCannotTakeItsTaperGetsAPierAtItsBends()
        {
            // A zig-zag with a 2 m stretch: a 45° mitre's taper would need about 1.7 m, more than 45% of it.
            List<WallPiece> pieces = Lay(Wall(WallKind.FloodWall, 2f, (0, 0), (20, 0), (21.414f, 1.414f), (41.414f, 1.414f)));
            Assert.That(Of(pieces, WallPieceKind.Pier).Count, Is.EqualTo(2 + 2), "the two ends and the two bends");
            // A gentle bend on long stretches is still mitred.
            List<WallPiece> gentle = Lay(Wall(WallKind.FloodWall, 2f, (0, 0), (20, 0), (40, 3)));
            Assert.That(Of(gentle, WallPieceKind.Pier).Count, Is.EqualTo(2));
            Assert.That(Unmatched(Of(gentle, WallPieceKind.Body)), Is.EqualTo(1));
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
        public void ALeveeBreachIsTheSimulatedWidthAtItsFoot()
        {
            WaterWall w = Wall(WallKind.Levee, 3f, (0, 0), (100, 0));
            w.BreachAlong = 50f;
            w.BreachWidthM = WaterworksDesign.LeveeBreachWidthM;
            List<WallPiece> pieces = Lay(w);
            // Its rounded ends are set back by their reach, the crest's half-width and 3 m out for each metre up: 10.5 m.
            float reach = WaterworksDesign.LeveeCrestWidthM * 0.5f + WaterworksDesign.LeveeSlope * 3f;
            List<WallPiece> crest = Of(pieces, WallPieceKind.LeveeCrest).Where(p => Turn(p.Yaw, (float)Math.PI / 2) < 1e-4).ToList();
            Assert.That(crest.Where(p => p.X < 50f).Max(p => p.X + p.ScaleZ * 0.5f), Is.EqualTo(30f - reach).Within(1e-3));
            Assert.That(crest.Where(p => p.X > 50f).Min(p => p.X - p.ScaleZ * 0.5f), Is.EqualTo(70f + reach).Within(1e-3));

            // The rounded ends' sides reach down to the ground at the breach's edges: 40 m apart at the foot.
            float toeWest = float.MinValue, toeEast = float.MaxValue;
            foreach (WallPiece p in Of(pieces, WallPieceKind.LeveeSlope))
            {
                // A side piece's toe is 3 m out for each metre of its stretch, to its left (glTF +X, mirrored).
                float toeX = p.X - (float)Math.Cos(p.Yaw) * WaterworksDesign.LeveeSlope * p.ScaleX;
                if (p.X > 15f && p.X < 50f) toeWest = Math.Max(toeWest, toeX);
                if (p.X > 50f && p.X < 85f) toeEast = Math.Min(toeEast, toeX);
            }

            Assert.That(toeWest, Is.EqualTo(30f).Within(0.1f));
            Assert.That(toeEast, Is.EqualTo(70f).Within(0.1f));
            Assert.That(toeWest, Is.LessThanOrEqualTo(30f + 1e-3f), "nothing in the gap");
            Assert.That(toeEast, Is.GreaterThanOrEqualTo(70f - 1e-3f));
            int fan = (int)Math.Ceiling(180f / WallPieces.FanStepDegrees);
            Assert.That(Of(pieces, WallPieceKind.LeveeCrest).Count, Is.EqualTo(crest.Count + 4 * fan), "both of the gap's sides rounded off, as the ends are");
        }

        [Test]
        public void AWallBreachIsLeftOpenAtItsWidth()
        {
            WaterWall w = Wall(WallKind.FloodWall, 2f, (0, 0), (100, 0));
            w.BreachAlong = 50f;
            w.BreachWidthM = WaterworksDesign.WallBreachWidthM;
            List<WallPiece> body = Of(Lay(w), WallPieceKind.Body);
            Assert.That(body.Where(p => p.X < 50f).Max(p => p.X + p.ScaleZ * 0.5f), Is.EqualTo(44f).Within(1e-3));
            Assert.That(body.Where(p => p.X > 50f).Min(p => p.X - p.ScaleZ * 0.5f), Is.EqualTo(56f).Within(1e-3));
        }

        static WaterCanal Canal(params (float x, float z)[] points)
        {
            var c = new WaterCanal
            {
                Xs = points.Select(p => p.x).ToArray(),
                Zs = points.Select(p => p.z).ToArray(),
                Widths = points.Select(_ => 10f).ToArray(),
                Depths = points.Select(_ => 3f).ToArray(),
                Bank = CanalBank.Walled,
            };
            return c;
        }

        static List<WallPiece> LayCanal(WaterCanal c, Func<float, float, float> ground = null)
        {
            var pieces = new List<WallPiece>();
            WallPieces.LayoutCanal(c, ground ?? Flat, pieces);
            return pieces;
        }

        [Test]
        public void AWalledCanalHasAWallEachSideWithLaddersAndRings()
        {
            WaterCanal c = Canal((0, 0), (100, 0));
            c.Pounds.Add(new CanalPound { Level = 2f, FromAlong = 0f, ToAlong = 100f });
            List<WallPiece> pieces = LayCanal(c);
            List<WallPiece> body = Of(pieces, WallPieceKind.Body);
            Assert.That(body.All(p => p.Model == "canal-wall"));
            // Their middles 0.3 m beyond the water's edge, 5 m out; the north one runs along the line, its land on its left, the south one turned half round.
            List<WallPiece> north = body.Where(p => p.Z > 0f).ToList(), south = body.Where(p => p.Z < 0f).ToList();
            Assert.That(north.Count, Is.EqualTo(100));
            Assert.That(south.Count, Is.EqualTo(100));
            Assert.That(north.All(p => Math.Abs(p.Z - 5.3f) < 1e-3 && Turn(p.Yaw, (float)Math.PI / 2) < 1e-4));
            Assert.That(south.All(p => Math.Abs(p.Z + 5.3f) < 1e-3 && Turn(p.Yaw, -(float)Math.PI / 2) < 1e-4));
            // From below the bed (the level less the depth) to the water and its freeboard.
            Assert.That(body.All(p => Math.Abs(p.Y - (2f - 3f - WallPieces.SinkM)) < 1e-4));
            Assert.That(body.All(p => Math.Abs(p.Y + p.ScaleY - (2f + WaterworksDesign.FreeboardM - WallPieces.UnderCopingM)) < 1e-4));

            // A ladder every 40 m and a ring every 10 m on each bank, not stretched; the coping a piece a metre.
            List<WallPiece> ladders = Of(pieces, WallPieceKind.CopingLadder), rings = Of(pieces, WallPieceKind.CopingRing);
            Assert.That(ladders.Count, Is.EqualTo(2 * 2), "at 20 and 60 m; none within 5 m of an end");
            Assert.That(rings.Count, Is.EqualTo(2 * 10));
            Assert.That(ladders.Concat(rings).All(p => p.ScaleY == 1f && p.Model.StartsWith("canal-wall-coping-")));
            Assert.That(ladders.Where(p => p.Z > 0f).Select(p => (float)Math.Round(p.X - 0.5f)), Is.EqualTo(new[] { 20f, 60f }));
            Assert.That(Of(pieces, WallPieceKind.Coping).Count + ladders.Count + rings.Count, Is.EqualTo(200));
            Assert.That(Of(pieces, WallPieceKind.Pier), Is.Empty);
        }

        [Test]
        public void ACanalWallStepsAtALockAndMitresAtItsBends()
        {
            WaterCanal c = Canal((0, 0), (100, 0), (100, 100));
            c.Pounds.Add(new CanalPound { Level = 2f, FromAlong = 0f, ToAlong = 50f });
            c.Pounds.Add(new CanalPound { Level = 5f, FromAlong = 50f, ToAlong = 200f });
            List<WallPiece> pieces = LayCanal(c);
            List<WallPiece> coping = pieces.Where(p => p.Model.StartsWith("canal-wall-coping")).ToList();
            Assert.That(coping.Where(p => p.X < 49f && p.Z > 0f).All(p => Math.Abs(p.Y - 2.5f) < 1e-4), "the lower pound's water and freeboard");
            Assert.That(coping.Where(p => p.X > 51f && p.X < 90f && p.Z > 0f).All(p => Math.Abs(p.Y - 5.5f) < 1e-4), "the upper pound's");
            // Each bank one strand with no gap or overlap round the corner, the outer one (south and east) the longer.
            List<WallPiece> body = Of(pieces, WallPieceKind.Body);
            List<WallPiece> inner = body.Where(p => p.X < 95f && p.Z > 5f).ToList();
            List<WallPiece> outer = body.Where(p => !inner.Contains(p)).ToList();
            Assert.That(Unmatched(inner), Is.EqualTo(1));
            Assert.That(Unmatched(outer), Is.EqualTo(1));
            Assert.That(outer.Sum(p => p.ScaleZ), Is.GreaterThan(inner.Sum(p => p.ScaleZ)));
        }

        [Test]
        public void AnEarthBankedCanalHasNoWalls()
        {
            WaterCanal c = Canal((0, 0), (100, 0));
            c.Bank = CanalBank.Earth;
            c.Pounds.Add(new CanalPound { Level = 2f, FromAlong = 0f, ToAlong = 100f });
            Assert.That(LayCanal(c), Is.Empty);
        }

        [Test]
        public void EveryModelIsListedWithItsTapers()
        {
            List<string> all = WallPieces.AllModels();
            Assert.That(all.Count, Is.EqualTo(all.Distinct().Count()));
            Assert.That(all.Count, Is.EqualTo(53));
            foreach (string id in all.Where(id => !id.Contains("-taper-")))
            {
                bool tapers = all.Contains(WallPieces.TaperOf(id, true));
                Assert.That(all.Contains(WallPieces.TaperOf(id, false)), Is.EqualTo(tapers), id);
            }

            Assert.That(WallPieces.CanalModels(), Does.Contain("canal-wall-coping-ladder"));
            Assert.That(WallPieces.CanalModels(), Does.Contain("canal-wall-taper-plus"));
            Assert.That(WallPieces.CanalModelOf(WallPieceKind.CopingRing), Is.EqualTo("canal-wall-coping-ring"));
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
