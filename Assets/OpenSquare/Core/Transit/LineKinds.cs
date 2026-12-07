using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The kind of a line, chosen when it is made: a <see cref="TransitMode"/>
    /// (bus, tram, metro, commuter rail, intercity, high-speed...). It decides
    /// which depot the line runs from, the first vehicle it gets (the
    /// catalog's first of the mode on the market) and its starting timetable;
    /// afterwards the line's kind is its vehicle's mode, so choosing a vehicle
    /// of another kind in the lines panel changes it. Left unchosen
    /// ("automatic"), a line takes its depot's usual kind; a train line the
    /// first rail kind whose trains fit every station and reach every leg, so
    /// a line on metro track becomes a metro line. See docs/TRANSIT.md.
    /// </summary>
    public static class LineKinds
    {
        /// <summary>Every kind a line can be made as, in the order the line tool offers them: the systems with <see cref="TransitSystem.LineTool"/>.</summary>
        public static IReadOnlyList<TransitMode> All => TransitSystems.Current.LineKinds;

        /// <summary>The kind a line from this depot gets when none is chosen and nothing else fits: the first system <see cref="TransitSystem.DefaultAt"/> it, else buses.</summary>
        public static TransitMode DefaultFor(TransportFacilityKind depot)
        {
            foreach (TransitSystem s in TransitSystems.Current.All)
            {
                if (s.IsDefaultAt(depot)) return s.Mode;
            }

            return TransitMode.Bus;
        }

        /// <summary>
        /// The kinds an automatic line from this depot tries, best first: the
        /// systems with an <see cref="TransitSystem.AutomaticRank"/> that run
        /// from it (every train kind from a train depot, commuter first, as it
        /// was the only one), else its <see cref="DefaultFor(TransportFacilityKind)"/>.
        /// </summary>
        public static IReadOnlyList<TransitMode> AutomaticFor(TransportFacilityKind depot)
        {
            TransitSystemSet set = TransitSystems.Current;
            List<TransitMode> kinds = null;
            foreach (TransitMode m in set.Ranked)
            {
                if (set.Of(m).RunsFrom(depot)) (kinds ??= new List<TransitMode>()).Add(m);
            }

            return kinds != null ? (IReadOnlyList<TransitMode>)kinds : new[] { DefaultFor(depot) };
        }

        /// <summary>
        /// Whether a line of this kind runs from this depot (its system's
        /// <see cref="TransitSystem.Depots"/>): trams from a tram depot, trains
        /// (light rail, metro and main-line kinds) from a train depot, road
        /// vehicles from a bus depot, coaches from a coach terminal.
        /// </summary>
        public static bool RunsFrom(TransitMode mode, TransportFacilityKind depot) => TransitSystems.Of(mode).RunsFrom(depot);

        /// <summary>Why a line of this kind cannot run from this depot, or null when it can. Untranslated.</summary>
        public static string DepotReason(TransitMode mode, TransportFacilityKind depot)
        {
            if (RunsFrom(mode, depot))
            {
                return null;
            }

            // The system says why (its depot_refusal, #434); at a coach terminal a road or water system is told what the terminal runs.
            TransitSystem s = TransitSystems.Of(mode);
            if (depot == TransportFacilityKind.CoachTerminal && s.Guideway != Guideway.Rail)
            {
                return Translations.Mark("A coach terminal's lines run coaches.");
            }

            return s.DepotRefusal ?? Translations.Mark("No depot runs this kind of line yet.");
        }

        /// <summary>
        /// Whether a line of this kind runs from a depot of this type: a depot
        /// with yards (<see cref="TransportFacilityType.Yards"/>, issue #433)
        /// runs only the kinds of its yards (metro trains from a metro depot,
        /// main-line trains from a train depot, each yard of a combined site
        /// its own system); one without runs what its kind does
        /// (<see cref="RunsFrom(TransitMode, TransportFacilityKind)"/>).
        /// </summary>
        public static bool RunsFrom(TransitMode mode, TransportFacilityType depot) =>
            depot != null && (depot.Yards == null ? RunsFrom(mode, depot.Kind) : DepotYards.IndexOf(depot, mode) >= 0);

        /// <summary>Why a line of this kind cannot run from a depot of this type, or null when it can. Untranslated.</summary>
        public static string DepotReason(TransitMode mode, TransportFacilityType depot)
        {
            if (depot == null || RunsFrom(mode, depot))
            {
                return null;
            }

            if (depot.Yards == null || TrainRoutes.KindOf(mode) == null)
            {
                return DepotReason(mode, depot.Kind);
            }

            return TransitSystems.Of(mode).YardRefusal ?? Translations.Mark("This depot has no yard for this kind of train.");
        }

        /// <summary>The first system on street track (<see cref="TransitSystem.StreetTrack"/>: trams), or null when none is.</summary>
        public static TransitMode? StreetKind
        {
            get
            {
                foreach (TransitSystem s in TransitSystems.Current.All)
                {
                    if (s.StreetTrack) return s.Mode;
                }

                return null;
            }
        }

        /// <summary>The first system on street track a depot of this type has a yard for (a combined site's tram yard, #433), or null.</summary>
        public static TransitMode? StreetKindAt(TransportFacilityType depot)
        {
            if (depot?.Yards == null) return null;
            foreach (TransitSystem s in TransitSystems.Current.All)
            {
                if (s.StreetTrack && DepotYards.IndexOf(depot, s.Mode) >= 0) return s.Mode;
            }

            return null;
        }

        /// <summary>The kinds an automatic line from a depot of this type tries, best first: its kind's, kept to those its yards take.</summary>
        public static IReadOnlyList<TransitMode> AutomaticFor(TransportFacilityType depot)
        {
            if (depot == null)
            {
                return new[] { TransitMode.Bus };
            }

            if (depot.Yards == null)
            {
                return AutomaticFor(depot.Kind);
            }

            var kinds = new List<TransitMode>();
            foreach (TransitMode m in AutomaticFor(depot.Kind))
            {
                if (RunsFrom(m, depot)) kinds.Add(m);
            }

            // A yard's kind the depot's kind does not try (a rack yard): after them, in the yards' order.
            for (int i = 0; i < depot.Yards.Length; i++)
            {
                if (TryParse(depot.Yards[i], out TransitMode m) && !kinds.Contains(m)) kinds.Add(m);
            }

            return kinds.Count > 0 ? kinds : AutomaticFor(depot.Kind);
        }

        /// <summary>
        /// The timetable a new line of this kind starts with, or null for the
        /// standard urban timetable (<see cref="Timetable.UrbanDefault"/>):
        /// metros run often, commuter trains every quarter of an hour in the
        /// peaks, intercity and high-speed trains at clock-face times, coaches hourly.
        /// </summary>
        public static Timetable DefaultTimetable(TransitMode mode) => TransitSystems.Of(mode).Timetable switch
        {
            "frequent" => Timetable.Frequent(),
            "suburban" => Timetable.Suburban(),
            "intercity" => Intercity(),
            "high-speed" => HighSpeed(),
            _ => null,
        };

        /// <summary>A train an hour on weekdays from 6 to 22, every two hours at weekends, at the same minutes past the hour.</summary>
        public static Timetable Intercity()
        {
            var t = new Timetable { Kind = TimetableKind.ClockFace };
            t.SetPeriods(ServiceDay.Weekday, new[] { new ServicePeriod(6 * 60, 22 * 60, 60 * 60) });
            t.SetPeriods(ServiceDay.Saturday, new[] { new ServicePeriod(7 * 60, 22 * 60, 120 * 60) });
            t.SetPeriods(ServiceDay.Sunday, new[] { new ServicePeriod(7 * 60, 22 * 60, 120 * 60) });
            return t;
        }

        /// <summary>A train an hour in the weekday peaks (7-10, 16-20), every two hours otherwise from 6 to 22 and at weekends.</summary>
        public static Timetable HighSpeed()
        {
            var t = new Timetable { Kind = TimetableKind.ClockFace };
            t.SetPeriods(ServiceDay.Weekday, new[]
            {
                new ServicePeriod(6 * 60, 7 * 60, 120 * 60),
                new ServicePeriod(7 * 60, 10 * 60, 60 * 60),
                new ServicePeriod(10 * 60, 16 * 60, 120 * 60),
                new ServicePeriod(16 * 60, 20 * 60, 60 * 60),
                new ServicePeriod(20 * 60, 22 * 60, 120 * 60),
            });
            t.SetPeriods(ServiceDay.Saturday, new[] { new ServicePeriod(7 * 60, 22 * 60, 120 * 60) });
            t.SetPeriods(ServiceDay.Sunday, new[] { new ServicePeriod(7 * 60, 22 * 60, 120 * 60) });
            return t;
        }

        /// <summary>The kind's name in the line tool (its system's <see cref="TransitSystem.Name"/>), untranslated.</summary>
        public static string Name(TransitMode mode) => TransitSystems.Of(mode).Name ?? TransitSystems.Of(mode).Id;

        /// <summary>
        /// The kind from a word, as the console and scripts write it ("metro",
        /// "commuter", "intercity", "high_speed"...): a kind of line's system id
        /// or one of its <see cref="TransitSystem.Aliases"/>; false when it names none.
        /// </summary>
        public static bool TryParse(string text, out TransitMode mode)
        {
            mode = TransitMode.Bus;
            TransitSystem s = TransitSystems.Current.LineKind(text?.Trim().ToLowerInvariant().Replace('-', '_'));
            if (s == null) return false;
            mode = s.Mode;
            return true;
        }
    }
}
