using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>A track of a terminal: a segment with a role, or the stretch of a platform a parcel place is on.</summary>
    public struct TerminalTrack
    {
        public long Segment;
        public FreightTrackRole Role;

        /// <summary>Metres; of a parcel place's track, the metres of the place.</summary>
        public float Length;

        /// <summary>A place that works trains stands beside it; the lorry ramp stands at its end.</summary>
        public bool HasPlace, HasRamp;

        /// <summary>The whole track it is a piece of (<see cref="YardTracks.TrackOf"/>); 0: it is one by itself.</summary>
        public long Track;

        /// <summary>The nodes at its start and end, for the order of a track's pieces; both 0 when not known.</summary>
        public long Start, End;

        /// <summary>Metres its lorry ramp takes up at its dead end, and the ramp's foot on its centre line: trains stand in line with it, up to there. 0 without one.</summary>
        public float RampMetres, FootX, FootZ;

        /// <summary>The middle of its places on its centre line; false without one.</summary>
        public bool HasSpot;
        public float SpotX, SpotZ;

        /// <summary>The classes of goods its places work, as <see cref="TerminalModel.Wagons"/> has them.</summary>
        public uint Classes;

        /// <summary>It is part of a running line with no way round it (<see cref="YardTracks.CutsLine"/>): a train that is worked there keeps the others waiting.</summary>
        public bool OnLine;

        /// <summary>Why no goods train waits there for a loading track, and why no rolling road's (<see cref="TerminalModel.SetBars"/>).</summary>
        public WaitBar Bar, LorryBar;
    }

    public struct TerminalPlace
    {
        public long Id;
        public LoadingPlaceKind Kind;
        public PlaceFlags Flags;
        public TankProduct Product;
        public int Positions;
        public float X, Z;
    }

    public struct TerminalStore
    {
        public long Id;
        public FreightStorageKind Kind;
        public PlaceFlags Flags;
        public TankProduct Product;
        public long CapKg;

        /// <summary>Bays of a lorry park.</summary>
        public int Bays;

        /// <summary>A silo or tank holds one good until it is empty: its id, or null when empty.</summary>
        public string GoodId;

        /// <summary>The UN classes it can hold.</summary>
        public uint Classes;
    }

    /// <summary>What a terminal's tracks make of its trains (<see cref="TerminalModel.Figures"/>).</summary>
    public struct TerminalFigures
    {
        /// <summary>Metres of loading track its trains can use, buffer stops off.</summary>
        public float UsableMetres;

        /// <summary>Wagons behind the locomotive, and the train's length.</summary>
        public int Wagons;
        public float TrainMetres;

        /// <summary>How often a train is cut to fit its loading tracks; each takes <see cref="FreightTrackRules.RespotSeconds"/> [T2].</summary>
        public int Cuts;

        /// <summary>Trains its tracks hold, of all its services.</summary>
        public int TrainsHeld;

        /// <summary>Wagons its tracks could sort in a day; whether they do is the player's switch (<see cref="TerminalModel.Sorts"/>).</summary>
        public int WagonsSortedPerDay;

        /// <summary>What it still needs to open, English, translated when shown; null when nothing.</summary>
        public string Missing;
    }

    /// <summary>
    /// A freight terminal as data (#1363): its tracks, places and stores, what goods it takes, what they travel as, how
    /// much it stores and the train that fits it. Built from the city, from an old yard's declared parts
    /// (<see cref="TerminalLayouts.Model"/>) or by an airport.
    /// </summary>
    public sealed partial class TerminalModel
    {
        /// <summary>The key goods and trains know it by, and its own number, never used again.</summary>
        public long Key;
        public int Number;
        public MapPoint Gate;

        /// <summary>The old yard it was made from, and the building of the firm whose siding it is; 0 for none.</summary>
        public long Facility;
        public long Firm;

        /// <summary>No firm is in the building of a firm's siding (<see cref="Firm"/>): it is closed, nobody is hired there and the city pays its upkeep.</summary>
        public bool FirmGone;

        /// <summary>The premises in that building, as the economy names them (<see cref="Core.Economy.Firm.SiteId"/>); -1 for none. Never saved: <see cref="Firm"/> is the building's persistent id.</summary>
        public int FirmSite = -1;

        public YardConnection Connection;

        /// <summary>
        /// Where its trains stop: on the track of its first place whose track reaches the line, or on the old yard's line while
        /// trains come in as they did (<see cref="LegacyAccess"/>). Without one, at its gate.
        /// </summary>
        public bool HasStop;
        public float StopX, StopZ;

        /// <summary>Where the rolling road's train stops, on the track of its first lorry ramp that reaches the line; false without one.</summary>
        public bool HasRampStop;
        public float RampX, RampZ;

        /// <summary>Trains still come in where the old yard's did.</summary>
        public bool LegacyAccess;

        /// <summary>A track its goods or parcel trains are worked at reaches a running line.</summary>
        public bool Connected;

        /// <summary>A track with a lorry ramp does: the rolling road's own way, for the ramp may stand on another track.</summary>
        public bool RampConnected;

        /// <summary>Nobody has paid for the points to the line yet (a ready-made terminal's).</summary>
        public bool NeedsConnection;

        /// <summary>Lorries its gates let through at once.</summary>
        public int GateLanes;

        public readonly List<TerminalTrack> Tracks = new List<TerminalTrack>();
        public readonly List<TerminalPlace> Places = new List<TerminalPlace>();
        public readonly List<TerminalStore> Stores = new List<TerminalStore>();

        /// <summary>Share of its posts that are filled: it works slower below 1.</summary>
        public float Staffing = 1f;

        /// <summary>When its trains are worked; not set: always.</summary>
        public OpeningHours Hours;

        /// <summary>Its staff's id in the labour market (<see cref="TerminalBudget.PostId"/>); 0: it has none of its own.</summary>
        public int PostId;

        /// <summary>A parcel terminal: it takes parcels, nothing whole.</summary>
        public bool Parcels;

        /// <summary>Why no stretch of platform is left for a parcel terminal's trains, English, translated when shown; null while it has one.</summary>
        public string PlatformClosed;

        /// <summary>
        /// The classes a wagon exists for on its gauge, or that the player's chosen wagons carry, as bits
        /// (1 &lt;&lt; class): a good without a wagon is not taken.
        /// </summary>
        public uint Wagons = uint.MaxValue;

        /// <summary>
        /// The classes whose wagons are too long for its trains, as bits: its track is short and all of them run to a sorting yard
        /// (#1364). Set with the services (<see cref="Transit.RailFreightBook.SetRoutes"/>); none of these is taken either.
        /// </summary>
        public uint TooLong;

        public bool HasWagon(StockClass stock) => (Wagons & ~TooLong & (1u << (int)stock)) != 0;

        /// <summary>The classes its places work, either way, as bits (1 &lt;&lt; class), whether or not a wagon carries them.</summary>
        public uint Worked
        {
            get
            {
                uint classes = 0;
                for (StockClass s = StockClass.Box; StockClasses.IsValid(s); s++)
                {
                    if (KgPerHour(s, true, 0) > 0 || KgPerHour(s, false, 0) > 0) classes |= 1u << (int)s;
                }

                return classes;
            }
        }

        /// <summary>Whether a wagon for a class exists, but its trains are too short for it.</summary>
        public bool IsTooLong(StockClass stock) => (Wagons & TooLong & (1u << (int)stock)) != 0;

        /// <summary>Whether goods trains are worked there, and whether lorries board trains there: which services it gets.</summary>
        public bool HasGoodsPlaces
        {
            get
            {
                foreach (TerminalPlace p in Places)
                {
                    if (LoadingPlaceKinds.WorksTrains(p.Kind) && p.Kind != LoadingPlaceKind.ParcelPlatform) return true;
                }

                return false;
            }
        }

        public bool HasRamp
        {
            get
            {
                foreach (TerminalPlace p in Places)
                {
                    if (p.Kind == LoadingPlaceKind.RollingRoadRamp) return true;
                }

                return false;
            }
        }

        /// <summary>
        /// Whether it takes a good whole: a place there handles it, loading it for an export or unloading an import, and
        /// a wagon carries it; dangerous goods only where their store takes them too (<see cref="StoresTake"/>). Never at a
        /// parcel terminal, or where only lorries board.
        /// </summary>
        public bool Takes(GoodDef good, FreightDirection direction) => StockOf(good, direction, null) != StockClass.None;

        /// <summary>Whether it takes parcels of a good.</summary>
        public bool TakesParcels(GoodDef good)
        {
            if (!Parcels || !HasWagon(StockClass.Parcels) || ParcelTraffic.ShareBp(good) <= 0) return false;
            foreach (TerminalPlace p in Places)
            {
                if (p.Kind == LoadingPlaceKind.ParcelPlatform) return true;
            }

            return false;
        }

        /// <summary>
        /// What a good travels as from here, either way: in a container, else in a trailer, else in its own wagons; the
        /// first taken with room (<paramref name="roomKg"/>), or where none has any or nobody asks, the first taken. None
        /// when it is not taken.
        /// </summary>
        public StockClass StockOf(GoodDef good, Func<StockClass, long> roomKg = null)
        {
            StockClass export = StockOf(good, FreightDirection.Export, roomKg);
            return export != StockClass.None ? export : StockOf(good, FreightDirection.Import, roomKg);
        }

        /// <summary>The same, one way only: an unloading pit takes no exports.</summary>
        /// <param name="without">Classes left out, as bits (1 &lt;&lt; class): those the service asked about has no wagon for (<see cref="RouteCandidate.TooLong"/>).</param>
        public StockClass StockOf(GoodDef good, FreightDirection direction, Func<StockClass, long> roomKg, uint without = 0)
        {
            if (good == null || Parcels) return StockClass.None;
            StockClass first = StockClass.None;
            StockClass own = StockClasses.Of(good, false);
            for (int i = 0; i < 3; i++)
            {
                StockClass s = i == 0 ? StockClass.Box : i == 1 ? StockClass.Trailer : own;
                if ((without & (1u << (int)s)) != 0 || !TakesAs(good, s, direction)) continue;
                if (roomKg == null || roomKg(s) > 0) return s;
                if (first == StockClass.None) first = s;
            }

            return first;
        }

        bool AnyPlace(GoodDef good, StockClass stock, FreightDirection direction)
        {
            FreightPlaceRules rules = FreightPlaceRules.Current;
            foreach (TerminalPlace p in Places)
            {
                PlaceRule rule = rules.Of(p.Kind);
                if (rule == null || p.Positions <= 0 || !rule.Works(stock, p.Product) || !rule.Takes(good, p.Flags, p.Product)) continue;
                if (rule.KgPerHour(direction == FreightDirection.Export, p.Product) > 0) return true;
            }

            return false;
        }

        /// <summary>
        /// The most goods of a class it keeps, kilograms [D8]: its stores and the buffers of its places. For a good
        /// (<paramref name="goodId"/>) silos and tanks that hold another one do not count; a stockpile's goods share it, so
        /// its whole room is given for each and the caller takes off what lies there.
        /// </summary>
        public long CapKg(StockClass stock, string goodId)
        {
            long kg = 0;
            foreach (TerminalStore s in Stores)
            {
                if (!FreightStorageKinds.Keeps(s.Kind, s.Product, stock, Parcels)) continue;
                if (stock == StockClass.Chilled && (s.Flags & PlaceFlags.Reefer) == 0) continue;
                if (FreightStorageKinds.IsStepped(s.Kind) && !string.IsNullOrEmpty(goodId) && !string.IsNullOrEmpty(s.GoodId) && s.GoodId != goodId) continue;
                kg += s.CapKg;
            }

            FreightPlaceRules rules = FreightPlaceRules.Current;
            foreach (TerminalPlace p in Places)
            {
                PlaceRule rule = rules.Of(p.Kind);
                if (rule != null && rule.Works(stock, p.Product)) kg += FreightPlaceRules.BufferKg(p.Kind) * Math.Max(0, p.Positions);
            }

            return kg;
        }

        /// <summary>Lorries loaded or unloaded at once: its dock doors, or without any as many as its gates let in; at least 1.</summary>
        public int LorryDocks
        {
            get
            {
                int docks = Docks;
                return Math.Max(1, docks > 0 ? docks : GateLanes);
            }
        }

        int Docks
        {
            get
            {
                int docks = 0;
                foreach (TerminalPlace p in Places)
                {
                    if (p.Kind == LoadingPlaceKind.GoodsDockRoad) docks += Math.Max(0, p.Positions);
                }

                return docks;
            }
        }

        /// <summary>
        /// Kilograms an hour the places that work a class load or unload together, at most one position a wagon
        /// (<paramref name="wagons"/>), slower when short of staff (never below a quarter); 0 when none does.
        /// </summary>
        public long KgPerHour(StockClass stock, bool load, int wagons)
        {
            FreightPlaceRules rules = FreightPlaceRules.Current;
            long rate = 0, positions = 0;
            foreach (TerminalPlace p in Places)
            {
                PlaceRule rule = rules.Of(p.Kind);
                if (rule == null || p.Positions <= 0 || !rule.Works(stock, p.Product)) continue;
                int each = rule.KgPerHour(load, p.Product);
                if (each <= 0) continue;
                rate += (long)each * p.Positions;
                positions += p.Positions;
            }

            if (positions > wagons && wagons > 0) rate = rate * wagons / positions;
            return Staffed(rate);
        }

        /// <summary>Wagons of a class its places load or unload at once, of a train of <paramref name="wagons"/>; at least 1, where they are worked by hand.</summary>
        public int PositionsOf(StockClass stock, bool load, int wagons)
        {
            FreightPlaceRules rules = FreightPlaceRules.Current;
            long positions = 0;
            foreach (TerminalPlace p in Places)
            {
                PlaceRule rule = rules.Of(p.Kind);
                if (rule != null && p.Positions > 0 && rule.Works(stock, p.Product) && rule.KgPerHour(load, p.Product) > 0) positions += p.Positions;
            }

            return (int)Math.Max(1, wagons > 0 ? Math.Min(positions, wagons) : positions);
        }

        /// <summary>The share of its speed it works at with its staff, thousandths: 250 at least.</summary>
        public int StaffingMilli => MilliOf(Staffing);

        /// <summary>The same for a share of the posts that is filled.</summary>
        public static int MilliOf(float staffing) => (int)Math.Round(Math.Max(0.25f, Math.Min(1f, float.IsNaN(staffing) ? 1f : staffing)) * 1_000f);

        long Staffed(long rate) => rate * StaffingMilli / 1_000;

        // ---- trains --------------------------------------------------------------

        /// <summary>Trains of a length that find a place on its tracks at once, each on tracks of its own (<see cref="TerminalStands.Count"/>).</summary>
        public int Holds(FreightTrackRules rules, float trainMetres, bool rolling = false) => TerminalStands.Count(TerminalStands.Tracks(this, rules), trainMetres, rolling);

        /// <summary>Notes on which tracks the trains of a service would not wait, by segment, as they found it on the railway; a track not in it is left as it is.</summary>
        public void SetBars(bool rolling, IReadOnlyDictionary<long, WaitBar> bars)
        {
            for (int i = 0; bars != null && i < Tracks.Count; i++)
            {
                TerminalTrack t = Tracks[i];
                if (!bars.TryGetValue(t.Segment, out WaitBar bar)) continue;
                if (rolling) t.LorryBar = bar;
                else t.Bar = bar;
                Tracks[i] = t;
            }
        }

        /// <summary>What the player is told of a track that is for waiting (<see cref="FreightTrackRoles.ForWaiting"/>): why no train at all does; nothing where those of one service do.</summary>
        public static WaitBar BarOf(in TerminalTrack t) => !FreightTrackRoles.ForWaiting(t.Role) ? WaitBar.Unknown :
            t.Bar == WaitBar.Unknown ? t.LorryBar : t.LorryBar == WaitBar.None ? WaitBar.None : t.Bar;

        /// <summary>Whether a train worked at one of its tracks keeps the trains of the line waiting (<see cref="TerminalTrack.OnLine"/>).</summary>
        public bool BlocksLine
        {
            get
            {
                foreach (TerminalTrack t in Tracks)
                {
                    if (t.OnLine && (WorkedAt(t, false) || WorkedAt(t, true))) return true;
                }

                return false;
            }
        }

        /// <summary>
        /// The train that fits it [T2]: all loading tracks with a place count together, up to the region's train; a train
        /// longer than one is cut. A parcel train stands at one platform, so the longest stretch decides and it is never cut.
        /// </summary>
        public TerminalFigures Figures(FreightTrackRules rules, float locoMetres, float wagonMetres) => Figures(rules, locoMetres, wagonMetres, false);

        /// <summary>The same for the rolling road's train: only tracks with a ramp, and its own usual length (<see cref="RollingRoadRule.TrainLength"/>).</summary>
        public TerminalFigures RollingRoadFigures(FreightTrackRules rules, float locoMetres, float wagonMetres) => Figures(rules, locoMetres, wagonMetres, true);

        TerminalFigures Figures(FreightTrackRules rules, float locoMetres, float wagonMetres, bool rolling)
        {
            rules ??= FreightTrackRules.Current;
            var usable = new List<float>();
            float longest = 0f;
            int arrivals = WholeTracks(FreightTrackRole.Arrival), bowls = WholeTracks(FreightTrackRole.Bowl), sorting = WholeTracks(FreightTrackRole.Departure) + bowls;
            bool hump = WholeTracks(FreightTrackRole.Hump) > 0;
            foreach (TerminalTrack t in Tracks)
            {
                if (Parcels && WorkedAt(t, rolling)) usable.Add(Math.Max(0f, t.Length));
            }

            List<StandTrack> stands = null;
            if (!Parcels)
            {
                stands = TerminalStands.Tracks(this, rules);
                foreach (StandTrack t in stands)
                {
                    if (t.Works(rolling)) usable.Add(t.Metres);
                }
            }

            foreach (float metres in usable) longest = Math.Max(longest, metres);
            var f = new TerminalFigures { WagonsSortedPerDay = arrivals > 0 && sorting > 0 ? rules.WagonsSorted(arrivals + sorting, bowls, hump) : 0 };
            float usual = rolling ? Math.Min(rules.TrainLength, FreightPlaceRules.Current.RollingRoad.TrainLength) : rules.TrainLength;
            // The longest first: the fewest tracks a train is cut over.
            usable.Sort((a, b) => b.CompareTo(a));
            float sum = 0f;
            foreach (float m in usable) sum += m;
            f.UsableMetres = Parcels ? longest : sum;
            float wagon = Math.Max(1f, wagonMetres), loco = Math.Max(0f, locoMetres);
            f.Wagons = Math.Max(1, (int)Math.Floor((Math.Min(usual, f.UsableMetres) - loco) / wagon + 1e-3f));
            f.TrainMetres = loco + f.Wagons * wagon;
            if (Parcels)
            {
                f.TrainsHeld = usable.Count;
            }
            else
            {
                f.Cuts = CutsOver(usable, f.TrainMetres);
                f.TrainsHeld = TerminalStands.Count(stands, f.TrainMetres, rolling);
            }

            f.Missing = MissingOf(rolling);
            return f;
        }

        /// <summary>How often a goods train of a length is cut over the loading tracks: one that came in before they changed may be longer or shorter than what fits now.</summary>
        public int CutsOf(FreightTrackRules rules, float trainMetres)
        {
            if (Parcels) return 0;
            var usable = new List<float>();
            foreach (StandTrack t in TerminalStands.Tracks(this, rules))
            {
                if (t.Works(false)) usable.Add(t.Metres);
            }

            usable.Sort((a, b) => b.CompareTo(a));
            return CutsOver(usable, trainMetres);
        }

        // The fewest tracks, the longest first, that hold the train; one longer than all of them together stands over them all.
        static int CutsOver(List<float> longestFirst, float trainMetres)
        {
            float stood = 0f;
            int parts = 0;
            while (parts < longestFirst.Count && (parts == 0 || stood + 0.01f < trainMetres)) stood += longestFirst[parts++];
            return Math.Max(0, parts - 1);
        }

        /// <summary>Whether it is the own siding of the firm at some premises (<see cref="Core.Economy.Firm.SiteId"/>, never the building's id); below 0: no firm in particular.</summary>
        public bool IsOwnOf(long site) => Firm != 0 && site >= 0 && FirmSite == site;

        /// <summary>Whether its trains stand on a track of a role: a firm's own on its siding too.</summary>
        internal bool Stands(FreightTrackRole role) => FreightTrackRoles.HoldsTrains(role) || (Firm != 0 && role == FreightTrackRole.Siding);

        /// <summary>Whether trains are worked at a track: the rolling road's at its ramp, the others at their places.</summary>
        internal bool WorkedAt(in TerminalTrack t, bool rolling) =>
            (rolling ? t.HasRamp : t.HasPlace) && (Parcels || t.Role == FreightTrackRole.Loading || (Firm != 0 && t.Role == FreightTrackRole.Siding));

        string MissingOf(bool rolling)
        {
            bool any = false;
            foreach (TerminalTrack t in Tracks) any |= WorkedAt(t, rolling);
            return Firm != 0 && FirmGone ? NoFirm
                : !any ? rolling ? NoRamp : Parcels && PlatformClosed != null ? PlatformClosed : NoPlace
                : Firm == 0 && GateLanes <= 0 && Docks <= 0 ? NoGate
                // The old yard's way in is for its goods trains; a ramp needs track of its own to the line, but no points are sold there.
                : LegacyAccess && !rolling ? null : !(rolling ? RampConnected : Connected) ? NotConnected : NeedsConnection && !LegacyAccess ? NoConnection : null;
        }

        /// <summary>What it still needs before goods or parcel trains call, English, translated when shown; null when it is open (as <see cref="TerminalFigures.Missing"/>).</summary>
        public string Missing => MissingOf(false);

        /// <summary>Whether its rolling road can run: a ramp, a gate lane for the lorries (dock doors do not let them in) and a connection.</summary>
        public bool RollingRoadOpen => GateLanes > 0 && MissingOf(true) == null;

        /// <summary>
        /// A mark of what an edit of the railway changes in terminals, though nobody edited them: whether they are joined to the
        /// line and paid for, where their trains stop, and their tracks. The same for the same tracks, whatever the machine.
        /// </summary>
        public static ulong TracksMark(IReadOnlyList<TerminalModel> terminals)
        {
            ulong mark = 14695981039346656037UL;
            void Add(long value) => mark = unchecked((mark ^ (ulong)value) * 1099511628211UL);
            void AddMetres(float metres) => Add((long)Math.Round((double)metres * 100.0));
            foreach (TerminalModel t in terminals)
            {
                Add(t.Key);
                Add((t.Connected ? 1 : 0) | (t.NeedsConnection ? 2 : 0) | (t.LegacyAccess ? 4 : 0) | (t.HasStop ? 8 : 0) | (t.Missing != null ? 16 : 0) | (t.RampConnected ? 32 : 0) | (t.ArrivalsConnected ? 64 : 0));
                AddMetres(t.StopX);
                AddMetres(t.StopZ);
                if (t.HasRampStop)
                {
                    AddMetres(t.RampX);
                    AddMetres(t.RampZ);
                }

                Add(t.Tracks.Count);
                foreach (TerminalTrack track in t.Tracks)
                {
                    Add(track.Segment);
                    Add(((int)track.Role << 2) | (track.HasPlace ? 1 : 0) | (track.HasRamp ? 2 : 0));
                    AddMetres(track.Length);
                    Add(track.Track);
                    AddMetres(track.SpotX);
                    AddMetres(track.SpotZ);
                    AddMetres(track.RampMetres);
                    Add(track.Classes);
                    AddMetres(track.FootX);
                    AddMetres(track.FootZ);
                    Add(track.OnLine ? 1 : 0);
                }
            }

            return mark;
        }

        // TRANSLATORS: why a firm's own railway siding is closed: the firm has left the building, or the one there has no goods; it opens again when another firm moves in.
        static readonly string NoFirm = Translations.Mark("No firm with goods is in its building");
        // TRANSLATORS: what a railway goods terminal still needs before it opens: a place beside a track where trains are loaded.
        static readonly string NoPlace = Translations.Mark("It needs a loading place at a loading track");
        // TRANSLATORS: what a railway terminal for lorries still needs before it opens: a ramp at the end of a track, over which lorries drive onto the train.
        static readonly string NoRamp = Translations.Mark("It needs a lorry ramp at the end of a loading track");
        // TRANSLATORS: what a railway goods terminal still needs before it opens: a gate or doors for lorries.
        static readonly string NoGate = Translations.Mark("It needs a gate or lorry docks");
        // TRANSLATORS: what a railway goods terminal still needs before it opens: its tracks must join a railway line.
        static readonly string NotConnected = Translations.Mark("Its loading track does not reach a railway line");
        // TRANSLATORS: what a railway goods terminal still needs before it opens: the player must choose, and pay for, the way its points (where its track leaves the line) are worked: by hand or from a signal box.
        static readonly string NoConnection = Translations.Mark("Choose how its points to the line are worked");
    }
}
