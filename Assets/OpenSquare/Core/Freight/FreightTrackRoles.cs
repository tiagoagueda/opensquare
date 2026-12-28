using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// What a stretch of track is for in a freight yard (#1363). Any track can have one; a segment without is ordinary
    /// track. Not <see cref="Rail.TrackRole"/>, which says how trains use a line's tracks. Saved: append only.
    /// </summary>
    public enum FreightTrackRole : byte
    {
        None = 0,
        /// <summary>Trains come in here and wait to be worked.</summary>
        Arrival = 1,
        /// <summary>Trains made up here wait to leave.</summary>
        Departure = 2,
        /// <summary>Trains are loaded and unloaded here: loading places stand beside it.</summary>
        Loading = 3,
        /// <summary>Trains and wagons wait here.</summary>
        Holding = 4,
        /// <summary>A firm's own track.</summary>
        Siding = 5,
        /// <summary>A balloon loop a train is worked on as it rolls, or turns on.</summary>
        Loop = 6,
        /// <summary>A sorting track below a hump.</summary>
        Bowl = 7,
        /// <summary>The track over a hump.</summary>
        Hump = 8,
        /// <summary>Locomotives and wagons are kept here.</summary>
        Depot = 9,
    }

    public static class FreightTrackRoles
    {
        /// <summary>Every role a track can be given, in the order the tools show them.</summary>
        public static readonly FreightTrackRole[] All =
        {
            FreightTrackRole.Arrival, FreightTrackRole.Departure, FreightTrackRole.Loading, FreightTrackRole.Holding, FreightTrackRole.Siding,
            FreightTrackRole.Loop, FreightTrackRole.Bowl, FreightTrackRole.Hump, FreightTrackRole.Depot,
        };

        public static bool IsValid(FreightTrackRole r) => r <= FreightTrackRole.Depot;

        /// <summary>Whether a terminal's trains stand on it (they count in the trains it holds).</summary>
        public static bool HoldsTrains(FreightTrackRole r) =>
            r == FreightTrackRole.Arrival || r == FreightTrackRole.Departure || r == FreightTrackRole.Loading || r == FreightTrackRole.Holding;

        /// <summary>Whether it is there for trains to wait on for a loading track. They wait on others that hold trains too, but nobody lays those for it.</summary>
        public static bool ForWaiting(FreightTrackRole r) => r == FreightTrackRole.Arrival || r == FreightTrackRole.Holding;

        /// <summary>Whether wagons are left standing on it, so that <c>parking_max_grade</c> judges it.</summary>
        public static bool Parks(FreightTrackRole r) => HoldsTrains(r) || r == FreightTrackRole.Siding || r == FreightTrackRole.Depot;

        /// <summary>Whether the yard brush keeps the wider ladder spacing beside it: people walk between trains there.</summary>
        public static bool WantsLadder(FreightTrackRole r) => r == FreightTrackRole.Arrival || r == FreightTrackRole.Departure || r == FreightTrackRole.Bowl;

        /// <summary>The role's name, English, translated when shown.</summary>
        public static string Name(FreightTrackRole r) => r switch
        {
            FreightTrackRole.Arrival => ArrivalName,
            FreightTrackRole.Departure => DepartureName,
            FreightTrackRole.Loading => LoadingName,
            FreightTrackRole.Holding => HoldingName,
            FreightTrackRole.Siding => SidingName,
            FreightTrackRole.Loop => LoopName,
            FreightTrackRole.Bowl => BowlName,
            FreightTrackRole.Hump => HumpName,
            FreightTrackRole.Depot => DepotName,
            _ => NoneName,
        };

        // TRANSLATORS: what a railway track in a freight yard is for; no particular use, ordinary track.
        static readonly string NoneName = Translations.Mark("Ordinary track");
        // TRANSLATORS: what a railway track in a freight yard is for; freight trains come in on it.
        static readonly string ArrivalName = Translations.Mark("Arrival track");
        // TRANSLATORS: what a railway track in a freight yard is for; freight trains leave from it.
        static readonly string DepartureName = Translations.Mark("Departure track");
        // TRANSLATORS: what a railway track in a freight yard is for; trains are loaded and unloaded on it.
        static readonly string LoadingName = Translations.Mark("Loading track");
        // TRANSLATORS: what a railway track in a freight yard is for; trains wait on it.
        static readonly string HoldingName = Translations.Mark("Holding track");
        // TRANSLATORS: what a railway track is for; a firm's own track, where its trains are loaded.
        static readonly string SidingName = Translations.Mark("Firm's siding");
        // TRANSLATORS: what a railway track in a freight yard is for; a circle of track on which a train turns or is loaded while it rolls slowly.
        static readonly string LoopName = Translations.Mark("Loop track");
        // TRANSLATORS: what a railway track in a freight yard is for; wagons roll down into it from the hump (a small hill) and are sorted into trains.
        static readonly string BowlName = Translations.Mark("Sorting track");
        // TRANSLATORS: what a railway track in a freight yard is for; it goes over the hump, a small hill that wagons roll down from to be sorted.
        static readonly string HumpName = Translations.Mark("Hump track");
        // TRANSLATORS: what a railway track is for; locomotives and wagons are kept on it.
        static readonly string DepotName = Translations.Mark("Depot track");
    }
}
