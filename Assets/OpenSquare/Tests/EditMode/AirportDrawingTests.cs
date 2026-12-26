using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>How an airport is drawn (issue #1703): its taxiways as one pavement, its car parks, and the wild trees kept off its ground.</summary>
    public class AirportDrawingTests
    {
        static readonly string[] s_Presets = AirportPresets.All.Select(p => p.Id).ToArray();

        static Airport Preset(string id, float heading = 37f, int side = 1)
        {
            AirportPreset p = AirportPresets.Find(id);
            var rw = new AirportRunway(500f, -300f, heading, AirportPresets.ClampRunway(p, 0), 45f, 20f, 24f);
            return new Airport { TypeId = p.TypeId, Runway = rw, Side = side, Plan = AirportPresets.Build(p, rw, side) };
        }

        /// <summary>An airport of a runway and the taxiways given, in metres along the runway and across from it.</summary>
        static AirportLayout Field(params (float along, float across)[][] taxiways)
        {
            var rw = new AirportRunway(0f, 0f, 90f, 2_400f, 45f, 10f, 10f);   // along is east, across is south
            var plan = new AirportPlan();
            var r = new AirportPart { Kind = AirportPartKind.Runway, Letter = CodeLetter.C };
            r.Points.Add((-1_200f, 0f));
            r.Points.Add((1_200f, 0f));
            plan.Add(r);
            foreach ((float along, float across)[] line in taxiways)
            {
                var t = new AirportPart { Kind = AirportPartKind.Taxiway, Letter = CodeLetter.C };
                foreach ((float along, float across) in line) t.Points.Add((along, -across));
                plan.Add(t);
            }

            return new AirportLayout(Airports.Type("airport.regional"), rw, plan);
        }

        static double Distance((double x, double z) p, (float x, float z) a, (float x, float z) b, out double t)
        {
            double dx = b.x - a.x, dz = b.z - a.z;
            t = ((p.x - a.x) * dx + (p.z - a.z) * dz) / (dx * dx + dz * dz);
            double u = Math.Max(0, Math.Min(1, t)), cx = a.x + dx * u - p.x, cz = a.z + dz * u - p.z;
            return Math.Sqrt(cx * cx + cz * cz);
        }

        // ---------------------------------------------------------------- the taxiways

        [Test]
        public void EdgeLinesStopWhereAnotherTaxiwayOrARunwayBegins([ValueSource(nameof(s_Presets))] string id)
        {
            AirportLayout layout = Preset(id).WholeLayout;
            TaxiwayPaving paving = TaxiwayPaving.Of(layout);
            Assert.That(paving.EdgeLines, Is.Not.Empty);
            var lines = TaxiwayPaving.Lines(layout).ToList();
            foreach (TaxiwayPaving.Stroke s in paving.EdgeLines)
            {
                for (int k = 1; k < 8; k++)
                {
                    (double x, double z) p = (s.X0 + (s.X1 - s.X0) * k / 8, s.Z0 + (s.Z1 - s.Z0) * k / 8);
                    foreach (var line in lines)
                    {
                        for (int i = 0; i + 1 < line.points.Count; i++)
                        {
                            double d = Distance(p, line.points[i], line.points[i + 1], out double t);
                            if (t > 0 && t < 1) Assert.That(d, Is.GreaterThan(line.width * 0.5 - TaxiwayPaving.SecondEdgeLineM - 0.02), $"an edge line across a taxiway at {p}");
                        }
                    }

                    foreach (LaidRunway r in layout.Runways)
                    {
                        r.Geometry.ToLocal((float)p.x, (float)p.z, out float along, out float right);
                        float half = AirportPartCatalog.PavedWidthOf(r.Part, AerodromeCode.NumberOfLength(r.Geometry.LengthM)) * 0.375f;
                        Assert.That(Math.Abs(along) > r.Geometry.LengthM * 0.5f - 0.01f || Math.Abs(right) > half - 0.01f, Is.True, $"an edge line on a runway at {p}");
                    }
                }
            }
        }

        [Test]
        public void ShouldersNeverLieOnAsphaltAndCentreLinesAlwaysDo([ValueSource(nameof(s_Presets))] string id)
        {
            TaxiwayPaving paving = TaxiwayPaving.Of(Preset(id, 200f, -1).WholeLayout);
            foreach (TaxiwayPaving.Piece piece in paving.Pieces)
            {
                Assert.That(piece.Points.Length, Is.GreaterThanOrEqualTo(3));
                (double x, double z) middle = (piece.Points.Average(p => p.x), piece.Points.Average(p => p.z));
                bool on = paving.OnAsphalt(middle.x, middle.z);
                if (piece.Kind == PavingKind.Shoulder) Assert.That(on, Is.False, $"a shoulder on asphalt at {middle}");
                else Assert.That(on, Is.True, $"{piece.Kind} off the asphalt at {middle}");
            }

            foreach ((double x, double z) in paving.Lights) Assert.That(paving.OnAsphalt(x, z), Is.False, "an edge light on asphalt");
        }

        [Test]
        public void ATaxiwayMeetingAnotherOpensItsEdgeAndTurnsBothWays()
        {
            AirportLayout layout = Field(new[] { (-500f, 200f), (500f, 200f) }, new[] { (0f, 200f), (0f, 500f) });
            TaxiwayPaving paving = TaxiwayPaving.Of(layout);
            float half = AirportPartCatalog.WidthOf(layout.Plan.Of(AirportPartKind.Taxiway).First()) * 0.5f;

            // Along the far edge the double line runs whole; on the near one it opens for the side taxiway and its two curves (30 m).
            double Painted(double across) => paving.EdgeLines.Where(s => Math.Abs(s.Z0 + across) < 0.01 && Math.Abs(s.Z1 + across) < 0.01).Sum(s => s.Length);
            Assert.That(Painted(200 - half + 0.3), Is.EqualTo(1_000).Within(0.5));
            Assert.That(Painted(200 + half - 0.3), Is.EqualTo(1_000 - 60).Within(1.5));

            // The centre lines: 1 000 m through, the side one from 30 m out, two quarter circles of 30 m.
            Assert.That(paving.CentreLines.Sum(s => s.Length), Is.EqualTo(1_000 + 270 + 2 * Math.PI * 15).Within(1));

            // The corner inside each curve is paved, the grass beyond it is not.
            Assert.That(paving.OnAsphalt(half + 3, -(200 + half + 3)), Is.True);
            Assert.That(paving.OnAsphalt(30, -230), Is.False);
        }

        [Test]
        public void EachStretchOfACentreLineIsPaintedOnce()
        {
            // A rapid exit onto a parallel taxiway, as the ready-made airports have it.
            var rw = new AirportRunway(0f, 0f, 90f, 2_400f, 45f, 10f, 10f);
            (float along, float across)[] exit = TaxiNetwork.RapidExit(rw, (-100f, 0f), (900f, -160f)).Select(q => (q.x, -q.z)).ToArray();
            TaxiwayPaving paving = TaxiwayPaving.Of(Field(new[] { (-900f, 160f), (900f, 160f) }, exit));
            float end = exit[exit.Length - 1].along;
            IReadOnlyList<TaxiwayPaving.Stroke> lines = paving.CentreLines;

            int On(double x, double across) => lines.Count(s => Math.Min(s.X0, s.X1) < x && Math.Max(s.X0, s.X1) > x &&
                Math.Abs(s.Z0 + (s.Z1 - s.Z0) * (x - s.X0) / (s.X1 - s.X0) + across) < 0.05);
            foreach (double x in new[] { -800, end - 200.0, end - 100.0, end - 1.0, end + 1.0, end + 100.0 }) Assert.That(On(x, 160), Is.EqualTo(1), $"along the taxiway at {x}");

            // Two turns: 30 degrees on, and back the way it came.
            double through = 1_800, straight = exit.Zip(exit.Skip(1), (a, b) => Math.Sqrt((a.along - b.along) * (a.along - b.along) + (a.across - b.across) * (a.across - b.across))).Sum();
            Assert.That(lines.Sum(s => s.Length), Is.GreaterThan(through + straight).And.LessThan(through + straight + 120));
            Assert.That(paving.EdgeLines.Count, Is.LessThan(120), "no scraps of line");
        }

        [Test]
        public void ABendIsRoundOutsideAndPaintedInOneCurve()
        {
            TaxiwayPaving paving = TaxiwayPaving.Of(Field(new[] { (-500f, 200f), (0f, 200f), (0f, 600f) }));
            Assert.That(paving.CentreLines.Sum(s => s.Length), Is.EqualTo(470 + 370 + Math.PI * 15).Within(0.5));
            Assert.That(paving.OnAsphalt(4, -196), Is.True, "the outside of the corner is filled");
            Assert.That(paving.OnAsphalt(7, -193), Is.False, "and round");
        }

        [Test]
        public void AnOldAirportsTaxiwaysArePavedToo()
        {
            foreach (AirportType type in Airports.Types)
            {
                var layout = new AirportLayout(type, new AirportRunway(0f, 0f, 10f, 1_800f, 45f, 5f, 5f), 1);
                TaxiwayPaving paving = TaxiwayPaving.Of(layout);
                (float x, float z) = layout.Point(0f, layout.TaxiwayAcross);
                Assert.That(paving.OnAsphalt(x, z), Is.True);
                (x, z) = layout.Point(layout.LinkAlongA, layout.TaxiwayAcross * 0.5f);
                Assert.That(paving.OnAsphalt(x, z), Is.True);
                Assert.That(paving.RunwayHeight(0, 0, out float height), Is.True);
                Assert.That(height, Is.EqualTo(5f).Within(0.01f));
            }
        }

        [Test]
        public void ATaxiwayNotBuiltYetLeavesNoJunction()
        {
            AirportLayout layout = Field(new[] { (-500f, 200f), (500f, 200f) }, new[] { (0f, 200f), (0f, 500f) });
            int side = layout.Plan.Of(AirportPartKind.Taxiway).Last().Id;
            TaxiwayPaving paving = TaxiwayPaving.Of(layout, p => p.Id != side);
            Assert.That(paving.CentreLines.Count, Is.EqualTo(1));
            Assert.That(paving.EdgeLines.Count, Is.EqualTo(4));
        }

        // ---------------------------------------------------------------- the car parks

        static AirportCarPark Park(int spaces, int levels, float w = 0f, float d = 0f) =>
            new AirportCarPark(new AirportPart { Kind = AirportPartKind.CarPark, Count = spaces, Value = levels, SizeX = w, SizeZ = d });

        [Test]
        public void ACarParkFillsItsOwnGroundAndLevels()
        {
            foreach ((int spaces, int levels, float w, float d) in new[] { (1, 1, 0f, 0f), (400, 1, 0f, 0f), (1_000, 1, 0f, 0f), (1_500, 3, 0f, 0f), (3_000, 5, 0f, 0f), (300, 1, 40f, 120f), (900, 8, 30f, 70f), (20, 1, 6f, 5f) })
            {
                var part = new AirportPart { Kind = AirportPartKind.CarPark, Count = spaces, Value = levels, SizeX = w, SizeZ = d };
                AirportCarPark park = new AirportCarPark(part);
                (float sx, float sz) = AirportPartCatalog.Size(part);
                string what = $"{spaces} spaces on {levels}, {sx} x {sz}";
                Assert.That(park.Levels, Is.EqualTo(levels), what);
                foreach (CarParkBlock b in park.Blocks)
                {
                    double yaw = b.YawDeg * Math.PI / 180, tilt = b.RiseDeg * Math.PI / 180, deep = b.Depth * Math.Cos(tilt) + b.High * Math.Sin(tilt);
                    double hx = (b.Width * Math.Abs(Math.Cos(yaw)) + deep * Math.Abs(Math.Sin(yaw))) * 0.5, hz = (b.Width * Math.Abs(Math.Sin(yaw)) + deep * Math.Abs(Math.Cos(yaw))) * 0.5;
                    Assert.That(Math.Abs(b.Across) + hx, Is.LessThanOrEqualTo(sx * 0.5 + 0.01), $"{what}: {b.Kind}");
                    Assert.That(Math.Abs(b.Ahead) + hz, Is.LessThanOrEqualTo(sz * 0.5 + 0.01), $"{what}: {b.Kind}");
                    // The height it was allowed to be built to.
                    if (levels > 1) Assert.That(b.Up + b.High * 0.5f, Is.LessThanOrEqualTo(AirportTerminals.HeightOf(part) + 0.01f), $"{what}: {b.Kind}");
                }

                foreach (CarParkBay b in park.Bays)
                {
                    Assert.That(Math.Abs(b.Across), Is.LessThan(sx * 0.5f - 1f), what);
                    Assert.That(Math.Abs(b.Ahead), Is.LessThan(sz * 0.5f - 1f), what);
                    Assert.That(b.Rank, Is.InRange(0f, 1f));
                }

                if (levels > 1) Assert.That(park.Bays.Max(b => b.Up), Is.EqualTo((levels - 1) * AirportCarPark.LevelM), what);
            }
        }

        [Test]
        public void ASurfaceCarParkHasAboutTheBaysItIsSoldWith()
        {
            foreach (int spaces in new[] { 100, 400, 1_000 }) Assert.That(Park(spaces, 1).Bays.Count, Is.InRange(spaces * 0.6, spaces * 1.3), $"{spaces} spaces");
            // No two cars in one place.
            List<CarParkBay> bays = Park(400, 1, 60f, 160f).Bays.ToList();
            for (int i = 0; i < bays.Count; i++)
            {
                for (int k = i + 1; k < bays.Count; k++) Assert.That(Math.Abs(bays[i].Across - bays[k].Across) + Math.Abs(bays[i].Ahead - bays[k].Ahead), Is.GreaterThan(2.4f));
            }
        }

        [Test]
        public void CarParksFillWithTheStands()
        {
            Airport a = Preset("low-cost");
            Assert.That(AirportCarPark.Taken(a, 0f), Is.Zero);
            float half = AirportCarPark.Taken(a, 0.5f), full = AirportCarPark.Taken(a, 1f);
            Assert.That(half, Is.GreaterThan(0f));
            Assert.That(full, Is.GreaterThanOrEqualTo(half).And.LessThanOrEqualTo(1f));
        }

        // ---------------------------------------------------------------- the trees

        [Test]
        public void NoTreeStandsOnAnAirport([ValueSource(nameof(s_Presets))] string id)
        {
            foreach (int side in new[] { 1, -1 })
            {
                Airport a = Preset(id, 115f, side);
                var clear = new GroundClearing();
                AirportClearing.Add(a, clear);
                AirportLayout layout = a.WholeLayout;
                foreach (AirportPiece p in layout.Pieces) Assert.That(clear.Covers(p.X, p.Z), Is.True, $"{p.Kind} at {p.X}, {p.Z}");
                foreach (TaxiwayPaving.Piece piece in TaxiwayPaving.Of(layout).Pieces)
                {
                    foreach ((double x, double z) in piece.Points) Assert.That(clear.Covers((float)x, (float)z), Is.True, $"{piece.Kind} at {x}, {z}");
                }

                foreach (AirportPart p in a.Plan.Parts)
                {
                    if (p.Kind != AirportPartKind.CarPark && !AirportTerminals.IsTerminalBuilding(p.Kind) && p.Kind != AirportPartKind.Stand && p.Kind != AirportPartKind.Hangar) continue;
                    (float w, float d) = p.Kind == AirportPartKind.Stand ? AirportPartCatalog.StandSize(p) : AirportPartCatalog.Size(p);
                    foreach (int sx in new[] { -1, 1 })
                    {
                        foreach (int sz in new[] { -1, 1 })
                        {
                            (float x, float z) = AirportTerminals.World(p, sx * w * 0.5f, sz * d * 0.5f);
                            Assert.That(clear.Covers(x, z), Is.True, $"a corner of a {p.Kind}");
                        }
                    }
                }

                // The strip, and open land well away from everything.
                (float ex, float ez) = layout.Point(a.Runway.LengthM * 0.5f + 25f, -25f);
                Assert.That(clear.Covers(ex, ez), Is.True, "beyond the runway's end, in its strip");
                (ex, ez) = layout.Point(0f, -600f);
                Assert.That(clear.Covers(ex, ez), Is.False, "the woods across the runway stay");
            }
        }

        [Test]
        public void AnOldAirportsGroundIsClearedToo()
        {
            foreach (AirportType type in Airports.Types)
            {
                var a = new Airport { TypeId = type.Id, Runway = new AirportRunway(0f, 0f, 60f, 1_800f, 45f, 5f, 5f), Side = -1 };
                var clear = new GroundClearing();
                AirportClearing.Add(a, clear);
                foreach (AirportPiece p in a.WholeLayout.Pieces) Assert.That(clear.Covers(p.X, p.Z), Is.True, $"{type.Id}: {p.Kind}");
            }
        }
    }
}
