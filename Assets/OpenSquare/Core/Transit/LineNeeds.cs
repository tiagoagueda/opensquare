using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// What one kind of line or service needs, as <c>core.transport/transport/line-needs.toml</c>
    /// gives it (issue #829, from #609): a table named by the kind's id (a
    /// transit system's id, or "lift" and "air" for what is not a system), with
    /// its English <see cref="Name"/> and its <see cref="Needs"/>, words of
    /// <see cref="LineNeeds.Words"/>.
    /// </summary>
    public sealed class LineNeedList
    {
        public string Id;

        /// <summary>English, translated when shown.</summary>
        public string Name;

        /// <summary>The words of what must be there, in the order they are met.</summary>
        public string[] Needs;
    }

    /// <summary>
    /// What a kind of line needs before it runs (issue #829, from #609). The
    /// lists are package data (<see cref="LineNeedList"/>, line-needs.toml),
    /// one for each kind the line tool makes and for ferries, monorails, cable
    /// cars, funiculars, street lifts and air services, which their own tools
    /// build whole. The depot and stop types declare their own needs
    /// (<see cref="TransportNeeds"/>); this is the same list seen from the
    /// line's side, and the check that a line's depot and stops are ones the
    /// kind can use at all (a tram line from a bus depot, a metro line calling
    /// at a bus stop). Pure, so tested in .NET.
    /// </summary>
    public static class LineNeeds
    {
        /// <summary>A depot that runs this kind of line.</summary>
        public const string Depot = "depot";
        /// <summary>Two stops (road kinds) or stations (train kinds) to call at.</summary>
        public const string Stops = "stops";
        /// <summary>Two piers at the water's edge (ferries).</summary>
        public const string Piers = "piers";
        /// <summary>Two stations to call at, where no stop or depot comes into it (monorails, cable cars, funiculars).</summary>
        public const string Stations = "stations";
        /// <summary>A beam on piers between the stations (monorails).</summary>
        public const string Beam = "beam";
        /// <summary>Towers and a cable between the stations (cable cars).</summary>
        public const string Cable = "cable";
        /// <summary>Track up a slope between the stations (funiculars).</summary>
        public const string Slope = "slope";
        /// <summary>A lower street and an upper one to join (street lifts).</summary>
        public const string Levels = "levels";
        /// <summary>Two helipads, heliports or airports to fly between (air services).</summary>
        public const string Pads = "pads";

        /// <summary>The words a list may use.</summary>
        public static readonly IReadOnlyList<string> Words = new[] { Depot, Stops, Piers, Stations, Beam, Cable, Slope, Levels, Pads };

        static IReadOnlyList<LineNeedList> s_Lists;

        /// <summary>
        /// Puts the lists of a game's packages in play; null or empty goes back
        /// to the built-in rule (a depot and two stops for every kind the line
        /// tool makes, nothing for the others).
        /// </summary>
        public static void Use(IReadOnlyList<LineNeedList> lists) => s_Lists = lists == null || lists.Count == 0 ? null : lists;

        /// <summary>Adds to <paramref name="problems"/> what is wrong with a list: no needs, or a word that is not one of <see cref="Words"/>.</summary>
        public static void Check(LineNeedList list, List<string> problems)
        {
            if (list.Needs == null || list.Needs.Length == 0)
            {
                problems.Add("'needs' must name at least one need");
                return;
            }

            foreach (string need in list.Needs)
            {
                if (!Words.Contains(need)) problems.Add($"'{need}' is not a need of a line ({string.Join(", ", Words)})");
            }
        }

        /// <summary>Every list in play, in the order the files give them (without files: each kind the line tool makes, a depot and two stops).</summary>
        public static IReadOnlyList<LineNeedList> All
        {
            get
            {
                if (s_Lists != null) return s_Lists;
                var lists = new List<LineNeedList>();
                foreach (TransitSystem s in TransitSystems.Current.All)
                {
                    if (s.LineTool) lists.Add(new LineNeedList { Id = s.Id, Name = s.Name, Needs = new[] { Depot, Stops } });
                }

                return lists;
            }
        }

        /// <summary>The list with this id (a transit system's, "lift" or "air"), or null when none is given.</summary>
        public static LineNeedList Find(string id)
        {
            foreach (LineNeedList list in All)
            {
                if (list.Id == id) return list;
            }

            return null;
        }

        /// <summary>Whether the kind is one the line tool makes, so its depot and stops can be checked.</summary>
        public static bool Covers(TransitMode mode)
        {
            for (int i = 0; i < LineKinds.All.Count; i++)
            {
                if (LineKinds.All[i] == mode) return true;
            }

            return false;
        }

        /// <summary>The needs of the kind with this id, in the order they are met; empty for a kind no list names.</summary>
        public static IReadOnlyList<string> Of(string id)
        {
            LineNeedList list = Find(id);
            if (list != null) return list.Needs;
            TransitSystem s = TransitSystems.Find(id);
            return s != null && s.LineTool && s_Lists != null ? new[] { Depot, Stops } : new string[0];
        }

        /// <summary>The needs of a kind of line, in the order they are met; empty for a kind no list names.</summary>
        public static IReadOnlyList<string> Of(TransitMode mode) => Of(TransitSystems.Of(mode).Id);

        /// <summary>Whether the kind calls at rail stations (trains) rather than at stops on a street.</summary>
        public static bool AtStations(TransitMode mode) => TrainRoutes.KindOf(mode) != null;

        /// <summary>What a need of a kind of line says, translated.</summary>
        public static string Text(TransitMode mode, string need) => Text(TransitSystems.Of(mode).Id, need);

        /// <summary>What a need of the kind with this id says, translated.</summary>
        public static string Text(string id, string need)
        {
            switch (need)
            {
                case Depot: return Translations.T("A depot that runs this kind of line");
                case Piers: return Translations.T("Two piers at the water's edge, in water deep enough");
                case Stations: return Translations.T("Two stations to call at");
                case Beam: return Translations.T("A beam on piers between the stations");
                case Cable: return Translations.T("Towers and a cable between the stations");
                case Slope: return Translations.T("Track up a slope between the stations");
                case Levels: return Translations.T("A lower street and an upper one to join");
                case Pads: return Translations.T("Two helipads, heliports or airports to fly between");
                default:
                    TransitSystem s = TransitSystems.Find(id);
                    return s != null && AtStations(s.Mode) ? Translations.T("Two rail stations to call at") : Translations.T("Two stops to call at");
            }
        }

        /// <summary>The checklist for the line tool's hint, or null for a kind with none.</summary>
        public static string Hint(TransitMode mode) => Hint(TransitSystems.Of(mode).Id);

        /// <summary>The checklist of the kind with this id, or null for a kind with none.</summary>
        public static string Hint(string id)
        {
            IReadOnlyList<string> needs = Of(id);
            if (needs.Count == 0) return null;
            var parts = new List<string>();
            foreach (string need in needs) parts.Add(Text(id, need));
            return Translations.T("To work, this needs:") + " " + string.Join(" · ", parts);
        }

        /// <summary>
        /// Whether a line of this kind may call at a stop or station of this type:
        /// trains at rail stations (a vacuum tube's pods only where there are airlocks),
        /// the road kinds and trams at bus stops and coach terminals. An unknown type passes.
        /// </summary>
        public static bool CallsAt(TransitMode mode, TransportFacilityType stop)
        {
            if (stop == null || !Covers(mode)) return true;
            if (AtStations(mode)) return stop.Kind == TransportFacilityKind.RailStation && RailStations.CallsAt(stop, mode);
            return stop.Kind == TransportFacilityKind.BusStop || stop.Kind == TransportFacilityKind.CoachTerminal;
        }

        /// <summary>
        /// Why a line of this kind cannot use this depot and these stops, or null
        /// when it can. A line from a depot without a yard of its kind that was
        /// made before depots were per system keeps running
        /// (<see cref="DepotYards.SharesDepot"/>). Untranslated.
        /// </summary>
        public static string Problem(TransitMode mode, TransportFacilityType depot, IReadOnlyList<TransportFacilityType> stops)
        {
            if (!Covers(mode)) return null;
            if (depot != null && !LineKinds.RunsFrom(mode, depot) && !DepotYards.SharesDepot(mode, depot))
            {
                return LineKinds.DepotReason(mode, depot);
            }

            if (stops != null)
            {
                for (int i = 0; i < stops.Count; i++)
                {
                    if (!CallsAt(mode, stops[i]))
                    {
                        return AtStations(mode) ? Translations.Mark("A train line calls only at rail stations.") : Translations.Mark("A road line or tram calls only at bus stops.");
                    }
                }
            }

            return null;
        }
    }
}
