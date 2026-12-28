using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// A region's edits to <see cref="FreightTrackRules"/>: single fields of single kinds, as a platform region does it.
    /// <c>field</c> is a name of <see cref="FreightTrackRules.Fields"/>, <c>limit</c> whether the edit is of the value
    /// that refuses, not of the preferred one.
    /// </summary>
    public sealed class FreightTrackRegion
    {
        public string Id = string.Empty;
        public string Inherits = string.Empty;
        public string[] Countries = Array.Empty<string>();
        public readonly List<(RailKind kind, string field, double value, bool limit)> Edits = new List<(RailKind, string, double, bool)>();
    }

    /// <summary>
    /// The limits of freight track (#1363), the ruleset's <c>freight_track</c> table: train length, grades and curves by
    /// what the track is for, the spacing of yard tracks and what a yard sorts in a day, per rail kind. The preferred
    /// value warns, the limit refuses. A kind takes a field it does not set from the kind it inherits, else from the
    /// game's own rules: the curve from <see cref="RailRules.ServiceMinRadius"/>, the grade of standing trains from
    /// <see cref="PlatformRules"/> (<c>parking_max_grade</c>), so freight and passenger stabling share one number, and
    /// the rest from <c>heavy</c>. Regions change single fields for the game's railway country.
    /// </summary>
    public sealed class FreightTrackRules
    {
        /// <summary>One field of the table: its name, whether it has a limit beside the preferred value, and the values it may take.</summary>
        public readonly struct TableField
        {
            public readonly string Key;
            public readonly bool HasLimit;
            public readonly double Min, Max;

            public TableField(string key, bool hasLimit, double min, double max)
            {
                Key = key;
                HasLimit = hasLimit;
                Min = min;
                Max = max;
            }
        }

        const int LengthField = 0, Parking = 1, LoopGrade = 2, BowlGrade = 3, HumpDescent = 4, Radius_ = 5, LoopRadius = 6, HumpRadius = 7,
            SpacingField = 8, LadderField = 9, Buffer = 10, Respot = 11, FlatPerTrack = 12, FlatMost = 13, HumpPerTrack = 14, HumpMost = 15,
            DirectShare = 16, SortingWait = 17;

        /// <summary>
        /// Every field. In a ruleset <c>min_radius</c> is the limit and <c>preferred_min_radius</c> the preferred value; a
        /// field without a limit has only the plain name.
        /// </summary>
        public static readonly TableField[] Fields =
        {
            new TableField("train_length", false, 50, 10_000),
            new TableField("parking_max_grade", true, 0, 0.1),
            new TableField("loop_max_grade", true, 0, 0.1),
            new TableField("bowl_max_grade", true, 0, 0.1),
            new TableField("hump_descent", true, 0, 0.2),
            new TableField("min_radius", true, 10, 10_000),
            new TableField("loop_min_radius", true, 10, 10_000),
            new TableField("hump_min_radius", true, 10, 10_000),
            new TableField("track_spacing", true, 2, 50),
            new TableField("ladder_spacing", true, 2, 50),
            new TableField("buffer_clearance", false, 0, 100),
            new TableField("respot_minutes", false, 0, 240),
            new TableField("sorted_flat_per_track", false, 0, 10_000),
            new TableField("sorted_flat_most", false, 0, 100_000),
            new TableField("sorted_hump_per_track", false, 0, 10_000),
            new TableField("sorted_hump_most", false, 0, 100_000),
            new TableField("wagonload_direct_share", false, 0, 10),
            new TableField("sorting_wait_hours", false, 0, 1_000),
        };

        /// <summary>A ruleset key ("min_radius", "preferred_min_radius") as a field and whether it is its limit; false for a name that is no field.</summary>
        public static bool TryKey(string key, out int field, out bool limit)
        {
            const string preferred = "preferred_";
            bool asPreferred = key != null && key.StartsWith(preferred, StringComparison.Ordinal);
            string name = asPreferred ? key.Substring(preferred.Length) : key;
            field = Array.FindIndex(Fields, f => f.Key == name);
            limit = field >= 0 && Fields[field].HasLimit && !asPreferred;
            return field >= 0 && (!asPreferred || Fields[field].HasLimit);
        }

        const int KindCount = (int)RailKind.VacuumTube + 1;

        // Per kind and field, NaN where the kind does not set it.
        double[,] m_Preferred = Unset();
        double[,] m_Limit = Unset();
        int[] m_Inherits = NoParents();
        List<FreightTrackRegion> m_Regions = new List<FreightTrackRegion>();

        static double[,] Unset()
        {
            var a = new double[KindCount, Fields.Length];
            for (int k = 0; k < KindCount; k++)
            {
                for (int f = 0; f < Fields.Length; f++) a[k, f] = double.NaN;
            }

            return a;
        }

        static int[] NoParents()
        {
            var a = new int[KindCount];
            for (int i = 0; i < a.Length; i++) a[i] = -1;
            return a;
        }

        // ---- the rules of the game in progress --------------------------------

        static FreightTrackRules s_Current;
        static FreightTrackRules s_RegionalFrom;
        static FreightTrackRules s_Regional;
        static string s_RegionalCountry;

        /// <summary>The rules of the game in progress, as the region of the game's country has them; never null.</summary>
        public static FreightTrackRules Current
        {
            get
            {
                FreightTrackRules rules = s_Current ??= Default();
                string country = GameSetup.Current?.RailCountry ?? string.Empty;
                if (country.Length == 0 || rules.m_Regions.Count == 0) return rules;
                if (!ReferenceEquals(s_RegionalFrom, rules) || !string.Equals(s_RegionalCountry, country, StringComparison.Ordinal))
                {
                    s_Regional = rules.ForCountry(country);
                    s_RegionalFrom = rules;
                    s_RegionalCountry = country;
                }

                return s_Regional;
            }
        }

        /// <summary>Sets the rules (null: the game's own).</summary>
        public static void Set(FreightTrackRules rules) => s_Current = rules;

        /// <summary>The game's own values (#1363 and its research).</summary>
        public static FreightTrackRules Default()
        {
            var r = new FreightTrackRules();
            void Heavy(int field, double preferred, double limit = double.NaN)
            {
                r.m_Preferred[(int)RailKind.Heavy, field] = preferred;
                r.m_Limit[(int)RailKind.Heavy, field] = limit;
            }

            Heavy(LengthField, 740);
            Heavy(Parking, 0); // Its limit is the platform rules'.
            Heavy(LoopGrade, 0, 0.005);
            Heavy(BowlGrade, 0.001, 0.004);
            Heavy(HumpDescent, 0.04, 0.055);
            Heavy(Radius_, 190, 100);
            Heavy(LoopRadius, 233, 200);
            Heavy(HumpRadius, 190, 100);
            Heavy(SpacingField, 4.5, 4);
            Heavy(LadderField, 6.1, 4.5);
            Heavy(Buffer, 10);
            Heavy(Respot, 10);
            Heavy(FlatPerTrack, 50);
            Heavy(FlatMost, 1_500);
            Heavy(HumpPerTrack, 75);
            Heavy(HumpMost, 3_000);
            Heavy(DirectShare, 0.5);
            Heavy(SortingWait, 24);
            r.SetInherits(RailKind.Commuter, RailKind.Heavy);

            FreightTrackRegion Region(string id, params string[] countries)
            {
                var region = new FreightTrackRegion { Id = id, Countries = countries };
                return region;
            }

            FreightTrackRegion us = Region("us", "US", "CA");
            us.Edits.Add((RailKind.Heavy, "train_length", 2_400, false));
            us.Edits.Add((RailKind.Heavy, "min_radius", 146, true));
            us.Edits.Add((RailKind.Heavy, "track_spacing", 4.3, false));
            us.Edits.Add((RailKind.Heavy, "loop_max_grade", 0.002, true));
            FreightTrackRegion cis = Region("cis", "RU", "BY", "KZ", "UZ", "KG", "TJ", "TM", "AM", "AZ");
            cis.Edits.Add((RailKind.Heavy, "train_length", 1_050, false));
            cis.Edits.Add((RailKind.Heavy, "parking_max_grade", 0.0015, false));
            FreightTrackRegion china = Region("china", "CN");
            china.Edits.Add((RailKind.Heavy, "train_length", 850, false));
            FreightTrackRegion india = Region("india", "IN");
            india.Edits.Add((RailKind.Heavy, "train_length", 650, false));
            FreightTrackRegion australia = Region("australia", "AU");
            australia.Edits.Add((RailKind.Heavy, "train_length", 1_800, false));
            FreightTrackRegion japan = Region("japan", "JP");
            japan.Edits.Add((RailKind.Heavy, "train_length", 520, false));
            r.SetRegions(new List<FreightTrackRegion> { us, cis, china, india, australia, japan });
            return r;
        }

        // ---- values ---------------------------------------------------------------

        /// <summary>Sets one value of one kind; NaN unsets it.</summary>
        public void SetValue(RailKind kind, int field, bool limit, double value) => (limit ? m_Limit : m_Preferred)[(int)kind, field] = value;

        /// <summary>What a kind itself sets for a field, NaN for nothing.</summary>
        public double OwnValue(RailKind kind, int field, bool limit) => (limit ? m_Limit : m_Preferred)[(int)kind, field];

        /// <summary>The kind another takes the fields from that it does not set, or null.</summary>
        public RailKind? InheritsOf(RailKind kind) => m_Inherits[(int)kind] < 0 ? (RailKind?)null : (RailKind)m_Inherits[(int)kind];

        /// <summary>Sets the kind a kind inherits (null: none); throws <see cref="ArgumentException"/> for a loop.</summary>
        public void SetInherits(RailKind kind, RailKind? from)
        {
            for (int k = from.HasValue ? (int)from.Value : -1; k >= 0; k = m_Inherits[k])
            {
                if (k == (int)kind) throw new ArgumentException($"{kind.Key()} inherits itself");
            }

            m_Inherits[(int)kind] = from.HasValue ? (int)from.Value : -1;
        }

        double Value(RailKind kind, int field, bool limit)
        {
            double[,] values = limit ? m_Limit : m_Preferred;
            for (int k = (int)kind; k >= 0; k = m_Inherits[k])
            {
                if (!double.IsNaN(values[k, field])) return values[k, field];
            }

            return double.NaN;
        }

        double Heavy_(int field, bool limit = false) => Value(RailKind.Heavy, field, limit);

        // A pair where either may be missing; the preferred value is never looser than the limit.
        static Limit AtMost(double preferred, double hard, double fallback)
        {
            if (double.IsNaN(hard)) hard = fallback;
            if (double.IsNaN(preferred)) preferred = hard;
            return Limit.AtMost((float)Math.Min(preferred, hard), (float)hard);
        }

        static Limit AtLeast(double preferred, double hard, double fallback)
        {
            if (double.IsNaN(hard)) hard = fallback;
            if (double.IsNaN(preferred)) preferred = hard;
            return Limit.AtLeast((float)Math.Max(preferred, hard), (float)hard);
        }

        /// <summary>The usual freight train, metres: what a terminal makes its trains up to. Never refused.</summary>
        public float TrainLength => (float)Heavy_(LengthField);

        /// <summary>Metres of a yard track a train cannot use: the buffer stop and the clearance at the points.</summary>
        public float BufferClearance => (float)Heavy_(Buffer);

        /// <summary>Seconds each cut of a train longer than a loading track takes to move onto its next one [T2].</summary>
        public int RespotSeconds => (int)Math.Round(Heavy_(Respot) * 60);

        /// <summary>
        /// The steepest a track may be for its use, as a fraction: a standing train's (by default the platform rules'
        /// <c>parking_max_grade</c> of the kind), a loop's, a bowl's, a hump's fall. <see cref="Limit.None"/> for ordinary
        /// track and for kinds that stand on their line's grade (rack).
        /// </summary>
        public Limit Grade(FreightTrackRole role, RailKind kind)
        {
            switch (role)
            {
                case FreightTrackRole.None:
                    return Limit.None;
                case FreightTrackRole.Loop:
                    return Or(kind, LoopGrade);
                case FreightTrackRole.Bowl:
                    return Or(kind, BowlGrade);
                case FreightTrackRole.Hump:
                    return Or(kind, HumpDescent);
                default:
                    double hard = Value(kind, Parking, true);
                    if (double.IsNaN(hard))
                    {
                        Limit platforms = PlatformRules.Current.Kind(PlatformKinds.OfRail(kind)).ParkingGradeLimit(drawing: false);
                        if (platforms.IsNone) return Limit.None;
                        hard = platforms.Hard;
                    }

                    return AtMost(Value(kind, Parking, false), hard, hard);
            }

            Limit Or(RailKind k, int field)
            {
                double most = Value(k, field, true);
                return double.IsNaN(most) ? AtMost(Heavy_(field), Heavy_(field, true), 0) : AtMost(Value(k, field, false), most, most);
            }
        }

        /// <summary>The tightest curve a track may have for its use, metres: by default the kind's station and yard curve (<see cref="RailRules.ServiceMinRadius"/>).</summary>
        public Limit Radius(FreightTrackRole role, RailKind kind)
        {
            if (role == FreightTrackRole.None) return Limit.AtLeast(0f, 0f);
            int field = role == FreightTrackRole.Loop ? LoopRadius : role == FreightTrackRole.Hump ? HumpRadius : Radius_;
            double hard = Value(kind, field, true);
            return AtLeast(Value(kind, field, false), hard, double.IsNaN(hard) ? RailRules.Current.ServiceMinRadius(kind) : hard);
        }

        /// <summary>Metres between the centre lines of neighbouring yard tracks, and at the ends of a yard, where people walk between trains.</summary>
        public Limit Spacing => AtLeast(Heavy_(SpacingField), Heavy_(SpacingField, true), 0);
        public Limit LadderSpacing => AtLeast(Heavy_(LadderField), Heavy_(LadderField, true), 0);

        /// <summary>
        /// Wagons a yard sorts in a day, a figure for its card (#1363): each sorting track below a hump, or each track of
        /// a flat yard, up to the most a hump or a flat yard works.
        /// </summary>
        public int WagonsSorted(int flatTracks, int bowlTracks, bool hump)
        {
            double sorted = hump
                ? Math.Min(Math.Max(0, bowlTracks) * Heavy_(HumpPerTrack), Heavy_(HumpMost))
                : Math.Min(Math.Max(0, flatTracks) * Heavy_(FlatPerTrack), Heavy_(FlatMost));
            return (int)Math.Round(sorted);
        }

        /// <summary>The share of a whole train of one class from which goods go by a direct train and not by a sorting yard (#1364, <see cref="WagonloadChoice"/>).</summary>
        public double WagonloadDirectShare => Heavy_(DirectShare);

        /// <summary>The longest a sorting yard may be behind, seconds of the trains' clock, before new goods go direct where they can (#1364).</summary>
        public long SortingWaitSeconds => (long)Math.Round(Heavy_(SortingWait) * 3_600);

        // ---- regions ---------------------------------------------------------------

        public IReadOnlyList<FreightTrackRegion> Regions => m_Regions;

        /// <summary>The region these rules were made for, or empty.</summary>
        public string Region { get; private set; } = string.Empty;

        /// <summary>
        /// Sets the regions. Each <c>inherits</c> must name another region, without a loop, each country may be in one
        /// region only and each edit must name a field; throws <see cref="ArgumentException"/> otherwise.
        /// </summary>
        public void SetRegions(List<FreightTrackRegion> regions)
        {
            var list = new List<FreightTrackRegion>(regions ?? new List<FreightTrackRegion>());
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var countries = new HashSet<string>(StringComparer.Ordinal);
            foreach (FreightTrackRegion r in list)
            {
                if (!ids.Add(r.Id)) throw new ArgumentException($"region '{r.Id}' is named twice");
                foreach (string c in r.Countries)
                {
                    if (!countries.Add(c)) throw new ArgumentException($"country '{c}' is in two freight track regions");
                }

                foreach ((RailKind _, string field, double _, bool limit) in r.Edits)
                {
                    int f = Array.FindIndex(Fields, x => x.Key == field);
                    if (f < 0 || (limit && !Fields[f].HasLimit)) throw new ArgumentException($"region '{r.Id}' sets '{field}', which is no such field");
                }
            }

            foreach (FreightTrackRegion r in list)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal) { r.Id };
                for (string parent = r.Inherits; !string.IsNullOrEmpty(parent);)
                {
                    FreightTrackRegion p = list.Find(x => x.Id == parent) ?? throw new ArgumentException($"region '{r.Id}' inherits '{parent}', which is not a region");
                    if (!seen.Add(p.Id)) throw new ArgumentException($"region '{r.Id}' inherits itself through '{parent}'");
                    parent = p.Inherits;
                }
            }

            m_Regions = list;
        }

        /// <summary>The rules as a country's region has them: the regions it inherits first, then its own; these when it has none.</summary>
        public FreightTrackRules ForCountry(string country)
        {
            string c = RailRules.CleanCountry(country);
            FreightTrackRegion region = c.Length == 0 ? null : m_Regions.Find(r => Array.IndexOf(r.Countries, c) >= 0);
            if (region == null) return this;
            var chain = new List<FreightTrackRegion>();
            for (FreightTrackRegion r = region; r != null; r = string.IsNullOrEmpty(r.Inherits) ? null : m_Regions.Find(x => x.Id == r.Inherits)) chain.Insert(0, r);

            FreightTrackRules result = Clone();
            foreach (FreightTrackRegion r in chain)
            {
                foreach ((RailKind kind, string field, double value, bool limit) in r.Edits)
                {
                    result.SetValue(kind, Array.FindIndex(Fields, x => x.Key == field), limit, value);
                }
            }

            result.Region = region.Id;
            return result;
        }

        public FreightTrackRules Clone()
        {
            var c = (FreightTrackRules)MemberwiseClone();
            c.m_Preferred = (double[,])m_Preferred.Clone();
            c.m_Limit = (double[,])m_Limit.Clone();
            c.m_Inherits = (int[])m_Inherits.Clone();
            c.m_Regions = new List<FreightTrackRegion>(m_Regions);
            return c;
        }

        // ---- reasons ----------------------------------------------------------------

        // TRANSLATORS: warning while drawing a track in a freight yard: it curves more than is good for freight wagons.
        public static readonly string TighterThanPreferred = Translations.Mark("Tighter than freight track should be");
        // TRANSLATORS: why a track in a freight yard cannot be drawn there: it curves more than freight wagons can take.
        public static readonly string TooTight = Translations.Mark("Too tight a curve for freight track");
        // TRANSLATORS: warning while drawing a track in a freight yard: it slopes more than it should where wagons are left standing.
        public static readonly string SteeperThanPreferred = Translations.Mark("Steeper than a yard track should be");
        // TRANSLATORS: why a track in a freight yard cannot be drawn there: wagons left standing on it could roll away.
        public static readonly string TooSteep = Translations.Mark("Too steep: standing wagons could roll away");
        // TRANSLATORS: why the track over a freight yard's hump (a small hill wagons roll down from) cannot be drawn there.
        public static readonly string HumpTooSteep = Translations.Mark("The hump falls too steeply");
        // TRANSLATORS: warning while drawing the tracks of a freight yard: they are close together.
        public static readonly string CloserThanPreferred = Translations.Mark("Closer together than yard tracks should be");
        // TRANSLATORS: why the tracks of a freight yard cannot be drawn there: wagons on them would touch.
        public static readonly string TooClose = Translations.Mark("The tracks are too close together");
    }
}
