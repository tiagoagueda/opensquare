using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>A terminal's staff (#1363): its parts' posts [D1], worked for the hours it keeps, as jobs in the labour market.</summary>
    public static class TerminalBudget
    {
        /// <summary>Terminals' post ids start here, above the airports' (1 &lt;&lt; 27) and below the ports' (1 &lt;&lt; 28).</summary>
        public const int PostIdBase = 7 << 25;

        public const int PostIdLimit = (1 << 28) - PostIdBase;

        /// <summary>The default hours: 05:00 to 21:00, Monday to Friday, a year.</summary>
        public static readonly OpeningHours DefaultHours = new OpeningHours(5 * 60, 21 * 60, OpeningHours.Weekdays);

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

        /// <summary>People on duty at once while it is open: its places, its gate, its flat yard. Not the hump's (<see cref="HumpPosts"/>).</summary>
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
            if (!HasHump(terminal))
            {
                int sorting = 0;
                foreach (TerminalTrack t in terminal.Tracks)
                {
                    if (t.Role == FreightTrackRole.Arrival || t.Role == FreightTrackRole.Departure || t.Role == FreightTrackRole.Bowl) sorting++;
                }

                posts += sorting * costs.Part(FreightPartKeys.FlatYard).Posts;
            }

            return posts;
        }

        /// <summary>People on duty at its hump day and night; 0 without one.</summary>
        public static float HumpPosts(TerminalModel terminal, FreightPartCosts costs) => HasHump(terminal) ? (costs ?? FreightPartCosts.Current).Part(FreightPartKeys.HumpCrest).Posts : 0f;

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

        /// <summary>A terminal's posts for the labour market, by its number; false when it has no jobs.</summary>
        public static bool TryPost(int terminalNumber, MapPoint at, float posts, double hoursPerYear, OpeningHours hours, StationStaffRules rules, out PublicPost post)
        {
            post = default;
            int jobs = Jobs(posts, hoursPerYear, rules);
            if (jobs <= 0) return false;
            post = new PublicPost { Id = PostId(terminalNumber), Position = at, Posts = StationStaffing.Split(jobs, rules), Hours = hours };
            return true;
        }

        public static int PostId(int terminalNumber) => PostIdBase + (int)((uint)terminalNumber % PostIdLimit);
    }
}
