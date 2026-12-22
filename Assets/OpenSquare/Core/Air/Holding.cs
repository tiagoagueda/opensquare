using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// Holding stacks (issue #955): arrivals that cannot be sequenced onto the
    /// approach yet wait in a racetrack just beyond the map's edge, along the
    /// air route they come in by, stacked <see cref="LevelStepM"/> apart from
    /// the route's height (<see cref="FlightPlans.RouteHeightM"/> above the
    /// runway) upwards. A stack is an airport's and one air route's, whichever
    /// runway its planes land on (issue #1419: an airport of several runways
    /// has one stack a route, laid out on its longest runway, <see cref="StackRunway"/>,
    /// and a plane takes its runway when it leaves); the lowest plane leaves
    /// first, at the fix, and the ones above then step down a level. Across the
    /// stacks of one airport, the lowest waiting plane with the smallest id goes
    /// first (a go-around, being older, comes before new arrivals). Everything
    /// is worked out from saved fields, in id order. Plain C#.
    /// </summary>
    public static class Holding
    {
        /// <summary>Height between the levels of a stack, metres.</summary>
        public const double LevelStepM = 300;

        /// <summary>Most planes in one stack; a new arrival finding it full comes later. A go-around always joins.</summary>
        public const int MaxLevels = 6;

        /// <summary>Length of the racetrack's straight legs, metres.</summary>
        public const double LegM = 3000;

        /// <summary>How fast a plane climbs or descends between levels, m/s (about 1 500 ft a minute).</summary>
        public const double LevelChangeRate = 8;

        /// <summary>Pieces each half-circle turn of the racetrack is cut into.</summary>
        public const int TurnPieces = 16;

        /// <summary>The runway an airport's stacks are laid out on (issue #1419): its longest (the first of equal ones).</summary>
        public static Runway StackRunway(Airfield f) => f.Runways[Math.Max(0, f.LongestRunway)];

        /// <summary>The lowest level's height, metres above sea level: the air route's.</summary>
        public static double BaseHeight(in Runway r) => r.Elevation + FlightPlans.RouteHeightM;

        /// <summary>A level's height, metres above sea level.</summary>
        public static double LevelHeight(in Runway r, int level) => BaseHeight(r) + Math.Max(0, level) * LevelStepM;

        /// <summary>
        /// The holding fix of an air route: one turn radius beyond where the
        /// route crosses the edge (<paramref name="entry"/>, from
        /// <see cref="FlightPlans.EdgePoint"/>), so the turn after the fix stays
        /// beyond the edge. Approaches start here.
        /// </summary>
        public static FlightPoint Fix(FlightPoint entry, double bearingDegrees)
        {
            Outward(bearingDegrees, out double dx, out double dz);
            return entry.Moved(dx, dz, FlightPlans.AirTurnRadiusM);
        }

        /// <summary>The holding fix of a runway's air route, at the stack's lowest level.</summary>
        public static FlightPoint Fix(in Runway r, double bearingDegrees, FlightBounds bounds) =>
            Fix(FlightPlans.EdgePoint(r.Middle, bearingDegrees, bounds), bearingDegrees).WithY(BaseHeight(r));

        /// <summary>The ground direction away from the airport along an air route.</summary>
        static void Outward(double bearingDegrees, out double dx, out double dz)
        {
            double a = bearingDegrees * Math.PI / 180;
            dx = Math.Sin(a);
            dz = Math.Cos(a);
        }

        /// <summary>
        /// The racetrack at <paramref name="fix"/>'s height: it starts at the fix
        /// heading in (towards the airport), turns right through a half circle
        /// (as far in as the edge point), flies the outbound leg away from the
        /// map, turns right again and flies the inbound leg back to the fix. A
        /// closed loop of length 2 <see cref="LegM"/> + 2π turn radius.
        /// </summary>
        public static FlightPath Racetrack(FlightPoint fix, double bearingDegrees)
        {
            Outward(bearingDegrees, out double dx, out double dz);
            double hx = -dx, hz = -dz; // inbound heading
            double rx = hz, rz = -hx;  // its right
            double radius = FlightPlans.AirTurnRadiusM, y = fix.Y;
            double c1x = fix.X + rx * radius, c1z = fix.Z + rz * radius;
            double c2x = c1x + dx * LegM, c2z = c1z + dz * LegM;
            // Exactly at the fix, where the approach starts.
            var points = new List<FlightPoint>(2 * TurnPieces + 3) { fix };
            for (int k = 1; k <= TurnPieces; k++)
            {
                double phi = Math.PI * k / TurnPieces, c = Math.Cos(phi), s = Math.Sin(phi);
                points.Add(new FlightPoint(c1x - rx * radius * c + hx * radius * s, y, c1z - rz * radius * c + hz * radius * s));
            }

            for (int k = 0; k <= TurnPieces; k++)
            {
                double phi = Math.PI * k / TurnPieces, c = Math.Cos(phi), s = Math.Sin(phi);
                points.Add(new FlightPoint(c2x + rx * radius * c - hx * radius * s, y, c2z + rz * radius * c - hz * radius * s));
            }

            points.Add(fix);
            return new FlightPath(points);
        }

        /// <summary>The racetrack of a runway's air route, at the stack's lowest level.</summary>
        public static FlightPath Racetrack(in Runway r, double bearingDegrees, FlightBounds bounds) =>
            Racetrack(Fix(r, bearingDegrees, bounds), bearingDegrees);

        /// <summary>Where planes join a racetrack: the start of its outbound leg, after the first turn.</summary>
        public static double JoinDistance(FlightPath racetrack) => racetrack.DistanceAt(Math.Min(TurnPieces, racetrack.Count - 1));

        /// <summary>The point planes join a runway's stack at (<see cref="JoinDistance"/>), at the lowest level.</summary>
        public static FlightPoint JoinPoint(in Runway r, double bearingDegrees, FlightBounds bounds)
        {
            FlightPath track = Racetrack(r, bearingDegrees, bounds);
            return track.PointAt(JoinDistance(track));
        }

        /// <summary>Whether two planes wait in the same stack: one airport, one air route (any runway, issue #1419).</summary>
        public static bool SameStack(Aircraft a, Aircraft b) =>
            a.AirfieldId == b.AirfieldId && Math.Abs(a.RouteBearing - b.RouteBearing) < 1e-6;

        /// <summary>Whether any plane waits in a stack of this airport (<paramref name="runway"/> is no longer looked at: the stacks are the airport's, issue #1419).</summary>
        public static bool AnyWaiting(IReadOnlyList<Aircraft> planes, long airfieldId, int runway = -1)
        {
            foreach (Aircraft b in planes)
            {
                if (b.Phase == FlightPhase.Stack && b.AirfieldId == airfieldId) return true;
            }

            return false;
        }

        /// <summary>The level a plane joining <paramref name="plane"/>'s stack takes: on top, one above the highest (0 when empty).</summary>
        public static int NextLevel(IReadOnlyList<Aircraft> planes, Aircraft plane)
        {
            int level = 0;
            foreach (Aircraft b in planes)
            {
                if (b != plane && b.Phase == FlightPhase.Stack && SameStack(b, plane)) level = Math.Max(level, b.HoldLevel + 1);
            }

            return level;
        }

        /// <summary>
        /// Puts a plane in its stack at <paramref name="level"/>, joining the
        /// racetrack at the start of the outbound leg at its speed: at that
        /// level's height, or at <paramref name="fromHeight"/> (then it climbs
        /// or descends to it; NaN for the level's). Returns the racetrack.
        /// </summary>
        public static FlightPath Join(Aircraft a, in Runway r, int level, FlightBounds bounds, double fromHeight)
        {
            FlightPath track = Racetrack(r, a.RouteBearing, bounds);
            a.Phase = FlightPhase.Stack;
            a.HoldLevel = level;
            a.HoldHeight = double.IsNaN(fromHeight) ? LevelHeight(r, level) : fromHeight;
            a.Path = track;
            a.Agent = new FlyingAgent(JoinDistance(track), a.Agent.Speed);
            return track;
        }

        /// <summary>
        /// Flies a plane in a stack round its racetrack for <paramref name="seconds"/>,
        /// at its climb speed, moving towards its level's height. True when it
        /// passed the fix (the start of the racetrack, where it may leave).
        /// </summary>
        public static bool Fly(Aircraft a, in Runway r, double seconds)
        {
            if (a.Path == null || !(seconds > 0)) return false;
            double cruise = a.Type != null ? a.Type.ClimbSpeed : a.Agent.Speed;
            double v = a.Agent.Speed;
            v = v < cruise ? Math.Min(cruise, v + FlightPlans.AirAccel * seconds) : Math.Max(cruise, v - FlightPlans.AirDecel * seconds);
            a.Agent.Speed = v;
            double target = LevelHeight(r, a.HoldLevel), change = LevelChangeRate * seconds;
            a.HoldHeight = a.HoldHeight < target ? Math.Min(target, a.HoldHeight + change) : Math.Max(target, a.HoldHeight - change);
            double length = a.Path.Length;
            a.Agent.Distance += v * seconds;
            if (!(length > 0) || a.Agent.Distance < length) return false;
            while (a.Agent.Distance >= length) a.Agent.Distance -= length;
            return true;
        }

        /// <summary>Whether no other plane in its stack is lower.</summary>
        static bool LowestOfStack(IReadOnlyList<Aircraft> planes, Aircraft a)
        {
            foreach (Aircraft b in planes)
            {
                if (b != a && b.Phase == FlightPhase.Stack && SameStack(a, b) && (b.HoldLevel < a.HoldLevel || (b.HoldLevel == a.HoldLevel && b.Id < a.Id))) return false;
            }

            return true;
        }

        /// <summary>
        /// Whether a plane at its stack's fix may leave for the approach (the
        /// runway's spacing still to be checked): it is the lowest of its stack,
        /// down at the lowest level, and no lowest plane of another stack of the
        /// airport has a smaller id. <paramref name="r"/> is the stacks' runway (<see cref="StackRunway"/>). A lowest plane above a gap (a plane above
        /// it gone with its airport's stands) steps down a level instead.
        /// </summary>
        public static bool MayLeave(IReadOnlyList<Aircraft> planes, Aircraft a, in Runway r)
        {
            if (a.Phase != FlightPhase.Stack || !LowestOfStack(planes, a)) return false;
            if (a.HoldLevel > 0)
            {
                a.HoldLevel--;
                return false;
            }

            if (Math.Abs(a.HoldHeight - BaseHeight(r)) > 1) return false;
            foreach (Aircraft b in planes)
            {
                if (b.Id >= a.Id || b.Phase != FlightPhase.Stack || b.AirfieldId != a.AirfieldId || SameStack(a, b)) continue;
                if (LowestOfStack(planes, b)) return false;
            }

            return true;
        }

        /// <summary>The planes above one leaving its stack step down a level.</summary>
        public static void StepDown(IReadOnlyList<Aircraft> planes, Aircraft leaving)
        {
            foreach (Aircraft b in planes)
            {
                if (b != leaving && b.Phase == FlightPhase.Stack && SameStack(b, leaving) && b.HoldLevel > leaving.HoldLevel) b.HoldLevel--;
            }
        }
    }
}
