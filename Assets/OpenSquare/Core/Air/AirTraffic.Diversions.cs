using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// Diverted flights (issue #1449): a plane held in its stack below the
    /// minima for <see cref="DivertAfterS"/> flies to the nearest other airport
    /// of the map that can take it now (a runway open in the weather and long
    /// enough, a free stand, room in the stack) and joins that airport's stack,
    /// its stand kept for it; when there is none, or when it has diverted once
    /// already, it flies off the map. Where it set out from is saved with the
    /// plane; the path is derived.
    /// </summary>
    public sealed partial class AirTraffic
    {
        /// <summary>A diverted plane first flies on at its height for this long, metres, before it climbs over the stacks.</summary>
        public const double DivertLevelM = 5000;

        /// <summary>How far a plane leaving the map for another airport flies before it is gone, metres.</summary>
        public const double DivertAwayM = 15_000;

        /// <summary>Planes that diverted since the game started, to another airport of the map or off it (issue #1418; saved since version 5).</summary>
        public long Diversions;

        /// <summary>Those of <see cref="Diversions"/> that left the map (issue #1449).</summary>
        public long DivertedAway;

        /// <summary>Whether a waiting plane could land on any runway it may use in the weather now (issue #1418).</summary>
        bool MayLandNow(Aircraft a, Airfield f)
        {
            AirfieldState s = m_States[a.AirfieldId];
            bool any = false;
            for (int r = 0; r < f.Runways.Count; r++)
            {
                if (!UsesRunway(f, r, a.Type)) continue;
                any = true;
                if (WeatherAt(f.Id, r, s.Runways[r].FromA) == RunwayWeather.Open) return true;
            }

            // No runway takes it now (the crosswind): its own decides.
            return !any && WeatherAt(f.Id, a.Runway, s.Runways[a.Runway].FromA) == RunwayWeather.Open;
        }

        /// <summary>Sends a plane out of its stack to another airport, or off the map.</summary>
        void Divert(Aircraft a, Airfield f)
        {
            FlightPose at = a.PoseOn(f);
            Holding.StepDown(m_Aircraft, a);
            Diversions++;
            if (a.Diverted || !FindAlternate(a, at, out Airfield to, out int runway, out int stand, out double route))
            {
                DivertedAway++;
                a.Stand = 0;
            }
            else
            {
                a.AirfieldId = to.Id;
                a.Runway = runway;
                a.FromA = m_States[to.Id].Runways[runway].FromA;
                a.Stand = stand;
                a.RouteBearing = route;
                a.Procedure = to.ProcedureOf(runway, a.FromA);
            }

            a.Diverted = true;
            a.DivertedAt = new FlightPoint(at.X, at.Y, at.Z);
            a.DivertedYaw = at.Yaw;
            a.Wait = 0;
            a.HoldLevel = 0;
            a.HoldHeight = 0;
            a.Missed = 0;
            a.Taxi = null;
            Enter(a, FlightPhase.Diverting, true);
        }

        /// <summary>The nearest other airport that can take a plane now (by the way to its stack; the lowest id on a tie), its runway, a free stand and the air route whose stack it joins.</summary>
        bool FindAlternate(Aircraft a, FlightPose at, out Airfield to, out int runway, out int stand, out double route)
        {
            to = null;
            runway = -1;
            stand = 0;
            route = 0;
            double best = double.PositiveInfinity;
            var here = new FlightPoint(at.X, at.Y, at.Z);
            foreach (AirfieldState s in m_States.Values)
            {
                if (s.Id == a.AirfieldId || IsShut(s.Id)) continue;
                Airfield f = m_Airfields[s.Id];
                if (!f.Takes(a.Type)) continue;
                int r = -1;
                foreach (int k in ArrivalRunways(s, f, a.Type))
                {
                    if (!UsesRunway(f, k, a.Type) || WeatherAt(f.Id, k, s.Runways[k].FromA) != RunwayWeather.Open) continue;
                    r = k;
                    break;
                }

                if (r < 0) continue;
                int free = 0;
                for (int k = 0; k < f.Stands.Count && free == 0; k++)
                {
                    if (f.Stands[k].Takes(a.Type) && StandFree(f.Id, f.StandId(k))) free = f.StandId(k);
                }

                if (free == 0) continue;
                f.Runways[r].Direction(s.Runways[r].FromA, out double ux, out double uz);
                int routes = Math.Max(1, f.RouteBearings.Count);
                for (int k = 0; k < routes; k++)
                {
                    double bearing = f.RouteBearings.Count > 0 ? f.RouteBearings[k] : FlightPlans.BearingOf(ux, uz);
                    double d = here.GroundDistanceTo(Holding.JoinPoint(Holding.StackRunway(f), bearing, m_Bounds));
                    if (d >= best || StackPlanes(f.Id, bearing) >= Holding.MaxLevels) continue;
                    best = d;
                    to = f;
                    runway = r;
                    stand = free;
                    route = bearing;
                }
            }

            return to != null;
        }

        /// <summary>The planes in a stack or on their way to it from another airport.</summary>
        int StackPlanes(long airfieldId, double bearing)
        {
            int n = 0;
            foreach (Aircraft b in m_Aircraft)
            {
                if (b.AirfieldId == airfieldId && Math.Abs(b.RouteBearing - bearing) < 1e-6 &&
                    (b.Phase == FlightPhase.Stack || (b.Phase == FlightPhase.Diverting && b.Stand > 0))) n++;
            }

            return n;
        }

        /// <summary>
        /// The way of a diverted plane: on at its height out of its stack's
        /// levels, then climbing towards the height over the top level of a
        /// stack, to where it joins the other airport's (<see cref="Holding.JoinPoint"/>);
        /// without a stand kept for it, straight out along its air route and gone.
        /// </summary>
        public static FlightPath DiversionPath(Aircraft a, Airfield f, FlightBounds bounds)
        {
            Runway r = Holding.StackRunway(f);
            FlightPoint from = a.DivertedAt;
            double hx = Math.Sin(a.DivertedYaw), hz = Math.Cos(a.DivertedYaw);
            double b = a.RouteBearing * Math.PI / 180, dx = Math.Sin(b), dz = Math.Cos(b);
            var corners = new List<FlightPoint> { from, from.Moved(hx, hz, 1.5 * FlightPlans.AirTurnRadiusM) };
            if (a.Stand > 0)
            {
                FlightPoint join = Holding.JoinPoint(r, a.RouteBearing, bounds);
                // Lined up with the stack's outbound leg before it joins, as after a missed approach.
                corners.Add(join.Moved(-dx, -dz, FlightPlans.AirTurnRadiusM));
                corners.Add(join);
            }
            else
            {
                // A turn to the side first where it was heading in, so it does not reverse on the spot.
                if (hx * dx + hz * dz < 0) corners.Add(corners[1].Moved(hz, -hx, 2 * FlightPlans.AirTurnRadiusM));
                corners.Add(corners[corners.Count - 1].Moved(dx, dz, DivertAwayM));
            }

            double top = Math.Max(from.Y, Holding.LevelHeight(r, Holding.MaxLevels)), flown = 0, y = from.Y;
            for (int i = 1; i < corners.Count; i++)
            {
                double leg = corners[i - 1].GroundDistanceTo(corners[i]);
                double climbing = Math.Max(0, flown + leg - Math.Max(flown, DivertLevelM));
                flown += leg;
                y = Math.Min(top, y + climbing * FlightPlans.ClimbGradient);
                corners[i] = corners[i].WithY(y);
            }

            return FlightPath.Rounded(corners, FlightPlans.AirTurnRadiusM, 150);
        }
    }
}
