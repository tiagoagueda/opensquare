using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Tests.JunctionFixtures;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests.HeightFixtures
{
    /// <summary>
    /// The room between the streets of real junctions that cross on two levels (issues #1205, #1206), as the whole import's height plan
    /// leaves it: too little of it and the upper street was refused, which cut the network (Almada), or lay in the lower one's lanes
    /// (Buraca, Lumiar). On every height clip and every junction clip with a ground beside it.
    /// </summary>
    [TestFixture]
    public class TwoLevelRoomTests
    {
        const string Almada = "sunk-links-roundabout-almada", Lumiar = "viaduct-turns-eixo-ns-lumiar", Sacavem = "landmark-deck-end-a1-sacavem";

        static IEnumerable<string> Clips() =>
            Directory.GetFiles(ImportedJunction.Folder, "*.ground").Concat(Directory.GetFiles(HeightFixture.Folder, "*.ground")).Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.Ordinal);

        static HeightFixture Planned(string name)
        {
            var fixture = new HeightFixture(name, File.Exists(Path.Combine(HeightFixture.Folder, name + ".ground")) ? HeightFixture.Folder : ImportedJunction.Folder);
            fixture.Rules.Clearance = piece => RoadEngineering.MinClearance(piece.Profile.Class);
            ImportHeightPlan.PlanWhole(fixture.Streets.Pieces, fixture.Rules);
            return fixture;
        }

        static double Along(OsmStreetPiece p, NVector2 at)
        {
            double best = double.MaxValue, along = 0;
            for (int i = 0; i <= 200; i++)
            {
                double d = NVector2.Distance(OsmStreetNetwork.Bezier(p.A, p.B, p.C, p.D, i / 200f), at);
                if (d >= best) continue;
                best = d;
                along = i / 200.0;
            }

            return along;
        }

        /// <summary>A planned piece's height at a place on it.</summary>
        static double Height(HeightFixture fixture, OsmStreetPiece p, NVector2 at)
        {
            double t = Along(p, at);
            if (p.Heights == null) return fixture.Ground(at.X, at.Y);
            if (p.Bridge || p.Lifted) t = (p.StartAlong + (p.EndAlong - p.StartAlong) * t) / Math.Max(0.01, p.EdgeLength);
            double u = t * (p.Heights.Length - 1);
            int k = Math.Min(p.Heights.Length - 2, (int)u);
            return p.Heights[k] + (p.Heights[k + 1] - p.Heights[k]) * (u - k);
        }

        [TestCaseSource(nameof(Clips))]
        public void StreetsOnTwoLevelsHaveRoomForWhatIsUnder(string name)
        {
            HeightFixture fixture = Planned(name);
            List<OsmStreetPiece> pieces = fixture.Streets.Pieces;
            var little = new List<string>();
            foreach (OsmStreetPiece upper in pieces)
            {
                foreach (OsmStreetPass pass in upper.Passes ?? Array.Empty<OsmStreetPass>())
                {
                    if (!pass.Over || pass.OtherSunk < 0f) continue;   // a sunk street's roof, or the deck built over its cutting: ACuttingUnderARoadIsLeftOpen
                    OsmStreetPiece lower = pieces.FirstOrDefault(q => q != upper && q.Passes != null &&
                        q.Passes.Any(c => !c.Over && NVector2.Distance(c.At, pass.At) < 0.01f && Math.Abs(NVector2.Dot(c.Along, pass.Other)) > 0.99f));
                    if (lower == null) continue;
                    double room = Height(fixture, upper, pass.At) - Height(fixture, lower, pass.At);
                    double need = RoadEngineering.MinClearance(lower.Profile.Class) + RoadEngineering.DeckDepth;
                    if (room < need - 0.05) little.Add($"{upper.WayId} over {lower.WayId} at {pass.At.X:0},{pass.At.Y:0}: {room:0.0} m");
                }
            }

            Assert.That(little, Is.Empty);
        }

        /// <summary>Almada: the ground roundabout and the exit to it pass over two slip roads in short tunnels, built as open cuttings. The beds filled them up.</summary>
        [Test]
        public void ACuttingUnderARoadIsLeftOpen()
        {
            HeightFixture fixture = Planned(Almada);
            int cuttings = 0;
            foreach (OsmStreetPiece piece in fixture.Streets.Pieces)
            {
                // As RoadNetworkEditor.NoteCuttings has it once the slip roads are built.
                for (int i = 0; i < (piece.Passes?.Length ?? 0); i++)
                {
                    if (piece.Passes[i].Over && piece.Passes[i].OtherSunk < 0f) piece.Passes[i].OtherSunk = ImportPasses.Cutting;
                }

                List<OsmStreetPass> cuts = (piece.Passes ?? Array.Empty<OsmStreetPass>()).Where(p => ImportPasses.OverOpenCut(p)).ToList();
                var bed = new ImportHeightPlan.Bed { Piece = piece, X = new double[21], Z = new double[21], Height = new double[21] };
                for (int k = 0; k <= 20; k++)
                {
                    NVector2 at = OsmStreetNetwork.Bezier(piece.A, piece.B, piece.C, piece.D, k / 20f);
                    bed.X[k] = at.X;
                    bed.Z[k] = at.Y;
                }

                List<ImportHeightPlan.Bed> parts = ImportHeightPlan.WithoutCuts(bed);
                if (cuts.Count == 0)
                {
                    Assert.That(parts.Single(), Is.SameAs(bed));
                    continue;
                }

                cuttings += cuts.Count;
                foreach (OsmStreetPass cut in cuts)
                {
                    foreach (ImportHeightPlan.Bed part in parts)
                    {
                        for (int k = 0; k < part.Count; k++)
                        {
                            Assert.That(NVector2.Distance(new NVector2((float)part.X[k], (float)part.Z[k]), cut.At), Is.GreaterThan(cut.OtherHalfWidth), "a bed over the lanes in the cutting");
                        }
                    }
                }
            }

            Assert.That(cuttings, Is.GreaterThanOrEqualTo(4));
            foreach (long way in new[] { 438727666L, 683822124L })
            {
                Assert.That(fixture.Streets.Pieces.Where(p => p.WayId == way && p.Passes != null).SelectMany(p => p.Passes).Any(p => ImportPasses.OverOpenCut(p)), Is.True, way + " passes over a cutting");
            }
        }

        /// <summary>
        /// Almada: the slip roads' tunnels under the roundabout were sunk a level at their ends and were less than a tunnel's depth under the
        /// ring between them, where they were built as a cutting with portals in the ring road.
        /// </summary>
        [Test]
        public void ATunnelUnderARoundaboutIsInTheTunnelAllTheWay()
        {
            const double least = 7.5, depth = least + 0.5;
            HeightFixture fixture = Planned(Almada);
            List<OsmStreetPiece> tunnels = fixture.Streets.Pieces.Where(p => p.Tunnel).ToList();
            double Cover(OsmStreetPiece p, double along)
            {
                NVector2 at = OsmStreetNetwork.Bezier(p.A, p.B, p.C, p.D, (float)((along - p.StartAlong) / (p.EndAlong - p.StartAlong)));
                double a = fixture.Ground(p.EdgeStart.X, p.EdgeStart.Y) - depth - p.SinkStart, b = fixture.Ground(p.EdgeEnd.X, p.EdgeEnd.Y) - depth - p.SinkEnd;
                return fixture.Ground(at.X, at.Y) - (a + (b - a) * along / p.EdgeLength);
            }

            double Least() => tunnels.Min(p => Enumerable.Range(0, 21).Select(k => p.StartAlong + (p.EndAlong - p.StartAlong) * k / 20.0)
                .Where(d => d > 4 && d < p.EdgeLength - 4).Min(d => Cover(p, d)));

            Assert.That(tunnels, Has.Count.EqualTo(4));
            Assert.That(Least(), Is.LessThan(least), "by their levels alone");
            ImportSinks.Set(fixture.Streets.Pieces, fixture.Ground, _ => depth, _ => least);
            Assert.That(Least(), Is.GreaterThan(least));
            Assert.That(tunnels.Max(p => Math.Max(p.SinkStart, p.SinkEnd)), Is.LessThanOrEqualTo(ImportSinks.MostDeeper + ImportSinks.Spare));
            TestContext.WriteLine("deeper by " + string.Join(" ", tunnels.Select(p => $"{p.WayId}:{p.SinkStart:0.0}/{p.SinkEnd:0.0}")));
            Assert.That(fixture.Streets.Pieces.Where(p => !p.Tunnel).All(p => p.SinkStart == 0f && p.SinkEnd == 0f), Is.True);
        }

        /// <summary>Lumiar: the road under a viaduct that also climbs to it rose with it, 15 m over its ground, and the viaduct rose to clear it.</summary>
        [Test]
        public void ARoadThatTurnsBackUnderItsOwnViaductStaysOnItsGround()
        {
            HeightFixture fixture = Planned(Lumiar);
            OsmStreetPiece deck = fixture.Streets.Pieces.Single(p => p.WayId == 174189928);
            OsmStreetPass pass = deck.Passes.Single(p => p.Over);
            OsmStreetPiece under = fixture.Streets.Pieces.Where(p => p.WayId == 115227260).OrderBy(p => NVector2.Distance(OsmStreetNetwork.Bezier(p.A, p.B, p.C, p.D, (float)Along(p, pass.At)), pass.At)).First();
            double ground = fixture.Ground(pass.At.X, pass.At.Y);
            // Moved out from the carriageway beside it (#1205), it passes nearer the viaduct's end, and is dug in a little to clear it.
            Assert.That(Height(fixture, under, pass.At), Is.EqualTo(ground).Within(3.0));
            Assert.That(Height(fixture, deck, pass.At), Is.LessThan(ground + 8.5));
        }

        // ---------------------------------------------------------------- the streets at a landmark's deck (Sacavem)

        static readonly DeckEnd s_End = new DeckEnd(0, true, DeckNetwork.Road, 0.3, 40, -0.4, -0.9932, -0.116, 0);

        static HeightFixture AtTheDeck()
        {
            var fixture = new HeightFixture(Sacavem, ImportedJunction.Folder);
            var line = new DeckEnds.Line { Network = DeckNetwork.Road, Reach = 21 };
            line.Points.Add((0.3, 40, -0.4));
            line.Points.Add((480, 41, 56));
            OsmDeckJoins.Mark(fixture.Streets.Pieces, new[] { line }, new List<DeckEnd> { s_End }, _ => DeckNetwork.Road, fixture.Ground);
            return fixture;
        }

        static bool OnTheEnd(NVector2 p) => NVector2.Distance(p, new NVector2((float)s_End.X, (float)s_End.Z)) < 0.1f;

        /// <summary>The trunk road 10 m under the deck's end was joined to it by distance alone, with whatever else ended within 30 m.</summary>
        [Test]
        public void OnlyWhatOsmJoinsToTheBridgeIsJoinedToALandmarksDeck()
        {
            HeightFixture fixture = AtTheDeck();
            List<OsmStreetPiece> pieces = fixture.Streets.Pieces;
            long[] joined = pieces.Where(p => !p.OnDeck && (OnTheEnd(p.A) || OnTheEnd(p.D))).Select(p => p.WayId).Distinct().OrderBy(id => id).ToArray();
            Assert.That(joined, Is.EqualTo(new long[] { 4319262, 22935272, 22935457, 344100529, 405372526 }));
            foreach (OsmStreetPiece p in pieces.Where(p => p.WayId == 95119678 || p.WayId == 22935166))
            {
                Assert.That(p.OnDeck, Is.False);
                Assert.That(OnTheEnd(p.A) || OnTheEnd(p.D), Is.False, p.WayId + " passes under the deck");
                if (NVector2.Distance(p.A, default) < DeckEnds.ImportRadius) Assert.That(p.StartOffDecks, Is.True, p.WayId + " is left where it starts");
                if (NVector2.Distance(p.D, default) < DeckEnds.ImportRadius) Assert.That(p.EndOffDecks, Is.True, p.WayId + " is left where it ends");
            }

            Assert.That(pieces.Where(p => p.WayId == 8136818).All(p => p.OnDeck), Is.True, "the bridge in the map is the landmark's");
        }

        [Test]
        public void TheRoadsToALandmarksDeckClimbToItWithinTheirGrade()
        {
            HeightFixture fixture = AtTheDeck();
            fixture.Rules.Existing = (x, z) => OnTheEnd(new NVector2((float)x, (float)z)) ? s_End.Y : (double?)null;
            ImportHeightPlan.PlanWhole(fixture.Streets.Pieces, fixture.Rules);
            int climbing = 0;
            foreach (OsmStreetPiece p in fixture.Streets.Pieces)
            {
                if (p.OnDeck || p.Heights == null || (!OnTheEnd(p.A) && !OnTheEnd(p.D))) continue;
                climbing++;
                float[] h = p.Heights;
                Assert.That(OnTheEnd(p.A) ? h[0] : h[h.Length - 1], Is.EqualTo(s_End.Y).Within(0.01), p.WayId + " meets the deck");
                double step = (p.EndAlong - p.StartAlong) / (h.Length - 1);
                for (int k = 1; k < h.Length; k++)
                {
                    Assert.That(Math.Abs(h[k] - h[k - 1]) / step, Is.LessThan(0.12), $"{p.WayId} climbs to the deck evenly, step {k} of {string.Join(" ", h)}");
                }
            }

            Assert.That(climbing, Is.EqualTo(5));
        }
    }
}
