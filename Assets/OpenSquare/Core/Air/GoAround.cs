using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What else keeps a runway (issue #955): planes crossing it on the
    /// ground, or anything the airport's ground movement blocks it for. The
    /// air traffic asks it when a landing plane nears touchdown, before one
    /// lines up or taxies across, and before it turns a runway round
    /// (<see cref="AirTraffic.RunwayOccupancy"/>); the planes rolling on the
    /// runway themselves are counted by the air traffic.
    /// </summary>
    public interface IRunwayOccupancy
    {
        /// <summary>
        /// When the runway (its index in the airport's runways) will be clear,
        /// seconds of the movement clock (<see cref="AirTraffic.Clock"/>):
        /// <paramref name="clock"/> or earlier when it is clear now,
        /// <see cref="double.PositiveInfinity"/> when not known.
        /// </summary>
        double ClearAt(long airfieldId, int runway, double clock);

        /// <summary>Whether a plane may start to taxi across the runway: it is clear and nothing is about to land on it.</summary>
        bool MayCross(long airfieldId, int runway, double clock);

        /// <summary>Whether anything still uses the runway the way it is used now, on it, on its way to it or in the air: it is not turned round then.</summary>
        bool InUse(long airfieldId, int runway);
    }

    /// <summary>
    /// Go-arounds (issue #955): a landing plane whose runway will not be
    /// clear by its touchdown (a plane still landing, lining up or rolling on
    /// it, or one crossing it) climbs away on the missed-approach path and
    /// joins the sequence again, on top of its air route's holding stack
    /// (<see cref="Holding"/>). The decision is taken from
    /// <see cref="DecisionS"/> before touchdown, on the movement clock only.
    /// Plain C#.
    /// </summary>
    public static class GoAround
    {
        /// <summary>From this long before touchdown a landing plane goes around if the runway will not be clear in time, seconds (about 1.4 km out).</summary>
        public const double DecisionS = 20;

        /// <summary>After its landing run a plane still needs this long to turn off the runway, seconds.</summary>
        public const double VacateS = 15;

        /// <summary>Seconds to touchdown of a plane on the approach (at its speed now), or infinity without a path.</summary>
        public static double SecondsToTouchdown(Aircraft a)
        {
            if (a.Path == null || a.Phase != FlightPhase.Approach) return double.PositiveInfinity;
            return Math.Max(0, a.Path.Length - a.Agent.Distance) / Math.Max(1, a.Agent.Speed);
        }

        /// <summary>Whether a plane on the approach goes around now: it is within <see cref="DecisionS"/> of touchdown and the runway is clear only after it (<paramref name="clearAt"/>, movement clock seconds).</summary>
        public static bool Decide(Aircraft a, double clock, double clearAt)
        {
            double left = SecondsToTouchdown(a);
            return left <= DecisionS && clearAt > clock + left;
        }

        /// <summary>
        /// Seconds until a plane on the runway is off it: to the end of the
        /// landing run and turned off, or lined up, rolled and lifted off; 0
        /// for a plane not on the runway.
        /// </summary>
        public static double SecondsToClear(Aircraft b)
        {
            AircraftType t = b.Type;
            if (t == null) return 0;
            double left = b.Path != null ? Math.Max(0, b.Path.Length - b.Agent.Distance) : double.NaN;
            switch (b.Phase)
            {
                case FlightPhase.Landing:
                {
                    if (double.IsNaN(left)) left = t.LandingRun;
                    double v = Math.Max(FlightPlans.TaxiSpeed, (b.Agent.Speed + FlightPlans.TaxiSpeed) * 0.5);
                    return left / v + VacateS;
                }
                case FlightPhase.LineUp:
                {
                    if (double.IsNaN(left)) left = FlightPlans.LineUpM + FlightPlans.LineUpRunM + FlightPlans.HoldingOffsetM;
                    return left / FlightPlans.LineUpSpeed(b.Path) + t.RotationSpeed / Math.Max(0.5, t.Acceleration);
                }
                case FlightPhase.TakeOffRoll:
                    return Math.Max(0, t.RotationSpeed - b.Agent.Speed) / Math.Max(0.5, t.Acceleration);
                default:
                    return 0;
            }
        }

        /// <summary>
        /// The missed approach: from where the plane went around,
        /// <paramref name="missed"/> metres along its approach, straight ahead
        /// over the runway and <see cref="FlightPlans.ClimbOutM"/> beyond it,
        /// climbing at <see cref="FlightPlans.ClimbGradient"/>; then a turn
        /// (through a point to the side when the route lies behind) back out
        /// along its air route to its holding stack, joining it at the start of
        /// the outbound leg at the stack's lowest level.
        /// </summary>
        public static FlightPath MissedApproach(Airfield f, in Runway r, bool fromA, double bearing, FlightBounds bounds, double missed,
            ApproachProcedure procedure = ApproachProcedure.Instrument)
        {
            FlightPath approach = ApproachPaths.Path(f, r, fromA, bearing, bounds, procedure);
            FlightPoint from = approach.PointAt(missed);
            r.Direction(fromA, out double ux, out double uz);
            double top = Holding.BaseHeight(r);
            FlightPoint far = r.Start(fromA).Moved(ux, uz, r.Length);
            double ahead = Math.Max(0, (far.X - from.X) * ux + (far.Z - from.Z) * uz) + FlightPlans.ClimbOutM;
            FlightPoint c1 = from.Moved(ux, uz, ahead);

            // The airport's stack for the route, whichever runway it went around from (issue #1419).
            FlightPoint join = Holding.JoinPoint(f != null && f.Runways.Count > 0 ? Holding.StackRunway(f) : r, bearing, bounds);
            double a = bearing * Math.PI / 180;
            // Lined up with the outbound leg a turn's radius before it joins.
            FlightPoint lead = join.Moved(-Math.Sin(a), -Math.Cos(a), FlightPlans.AirTurnRadiusM);

            var corners = new List<FlightPoint> { from, c1 };
            double ex = lead.X - c1.X, ez = lead.Z - c1.Z;
            if (ex * ux + ez * uz < 0)
            {
                // The stack lies behind: turn out to its side first.
                double nx = -uz, nz = ux;
                double side = ex * nx + ez * nz >= 0 ? 1 : -1;
                corners.Add(c1.Moved(nx * side + ux * 0.5, nz * side + uz * 0.5, FlightPlans.BaseOffsetM));
            }

            corners.Add(lead);
            corners.Add(join);
            for (int i = 1; i < corners.Count; i++)
            {
                double y = Math.Min(top, corners[i - 1].Y + corners[i - 1].GroundDistanceTo(corners[i]) * FlightPlans.ClimbGradient);
                corners[i] = corners[i].WithY(Math.Max(y, corners[i - 1].Y));
            }

            // At the stack's lowest level by the time it joins.
            corners[corners.Count - 1] = corners[corners.Count - 1].WithY(Math.Max(top, corners[corners.Count - 2].Y));
            return FlightPath.Rounded(corners, FlightPlans.AirTurnRadiusM, 150);
        }
    }
}
