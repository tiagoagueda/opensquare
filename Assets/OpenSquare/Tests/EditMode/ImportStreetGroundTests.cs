using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>The roofs' humps taken out of the ground under imported streets, and the hills left as they are (issue #1319).</summary>
    public class ImportStreetGroundTests
    {
        /// <summary>A roof in a surface model 30 m coarse: up and down again over some 60 m around a place.</summary>
        static double Roof(double x, double at, double height, double reach = 30.0) => height * Math.Max(0.0, 1.0 - Math.Abs(x - at) / reach);

        static OsmStreetPiece Piece(float x0, float z0, float x1, float z1, RoadClass roadClass = RoadClass.Local) => new OsmStreetPiece
        {
            Profile = new OsmStreetProfile { Class = roadClass },
            A = new Vector2(x0, z0), D = new Vector2(x1, z1), Points = new[] { new Vector2(x0, z0), new Vector2(x1, z1) },
        };

        /// <summary>The ground after a batch's cuts, along a line's places: a cut's own height where it has one.</summary>
        static double After(ImportStreetGround made, double x, double z, double raw)
        {
            foreach (ImportStreetGround.Cut cut in made.Cuts)
            {
                for (int i = 1; i < cut.X.Length; i++)
                {
                    double dx = cut.X[i] - cut.X[i - 1], dz = cut.Z[i] - cut.Z[i - 1], l = Math.Sqrt(dx * dx + dz * dz);
                    double along = ((x - cut.X[i - 1]) * dx + (z - cut.Z[i - 1]) * dz) / l, off = Math.Abs((x - cut.X[i - 1]) * dz - (z - cut.Z[i - 1]) * dx) / l;
                    if (along >= -1e-3 && along <= l + 1e-3 && off < 0.1) return cut.Height[i - 1] + (cut.Height[i] - cut.Height[i - 1]) * along / l;
                }
            }

            return raw;
        }

        static ImportStreetGround Make(Func<double, double, double> ground, params OsmStreetPiece[] pieces) => ImportStreetGround.Make(pieces, ground, (x, z) => null);

        [TestCase(0.0)]
        [TestCase(0.13)]
        [TestCase(0.25)]
        public void RoofsGoAndTheSlopeStays(double slope)
        {
            double Hill(double x) => 20.0 + slope * x;
            double Ground(double x, double z) => Hill(x) + Roof(x, 90.0, 12.0) + Roof(x, 210.0, 7.0);
            ImportStreetGround made = Make(Ground, Piece(0f, 0f, 300f, 0f));
            Assert.That(made.Cuts, Is.Not.Empty);
            for (int x = 0; x <= 300; x += 4) Assert.That(After(made, x, 0, Ground(x, 0)), Is.EqualTo(Hill(x)).Within(1.0), $"at {x} m");
        }

        [TestCase("steady 25 %")]
        [TestCase("a sharp top")]
        [TestCase("a rounded top")]
        [TestCase("a valley")]
        [TestCase("a step")]
        [TestCase("steeper and steeper")]
        public void RealHillsStay(string hill)
        {
            double Ground(double x, double z) => hill switch
            {
                "steady 25 %" => 0.25 * x,
                "a sharp top" => 40.0 - 0.2 * Math.Abs(x - 150.0),
                "a rounded top" => 40.0 - Math.Min(0.18 * Math.Abs(x - 150.0) - 2.7, (x - 150.0) * (x - 150.0) * 0.003) - 3.0,
                "a valley" => 0.2 * Math.Abs(x - 150.0),
                "a step" => Math.Max(0.0, Math.Min(12.0, (x - 120.0) * 0.25)),
                _ => x * x / 1000.0,
            };
            Assert.That(Make(Ground, Piece(0f, 0f, 300f, 0f)).Cuts, Is.Empty);
        }

        [Test]
        public void ARoofOverTheJointOfTwoPiecesGoesWhicheverBatchTheyComeIn()
        {
            double Ground(double x, double z) => 10.0 + 0.1 * x + Roof(x, 100.0, 10.0);
            OsmStreetPiece a = Piece(0f, 0f, 100f, 0f), b = Piece(100f, 0f, 200f, 0f);
            a.After = new[] { b.A, b.D };
            b.Before = new[] { a.D, a.A };
            foreach (OsmStreetPiece[] batch in new[] { new[] { a, b }, new[] { a }, new[] { b } })
            {
                ImportStreetGround made = Make(Ground, batch);
                Assert.That(After(made, 100.0, 0.0, Ground(100.0, 0.0)), Is.EqualTo(20.0).Within(0.6));
            }
        }

        [Test]
        public void ASideStreetComesDownToTheJunction()
        {
            // The house stands at the corner: over the main street and the side street's end.
            double Ground(double x, double z) => 10.0 + Roof(Math.Sqrt((x - 100.0) * (x - 100.0) + z * z), 0.0, 9.0);
            OsmStreetPiece a = Piece(0f, 0f, 100f, 0f), b = Piece(100f, 0f, 200f, 0f), side = Piece(100f, 0f, 100f, 120f);
            a.After = new[] { b.A, b.D };
            b.Before = new[] { a.D, a.A };
            ImportStreetGround made = Make(Ground, a, b, side);
            for (int z = 0; z <= 120; z += 4) Assert.That(After(made, 100.0, z, Ground(100.0, z)), Is.EqualTo(10.0).Within(0.6), $"{z} m up the side street");
        }

        [Test]
        public void ADeadEndAndAnotherNetworksNodeKeepTheirHeights()
        {
            // Up to a street's end: a hill or a house, there is no telling.
            double End(double x, double z) => 10.0 + Math.Max(0.0, (x - 60.0) * 0.4);
            Assert.That(Make(End, Piece(0f, 0f, 100f, 0f)).Cuts, Is.Empty);

            // A bridge starts on the hump: its end is the height plan's, and the street still meets it there.
            double Ground(double x, double z) => 10.0 + Roof(x, 100.0, 8.0);
            OsmStreetPiece a = Piece(0f, 0f, 100f, 0f), b = Piece(100f, 0f, 200f, 0f), bridge = Piece(100f, 0f, 100f, 80f);
            bridge.Bridge = true;
            a.After = new[] { b.A, b.D };
            b.Before = new[] { a.D, a.A };
            ImportStreetGround made = Make(Ground, a, b, bridge);
            Assert.That(After(made, 100.0, 0.0, Ground(100.0, 0.0)), Is.EqualTo(18.0).Within(0.3));
        }

        [Test]
        public void ANodeAlreadyBuiltKeepsItsHeight()
        {
            double Ground(double x, double z) => 10.0 + Roof(x, 100.0, 8.0);
            OsmStreetPiece b = Piece(100f, 0f, 200f, 0f);
            ImportStreetGround made = ImportStreetGround.Make(new[] { b }, Ground, (x, z) => x < 101.0 ? 10.5 : (double?)null);
            Assert.That(After(made, 100.0, 0.0, 18.0), Is.EqualTo(10.5).Within(1e-3));
            Assert.That(After(made, 112.0, 0.0, Ground(112.0, 0.0)), Is.EqualTo(10.4).Within(0.5));
        }

        [Test]
        public void ANodeBuiltOnAViaductLeavesTheGroundUnderTheStreetUpToIt()
        {
            // A slip road on the ground up to a viaduct's end (#1350), which the import marks NaN: the ground under it
            // is not graded up to the viaduct; the import builds the link up to it as steep as it may, or over its limit.
            double Ground(double x, double z) => 0.0;
            OsmStreetPiece link = Piece(0f, 0f, 0f, 140f);
            ImportStreetGround made = ImportStreetGround.Make(new[] { link }, Ground, (x, z) => z < 1.0 ? double.NaN : (double?)null);
            Assert.That(made.Cuts, Is.Empty);
        }

        [Test]
        public void OnlyOrdinaryStreetsAreCleaned()
        {
            double Ground(double x, double z) => 10.0 + Roof(x, 100.0, 12.0);
            foreach (RoadClass other in new[] { RoadClass.Motorway, RoadClass.Trunk, RoadClass.Footway })
            {
                Assert.That(Make(Ground, Piece(0f, 0f, 200f, 0f, other)).Cuts, Is.Empty, other.ToString());
            }

            OsmStreetPiece bridge = Piece(0f, 0f, 200f, 0f);
            bridge.Bridge = true;
            Assert.That(Make(Ground, bridge).Cuts, Is.Empty);
            Assert.That(Make(Ground, Piece(0f, 0f, 200f, 0f, RoadClass.Arterial)).Cuts.Count, Is.EqualTo(1));
        }
    }
}
