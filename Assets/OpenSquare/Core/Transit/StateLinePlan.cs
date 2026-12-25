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

        /// <summary>
        /// The rush hours a shorter headway may be asked for, weekdays, minutes after midnight: 7:00 to 9:30 and
        /// 16:30 to 19:00, as the game has them elsewhere (people out of doors, <c>Casualties.OutdoorsShare</c>).
        /// </summary>
        public const int MorningRushFrom = 7 * 60, MorningRushTo = 9 * 60 + 30, EveningRushFrom = 16 * 60 + 30, EveningRushTo = 19 * 60;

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

        /// <summary>
        /// Whether a rush-hour headway may go with <paramref name="headwayMinutes"/>: none (0), or one of
        /// <see cref="HeadwayMinutes"/> more often than the rest of the day.
        /// </summary>
        public static bool PeakOffered(int headwayMinutes, int peakMinutes) => peakMinutes == 0 || (Offered(peakMinutes) && peakMinutes < headwayMinutes);

        /// <summary>
        /// The next rush-hour headway from <paramref name="peakMinutes"/> for a line that runs every
        /// <paramref name="headwayMinutes"/>: none, then each offered headway shorter than it, more often or less.
        /// None stays none going less often; the most often stays. One that no longer fits goes to none.
        /// </summary>
        public static int StepPeak(int headwayMinutes, int peakMinutes, bool moreOften)
        {
            var steps = new List<int> { 0 };
            for (int i = HeadwayMinutes.Length - 1; i >= 0; i--)
            {
                if (HeadwayMinutes[i] < headwayMinutes) steps.Add(HeadwayMinutes[i]);
            }

            int at = steps.IndexOf(peakMinutes);
            if (at < 0) return 0;
            at = moreOften ? Math.Min(steps.Count - 1, at + 1) : Math.Max(0, at - 1);
            return steps[at];
        }

        /// <summary>
        /// The timetable the state runs: a train every <paramref name="headwayMinutes"/> every day from 6 to midnight,
        /// and, when <paramref name="peakMinutes"/> is given, that often in the weekday rush hours; at published times
        /// (a railway's).
        /// </summary>
        public static Timetable TimetableFor(int headwayMinutes, int peakMinutes = 0)
        {
            int every = Math.Max(1, headwayMinutes) * 60;
            Timetable t = Timetable.Every(every);
            if (peakMinutes > 0 && peakMinutes < headwayMinutes)
            {
                int peak = peakMinutes * 60;
                t.SetPeriods(ServiceDay.Weekday, new[]
                {
                    new ServicePeriod(6 * 60, MorningRushFrom, every),
                    new ServicePeriod(MorningRushFrom, MorningRushTo, peak),
                    new ServicePeriod(MorningRushTo, EveningRushFrom, every),
                    new ServicePeriod(EveningRushFrom, EveningRushTo, peak),
                    new ServicePeriod(EveningRushTo, 24 * 60, every),
                });
            }

            t.Kind = TimetableKind.ClockFace;
            return t;
        }

        /// <summary>The headway a timetable of the state's runs at outside the rush hours (a Sunday noon's), minutes; 0 when none.</summary>
        public static int HeadwayOf(Timetable t) => t == null ? 0 : t.HeadwayAt(ServiceDay.Sunday, 12 * 60) / 60;

        /// <summary>The rush-hour headway of a timetable of the state's, minutes; 0 when its rush hours are like the rest of the day.</summary>
        public static int PeakOf(Timetable t)
        {
            if (t == null) return 0;
            int peak = t.HeadwayAt(ServiceDay.Weekday, MorningRushFrom) / 60;
            return peak > 0 && peak != HeadwayOf(t) ? peak : 0;
        }

        /// <summary>
        /// What running trains of <paramref name="type"/> between stations (in order, there and back) takes at a
        /// headway (and rush-hour headway, which sizes the fleet): from the straight lines between them, at six tenths
        /// of the train's top speed.
        /// </summary>
        public static FleetEstimate Estimate(TransitVehicleType type, IReadOnlyList<(float x, float z)> stations, int headwayMinutes, int peakMinutes = 0)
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
            return FleetEstimate.For(type, line, TimetableFor(headwayMinutes, peakMinutes));
        }

        /// <summary>
        /// What a request for a state line is for (its <c>Target</c>): the kind of line's system id, the headway and
        /// the stations in order (to the whole metre), as <c>commuter.30.1f2e3d4c</c>, or with a rush-hour headway
        /// <c>commuter.30p10.1f2e3d4c</c>. Two requests for the same stations and frequencies have the same target;
        /// another frequency or other stops make another request.
        /// </summary>
        public static string Target(string systemId, int headwayMinutes, IReadOnlyList<(float x, float z)> stations, int peakMinutes = 0)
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

                string often = headwayMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (peakMinutes > 0) often += "p" + peakMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return systemId + "." + often + "." + hash.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        /// <summary>What a request costs the state, cents: the trains it buys and a year of running them. At least 1.</summary>
        public static long CostCents(FleetEstimate e) => e == null ? 1 : Math.Max(1, e.FleetPurchaseCents + e.YearlyCents);

        /// <summary>The trains the state puts on a line: what the timetable needs, as many as the depot has room for, at least one.</summary>
        public static int Trains(FleetEstimate e, int freeBays) => Math.Max(1, Math.Min(e?.Vehicles ?? 1, freeBays));

        /// <summary>
        /// How many trains of <paramref name="lengthMetres"/> stand in <paramref name="freeBays"/> of a depot (#1426), counted
        /// as a line's trains are when it is opened: a long train takes several bays of a depot with yards
        /// (<see cref="DepotYards.BaysPerVehicle"/>, #1372), and one bay in any other. 0 when not even one does.
        /// </summary>
        public static int TrainsThatFit(Transport.TransportFacilityType depot, float lengthMetres, int freeBays) =>
            Math.Max(0, freeBays) / (depot?.Yards == null ? 1 : DepotYards.BaysPerVehicle(depot, lengthMetres));

        /// <summary>
        /// Why a request for a state line is refused, in English (translate when shown), or null. What the world says
        /// of it: whether its depot is the state's, whether the state runs its kind of line, how many stations it
        /// names, how many of them do not stand and how many are not the state's; and the headways asked for.
        /// Whether track joins the stations is the world's own check.
        /// </summary>
        public static string Reason(bool depotIsStates, bool kindIsStates, int stations, int missing, int notStates, int headwayMinutes, int peakMinutes = 0)
        {
            if (!depotIsStates) return Translations.Mark("Ask the state for a line from one of its own train depots.");
            if (!kindIsStates) return Translations.Mark("The state does not run this kind of line.");
            if (stations < 2) return Translations.Mark("A line of the state's needs at least two of its stations.");
            if (stations > MaxStations) return Translations.Mark("That is more stations than one line calls at.");
            if (missing > 0) return Translations.Mark("Every stop of the line must be a station that stands.");
            if (notStates > 0) return Translations.Mark("Every stop must be one of the state's stations.");
            if (!Offered(headwayMinutes)) return Translations.Mark("Ask for a train every 10, 15, 20, 30, 60 or 120 minutes.");
            if (!PeakOffered(headwayMinutes, peakMinutes)) return Translations.Mark("At rush hours, ask for trains more often than the rest of the day.");
            return null;
        }
    }
}
