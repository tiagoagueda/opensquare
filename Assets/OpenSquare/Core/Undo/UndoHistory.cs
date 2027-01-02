using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Undo
{
    /// <summary>What an undo takes back (issue #484).</summary>
    public enum UndoKind : byte
    {
        /// <summary>A road, street or track drawn with the road tool.</summary>
        Road = 0,

        /// <summary>A grid of streets (the grid tool).</summary>
        StreetGrid = 1,

        /// <summary>Zoning painted or laid over an area.</summary>
        Zoning = 2,

        /// <summary>Props and trees placed by hand.</summary>
        Props = 3,

        /// <summary>A public service building.</summary>
        ServiceBuilding = 4,

        /// <summary>A drawn utility line: a power line, a cable, a main (issue #902).</summary>
        UtilityLine = 5,

        /// <summary>A utility facility: a plant, a substation, a pump (issue #902).</summary>
        UtilityFacility = 6,

        /// <summary>A stop, a depot or a car park (issue #902).</summary>
        TransportFacility = 7,

        /// <summary>A platform drawn or reshaped with the station tool (#1389).</summary>
        Platform = 8,

        /// <summary>A station part placed with the station tool's parts mode: stairs, a lift, a footbridge, a hall (#1390).</summary>
        StationPart = 9,

        /// <summary>Pipes, cables or wires changed to another type or voltage from a line's card (issue #435).</summary>
        LineChange = 10,

        /// <summary>Stretches of road or track rebuilt from their card: electrified, walled, a line laid under them (issue #435).</summary>
        SectionChange = 11,

        /// <summary>Props and trees put back after an area bulldoze took them (issue #828; 12 is reserved for another lane).</summary>
        AreaClear = 13,

        /// <summary>Stops, stations, depots and car parks put back after an area bulldoze took them (M13 wave 2).</summary>
        AreaClearStops = 14,

        /// <summary>Walls put back after an area bulldoze took them (M13 wave 2).</summary>
        AreaClearWalls = 15,

        /// <summary>Canals put back after an area bulldoze took them (M13 wave 2).</summary>
        AreaClearCanals = 16,

        /// <summary>A canal lock or weir placed by hand (issue #842, M13 wave 6).</summary>
        CanalLock = 17,

        /// <summary>A copy or a saved blueprint put down: its roads, lines, buildings and props together (issue #688).</summary>
        Blueprint = 18,

        /// <summary>A station preset put down: its platforms, parts and units, with any track and buildings it brought (#1381; the number kept for it).</summary>
        StationPreset = 12,

        /// <summary>A street stop drawn along a lane with the street stop tool, or an old one drawn again (#1401).</summary>
        StreetStop = 19,
        // Freight terminals (#1363); 19 to 29 are other lanes'.

        /// <summary>A freight yard's parallel tracks laid in one drag.</summary>
        YardTracks = 30,

        /// <summary>Tracks given a freight role, or freed of one.</summary>
        TrackRole = 31,

        /// <summary>A freight loading place drawn or reshaped.</summary>
        LoadingPlace = 32,

        /// <summary>A stack, a silo, a tank or a shed of a freight terminal.</summary>
        FreightStorage = 33,

        /// <summary>Another part of a freight terminal: its lorry gate.</summary>
        TerminalPart = 34,

        /// <summary>A ready-made freight terminal put down whole.</summary>
        TerminalPreset = 35,

        /// <summary>The loading places, stores and gates of freight terminals an area bulldoze took.</summary>
        AreaClearFreight = 36,

        /// <summary>A part of an airport's cargo: a shed, a room in it, truck docks, a lorry yard, a sort hub, a freighter stand (#1421).</summary>
        AirportCargoPart = 37,

        /// <summary>The mark for dangerous goods put on the parts of a freight terminal, or taken off them (#1695).</summary>
        DangerousGoodsMark = 38,

        /// <summary>The switch of a freight terminal that says whether wagons are sorted there (#1364).</summary>
        WagonSorting = 39,

        /// <summary>A phone mast a private telecom operator put up (issue #1412).</summary>
        TelecomMast = 45,

        /// <summary>A fibre cable a private telecom operator laid (issue #1412).</summary>
        TelecomCable = 46,

        /// <summary>Drawn platforms put back, with their track, after an area bulldoze took them (#1580).</summary>
        AreaClearPlatforms = 52,

        /// <summary>Ticket validators put on a drawn street stop (#1557).</summary>
        StreetStopValidators = 58,

        /// <summary>A ready-made seaplane base (issue #1437).</summary>
        SeaplaneBase = 80,

        /// <summary>A part drawn at a seaplane base: a waterlane, a berth, a fuel dock (issue #1437).</summary>
        SeaplanePart = 81,

        /// <summary>A seaplane line opened between two bases (issue #1437).</summary>
        SeaplaneLine = 82,

        /// <summary>A stop or a pair of rescue platforms dug at a tunnel (#1679).</summary>
        TunnelPlatforms = 95,

        /// <summary>A converter station a private company built (issue #1756).</summary>
        PowerLinkStation = 100,

        /// <summary>A direct-current cable a private company laid (issue #1756).</summary>
        PowerLinkCable = 101,

        /// <summary>Something painted or paved: an area, a strip, a stamp, a plaza (issues #701 and #702).</summary>
        SurfacePaint = 26,

        /// <summary>A transit line opened, with the stops it brought (issue #715).</summary>
        TransitLine = 24,

        /// <summary>Props, trees or natural woodland swapped for another kind over an area (issue #692; roads there are a <see cref="SectionChange"/>).</summary>
        AreaReplace = 25,

        /// <summary>The side traffic keeps to, painted over roads and tracks (issue #1729).</summary>
        DrivingSides = 90,

        /// <summary>A placed building, prop or tree moved with the props menu's move tool (issue #1688).</summary>
        Move = 96,
    }

    /// <summary>
    /// One thing the player built that can still be undone: what it was, how
    /// many pieces, when (real seconds, <see cref="UndoHistory{T}"/>), what it
    /// cost and the command that takes it back (<typeparamref name="T"/>; the
    /// game's is an undo command).
    /// </summary>
    public sealed class UndoEntry<T>
    {
        public readonly UndoKind Kind;

        /// <summary>Pieces made: road segments, zone cells, props; 1 for a building.</summary>
        public readonly int Count;

        /// <summary>When it was built, in real seconds on the player's own clock (any steady clock).</summary>
        public readonly double BuiltAt;

        /// <summary>What it cost, cents: what undoing it gives back (0 for what is free, as zoning).</summary>
        public readonly long CostCents;

        /// <summary>The command that takes it back.</summary>
        public readonly T Inverse;

        public UndoEntry(UndoKind kind, int count, double builtAt, long costCents, T inverse)
        {
            Kind = kind;
            Count = count;
            BuiltAt = builtAt;
            CostCents = costCents;
            Inverse = inverse;
        }

        /// <summary>What it is, for the undo button's tooltip (translated).</summary>
        public string Describe() => UndoText.What(Kind, Count);

        /// <summary>Whole seconds left to undo it at <paramref name="now"/>, rounded up; 0 once too late.</summary>
        public int SecondsLeft(double now)
        {
            double left = BuiltAt + UndoHistory<T>.WindowSeconds - now;
            return left <= 0 ? 0 : (int)System.Math.Ceiling(left);
        }
    }

    /// <summary>What came of an undo that was sent (#2006), for <see cref="UndoHistory{T}.Answer"/>.</summary>
    public enum UndoAnswer : byte
    {
        /// <summary>It took something back: the step is gone, also when a part of it had to stay.</summary>
        Applied = 0,

        /// <summary>It took nothing back, but may once what is in its way is gone: the step stays the next one, for the time it has left.</summary>
        Refused = 1,

        /// <summary>It took nothing back and never will (nothing of it is left, it is too old, it is not the player's): the step is gone.</summary>
        Gone = 2,
    }

    /// <summary>
    /// One player's undo stack (issue #484): the newest of what they built
    /// last, for <see cref="WindowSeconds"/> of real time after building it.
    /// After that a build is permanent: removing it is an ordinary demolition.
    /// Real time keeps running while the game is paused: a minute is a minute.
    /// Older entries fall off as time passes, and the oldest when more than
    /// <see cref="Capacity"/> are kept. Plain data, so it is tested without
    /// the game.
    ///
    /// Whether an undo applies is known only when its command comes back
    /// (#2006). Until then its entry stays, under way: a press
    /// (<see cref="Ask"/>) picks the entry shown, <see cref="Start"/> hands
    /// out one at a time to send, and <see cref="Answer"/> takes it off the
    /// stack or leaves it the next one. A further press meanwhile asks for the
    /// entry before it, which is sent only once the first is undone: when that
    /// is refused, no older one is undone in its stead.
    /// </summary>
    public sealed class UndoHistory<T>
    {
        /// <summary>How long a build can be undone, real seconds (the maintainer's minute, 6 Dec 2026).</summary>
        public const double WindowSeconds = 60;

        /// <summary>The most entries kept, as the land-use plan tool's undo.</summary>
        public const int DefaultCapacity = 32;

        readonly List<UndoEntry<T>> m_Entries = new List<UndoEntry<T>>();

        /// <summary>Pressed for while another was under way, in the order pressed.</summary>
        readonly List<UndoEntry<T>> m_Asked = new List<UndoEntry<T>>();

        public UndoHistory(int capacity = DefaultCapacity) => Capacity = capacity < 1 ? 1 : capacity;

        public int Capacity { get; }

        /// <summary>Whether something built at <paramref name="builtAt"/> can still be undone at <paramref name="now"/> (real seconds).</summary>
        public static bool InWindow(double builtAt, double now) => now >= builtAt && now - builtAt < WindowSeconds;

        /// <summary>Adds what was just built, on top.</summary>
        public void Push(UndoEntry<T> entry)
        {
            if (entry == null)
            {
                return;
            }

            m_Entries.Add(entry);
            while (m_Entries.Count > Capacity)
            {
                int oldest = m_Entries.FindIndex(e => !IsPressed(e));
                m_Entries.RemoveAt(oldest < 0 ? 0 : oldest);
            }
        }

        /// <summary>The entry whose undo was sent and has no answer yet, or null.</summary>
        public UndoEntry<T> UnderWay { get; private set; }

        bool IsPressed(UndoEntry<T> entry) => entry == UnderWay || m_Asked.Contains(entry);

        /// <summary>The newest entry that can still be undone and was not pressed for yet, or null; entries past the window are dropped.</summary>
        public UndoEntry<T> Peek(double now)
        {
            Expire(now);
            return m_Entries.FindLast(e => !IsPressed(e));
        }

        /// <summary>The player's press: asks for the entry of <see cref="Peek"/>, sent when its turn comes (<see cref="Start"/>). Null when there is none.</summary>
        public UndoEntry<T> Ask(double now)
        {
            UndoEntry<T> top = Peek(now);
            if (top != null)
            {
                m_Asked.Add(top);
            }

            return top;
        }

        /// <summary>The next entry asked for whose undo is to be sent now, under way from here on; null while another is, or when none was asked for.</summary>
        public UndoEntry<T> Start()
        {
            if (UnderWay != null || m_Asked.Count == 0)
            {
                return null;
            }

            UnderWay = m_Asked[0];
            m_Asked.RemoveAt(0);
            return UnderWay;
        }

        /// <summary>The entry whose undo passes <paramref name="test"/>, the one under way first; null when none does.</summary>
        public UndoEntry<T> Find(System.Predicate<T> test)
        {
            if (UnderWay != null && test(UnderWay.Inverse))
            {
                return UnderWay;
            }

            return m_Entries.FindLast(e => test(e.Inverse));
        }

        /// <summary>
        /// What came of the undo of <paramref name="entry"/>. Unless it was undone, what was pressed for after it is not
        /// undone either: the player asked for those with this one gone.
        /// </summary>
        public void Answer(UndoEntry<T> entry, UndoAnswer answer)
        {
            if (entry == null)
            {
                return;
            }

            if (entry == UnderWay)
            {
                UnderWay = null;
            }

            if (answer == UndoAnswer.Applied)
            {
                m_Asked.Remove(entry);
            }
            else
            {
                m_Asked.Clear();
            }

            if (answer != UndoAnswer.Refused)
            {
                m_Entries.Remove(entry);
            }
        }

        /// <summary>How many entries can still be undone, those pressed for not counted.</summary>
        public int Count(double now)
        {
            Expire(now);
            return m_Entries.FindAll(e => !IsPressed(e)).Count;
        }

        public void Clear()
        {
            m_Entries.Clear();
            m_Asked.Clear();
            UnderWay = null;
        }

        /// <summary>
        /// Drops the entries past the window (and all of them if the clock went back); returns how many went. One pressed for
        /// in time is not dropped: its undo may wait for the game to run on.
        /// </summary>
        public int Expire(double now)
        {
            int before = m_Entries.Count;
            foreach (UndoEntry<T> e in m_Entries)
            {
                if (e.BuiltAt > now)
                {
                    Clear();
                    return before;
                }
            }

            m_Entries.RemoveAll(e => !IsPressed(e) && !InWindow(e.BuiltAt, now));
            return before - m_Entries.Count;
        }
    }

    /// <summary>The words and pictograms of undo (issue #484).</summary>
    public static class UndoText
    {
        /// <summary>What an entry is, translated: "the road", "12 props".</summary>
        public static string What(UndoKind kind, int count)
        {
            switch (kind)
            {
                // TRANSLATORS: A text in the undo text. Short text: keep the translation short too
                case UndoKind.Road: return Translations.T("the road");
                case UndoKind.StreetGrid: return Translations.T("the street grid");
                // TRANSLATORS: A text in the undo text. Short text: keep the translation short too
                case UndoKind.Zoning: return Translations.T("the zoning");
                // TRANSLATORS: A text in the undo text. {0} is the count
                case UndoKind.Props: return Translations.N(count, "{0} prop", "{0} props");
                case UndoKind.ServiceBuilding: return Translations.T("the public building");
                case UndoKind.UtilityLine: return Translations.T("the utility line");
                case UndoKind.UtilityFacility: return Translations.T("the utility building");
                case UndoKind.TransportFacility: return Translations.T("the stop, depot or car park");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, a platform drawn or reshaped (#1389)
                case UndoKind.Platform: return Translations.T("the platform");
                case UndoKind.StationPart: return Translations.T("the station part");
                // TRANSLATORS: A text in the undo text. {0} is the count
                case UndoKind.LineChange: return Translations.N(count, "the change to {0} line", "the change to {0} lines");
                // TRANSLATORS: A text in the undo text. {0} is the count
                case UndoKind.SectionChange: return Translations.N(count, "the change to {0} stretch", "the change to {0} stretches");
                // TRANSLATORS: A text in the undo text. {0} is the count
                case UndoKind.AreaClear: return Translations.N(count, "{0} cleared prop or tree", "{0} cleared props and trees");
                // TRANSLATORS: A text in the undo text. {0} is the count
                case UndoKind.AreaClearStops: return Translations.N(count, "{0} cleared stop or station", "{0} cleared stops and stations");
                // TRANSLATORS: A text in the undo text. {0} is the count
                case UndoKind.AreaClearWalls: return Translations.N(count, "{0} cleared wall", "{0} cleared walls");
                // TRANSLATORS: A text in the undo text. {0} is the count
                case UndoKind.AreaClearCanals: return Translations.N(count, "{0} cleared canal", "{0} cleared canals");
                case UndoKind.CanalLock: return Translations.T("the canal lock");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back (#688). {0} is the count of pieces
                case UndoKind.Blueprint: return Translations.N(count, "the blueprint ({0} piece)", "the blueprint ({0} pieces)");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back (#1381). {0} is the count of platforms and parts
                case UndoKind.StationPreset: return Translations.N(count, "the station ({0} piece)", "the station ({0} pieces)");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, a bus or tram stop drawn along a street (#1401)
                case UndoKind.StreetStop: return Translations.T("the street stop");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, freight tracks laid side by side in one drag (#1363). {0} is the count of tracks
                case UndoKind.YardTracks: return Translations.N(count, "{0} yard track", "{0} yard tracks");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, what a freight track is used for (arrivals, loading, holding) (#1363). {0} is the count of tracks
                case UndoKind.TrackRole: return Translations.N(count, "the role of {0} track", "the roles of {0} tracks");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, a place where goods change between train and lorry (#1363)
                case UndoKind.LoadingPlace: return Translations.T("the loading place");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, a place where goods wait: a container stack, a silo, a tank, a shed (#1363)
                case UndoKind.FreightStorage: return Translations.T("the freight store");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, the gate where lorries enter a freight terminal (#1363)
                case UndoKind.TerminalPart: return Translations.T("the lorry gate");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, a whole ready-made freight terminal (#1363). {0} is the count of tracks, places and stores
                case UndoKind.TerminalPreset: return Translations.N(count, "the freight terminal ({0} piece)", "the freight terminal ({0} pieces)");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo puts back, parts of freight terminals the area bulldozer took: loading places, stores, lorry gates (#1363). {0} is the count
                case UndoKind.AreaClearFreight: return Translations.N(count, "{0} cleared part of a freight terminal", "{0} cleared parts of freight terminals");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, whether parts of a railway goods terminal (loading places, stores) take dangerous goods (#1695). {0} is the count of parts
                case UndoKind.DangerousGoodsMark: return Translations.N(count, "the dangerous goods mark of {0} part", "the dangerous goods mark of {0} parts");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, whether single railway wagons are sorted into new trains at a yard (#1364). Short text: keep the translation short too
                case UndoKind.WagonSorting: return Translations.T("the sorting of wagons");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, a part of an airport's cargo: a shed, a cold room, truck docks, a stand for cargo planes (#1421). Short text: keep the translation short too
                case UndoKind.AirportCargoPart: return Translations.T("the air cargo part");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back (issue #1412), a mobile phone mast. Short text: keep the translation short too
                case UndoKind.TelecomMast: return Translations.T("the phone mast");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back (issue #1412). Short text: keep the translation short too
                case UndoKind.TelecomCable: return Translations.T("the fibre cable");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back (issue #1756), a station between alternating and direct current. Short text: keep the translation short too
                case UndoKind.PowerLinkStation: return Translations.T("the converter station");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back (issue #1756). Short text: keep the translation short too
                case UndoKind.PowerLinkCable: return Translations.T("the direct-current cable");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back (#1580). {0} is the count of platforms, which come back with their track
                case UndoKind.AreaClearPlatforms: return Translations.N(count, "{0} cleared platform", "{0} cleared platforms");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, ticket validators put on a bus or tram stop (#1557). Short text: keep the translation short too
                case UndoKind.StreetStopValidators: return Translations.T("the stop's ticket validators");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back (issue #1437). Short text: keep the translation short too
                case UndoKind.SeaplaneBase: return Translations.T("the seaplane base");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back (issue #1437), a waterlane, a berth or another part of a seaplane base. Short text: keep the translation short too
                case UndoKind.SeaplanePart: return Translations.T("the part of the seaplane base");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back (issue #1437). Short text: keep the translation short too
                case UndoKind.SeaplaneLine: return Translations.T("the seaplane line");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back (#1679), a bus or tram stop or rescue platforms dug inside a tunnel. Short text: keep the translation short too
                case UndoKind.TunnelPlatforms: return Translations.T("the platforms in the tunnel");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back (#702), here painted ground or a paved square
                case UndoKind.SurfacePaint: return Translations.T("the painted ground");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, a public transport line (#715). Short text: keep the translation short too
                case UndoKind.TransitLine: return Translations.T("the line");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, trees, props or stands of woodland swapped for another kind (#692). {0} is the count
                case UndoKind.AreaReplace: return Translations.N(count, "{0} replacement", "{0} replacements");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, whether traffic drives on the left or the right of some roads and tracks (#1729). {0} is the count of stretches of road
                case UndoKind.DrivingSides: return Translations.N(count, "the driving side of {0} stretch", "the driving side of {0} stretches");
                // TRANSLATORS: A text in the undo button's mouse-over: what undo takes back, that a building or a tree was moved to another place (#1688). Short text: keep the translation short too
                case UndoKind.Move: return Translations.T("the move");
                default: return Translations.T("the last thing built");
            }
        }

        /// <summary>The Lucide pictogram of an entry.</summary>
        public static string Icon(UndoKind kind)
        {
            switch (kind)
            {
                case UndoKind.Road: return "route";
                case UndoKind.StreetGrid: return "grid-3x3";
                case UndoKind.Zoning: return "layout-grid";
                case UndoKind.Props: return "trees";
                case UndoKind.ServiceBuilding: return "building-2";
                case UndoKind.UtilityLine: return "utility-pole";
                case UndoKind.UtilityFacility: return "factory";
                case UndoKind.TransportFacility: return "bus";
                case UndoKind.Platform: return "rows-3";
                case UndoKind.StationPart: return "train-front";
                case UndoKind.LineChange: return "cable";
                case UndoKind.SectionChange: return "construction";
                case UndoKind.AreaClear: return "square-dashed";
                case UndoKind.AreaClearStops: return "bus";
                case UndoKind.AreaClearWalls: return "brick-wall";
                case UndoKind.AreaClearCanals: return "waves";
                case UndoKind.CanalLock: return "ship";
                case UndoKind.Blueprint: return "copy";
                case UndoKind.StationPreset: return "train-front";
                case UndoKind.StreetStop: return "bus";
                case UndoKind.YardTracks: return "rows-3";
                case UndoKind.TrackRole: return "paintbrush";
                case UndoKind.LoadingPlace: return "container";
                case UndoKind.FreightStorage: return "warehouse";
                case UndoKind.TerminalPart: return "door-open";
                case UndoKind.TerminalPreset: return "warehouse";
                case UndoKind.AreaClearFreight: return "warehouse";
                case UndoKind.AirportCargoPart: return "package";
                case UndoKind.DangerousGoodsMark: return "container";
                case UndoKind.WagonSorting: return "arrow-left-right";
                case UndoKind.TelecomMast: return "radio-tower";
                case UndoKind.TelecomCable: return "cable";
                case UndoKind.PowerLinkStation: return "factory";
                case UndoKind.PowerLinkCable: return "cable";
                case UndoKind.AreaClearPlatforms: return "rows-3";
                case UndoKind.StreetStopValidators: return "nfc";
                case UndoKind.TunnelPlatforms: return "rows-3";
                case UndoKind.SeaplaneBase: return "ship";
                case UndoKind.SeaplanePart: return "ship";
                case UndoKind.SeaplaneLine: return "plane";
                case UndoKind.SurfacePaint: return "paintbrush";
                case UndoKind.TransitLine: return "waypoints";
                case UndoKind.AreaReplace: return "repeat";
                case UndoKind.DrivingSides: return "arrow-left-right";
                case UndoKind.Move: return "move-right";
                default: return "undo-2";
            }
        }
    }
}
