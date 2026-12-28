using System;
using System.Collections.Generic;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>What a terminal can do as a train calls: the share of its staff that is there, and the movement seconds until it opens (0: open).</summary>
    public struct TerminalDuty
    {
        public float Staffing;
        public int ClosedSeconds;
    }

    /// <summary>
    /// A terminal's staff (#1363): its parts' posts [D1], worked for the hours it keeps, as jobs in the labour market; and what
    /// it costs a year and how loud it is.
    /// </summary>
    public static class TerminalBudget
    {
        /// <summary>Terminals' post ids start here, above the airports' (1 &lt;&lt; 27) and below the ports' (1 &lt;&lt; 28).</summary>
        public const int PostIdBase = 7 << 25;

        public const int PostIdLimit = (1 << 28) - PostIdBase;

        /// <summary>The default hours: 05:00 to 21:00, Monday to Friday, a year.</summary>
        public static readonly OpeningHours DefaultHours = new OpeningHours(5 * 60, 21 * 60, OpeningHours.Weekdays);

        /// <summary>The terminals' line on the city's budget, under transport.</summary>
        public const string UpkeepId = "transport.freight-terminals";

        /// <summary>A terminal's hours as it keeps them: the usual ones where none are set, the whole of its days where it closes the minute it opens.</summary>
        public static OpeningHours HoursOf(int openMinute, int closeMinute, byte days)
        {
            if ((days & OpeningHours.EveryDay) == 0 || openMinute < 0 || openMinute >= OpeningHours.MinutesPerDay || closeMinute < 0 || closeMinute > OpeningHours.MinutesPerDay) return DefaultHours;
            return openMinute == closeMinute % OpeningHours.MinutesPerDay ? new OpeningHours(0, OpeningHours.MinutesPerDay, days) : new OpeningHours(openMinute, closeMinute, days);
        }

        /// <summary>
        /// Movement seconds from a time of the calendar until a terminal opens; 0 when it is open or keeps no hours. The two
        /// clocks run apart: at the usual pace a night is under a minute.
        /// </summary>
        public static int SecondsUntilOpen(OpeningHours hours, long calendarMs, int calendarMsPerTick)
        {
            if (!hours.IsSet || calendarMsPerTick <= 0 || hours.IsOpenAt(calendarMs)) return 0;
            long today = GameCalendar.DayNumber(calendarMs);
            for (long day = today; day <= today + 14; day++)
            {
                long opens = day * GameCalendar.MsPerDay + hours.OpenMinute * GameCalendar.MsPerMinute;
                if (opens <= calendarMs || !hours.OpensOn(OpeningHours.EffectiveDayOfWeek(day))) continue;
                long perSecond = (long)calendarMsPerTick * SimConstants.TicksPerSecond;
                return (int)Math.Min(int.MaxValue, (opens - calendarMs + perSecond - 1) / perSecond);
            }

            return 0;
        }

        /// <summary>The share of its staff that is there: 1 for a terminal without jobs.</summary>
        public static float Staffing(int workers, int jobs) => jobs <= 0 ? 1f : Math.Max(0f, Math.Min(1f, workers / (float)jobs));

        /// <summary>The jobs of a terminal, worked for its own hours.</summary>
        public static int JobsOf(TerminalModel terminal, FreightPartCosts costs = null, StationStaffRules rules = null)
        {
            double hours = HoursPerYear(terminal.Hours.IsSet ? terminal.Hours : DefaultHours);
            return Jobs(PostsAt(terminal, costs, hours), hours, rules);
        }

        /// <summary>Hours a hump is worked in a year: always (X13).</summary>
        public const double HoursAlways = 365 * 24;

        /// <summary>The hours of a year a terminal is open.</summary>
        public static double HoursPerYear(OpeningHours hours)
        {
            int minutes = hours.CloseMinute > hours.OpenMinute ? hours.CloseMinute - hours.OpenMinute : hours.CloseMinute - hours.OpenMinute + OpeningHours.MinutesPerDay;
            int days = 0;
            for (int d = 0; d < 7; d++) days += (hours.Days >> d) & 1;
            return minutes / 60.0 * days * 365.0 / 7.0;
        }

        /// <summary>People on duty at once while it is open: its places, its gate, its flat yard, unless that is switched off (<see cref="TerminalModel.YardIdle"/>). Not the hump's (<see cref="HumpPosts"/>).</summary>
        public static float Posts(TerminalModel terminal, FreightPartCosts costs)
        {
            costs ??= FreightPartCosts.Current;
            float posts = 0f;
            bool papersOnly = true;
            foreach (TerminalPlace p in terminal.Places)
            {
                posts += costs.PostsOf(p.Kind, Math.Max(0, p.Positions));
                if (LoadingPlaceKinds.IsContainer(p.Kind) || p.Kind == LoadingPlaceKind.TrailerTransfer || p.Kind == LoadingPlaceKind.RollingRoadRamp) papersOnly = false;
            }

            posts += Math.Max(0, terminal.GateLanes) * (papersOnly ? costs.SmallGatePostsMilli / 1_000f : costs.Part(FreightPartKeys.GateLane).Posts);
            if (!HasHump(terminal) && !terminal.YardIdle)
            {
                int sorting = terminal.WholeTracks(FreightTrackRole.Arrival) + terminal.WholeTracks(FreightTrackRole.Departure) + terminal.WholeTracks(FreightTrackRole.Bowl);
                posts += sorting * costs.Part(FreightPartKeys.FlatYard).Posts;
            }

            return posts;
        }

        /// <summary>People on duty at its hump day and night; 0 without one, or while the yard is switched off.</summary>
        public static float HumpPosts(TerminalModel terminal, FreightPartCosts costs) => HasHump(terminal) && !terminal.YardIdle ? (costs ?? FreightPartCosts.Current).Part(FreightPartKeys.HumpCrest).Posts : 0f;

        static bool HasHump(TerminalModel terminal)
        {
            foreach (TerminalTrack t in terminal.Tracks)
            {
                if (t.Role == FreightTrackRole.Hump) return true;
            }

            return false;
        }

        /// <summary>All its posts as if they were worked for its own hours, for <see cref="TryPost"/>: the hump's count for the whole year.</summary>
        public static float PostsAt(TerminalModel terminal, FreightPartCosts costs, double hoursPerYear) =>
            Posts(terminal, costs) + (hoursPerYear > 0 ? (float)(HumpPosts(terminal, costs) * HoursAlways / hoursPerYear) : 0f);

        /// <summary>People on the payroll: posts × hours a year ÷ a full-time job's hours, at least one for any post.</summary>
        public static int Jobs(float posts, double hoursPerYear, StationStaffRules rules)
        {
            rules ??= StationStaffRules.Current;
            if (posts <= 0f || hoursPerYear <= 0) return 0;
            return Math.Max(1, (int)Math.Round(posts * hoursPerYear / Math.Max(1, rules.FteHours)));
        }

        /// <summary>A terminal's posts for the labour market, by its persistent id; false when it has no jobs.</summary>
        public static bool TryPost(ulong persistentId, MapPoint at, float posts, double hoursPerYear, OpeningHours hours, StationStaffRules rules, out PublicPost post)
        {
            post = default;
            int jobs = Jobs(posts, hoursPerYear, rules);
            if (jobs <= 0) return false;
            post = new PublicPost { Id = PostId(persistentId), Position = at, Posts = StationStaffing.Split(jobs, rules), Hours = hours };
            return true;
        }

        public static int PostId(ulong persistentId) => PostIdBase + (int)(persistentId % PostIdLimit);

        // ---- upkeep ----------------------------------------------------------------

        /// <summary>
        /// A place's upkeep a year, cents: its parts' shares of what it is worth [X3], so one that says its own positions or
        /// price pays for those.
        /// </summary>
        public static long PlaceUpkeepCents(LoadingPlaceKind kind, float length, float width, int positions, long valueCents, FreightPartCosts costs = null)
        {
            costs ??= FreightPartCosts.Current;
            // To the centimetre: the ends of a stretch are, but not what is between them.
            length = FreightSpans.Round(length);
            return OfValue(valueCents, costs.PlaceCents(kind, length, width, positions), costs.PlaceUpkeepCents(kind, length, width, positions));
        }

        /// <summary>A store's, the same way.</summary>
        public static long StorageUpkeepCents(FreightStorageKind kind, float areaM2, int size, TankProduct product, long valueCents, FreightPartCosts costs = null)
        {
            costs ??= FreightPartCosts.Current;
            return OfValue(valueCents, costs.StorageCents(kind, areaM2, size, product), costs.StorageUpkeepCents(kind, areaM2, size, product));
        }

        public static long GateUpkeepCents(long valueCents, FreightPartCosts costs = null) => (costs ?? FreightPartCosts.Current).Part(FreightPartKeys.GateLane).UpkeepCentsPerYear(valueCents);

        static long OfValue(long valueCents, long priceCents, long upkeepCents) => priceCents <= 0 ? 0 : EconomyMath.MulDiv(Math.Max(0, valueCents), upkeepCents, priceCents);

        /// <summary>The upkeep of its hump's crest and its bowl's brakes. The tracks themselves are kept with every other railway; a yard switched off has them out of use.</summary>
        public static long SortingUpkeepCents(TerminalModel terminal, FreightPartCosts costs = null)
        {
            costs ??= FreightPartCosts.Current;
            if (terminal.YardIdle) return 0;
            int bowls = terminal.WholeTracks(FreightTrackRole.Bowl);
            return (HasHump(terminal) ? costs.RoleUpkeepCents(FreightTrackRole.Hump) : 0) + bowls * costs.RoleUpkeepCents(FreightTrackRole.Bowl);
        }

        // ---- noise -----------------------------------------------------------------

        /// <summary>The sound power of a terminal at work, dB(A), its places, parks and sorting together: a hump's crest, or the shunting of a flat yard; 0 for a silent one.</summary>
        public static float NoiseDb(TerminalModel terminal, FreightPartCosts costs = null)
        {
            costs ??= FreightPartCosts.Current;
            var levels = new List<float>();
            foreach (TerminalPlace p in terminal.Places) levels.Add(costs.NoiseOf(p.Kind, p.Positions));
            foreach (TerminalStore s in terminal.Stores) levels.Add(costs.NoiseOf(s.Kind));
            bool sorting = false;
            foreach (TerminalTrack t in terminal.Tracks) sorting |= t.Role == FreightTrackRole.Arrival || t.Role == FreightTrackRole.Departure || t.Role == FreightTrackRole.Bowl;
            if (terminal.YardIdle) return FreightPartCosts.AddNoise(levels);
            if (HasHump(terminal)) levels.Add(costs.Part(FreightPartKeys.HumpCrest).AverageNoiseDb);
            else if (sorting) levels.Add(costs.Part(FreightPartKeys.FlatYard).AverageNoiseDb);
            return FreightPartCosts.AddNoise(levels);
        }
    }
}
