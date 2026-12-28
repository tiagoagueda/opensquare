using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Lines with both ends beyond the map (issue #1414): trains that come in at one railway end at the map edge and go
    /// out at another, with stops in between or none, as the passenger and goods trains through the Channel Tunnel do.
    /// The round is that of a line that leaves the map (<see cref="CoachLinks.LeaveFrom"/>) with a near end before its
    /// first stop: near edge, stops, far edge, stops back. At either edge a train is away for the trip to the town there
    /// and back (<see cref="OutsideLinks.OutsideSeconds"/>) and holds no track. It has no depot on the map.
    /// Passengers: those going through, end to end, and on a line that calls on the map those between its stops and
    /// either end. See docs/TRANSIT.md, "Lines through the map".
    /// </summary>
    public static class ThroughLines
    {
        /// <summary>The most trains such a line runs: no depot's bays say.</summary>
        public const int MaxTrains = 60;

        /// <summary>The operator of goods trains through the map: a railway beyond it, whose money the game does not follow.</summary>
        public const string FreightOperator = "freight";

        /// <summary>
        /// Gives a line definition, its stops on the map in <see cref="TransitLine.Outbound"/> (none is fine), an edge at
        /// both ends. It runs there and back, whatever shape it was given.
        /// </summary>
        public static void RunThrough(TransitLine line, long nearKey, long farKey)
        {
            CoachLinks.LeaveFrom(line, farKey);
            if (line.Outbound[0] != nearKey) line.Outbound.Insert(0, nearKey);
        }

        /// <summary>Metres beyond the near end on one trip out and back; 0 for a line without one.</summary>
        public static float NearMetres(TransitMode mode, int nearKm) => nearKm > 0 ? OutsideLinks.OutsideMetres(mode, nearKm) : 0f;

        /// <summary>
        /// Passengers from end to end on one vehicle of <paramref name="capacity"/> places in a calendar hour, one way: between
        /// the loads into and out of a town, as neither end is this one; half of it where the line calls on the map, the
        /// other places being for those who get on or off there.
        /// </summary>
        public static int Through(TransitMode mode, int capacity, int hour, bool callsOnMap)
        {
            int all = (OutsideLinks.Passengers(mode, capacity, hour, true) + OutsideLinks.Passengers(mode, capacity, hour, false)) / 2;
            return callsOnMap ? all / 2 : all;
        }

        /// <summary>
        /// Who gets on at a place of the round for or from beyond the map: groups by where they get off. At an edge
        /// those going through and a group for each stop on the way; at a stop its share of those for the edge ahead.
        /// </summary>
        public static List<(int alightAt, int count)> Boarding(TransitMode mode, int capacity, int hour, int roundCount, int farIndex, int index)
        {
            var groups = new List<(int, int)>();
            if (farIndex <= 0 || farIndex >= roundCount || index < 0 || index >= roundCount) return groups;
            bool back = index >= farIndex;
            int first = back ? farIndex + 1 : 1, stops = back ? roundCount - farIndex - 1 : farIndex - 1; // the stops this way
            int ahead = back ? 0 : farIndex;                                                             // the edge this way
            if (index == 0 || index == farIndex)
            {
                int through = Through(mode, capacity, hour, stops > 0);
                if (through > 0) groups.Add((ahead, through));
                int[] into = OutsideLinks.Spread(OutsideLinks.Passengers(mode, capacity, hour, intoTown: true) / 2, stops);
                for (int i = 0; i < stops; i++)
                {
                    if (into[i] > 0) groups.Add((first + i, into[i]));
                }

                return groups;
            }

            int[] shares = OutsideLinks.Spread(OutsideLinks.Passengers(mode, capacity, hour, intoTown: false) / 2, stops);
            if (shares[index - first] > 0) groups.Add((ahead, shares[index - first]));
            return groups;
        }

        /// <summary>A ticket between two places of the round, cents: by the kilometres beyond each edge it starts or ends at (<see cref="OutsideLinks.FareCents"/>).</summary>
        public static long FareCents(TransitMode mode, int boardAt, int alightAt, int farIndex, int nearKm, int farKm)
        {
            bool near = boardAt == 0 || alightAt == 0, far = boardAt == farIndex || alightAt == farIndex;
            return OutsideLinks.FareCents(mode, (near ? nearKm : 0) + (far ? farKm : 0));
        }

        /// <summary>The passengers one vehicle takes over a whole round, both ways together.</summary>
        public static int RidersARound(TransitMode mode, int capacity, int hour, bool callsOnMap)
        {
            int both = 2 * Through(mode, capacity, hour, callsOnMap);
            if (!callsOnMap) return both;
            return both + 2 * (OutsideLinks.Passengers(mode, capacity, hour, true) / 2) + 2 * (OutsideLinks.Passengers(mode, capacity, hour, false) / 2);
        }

        /// <summary>
        /// What they pay on average, cents: all of them the way from end to end on a line that does not call on the map; on
        /// one that does a third do, and the others are half and half for either end.
        /// </summary>
        public static long AverageFareCents(TransitMode mode, int nearKm, int farKm, bool callsOnMap)
        {
            long through = OutsideLinks.FareCents(mode, nearKm + farKm);
            return callsOnMap ? (through + OutsideLinks.FareCents(mode, nearKm) + OutsideLinks.FareCents(mode, farKm)) / 3 : through;
        }

        /// <summary>
        /// The end a train of the line comes in from when it has no place on it yet (a new line, one more train, or one that
        /// was lost on its way): each end in turn, so both directions run from the start.
        /// </summary>
        public static int StartsAt(int train, int farIndex) => train % 2 == 0 ? 0 : farIndex;

        /// <summary>Whether an end is so near the other that a line through the map would come out where it went in.</summary>
        public static bool SameEnd(float ax, float az, float bx, float bz) => Math.Abs(ax - bx) < 1f && Math.Abs(az - bz) < 1f;
    }
}
