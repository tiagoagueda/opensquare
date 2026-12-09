using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The lines the state runs on its railways at the town's request (issue #893), as far as they can be worked out
    /// without the world: how often the town may ask trains to run, the timetable that gives, how many trains it
    /// takes and what the state pays for it, and why a request is refused. The national operator
    /// (<see cref="TransitOperator.NationalId"/>) runs such a line: it buys the trains, pays to run them and keeps the
    /// fares, so the town's budget sees none of it. Unity-free.
    /// </summary>
    public static class StateLinePlan
    {
        /// <summary>How often the town may ask the state's trains to run, minutes between them, most often first.</summary>
        public static readonly int[] HeadwayMinutes = { 10, 15, 20, 30, 60, 120 };

        /// <summary>What the line tool asks for first: a train every half hour.</summary>
        public const int DefaultHeadwayMinutes = 30;

        /// <summary>The most stations a request may name.</summary>
        public const int MaxStations = 32;

        /// <summary>Whether a line's operator is the national one: the state runs it, not the town.</summary>
        public static bool IsNational(string operatorId) => operatorId == TransitOperator.NationalId;

        /// <summary>Whether the town may ask for trains this often.</summary>
        public static bool Offered(int headwayMinutes) => Array.IndexOf(HeadwayMinutes, headwayMinutes) >= 0;

        /// <summary>The next of <see cref="HeadwayMinutes"/> from <paramref name="minutes"/>: more often or less; the ends stay. One not offered goes to the default.</summary>
        public static int StepHeadway(int minutes, bool moreOften)
        {
            int i = Array.IndexOf(HeadwayMinutes, minutes);
            if (i < 0) return DefaultHeadwayMinutes;
            i = moreOften ? Math.Max(0, i - 1) : Math.Min(HeadwayMinutes.Length - 1, i + 1);
            return HeadwayMinutes[i];
        }

        /// <summary>The timetable the state runs at a headway: the same every day from 6 to midnight, at published times (a railway's).</summary>
        public static Timetable TimetableFor(int headwayMinutes)
        {
            Timetable t = Timetable.Every(Math.Max(1, headwayMinutes) * 60);
            t.Kind = TimetableKind.ClockFace;
            return t;
        }

        /// <summary>
        /// What running trains of <paramref name="type"/> between stations (in order, there and back) takes at a
        /// headway: from the straight lines between them, at six tenths of the train's top speed.
        /// </summary>
        public static FleetEstimate Estimate(TransitVehicleType type, IReadOnlyList<(float x, float z)> stations, int headwayMinutes)
        {
            double metres = 0;
            for (int i = 1; i < stations.Count; i++)
            {
                double dx = stations[i].x - stations[i - 1].x, dz = stations[i].z - stations[i - 1].z;
                metres += Math.Sqrt(dx * dx + dz * dz);
            }

            int calls = Math.Max(2, 2 * (stations.Count - 1));
            double speed = Math.Max(5.0, type.MaxSpeedKmh * 0.6) / 3.6;
            LineGeometry line = LineGeometry.FromStraightLine(type.Mode, metres * 2.0, calls, 2, speed);
            return FleetEstimate.For(type, line, TimetableFor(headwayMinutes));
        }

        /// <summary>
        /// What a request for a state line is for (its <c>Target</c>): the kind of line's system id, the headway and
        /// the stations in order (to the whole metre), as <c>commuter.30.1f2e3d4c</c>. Two requests for the same
        /// stations and frequency have the same target; another frequency or other stops make another request.
        /// </summary>
        public static string Target(string systemId, int headwayMinutes, IReadOnlyList<(float x, float z)> stations)
        {
            unchecked
            {
                uint hash = 2166136261;
                void Mix(int v)
                {
                    for (int b = 0; b < 4; b++)
                    {
                        hash = (hash ^ (uint)((v >> (8 * b)) & 0xFF)) * 16777619;
                    }
                }

                (int x, int z)? previous = null;
                foreach ((float x, float z) in stations)
                {
                    var at = ((int)Math.Round(x), (int)Math.Round(z));
                    if (previous == at) continue;   // a station clicked twice in a row is called at once
                    Mix(at.Item1);
                    Mix(at.Item2);
                    previous = at;
                }

                return systemId + "." + headwayMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture) + "." + hash.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        /// <summary>What a request costs the state, cents: the trains it buys and a year of running them. At least 1.</summary>
        public static long CostCents(FleetEstimate e) => e == null ? 1 : Math.Max(1, e.FleetPurchaseCents + e.YearlyCents);

        /// <summary>The trains the state puts on a line: what the timetable needs, as many as the depot has room for, at least one.</summary>
        public static int Trains(FleetEstimate e, int freeBays) => Math.Max(1, Math.Min(e?.Vehicles ?? 1, freeBays));

        /// <summary>
        /// Why a request for a state line is refused, in English (translate when shown), or null. What the world says
        /// of it: whether its depot is the state's, whether the state runs its kind of line, how many stations it
        /// names, how many of them do not stand and how many are not the state's; and the headway asked for.
        /// Whether track joins the stations is the world's own check.
        /// </summary>
        public static string Reason(bool depotIsStates, bool kindIsStates, int stations, int missing, int notStates, int headwayMinutes)
        {
            if (!depotIsStates) return Translations.Mark("Ask the state for a line from one of its own train depots.");
            if (!kindIsStates) return Translations.Mark("The state does not run this kind of line.");
            if (stations < 2) return Translations.Mark("A line of the state's needs at least two of its stations.");
            if (stations > MaxStations) return Translations.Mark("That is more stations than one line calls at.");
            if (missing > 0) return Translations.Mark("Every stop of the line must be a station that stands.");
            if (notStates > 0) return Translations.Mark("Every stop must be one of the state's stations.");
            if (!Offered(headwayMinutes)) return Translations.Mark("Ask for a train every 10, 15, 20, 30, 60 or 120 minutes.");
            return null;
        }
    }
}
