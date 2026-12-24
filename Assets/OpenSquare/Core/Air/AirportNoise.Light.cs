using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>An airport's light aircraft as the noise contours hear them (issue #1430): the types that fly there and their movements an hour.</summary>
    public sealed class LightNoiseSource
    {
        public IReadOnlyList<LightAircraftType> Types;

        /// <summary>Take-offs and landings together in each hour of the day (24 numbers).</summary>
        public double[] MovementsPerHour;

        public AerodromeRules Rules;

        /// <summary>The share of the movements from end A of each runway, by its place (each type flies from the shortest that fits it); null: the source's own share.</summary>
        public double[] FromAShares;

        /// <summary>
        /// The light aircraft of an airfield, or null when none fly there: their expected movements
        /// (<see cref="LightTraffic.ExpectedPerHour"/>) in the hours they fly and the curfew leaves open.
        /// <paramref name="fromAShare"/>: the share of the time a runway is used from end A (null: half).
        /// </summary>
        public static LightNoiseSource Of(Airfield f, IReadOnlyList<LightAircraftType> types, IReadOnlyList<AircraftType> airliners, AirportCurfew curfew, AerodromeRules rules,
            Func<Runway, double> fromAShare = null)
        {
            var stands = new List<int>();
            LightTraffic.LightStands(f, types, airliners, stands);
            if (stands.Count == 0) return null;
            var flying = new List<LightAircraftType>();
            double longest = 0;
            foreach (LightAircraftType t in types)
            {
                int r = LightTraffic.RunwayFor(f, t);
                bool fits = false;
                foreach (int s in stands) fits |= f.Stands[s].Takes(t.Airframe);
                if (r < 0 || !fits) continue;
                flying.Add(t);
                longest = Math.Max(longest, f.Runways[r].Length);
            }

            double usual = LightTraffic.ExpectedPerHour(stands.Count, longest, rules);
            var hours = new double[24];
            for (int h = 0; h < 24; h++) hours[h] = rules.LightHour(h) && (curfew == null || curfew.AllowedPerHour(h, 1) > 0) ? usual : 0;
            double[] shares = null;
            if (fromAShare != null)
            {
                shares = new double[f.Runways.Count];
                for (int r = 0; r < shares.Length; r++) shares[r] = AirportMovements.ShareFromA(f, r, fromAShare);
            }

            return new LightNoiseSource { Types = flying, MovementsPerHour = hours, Rules = rules, FromAShares = shares };
        }
    }

    /// <summary>
    /// The light aircraft's part of the contours (issue #1430): the circuit
    /// they fly round the field, which people living beside it hear all day,
    /// the touch-and-goes, and the straight climb and final approach of the
    /// flights that leave and come. Full power in the climb, less in level
    /// flight and on the way down.
    /// </summary>
    public static partial class AirportNoise
    {
        /// <summary>Level flight and the descent are this much quieter than full power, dB [E].</summary>
        public const double LightLevelQuieterDb = 5, LightDescentQuieterDb = 8;

        /// <summary>A light aircraft's track is cut into pieces of about this length, and a departure is drawn this far out, metres.</summary>
        const double LightPieceM = 150, LightTrackM = 6_000;

        static void LightPieces(AirportNoiseSource source, NoiseRules rules, List<Piece> into)
        {
            LightNoiseSource light = source.Light;
            if (light?.Types == null || light.Types.Count == 0) return;
            AerodromeRules ar = light.Rules ?? new AerodromeRules();
            int landings = Math.Max(1, ar.LightLandingsPerTraining);
            double train = ar.LightTrainingPct / 100, perFlight = train * 2 * landings + (1 - train) * 2;
            double flights = WeightedPerSecond(light.MovementsPerHour, rules) / perFlight / light.Types.Count;
            if (!(flights > 0)) return;
            foreach (LightAircraftType t in light.Types)
            {
                int place = LightTraffic.RunwayFor(source.Field, t);
                if (place < 0) continue;
                Runway r = source.Field.Runways[place];
                double fromAShare = light.FromAShares != null && place < light.FromAShares.Length ? light.FromAShares[place] : source.FromAShare;
                for (int way = 0; way < 2; way++)
                {
                    bool fromA = way == 0;
                    double each = flights * (fromA ? fromAShare : 1 - fromAShare);
                    if (!(each > 0)) continue;
                    FlightPath takeOff = LightPlans.TakeOff(r, fromA, t);
                    Along(into, takeOff, r, 0, t.RotationSpeed * 0.6, t, each, true);
                    FlightPath circuit = LightPlans.Circuit(r, fromA, takeOff.End, ar.LightCircuitHeightM);
                    Along(into, circuit, r, 0, t.CircuitSpeed, t, each * train * landings, false);
                    Along(into, LightPlans.Touch(r, fromA), r, 0, t.RotationSpeed, t, each * train * (landings - 1), true);

                    // The flights that leave climb straight out here (each turns its own way later); those that come fly the end of the circuit.
                    double top = ar.LightCircuitHeightM + LightPlans.RouteAboveCircuitM, run = top / LightPlans.ClimbGradient;
                    r.Direction(fromA, out double ux, out double uz);
                    FlightPoint lift = takeOff.End, high = lift.Moved(ux, uz, run, top);
                    var points = new List<FlightPoint> { lift, high };
                    if (run < LightTrackM) points.Add(high.Moved(ux, uz, LightTrackM - run));
                    Along(into, new FlightPath(points), r, 0, t.CircuitSpeed, t, each * (1 - train), false);
                    Along(into, circuit, r, circuit.Length * 0.5, t.CircuitSpeed, t, each * (1 - train), false);
                }
            }
        }

        /// <summary>Cuts a path from a distance to its end into pieces, each a line of sound at its height; at full power where <paramref name="full"/> or where it climbs.</summary>
        static void Along(List<Piece> into, FlightPath path, in Runway r, double from, double speed, LightAircraftType t, double perSecond, bool full)
        {
            if (!(perSecond > 0)) return;
            int n = Math.Max(1, (int)Math.Ceiling((path.Length - from) / LightPieceM));
            FlightPoint a = path.PointAt(from);
            for (int i = 1; i <= n; i++)
            {
                FlightPoint b = path.PointAt(from + (path.Length - from) * i / n);
                double length = a.GroundDistanceTo(b);
                if (length > 1e-3)
                {
                    double slope = (b.Y - a.Y) / length;
                    double lw = t.Airframe.SoundPowerDb - (full || slope > 0.02 ? 0 : slope < -0.02 ? LightDescentQuieterDb : LightLevelQuieterDb);
                    var p = new Piece
                    {
                        X0 = a.X, Z0 = a.Z, Ux = (b.X - a.X) / length, Uz = (b.Z - a.Z) / length, Length = length,
                        Height = Math.Max(0, (a.Y + b.Y) * 0.5 - r.Elevation) + GroundHeightM,
                        Power = perSecond * Math.Pow(10, lw / 10) / Math.Max(1, speed),
                    };
                    p.Reach = ReachOf(p);
                    if (p.Reach > 0) into.Add(p);
                }

                a = b;
            }
        }
    }
}
