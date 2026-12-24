using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// A kind of light aircraft that uses a runway (issue #1430): a vehicle
    /// asset with mode "air" and role "aircraft", slower than the airliners
    /// (<see cref="AircraftType.FixedWingKmh"/>), whose
    /// <c>[vehicle_aircraft]</c> table gives a code letter A or B and a
    /// take-off field length. A helicopter, balloon or airship gives no field
    /// length and a floatplane needs water, so none of them is one. Its
    /// speeds follow from its approach speed.
    /// </summary>
    public sealed class LightAircraftType
    {
        /// <summary>The aircraft as an airport checks it: size, field length, noise, fuel (<see cref="AircraftType.Design"/>).</summary>
        public readonly AircraftType Airframe;

        /// <summary>Speeds, m/s: over the threshold, lifting off, in the circuit and on a private flight.</summary>
        public readonly double ApproachSpeed, RotationSpeed, CircuitSpeed, CruiseSpeed;

        /// <summary>Fuel burnt in the air, litres an hour.</summary>
        public readonly double LitresPerHour;

        public uint Key => Airframe.Key;
        public string FullId => Airframe.FullId;

        /// <summary>Whether it burns avgas (a piston engine).</summary>
        public bool Avgas => Airframe.Design.Avgas;

        public LightAircraftType(AircraftType airframe, bool avgas)
        {
            Airframe = airframe ?? throw new ArgumentNullException(nameof(airframe));
            AircraftDesign d = airframe.Design;
            d.Avgas = avgas;
            ApproachSpeed = Math.Max(15, Math.Min(60, d.ApproachKt * 1852 / 3600));
            RotationSpeed = 0.85 * ApproachSpeed;
            CruiseSpeed = Math.Max(ApproachSpeed, 0.85 * airframe.TopSpeed);
            CircuitSpeed = Math.Max(ApproachSpeed, Math.Min(CruiseSpeed, 1.35 * ApproachSpeed));
            LitresPerHour = d.FuelLitresPerKm * CruiseSpeed * 3.6;
        }

        /// <summary>The take-off run from standing to lift-off, metres.</summary>
        public double TakeOffRun => RotationSpeed * RotationSpeed / (2 * Math.Max(0.5, Airframe.Acceleration));

        /// <summary>The landing run from touchdown down to turning-off speed, metres.</summary>
        public double LandingRun =>
            (ApproachSpeed * ApproachSpeed - LightPlans.TurnOffSpeed * LightPlans.TurnOffSpeed) / (2 * Math.Max(0.5, Airframe.Braking));

        /// <summary>Shortest runway it uses, metres: the longest of its take-off, its landing and a touch-and-go, with a margin.</summary>
        public double RunwayNeeded =>
            Math.Max(FlightPlans.LineUpM + FlightPlans.LineUpRunM + TakeOffRun, LightPlans.AimPointM + Math.Max(LandingRun, LightPlans.TouchRunM)) + LightPlans.RunwayMarginM;

        /// <summary>The type of a vehicle asset, or null when it is not a light aircraft that uses a runway.</summary>
        public static LightAircraftType From(CatalogAsset asset)
        {
            AssetDefinition d = asset?.Definition;
            if (d == null || d.Type != BuildingType.Vehicle || d.Mode != VehicleMode.Air || AssetCatalog.RoleOf(d) != "aircraft") return null;
            if (!(d.MaxSpeedKmh > 0) || d.MaxSpeedKmh >= AircraftType.FixedWingKmh) return null;
            AircraftSpec a = d.Aircraft;
            if (a == null || !(a.FieldLengthM > 0) || a.DM > 0 || (a.Tod50WaterM > 0 && !a.Amphibian)) return null;
            if (!AerodromeCode.TryParseLetter(a.CodeLetter, out CodeLetter letter) || letter > CodeLetter.B) return null;
            VehicleSpec s = d.Spec ?? new VehicleSpec();
            var airframe = new AircraftType
            {
                Key = asset.Key,
                FullId = asset.FullId ?? string.Empty,
                Wingspan = d.WidthMetres > 0 ? d.WidthMetres : 11,
                Length = d.DepthMetres > 0 ? d.DepthMetres : 8.3,
                TopSpeed = d.MaxSpeedKmh / 3.6,
                Acceleration = s.AccelerationMs2 > 0 ? s.AccelerationMs2 : 1.5,
                Braking = s.BrakingMs2 > 0 ? s.BrakingMs2 : 1.5,
                NoiseDb = s.NoiseDb > 0 ? s.NoiseDb : 100,
                Seats = s.Seats > 0 ? s.Seats : d.Passengers,
                Doors = s.Doors,
                CargoTonnes = d.CargoTonnes,
                Spec = a,
            };
            return new LightAircraftType(airframe, s.Primary == EnergySource.Avgas || s.Primary == EnergySource.Petrol);
        }

        /// <summary>The light aircraft of a catalog offered at a calendar time, by key (so every machine picks alike).</summary>
        public static List<LightAircraftType> FromCatalog(AssetCatalog catalog, long calendarMs)
        {
            var types = new List<LightAircraftType>();
            if (catalog == null) return types;
            foreach (CatalogAsset a in catalog.Vehicles)
            {
                LightAircraftType t = From(a);
                if (t != null && AssetAvailability.IsAvailable(a, calendarMs)) types.Add(t);
            }

            types.Sort((a, b) => a.Key.CompareTo(b.Key));
            return types;
        }

        public override string ToString() => FullId;
    }

    /// <summary>
    /// The geometry of the light aircraft's flights (issue #1430): the
    /// left-hand circuit round the runway, the way out to the map's edge and
    /// back in to join the circuit, and the ground between the runway and the
    /// stands. All of it follows from the airfield, the runway and the way it
    /// is used, the stand, the bearing and where the leg starts, so only those
    /// are saved. Distances along the runway are from the end used, across it
    /// to the left of the way flown. Plain C#.
    /// </summary>
    public static class LightPlans
    {
        /// <summary>Where they touch down, metres from the runway's end, and how much runway is left over.</summary>
        public const double AimPointM = 100, RunwayMarginM = 60;

        /// <summary>The run of a touch-and-go on the runway, metres.</summary>
        public const double TouchRunM = 280;

        /// <summary>Climb, rise per metre (about 600 ft a minute at 75 knots), and the final approach's slope, degrees.</summary>
        public const double ClimbGradient = 0.085, FinalSlopeDegrees = 4;

        /// <summary>The circuit: how far past the far end it turns, how far before the runway it turns final, and how far beside it runs, metres.</summary>
        public const double UpwindBeyondM = 700, FinalM = 1200, CircuitOffsetM = 1500;

        /// <summary>Radius of a turn in the air (about 30° of bank at 90 knots), and on the ground, metres.</summary>
        public const double TurnRadiusM = 350, GroundTurnRadiusM = 12;

        /// <summary>Speed when turning off the runway, taxiing and being pushed back, m/s.</summary>
        public const double TurnOffSpeed = 6, TaxiSpeed = 6, PushbackSpeed = 0.8;

        /// <summary>A private flight flies this much above the circuit, metres.</summary>
        public const double RouteAboveCircuitM = 200;

        /// <summary>The slope of the final approach, rise per metre.</summary>
        public static readonly double FinalSlope = Math.Tan(FinalSlopeDegrees * Math.PI / 180);

        /// <summary>The point <paramref name="along"/> metres from the end used, <paramref name="left"/> metres to the left of the way flown and <paramref name="up"/> metres above the runway.</summary>
        public static FlightPoint At(in Runway r, bool fromA, double along, double left = 0, double up = 0)
        {
            r.Direction(fromA, out double ux, out double uz);
            FlightPoint s = r.Start(fromA);
            return new FlightPoint(s.X + ux * along - uz * left, r.Elevation + up, s.Z + uz * along + ux * left);
        }

        /// <summary>How far along the runway a point is, from the end used, metres.</summary>
        public static double AlongOf(in Runway r, bool fromA, FlightPoint p)
        {
            r.Direction(fromA, out double ux, out double uz);
            FlightPoint s = r.Start(fromA);
            return (p.X - s.X) * ux + (p.Z - s.Z) * uz;
        }

        /// <summary>The touchdown point.</summary>
        public static FlightPoint Aim(in Runway r, bool fromA) => At(r, fromA, AimPointM);

        /// <summary>Where the landing run ends, kept on the runway.</summary>
        public static FlightPoint Stop(in Runway r, bool fromA, LightAircraftType t) =>
            At(r, fromA, Math.Min(AimPointM + t.LandingRun, Math.Max(AimPointM + 1, r.Length - RunwayMarginM * 0.5)));

        /// <summary>
        /// One circuit from <paramref name="from"/> (where it lifted off, or
        /// went around) to touchdown: straight ahead climbing, left across, back
        /// beside the runway at the circuit's height, left again and down the
        /// final approach.
        /// </summary>
        public static FlightPath Circuit(in Runway r, bool fromA, FlightPoint from, double heightM)
        {
            double s0 = AlongOf(r, fromA, from), y0 = Math.Max(0, from.Y - r.Elevation);
            double turn = Math.Max(r.Length + UpwindBeyondM, s0 + 900);
            double y1 = Math.Min(heightM, y0 + (turn - s0) * ClimbGradient), y2 = Math.Min(heightM, y1 + CircuitOffsetM * ClimbGradient);
            var corners = new List<FlightPoint>
            {
                from,
                At(r, fromA, turn, 0, y1),
                At(r, fromA, turn, CircuitOffsetM, y2),
            };
            // Level from where it reaches the circuit's height.
            double level = turn - (heightM - y2) / ClimbGradient;
            if (y2 < heightM && level > AimPointM + 1) corners.Add(At(r, fromA, level, CircuitOffsetM, heightM));
            AddDownwind(corners, r, fromA, heightM);
            return FlightPath.Rounded(corners, TurnRadiusM, 60);
        }

        /// <summary>From abeam the touchdown point: the end of the downwind leg, the base leg and the final approach.</summary>
        static void AddDownwind(List<FlightPoint> corners, in Runway r, bool fromA, double heightM)
        {
            double final = Math.Min(heightM, (AimPointM + FinalM) * FinalSlope);
            corners.Add(At(r, fromA, AimPointM, CircuitOffsetM, heightM));
            corners.Add(At(r, fromA, -FinalM, CircuitOffsetM, Math.Max(final, 0.65 * heightM)));
            corners.Add(At(r, fromA, -FinalM, 0, final));
            corners.Add(Aim(r, fromA));
        }

        /// <summary>
        /// Where along the downwind leg one decides whether to turn in: far enough before the corner that the rest of the way
        /// (<see cref="Arrive"/>) is the same path from there.
        /// </summary>
        public const double DecideAlongM = 2 * TurnRadiusM + 50 - FinalM;

        /// <summary>From where it decides to touchdown, about, metres.</summary>
        public const double DecideToLandM = 3_300;

        /// <summary>From where it decided on the downwind leg: the rest of it, the base leg and the final approach.</summary>
        public static FlightPath Arrive(in Runway r, bool fromA, FlightPoint from, double heightM)
        {
            var corners = new List<FlightPoint> { from };
            AddDownwind(corners, r, fromA, heightM);
            corners.RemoveAt(1); // abeam the touchdown point: passed
            return FlightPath.Rounded(corners, TurnRadiusM, 60);
        }

        /// <summary>One round to the left from the downwind leg back to the same place and heading, level: it waits there for the airliners to land.</summary>
        public static FlightPath Orbit(in Runway r, bool fromA, FlightPoint from)
        {
            const int pieces = 48;
            double along = AlongOf(r, fromA, from), left = LeftOf(r, fromA, from);
            var points = new List<FlightPoint> { from };
            for (int i = 1; i < pieces; i++)
            {
                double a = 2 * Math.PI * i / pieces;
                points.Add(At(r, fromA, along - TurnRadiusM * Math.Sin(a), left - TurnRadiusM * (1 - Math.Cos(a))).WithY(from.Y));
            }

            points.Add(from);
            return new FlightPath(points);
        }

        /// <summary>How far to the left of the runway's line a point is, for the way flown, metres.</summary>
        public static double LeftOf(in Runway r, bool fromA, FlightPoint p)
        {
            r.Direction(fromA, out double ux, out double uz);
            FlightPoint s = r.Start(fromA);
            return (p.X - s.X) * -uz + (p.Z - s.Z) * ux;
        }

        /// <summary>Off the map from the downwind leg: on past the runway's end, then straight away from it, level.</summary>
        static FlightPath LeaveDownwind(in Runway r, bool fromA, FlightPoint from, FlightBounds bounds)
        {
            FlightPoint turn = At(r, fromA, AlongOf(r, fromA, from) - 3 * TurnRadiusM, LeftOf(r, fromA, from)).WithY(from.Y);
            r.Direction(fromA, out double ux, out double uz);
            return FlightPath.Rounded(new[] { from, turn, FlightPlans.EdgePoint(turn, FlightPlans.BearingOf(-uz, ux), bounds) }, TurnRadiusM, 60);
        }

        /// <summary>Off the map by <paramref name="bearing"/> (from the downwind leg straight out on its side): straight ahead climbing, then a turn to it (across first when it lies behind).</summary>
        public static FlightPath Leave(in Runway r, bool fromA, FlightPoint from, double bearing, FlightBounds bounds, double heightM)
        {
            if (LeftOf(r, fromA, from) > CircuitOffsetM * 0.5) return LeaveDownwind(r, fromA, from, bounds);
            double s0 = AlongOf(r, fromA, from), y0 = Math.Max(0, from.Y - r.Elevation), top = heightM + RouteAboveCircuitM;
            double turn = Math.Max(r.Length + UpwindBeyondM, s0 + 900);
            var corners = new List<FlightPoint> { from, At(r, fromA, turn, 0, Math.Min(top, y0 + (turn - s0) * ClimbGradient)) };
            FlightPoint edge = FlightPlans.EdgePoint(r.Middle, bearing, bounds);
            if (AlongOf(r, fromA, edge) < turn)
            {
                r.Direction(fromA, out double ux, out double uz);
                FlightPoint s = r.Start(fromA);
                double side = (edge.X - s.X) * -uz + (edge.Z - s.Z) * ux >= 0 ? 1 : -1;
                corners.Add(At(r, fromA, turn + 400, side * (CircuitOffsetM + 900)));
            }

            corners.Add(edge);
            for (int i = 2; i < corners.Count; i++)
            {
                double y = corners[i - 1].Y + corners[i - 1].GroundDistanceTo(corners[i]) * ClimbGradient;
                corners[i] = corners[i].WithY(Math.Min(r.Elevation + top, y));
            }

            return FlightPath.Rounded(corners, TurnRadiusM, 60);
        }

        /// <summary>
        /// In from the map's edge by <paramref name="bearing"/>, above the circuit, down to its height before it comes under the
        /// airliners' own visual circuit (<see cref="ApproachPaths.CircuitOffsetM"/>), to join the downwind leg from its outer side, and down to land.
        /// </summary>
        public static FlightPath Join(in Runway r, bool fromA, double bearing, FlightBounds bounds, double heightM)
        {
            double route = heightM + RouteAboveCircuitM, ahead = r.Length + UpwindBeyondM;
            FlightPoint edge = FlightPlans.EdgePoint(r.Middle, bearing, bounds).WithY(r.Elevation + route);
            var corners = new List<FlightPoint> { edge };
            // From behind it flies on outside the circuit first, so it joins the way the others fly.
            if (AlongOf(r, fromA, edge) < ahead) corners.Add(At(r, fromA, ahead + 300, CircuitOffsetM + 2200, heightM));
            corners.Add(At(r, fromA, ahead, CircuitOffsetM + 900, heightM));
            corners.Add(At(r, fromA, Math.Max(AimPointM + 300, r.Length * 0.6), CircuitOffsetM, heightM));
            AddDownwind(corners, r, fromA, heightM);
            return FlightPath.Rounded(corners, TurnRadiusM, 60);
        }

        /// <summary>
        /// How far from the runway's centre line they hold and wait off it, on the
        /// apron's side (to the left of the way flown positive): as far as the
        /// airliners, but short of the taxiway and of the stands.
        /// </summary>
        static double HoldAcross(Airfield f, in Runway r, bool fromA, int runway, double along)
        {
            double off = r.Width * 0.5 + FlightPlans.HoldingOffsetM;
            IReadOnlyList<FlightPoint> line = f.TaxiwayFor(runway);
            if (line != null && line.Count >= 2)
            {
                FlightPoint here = At(r, fromA, along);
                double taxiway = FlightPlans.Nearest(line, here, out _, out _).GroundDistanceTo(here);
                off = Math.Min(off, Math.Max(r.Width * 0.5 + 8, taxiway * 0.8));
            }

            return off * FlightPlans.ApronSide(f, r) * (fromA ? 1 : -1);
        }

        /// <summary>The holding point beside the end used.</summary>
        public static FlightPoint HoldingPoint(Airfield f, in Runway r, bool fromA, int runway) =>
            At(r, fromA, FlightPlans.LineUpM, HoldAcross(f, r, fromA, runway, FlightPlans.LineUpM));

        /// <summary>Where a landed aircraft waits off the runway for its way to the stand.</summary>
        public static FlightPoint ExitPoint(Airfield f, in Runway r, bool fromA, LightAircraftType t, int runway)
        {
            double along = AlongOf(r, fromA, Stop(r, fromA, t));
            return At(r, fromA, along, HoldAcross(f, r, fromA, runway, along));
        }

        /// <summary>From the holding point onto the runway, lined up.</summary>
        public static FlightPath LineUp(Airfield f, in Runway r, bool fromA, int runway) => FlightPath.Rounded(
            new[] { HoldingPoint(f, r, fromA, runway), At(r, fromA, FlightPlans.LineUpM), FlightPlans.RollStart(r, fromA) }, GroundTurnRadiusM, 3);

        /// <summary>The take-off run, to lift-off.</summary>
        public static FlightPath TakeOff(in Runway r, bool fromA, LightAircraftType t)
        {
            double from = FlightPlans.LineUpM + FlightPlans.LineUpRunM;
            return new FlightPath(new[] { At(r, fromA, from), At(r, fromA, from + t.TakeOffRun) });
        }

        /// <summary>The run of a touch-and-go, from touchdown to lift-off.</summary>
        public static FlightPath Touch(in Runway r, bool fromA) => new FlightPath(new[] { Aim(r, fromA), At(r, fromA, AimPointM + TouchRunM) });

        /// <summary>The landing run, from touchdown.</summary>
        public static FlightPath Landing(in Runway r, bool fromA, LightAircraftType t) => new FlightPath(new[] { Aim(r, fromA), Stop(r, fromA, t) });

        /// <summary>Off the runway to the exit point.</summary>
        public static FlightPath Vacate(Airfield f, in Runway r, bool fromA, LightAircraftType t, int runway) =>
            new FlightPath(new[] { Stop(r, fromA, t), ExitPoint(f, r, fromA, t, runway) });

        /// <summary>From the exit point along the taxiway to the stand, lined up with it.</summary>
        public static FlightPath TaxiIn(Airfield f, in Runway r, bool fromA, LightAircraftType t, int stand, int runway) =>
            ToStand(f, t, stand, runway, ExitPoint(f, r, fromA, t, runway));

        /// <summary>From the holding point back along the taxiway to the stand.</summary>
        public static FlightPath TaxiBack(Airfield f, in Runway r, bool fromA, LightAircraftType t, int stand, int runway) =>
            ToStand(f, t, stand, runway, HoldingPoint(f, r, fromA, runway));

        static FlightPath ToStand(Airfield f, LightAircraftType t, int stand, int runway, FlightPoint from)
        {
            Stand s = f.Stands[stand];
            FlightPoint at = s.ParkedAt(t.Airframe), lead = at.Moved(Math.Sin(s.Yaw), Math.Cos(s.Yaw), -t.Airframe.Length * 1.5);
            var corners = new List<FlightPoint> { from };
            FlightPlans.Route(corners, from, lead, f.TaxiwayFor(runway));
            corners.Add(at);
            return FlightPath.Rounded(corners, GroundTurnRadiusM, 3);
        }

        /// <summary>
        /// The runways other than its own (<paramref name="own"/>) a path on the ground crosses, in order: where it waits short of
        /// each, and where it is clear, as far from the runway's centre line as planes hold there or as the way allows (a taxiway
        /// beside the runway may lie nearer). Runways too near each other to wait between are crossed at once.
        /// </summary>
        public static List<RunwayCrossing> Crossings(Airfield f, FlightPath path, int own, double lengthM)
        {
            var found = new List<RunwayCrossing>();
            if (path == null || f.Runways.Count < 2) return found;
            int n = Math.Max(1, (int)Math.Ceiling(path.Length / 2));
            var off = new double[n + 1];
            for (int r = 0; r < f.Runways.Count; r++)
            {
                if (r == own) continue;
                Runway runway = f.Runways[r];
                double on = runway.Width * 0.5 + lengthM * 0.5, hold = r < f.HoldingM.Count ? f.HoldingM[r] : runway.Width * 0.5 + FlightPlans.HoldingOffsetM;
                var line = new[] { runway.Start(true), runway.Start(false) };
                for (int i = 0; i <= n; i++)
                {
                    FlightPoint p = path.PointAt(path.Length * i / n);
                    off[i] = FlightPlans.Nearest(line, p, out _, out _).GroundDistanceTo(p);
                }

                for (int i = 0; i <= n; i++)
                {
                    if (off[i] > on) continue;
                    int from = i, to = i;
                    while (to < n && off[to + 1] <= on) to++;
                    i = to;
                    while (from > 0 && off[from] < hold && off[from - 1] > off[from]) from--;
                    while (to < n && off[to] < hold && off[to + 1] > off[to]) to++;
                    var x = new RunwayCrossing { Stop = path.Length * from / n, Clear = path.Length * to / n };
                    x.Runways.Add(r);
                    found.Add(x);
                }
            }

            found.Sort((a, b) => a.Stop != b.Stop ? a.Stop.CompareTo(b.Stop) : a.Runways[0].CompareTo(b.Runways[0]));
            for (int i = 1; i < found.Count; i++)
            {
                RunwayCrossing before = found[i - 1], x = found[i];
                if (x.Stop >= before.Clear) continue;
                before.Clear = Math.Max(before.Clear, x.Clear);
                foreach (int r in x.Runways)
                {
                    if (!before.Runways.Contains(r)) before.Runways.Add(r);
                }

                found.RemoveAt(i--);
            }

            return found;
        }

        /// <summary>From where it was pushed back to, along the taxiway to the holding point.</summary>
        public static FlightPath TaxiOut(Airfield f, in Runway r, bool fromA, LightAircraftType t, int stand, int runway)
        {
            FlightPoint from = FlightPlans.Pushback(f, r, fromA, t.Airframe, stand).End;
            var corners = new List<FlightPoint> { from };
            FlightPlans.Route(corners, from, HoldingPoint(f, r, fromA, runway), f.TaxiwayFor(runway));
            return FlightPath.Rounded(corners, GroundTurnRadiusM, 3);
        }
    }
}
