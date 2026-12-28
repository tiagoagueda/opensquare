using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// The size of a tunnel's bore(s), worked out from what runs inside: the
    /// carriageway or tracks, their clearance, walkways, equipment and, for
    /// fast trains, the air they push. Metres; heights are above the road
    /// surface or the top of the rails.
    /// </summary>
    public struct TunnelSection
    {
        public TunnelShape Shape;

        /// <summary>Number of bores side by side (1 or 2).</summary>
        public int Bores;

        /// <summary>Inside width and height of one bore (both the inner diameter for a round bore).</summary>
        public float InnerWidth;
        public float InnerHeight;

        /// <summary>Lining or wall thickness.</summary>
        public float Lining;

        /// <summary>Outside width and height of one bore (the diameter dug, for a round bore).</summary>
        public float OuterWidth;
        public float OuterHeight;

        /// <summary>Height of a bore's centre above the road surface or the rails.</summary>
        public float CentreAbove;

        /// <summary>Distance between the centres of twin bores (0 for one bore).</summary>
        public float BoreSpacing;

        /// <summary>Free area of one bore above the road or rails, m².</summary>
        public float FreeArea;

        /// <summary>Lanes or tracks in each bore.</summary>
        public int PerBore;

        /// <summary>Rise of the roof's half ellipse over the straight walls (a horseshoe's half circle: half its width); 0 for a box or a round bore.</summary>
        public float ArchRise;

        // ---- service bore (#1679) ------------------------------------------

        /// <summary>A small round bore for rescue and maintenance lies between twin bores or beside a single one.</summary>
        public bool HasService;

        /// <summary>Its diameter inside and outside, its centre sideways from the centre line, and above the road or rails.</summary>
        public float ServiceInner, ServiceOuter;
        public float ServiceOffset, ServiceCentreAbove;

        /// <summary>In a box: inside width of the service passage between the two cells; 0 for the usual gallery.</summary>
        public float ServiceCell;

        // ---- two decks -----------------------------------------------------

        /// <summary>Carriageways one over the other in the bore: 2 for a double deck, else 0 or 1. The lower deck is the road's own line.</summary>
        public int Decks;

        /// <summary>The upper road surface above the lower one, the upper deck's thickness, and the tallest vehicle let in (0: no limit).</summary>
        public float DeckRise, DeckSlab;
        public float HeightLimit;

        /// <summary>
        /// Where a direction of a double deck runs against where the segment has it (both side by side, at one
        /// height): forward on the lower deck and backward on the upper, both on the bore's axis. The move is
        /// sideways (right positive) and up; nothing without two decks.
        /// </summary>
        public readonly void DeckShift(bool backward, float carriagewayOffset, out float sideways, out float up)
        {
            sideways = Decks > 1 ? -carriagewayOffset : 0f;
            up = Decks > 1 && backward ? DeckRise : 0f;
        }

        // ---- a box shared with the line beside it --------------------------

        /// <summary>The wall on that side is common with a neighbour's cell.</summary>
        public bool SharedLeft, SharedRight;

        /// <summary>For a shared side: the middle of the common wall, sideways from the centre line.</summary>
        public float SharedLeftFace, SharedRightFace;

        /// <summary>The outer faces, sideways from the centre line; on a shared side the middle of the common wall.</summary>
        public readonly float LeftFace => SharedLeft ? SharedLeftFace : -OwnWidth * 0.5f;
        public readonly float RightFace => SharedRight ? SharedRightFace : OwnWidth * 0.5f;

        internal readonly float OwnHalf => OwnWidth * 0.5f;

        readonly float OwnWidth => Bores <= 1 ? OuterWidth : BoreSpacing * (Bores - 1) + OuterWidth;

        /// <summary>Width of everything dug, side to side (without a service bore beside a single bore).</summary>
        public readonly float TotalWidth => SharedLeft || SharedRight ? RightFace - LeftFace : OwnWidth;

        /// <summary>Lateral offset of each bore's centre from the road's centre line.</summary>
        public float BoreOffset(int bore) => Bores <= 1 ? 0f : (bore - (Bores - 1) * 0.5f) * BoreSpacing;

        /// <summary>The bore diameter a boring machine cuts (outer width of a round bore), 0 for other shapes.</summary>
        public float BoreDiameter => Shape == TunnelShape.Circular ? OuterWidth : 0f;
    }

    /// <summary>What runs in a road tunnel.</summary>
    public struct RoadTunnelNeeds
    {
        /// <summary>Lanes in total, and how many run each way (equal to <see cref="Lanes"/> on a one-way road).</summary>
        public int Lanes;
        public bool OneWay;
        public float LaneWidth;

        /// <summary>Clear height over the carriageway.</summary>
        public float Clearance;

        /// <summary>Jet fans hang in the crown.</summary>
        public bool JetFans;

        /// <summary>The directions are kept apart: a median, or two lanes and more each way.</summary>
        public bool Divided;

        /// <summary>
        /// The road's sidewalks kept in the tunnel (#1744), metres wide on each side with the strips between them
        /// and the lanes (<see cref="TunnelCarried.Left"/>); 0 for none. Each takes the place of the walkway on its
        /// side where it is wider; twin bores have the one of their side.
        /// </summary>
        public float WalkLeft, WalkRight;

        /// <summary>
        /// Metres across all the tunnel carries between its outermost strips for vehicles and bicycles (#1744,
        /// <see cref="TunnelStrips"/>): in one bore, and in each of twin bores or on each deck. 0, or less than the
        /// lanes: the lanes alone.
        /// </summary>
        public float Carried, CarriedEachWay;

        public int LanesEachWay => OneWay ? Lanes : Math.Max(1, (Lanes + 1) / 2);
    }

    /// <summary>
    /// The figures <see cref="TunnelProfiles"/> sizes bores with, metres
    /// (the lining share a share of the inner diameter): package data
    /// (issue #79), a <c>tunnel-profiles</c> file of
    /// <see cref="OpenSquare.Core.Transport.TransportContent"/>, the base game's in
    /// <c>core.transport/transport/tunnel-profiles.toml</c>. A package may set
    /// any of them; a later package's value wins. 0 until a file gives it.
    /// <code>
    /// catalog = "tunnel-profiles"
    /// [circular]    # a bored tunnel's segment lining
    /// lining_share = 0.04
    /// min_lining = 0.25
    /// annulus_gap = 0.15
    /// [box]         # cut and cover, immersed tubes
    /// wall = 1.0
    /// gallery = 1.5
    /// inner_wall = 0.6
    /// [horseshoe]   # drill and blast
    /// lining = 0.4
    /// [wires]       # overhead wires in a road tunnel, above the road
    /// trolleybus = 4.7
    /// tram = 4.5
    /// suspension = 0.4
    /// </code>
    /// </summary>
    public sealed class TunnelProfileFigures
    {
        public float LiningShare;
        public float MinLining;
        public float AnnulusGap;
        public float BoxWall;
        public float BoxGallery;
        public float BoxInnerWall;
        public float HorseshoeLining;
        public float TrolleyWireInTunnel;
        public float TramWireInTunnel;
        public float WireSuspension;

        /// <summary>The tables of a file, in order.</summary>
        public static readonly string[] Tables = { "circular", "box", "horseshoe", "wires" };

        static readonly (string Table, string Key, string Field)[] s_Keys =
        {
            ("circular", "lining_share", nameof(LiningShare)), ("circular", "min_lining", nameof(MinLining)), ("circular", "annulus_gap", nameof(AnnulusGap)),
            ("box", "wall", nameof(BoxWall)), ("box", "gallery", nameof(BoxGallery)), ("box", "inner_wall", nameof(BoxInnerWall)),
            ("horseshoe", "lining", nameof(HorseshoeLining)),
            ("wires", "trolleybus", nameof(TrolleyWireInTunnel)), ("wires", "tram", nameof(TramWireInTunnel)), ("wires", "suspension", nameof(WireSuspension)),
        };

        /// <summary>Sets one figure; false when the table has no such key.</summary>
        public bool Set(string table, string key, float value)
        {
            switch (Field(table, key))
            {
                case nameof(LiningShare): LiningShare = value; return true;
                case nameof(MinLining): MinLining = value; return true;
                case nameof(AnnulusGap): AnnulusGap = value; return true;
                case nameof(BoxWall): BoxWall = value; return true;
                case nameof(BoxGallery): BoxGallery = value; return true;
                case nameof(BoxInnerWall): BoxInnerWall = value; return true;
                case nameof(HorseshoeLining): HorseshoeLining = value; return true;
                case nameof(TrolleyWireInTunnel): TrolleyWireInTunnel = value; return true;
                case nameof(TramWireInTunnel): TramWireInTunnel = value; return true;
                case nameof(WireSuspension): WireSuspension = value; return true;
                default: return false;
            }
        }

        /// <summary>The figure's value by its field name.</summary>
        public float Get(string field) => field switch
        {
            nameof(LiningShare) => LiningShare,
            nameof(MinLining) => MinLining,
            nameof(AnnulusGap) => AnnulusGap,
            nameof(BoxWall) => BoxWall,
            nameof(BoxGallery) => BoxGallery,
            nameof(BoxInnerWall) => BoxInnerWall,
            nameof(HorseshoeLining) => HorseshoeLining,
            nameof(TrolleyWireInTunnel) => TrolleyWireInTunnel,
            nameof(TramWireInTunnel) => TramWireInTunnel,
            nameof(WireSuspension) => WireSuspension,
            _ => 0f,
        };

        static string Field(string table, string key)
        {
            foreach ((string t, string k, string f) in s_Keys)
            {
                if (t == table && k == key) return f;
            }

            return null;
        }

        /// <summary>The keys a table takes, for messages; the tables when it is not one.</summary>
        public static string KeysOf(string table)
        {
            var keys = new List<string>();
            foreach ((string t, string k, string _) in s_Keys)
            {
                if (t == table) keys.Add(k);
            }

            return keys.Count > 0 ? string.Join(", ", keys) : "tables: " + string.Join(", ", Tables);
        }

        /// <summary>"[table] key" of every figure still unset.</summary>
        public IEnumerable<string> Missing()
        {
            foreach ((string t, string k, string f) in s_Keys)
            {
                if (!(Get(f) > 0f)) yield return $"[{t}] {k}";
            }
        }
    }

    /// <summary>
    /// Sizes of road and rail tunnel bores. A round bore is the smallest circle
    /// around the traffic envelope, the walkways and the deck, lined with
    /// segments; boxes and horseshoes are the envelope with walls. Figures land
    /// where real ones do: a two-lane road bore near 10-11 m inside, a metro
    /// single track near 5.5-6 m, a double-track main line near 9-10 m, a
    /// 300 km/h single track near 8.5-9 m.
    /// </summary>
    public static class TunnelProfiles
    {
        /// <summary>The figures in play (package data, issue #79: <see cref="TunnelProfileFigures"/>).</summary>
        static TunnelProfileFigures Figures => OpenSquare.Core.Transport.TransportContent.Current.Tunnels;

        /// <summary>Segment lining of a round bore: this share of the inner diameter, and the grouted gap behind it.</summary>
        public static float LiningShare => Figures.LiningShare;
        public static float MinLining => Figures.MinLining;
        public static float AnnulusGap => Figures.AnnulusGap;

        /// <summary>Walls, roof and floor of a box or horseshoe.</summary>
        public static float BoxWall => Figures.BoxWall;
        public static float HorseshoeLining => Figures.HorseshoeLining;

        /// <summary>Central gallery between the cells of an immersed tube or a twin box (escape and services).</summary>
        public static float BoxGallery => Figures.BoxGallery;
        public static float BoxInnerWall => Figures.BoxInnerWall;

        /// <summary>
        /// Overhead wires in a road tunnel (issue #34), metres above the road:
        /// trolleybus wires and tram contact wire hang lower than in the street
        /// (5.8 and 6 m there), as in underpasses, and the hangers, insulators
        /// and fixings to the roof take <see cref="WireSuspension"/> above them.
        /// </summary>
        public static float TrolleyWireInTunnel => Figures.TrolleyWireInTunnel;
        public static float TramWireInTunnel => Figures.TramWireInTunnel;
        public static float WireSuspension => Figures.WireSuspension;

        /// <summary>
        /// Clear height a road tunnel needs over the carriageway for its wires:
        /// the road's own <paramref name="clearance"/>, or the wire's height and
        /// its suspension when that is more.
        /// </summary>
        public static float WiredClearance(float clearance, bool trolleybus, bool tram)
        {
            float wire = Math.Max(trolleybus ? TrolleyWireInTunnel : 0f, tram ? TramWireInTunnel : 0f);
            return wire > 0f ? Math.Max(clearance, wire + WireSuspension) : clearance;
        }

        /// <summary>Kinematic envelope width of a train for a gauge: about the gauge plus 1.7 m (3.15 m for standard gauge).</summary>
        public static float TrainWidth(int gaugeMm) => (gaugeMm > 0 ? gaugeMm : RailRules.StandardGaugeMm) / 1000f + 1.715f;

        /// <summary>Whether a road gets twin bores when the layout is left to the game.</summary>
        public static bool RoadTwinBores(RoadTunnelNeeds road, float length, TunnelRules rules)
        {
            rules ??= TunnelRules.Current;
            if (road.OneWay)
            {
                return false;
            }

            return road.LanesEachWay > rules.SingleBoreMaxLanesEachWay || length > rules.SingleBoreTwoWayMaxLength;
        }

        /// <summary>The bores of a road tunnel dug with a method's shape.</summary>
        public static TunnelSection Road(RoadTunnelNeeds road, TunnelShape shape, TunnelLayout layout, float length, DigClass ground, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            // A flat arch spans every lane unless twin bores are asked for (#1679).
            bool twin = layout == TunnelLayout.TwinBore || (layout == TunnelLayout.Auto && shape != TunnelShape.FlatArch && RoadTwinBores(road, length, rules));
            if (road.OneWay || road.Lanes < 2)
            {
                twin = false;
            }

            int perBore = twin ? road.LanesEachWay : Math.Max(1, road.Lanes);
            float lane = road.LaneWidth > 0f ? road.LaneWidth : 3.5f;
            // Every strip the bore carries counts (#1744): a median, parking or a cycle lane as much as the traffic lanes.
            float carriageway = Math.Max(perBore * lane, twin ? road.CarriedEachWay : road.Carried) + 2f * rules.RoadEdgeStrip;
            float height = road.Clearance + rules.EquipmentSpace + (road.JetFans ? rules.JetFanSpace : 0f);
            // A kept sidewalk (#1744) is the walkway of its side, as wide as the road has it; a bore of a pair has the
            // one of its outer side, and both bores are alike, so the wider one counts.
            float left = twin ? rules.WalkwayWidth : Math.Max(rules.WalkwayWidth, road.WalkLeft);
            float right = Math.Max(rules.WalkwayWidth, twin ? Math.Max(road.WalkLeft, road.WalkRight) : road.WalkRight);
            float least = Math.Min(left, right), most = Math.Max(left, right);
            // The bore's middle is the middle of all it holds: the carriageway lies off it by half of what one side has more.
            float half = carriageway * 0.5f + (most - least) * 0.5f;
            float walk = half + least;
            var points = new List<(float x, float y)>
            {
                (half, height),
                (half, -rules.RoadDeck),
                (walk, rules.WalkwayHeadroom + 0.2f),
                (walk, -rules.RoadDeck),
            };

            TunnelSection s = Build(shape, points, 0f, rules);
            s.PerBore = perBore;
            return Twin(s, twin ? 2 : 1, ground, rules);
        }

        /// <summary>
        /// One bore or box with a carriageway over the other (#1679), for low vehicles only: the lower one the
        /// road's own line, a walkway on each, the upper deck a slab. The Eurasia Tunnel, two lanes on each deck,
        /// is 12 m inside. Fans stand in niches, so none hang over the road.
        /// </summary>
        public static TunnelSection DoubleDeck(RoadTunnelNeeds road, TunnelShape shape, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            int perDeck = road.LanesEachWay;
            float lane = road.LaneWidth > 0f ? road.LaneWidth : 3.5f;
            float half = Math.Max(perDeck * lane, road.CarriedEachWay) * 0.5f + rules.RoadEdgeStrip;
            float walk = half + rules.WalkwayWidth;
            float clear = rules.DoubleDeckClearance + DeckEquipment;
            float rise = clear + DeckSlabThickness;
            var points = new List<(float x, float y)>
            {
                (half, rise + clear), (walk, rise + rules.WalkwayHeadroom), (walk, -rules.RoadDeck), (half, -rules.RoadDeck),
            };
            TunnelSection s = Build(shape, points, 0f, rules);
            s.PerBore = perDeck;
            s.Decks = 2;
            s.DeckRise = rise;
            s.DeckSlab = DeckSlabThickness;
            s.HeightLimit = rules.DoubleDeckClearance - rules.DoubleDeckMargin;
            return s;
        }

        /// <summary>Lights and signs over each deck, and the upper deck's thickness.</summary>
        const float DeckEquipment = 0.3f, DeckSlabThickness = 0.4f;

        /// <summary>
        /// Adds a service bore (#1679): between twin bores, moved apart to leave their pillar of ground on each side
        /// of it, or beside a single one on the right. A box with two cells gets a wider passage between them instead.
        /// </summary>
        public static TunnelSection WithService(TunnelSection s, DigClass ground, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            if (s.Shape == TunnelShape.Box)
            {
                if (s.Bores > 1)
                {
                    s.ServiceCell = Math.Max(BoxGallery, rules.ServiceCellWidth);
                    s.BoreSpacing += s.ServiceCell - BoxGallery;
                }

                return s;
            }

            s.HasService = true;
            s.ServiceInner = rules.ServiceBoreInner;
            s.ServiceOuter = s.ServiceInner + 2f * (Math.Max(MinLining, Round(LiningShare * s.ServiceInner)) + AnnulusGap);
            s.ServiceCentreAbove = s.ServiceInner * 0.5f - rules.RailTrackBed;   // its floor level with the main bores' own
            float pillar = rules.PillarFor(ground) * s.OuterWidth;
            if (s.Bores > 1)
            {
                s.BoreSpacing = Math.Max(s.BoreSpacing, s.OuterWidth + s.ServiceOuter + 2f * pillar);
            }
            else
            {
                s.ServiceOffset = (s.OuterWidth + s.ServiceOuter) * 0.5f + pillar;
            }

            return s;
        }

        /// <summary>Distance between the centre lines of two lines in one box (#1679): each one's cells to their inside, and an inner wall between.</summary>
        public static float SharedOffset(in TunnelSection a, in TunnelSection b) =>
            a.TotalWidth * 0.5f - a.Lining + BoxInnerWall + b.TotalWidth * 0.5f - b.Lining;

        /// <summary>The part of a shared box one line has, with its neighbour's centre line <paramref name="offset"/> to its right (negative: left).</summary>
        public static TunnelSection Shared(TunnelSection s, in TunnelSection neighbour, float offset)
        {
            if (s.Shape != TunnelShape.Box || neighbour.Shape != TunnelShape.Box) return s;
            // The wall fills what is left between the two insides; its middle is the face.
            float mine = s.OwnHalf - s.Lining, theirs = neighbour.OwnHalf - neighbour.Lining;
            float face = mine + Math.Max(0f, Math.Abs(offset) - mine - theirs) * 0.5f;
            if (offset > 0f)
            {
                s.SharedRight = true;
                s.SharedRightFace = face;
            }
            else
            {
                s.SharedLeft = true;
                s.SharedLeftFace = -face;
            }

            return s;
        }

        /// <summary>
        /// Whether a kind of railway's bores are dug for its gauge's loading gauge (#1763): the lines whose trains come
        /// from the national network. A tram's, a metro's and a guideway's trains are the line's own.
        /// </summary>
        public static bool TakesLoadingGauge(RailKind kind) =>
            kind == RailKind.Commuter || kind == RailKind.Heavy || kind == RailKind.HighSpeed || kind == RailKind.Rack;

        /// <summary>
        /// The loading gauge a railway's bores are dug for (#1763), or null where none counts: its gauge's (the kind's own where
        /// <paramref name="gaugeMm"/> is 0), and on dual-gauge track the wider and the taller of the two gauges' trains.
        /// </summary>
        public static LoadingGauge LoadingGaugeOf(RailKind kind, int gaugeMm, int secondGaugeMm, RailRules railRules)
        {
            if (!TakesLoadingGauge(kind)) return null;
            LoadingGauge one = railRules.LoadingGaugeOf(gaugeMm > 0 ? gaugeMm : railRules.Kind(kind).GaugeMm);
            LoadingGauge two = secondGaugeMm > 0 ? railRules.LoadingGaugeOf(secondGaugeMm) : null;
            if (one == null || two == null) return one ?? two;
            return new LoadingGauge
            {
                GaugeMm = Math.Max(one.GaugeMm, two.GaugeMm), Width = Math.Max(one.Width, two.Width),
                Height = Math.Max(one.Height, two.Height), BodyHeight = Math.Max(one.Body, two.Body),
            };
        }

        /// <summary>Whether a line can have bores for car shuttles and rolling roads (#1763): the main lines, not a rack railway.</summary>
        public static bool TakesWideShuttles(RailKind kind) => kind == RailKind.Commuter || kind == RailKind.Heavy || kind == RailKind.HighSpeed;

        /// <summary>
        /// The widest and tallest body the bores of a railway take, metres (#1763): its loading gauge's, or a car
        /// shuttle's where they are dug for those. Without a loading gauge, what the bore is sized for. The height counts a
        /// raised pantograph, as the trains' own does (<see cref="LoadingGauge.Height"/>).
        /// </summary>
        public static void LargestTrain(RailCrossSection rail, bool wide, bool before, out float width, out float height,
            RailRules railRules = null, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            railRules ??= RailRules.Current;
            RailKindRules k = railRules.Kind(rail.Kind);
            int gauge = Math.Max(rail.GaugeMm, rail.SecondGaugeMm);
            if (gauge <= 0) gauge = k.GaugeMm;
            width = TrainWidth(gauge);
            // Under wires the roof is higher than the trains; a train may be as tall as the wire lets it.
            height = rail.Electrification == Electrification.Overhead ? Math.Max(k.Clearance, k.ContactWireHeight - rules.OverheadReductionInTunnel) : k.Clearance;
            LoadingGauge limit = before ? null : LoadingGaugeOf(rail.Kind, rail.GaugeMm, rail.SecondGaugeMm, railRules);
            if (limit != null)
            {
                width = Math.Max(width, (float)limit.Width);
                height = Math.Max(height, (float)limit.Height);
            }

            if (wide && !before && TakesWideShuttles(rail.Kind))
            {
                width = Math.Max(width, rules.WideShuttleWidth);
                height = Math.Max(height, rules.WideShuttleHeight);
            }
        }

        /// <summary>
        /// Whether a body fits a bore dug for trains of a size (<see cref="LargestTrain"/>); a body of unknown size (0) does.
        /// The room left for sway and the walkway takes a body a little over the size.
        /// </summary>
        public static bool Takes(float width, float height, double bodyWidth, double bodyHeight) => bodyWidth <= width + WidthToSpare && bodyHeight <= height + HeightToSpare;

        const float WidthToSpare = 0.3f, HeightToSpare = 0.2f;

        /// <summary>
        /// Why bores for car shuttles cannot be dug for a railway (#1763), in English (translated when shown), or null:
        /// two tracks in one bore stand too close for two of their wagons to pass.
        /// </summary>
        public static string WideShuttlesProblem(RailCrossSection rail, TunnelShape shape, TunnelLayout layout, float length, RailRules railRules = null, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            railRules ??= RailRules.Current;
            if (rail == null || !TakesWideShuttles(rail.Kind))
            {
                // TRANSLATORS: Why a tunnel cannot be dug wide enough for trains that carry cars and lorries (car shuttles)
                return Translations.Mark("Only main lines have tunnels for car shuttles.");
            }

            int perBore = PerBore(rail.TrackCount, shape, layout, length, wide: true, SpacingOf(rail, railRules), rules);
            // TRANSLATORS: Why a tunnel cannot be dug wide enough for trains that carry cars and lorries (car shuttles)
            return perBore > 1 && !WideTrainsPass(SpacingOf(rail, railRules), rules) ? Translations.Mark("Car shuttles need a bore for each track.") : null;
        }

        static float SpacingOf(RailCrossSection rail, RailRules railRules)
        {
            List<float> at = rail.TrackOffsets();
            float least = float.PositiveInfinity;
            for (int i = 1; i < at.Count; i++) least = Math.Min(least, at[i] - at[i - 1]);
            return at.Count > 1 ? least : railRules.Kind(rail.Kind).TrackSpacing;
        }

        static bool WideTrainsPass(float spacing, TunnelRules rules) => spacing >= rules.WideShuttleWidth + rules.LoadingGaugeRoom;

        /// <summary>Tracks in each bore of a railway laid out as asked: all of them, or half in each of twin bores.</summary>
        static int PerBore(int tracks, TunnelShape shape, TunnelLayout layout, float length, bool wide, float spacing, TunnelRules rules)
        {
            bool twin = tracks > 1 && (layout == TunnelLayout.TwinBore || (layout == TunnelLayout.Auto && shape != TunnelShape.FlatArch
                && (tracks > rules.RailSingleBoreMaxTracks || length > rules.RailTwinBoreFrom || (wide && !WideTrainsPass(spacing, rules)))));
            return twin ? (tracks + 1) / 2 : tracks;
        }

        /// <summary>
        /// The bores of a rail tunnel for a kind of line, its tracks (1 to 4),
        /// electrification and gauge, dug with a method's shape. Twin bores
        /// carry half the tracks each. Under an overhead line the bore is as tall as
        /// the design fixed to its roof needs at the line's voltage (#1757,
        /// <see cref="TunnelOverheads.ClearHeight"/>); without a design, as
        /// tunnels were dug before there was the choice.
        ///
        /// <para>The bore takes the widest and tallest train of the line's loading gauge, or with <paramref name="wide"/>
        /// car shuttles (#1763), and <paramref name="spread"/> metres from its first track to its last where the
        /// formation has more than the kind's spacing between them. <paramref name="before"/>: by the rule of before
        /// that, for a tunnel that stays as it was dug then (<see cref="TunnelDugBore.Pinned"/>): two tracks at
        /// most, a gauge's usual train, and the air of fast trains given height alone. <paramref name="secondGaugeMm"/>
        /// is the narrower gauge of dual-gauge track, 0 for none: its trains may be the taller ones. Under wires the
        /// contact wire hangs clear of the tallest train, so the bore is as tall as that needs (<see cref="OverheadLine.Tallest"/>).</para>
        /// </summary>
        public static TunnelSection Rail(RailKind kind, int tracks, Electrification electrification, int gaugeMm, TunnelShape shape, TunnelLayout layout,
            float length, DigClass ground, RailRules railRules = null, TunnelRules rules = null, TunnelOverhead overhead = TunnelOverhead.Unchosen, int volts = 0,
            bool wide = false, bool before = false, float spread = 0f, int secondGaugeMm = 0)
        {
            rules ??= TunnelRules.Current;
            railRules ??= RailRules.Current;
            RailKindRules k = railRules.Kind(kind);
            tracks = Math.Max(1, before ? Math.Min(2, tracks) : tracks);
            wide &= !before && TakesWideShuttles(kind);
            int perBore = before ? Before(tracks, shape, layout, length, rules) : PerBore(tracks, shape, layout, length, wide, k.TrackSpacing, rules);
            bool twin = perBore < tracks;

            int gauge = gaugeMm > 0 ? gaugeMm : k.GaugeMm;
            float width = TrainWidth(gauge), body = 0f, tall = 0f;   // body and tall: a train with a loading gauge's square shoulders
            LoadingGauge limit = before ? null : LoadingGaugeOf(kind, gauge, secondGaugeMm, railRules);
            if (limit != null) (body, tall) = ((float)limit.Width + rules.LoadingGaugeRoom, (float)limit.Body + rules.LoadingGaugeRoom);
            if (wide) (body, tall) = (Math.Max(body, rules.WideShuttleWidth + rules.LoadingGaugeRoom), Math.Max(tall, rules.WideShuttleHeight + rules.LoadingGaugeRoom));
            width = Math.Max(width, body);
            var line = new OverheadLine
            {
                Wired = electrification == Electrification.Overhead, Light = kind == RailKind.LightRail, Volts = volts,
                Clearance = k.Clearance, OverheadClearance = k.OverheadClearance, ContactWire = k.ContactWireHeight,
                Tallest = before ? 0f : TunnelOverheads.TallestTrain(kind, gauge, wide ? rules.WideShuttleHeight : 0f, railRules, secondGaugeMm),
            };
            float height = TunnelOverheads.ClearHeight(overhead, line, rules);
            float spacing = (perBore - 1) * k.TrackSpacing;   // from its first track to its last
            if (!twin && !before) spacing = Math.Max(spacing, spread);
            float half = spacing * 0.5f + width * 0.5f;
            float shoulder = half;
            float walk = half + 0.3f + rules.WalkwayWidth;   // walkway clear of the envelope
            List<(float x, float y)> Envelope(float top)
            {
                var points = new List<(float x, float y)>
                {
                    (spacing * 0.5f + width * 0.3f, top),   // pantograph or roof, narrower at the top
                    (shoulder, top * 0.65f),
                    (shoulder, -rules.RailTrackBed),
                    (walk, rules.WalkwayHeadroom),
                    (walk, 0f),
                };
                if (body > 0f)
                {
                    // The corners a train of its loading gauge fills: full width to three quarters of its height, most of it to the top.
                    points.Add((spacing * 0.5f + body * 0.5f, tall * 0.75f));
                    points.Add((spacing * 0.5f + body * 0.4f, tall));
                }

                if (kind == RailKind.VacuumTube && !before)
                {
                    // The tube itself, a hand's width clear of the lining all round (#1763).
                    float r = TubeProfile.Radius + TubeProfile.JointDepth + TubeRoom, middle = TubeProfile.CentreHeight + TubeProfile.RunningLevelOverLine;
                    for (int i = 0; i <= 4; i++)
                    {
                        double a = i * Math.PI / 8.0;
                        points.Add((spacing * 0.5f + r * (float)Math.Cos(a), middle + r * (float)Math.Sin(a)));
                    }
                }

                return points;
            }

            // Only what pushes air needs room for it: a vacuum tube has none to push (#1679).
            float area = kind == RailKind.VacuumTube ? 0f : rules.FreeAreaFor(k.DesignSpeed * 3.6f, perBore);
            float ratio = before ? 0f : rules.RailHeightToWidth;
            TunnelSection s = Build(shape, Envelope(height), area, rules, ratio);
            float plain = TunnelOverheads.ClearHeight(TunnelOverhead.Unchosen, line, rules);
            if (shape == TunnelShape.Circular && height > plain)
            {
                // Where the air a fast train pushes sizes a round bore, a taller envelope sits lower in the circle and
                // would leave it a little smaller: a design that needs more height never digs less (#1757).
                TunnelSection least = Build(shape, Envelope(plain), area, rules, ratio);
                if (least.InnerWidth > s.InnerWidth)
                {
                    s.InnerWidth = s.InnerHeight = least.InnerWidth;
                    s.Lining = least.Lining;
                    s.OuterWidth = s.OuterHeight = least.OuterWidth;
                    s.FreeArea = AreaAbove(s.CentreAbove, s.InnerWidth * 0.5f);
                }
            }

            s.PerBore = perBore;
            return Twin(s, twin ? 2 : 1, ground, rules);
        }

        /// <summary>Room between a vacuum tube's joints and the lining round it, metres.</summary>
        const float TubeRoom = 0.1f;

        /// <summary>Tracks in each bore by the rule of before (#1763): twin bores only as asked, or by length.</summary>
        static int Before(int tracks, TunnelShape shape, TunnelLayout layout, float length, TunnelRules rules) =>
            tracks == 2 && (layout == TunnelLayout.TwinBore || (layout == TunnelLayout.Auto && shape != TunnelShape.FlatArch && length > rules.RailTwinBoreFrom)) ? 1 : tracks;

        /// <summary>
        /// The bores of a railway's tunnel: its kind, tracks, electrification
        /// and gauge (the wider one of dual-gauge track, and the taller of
        /// the two gauges' trains), dug with a method's
        /// shape. One bore holds every track as the formation has them, twin
        /// bores half each; <paramref name="wide"/> for car shuttles, <paramref name="before"/>
        /// by the rule of before (#1763).
        /// </summary>
        public static TunnelSection Rail(RailCrossSection rail, TunnelShape shape, TunnelLayout layout, float length, DigClass ground,
            RailRules railRules = null, TunnelRules rules = null, TunnelOverhead overhead = TunnelOverhead.Unchosen, bool wide = false, bool before = false)
        {
            List<float> at = rail.TrackOffsets();
            float spread = at.Count > 2 ? at[at.Count - 1] - at[0] : 0f;
            return Rail(rail.Kind, rail.TrackCount, rail.Electrification, Math.Max(rail.GaugeMm, rail.SecondGaugeMm), shape, layout, length, ground, railRules, rules,
                overhead, rail.Power.Volts, wide, before, spread, Math.Min(rail.GaugeMm, rail.SecondGaugeMm));
        }

        internal static TunnelSection Twin(TunnelSection s, int bores, DigClass ground, TunnelRules rules)
        {
            s.Bores = bores;
            if (bores > 1)
            {
                s.BoreSpacing = s.Shape == TunnelShape.Box
                    ? s.OuterWidth - s.Lining + BoxGallery + BoxInnerWall   // cells side by side, sharing walls around the gallery
                    : s.OuterWidth * (1f + rules.PillarFor(ground));
            }

            return s;
        }

        /// <summary>
        /// Sizes one bore of a shape around symmetric points (x ≥ 0 half-widths, y above the running surface), with a
        /// least free area above it. A round bore grows for that area all round. A box or an arch grows taller until its
        /// inside is <paramref name="tallest"/> times as high as wide, then wider and taller together (#1763); 0 for taller alone.
        /// </summary>
        internal static TunnelSection Build(TunnelShape shape, List<(float x, float y)> points, float freeArea, TunnelRules rules, float tallest = 0f)
        {
            var s = new TunnelSection { Shape = shape, Bores = 1 };
            float maxX = 0f, maxY = float.NegativeInfinity, minY = float.PositiveInfinity;
            foreach ((float x, float y) in points)
            {
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
                minY = Math.Min(minY, y);
            }

            switch (shape)
            {
                case TunnelShape.Circular:
                {
                    (float c, float r) = SmallestCircle(points);
                    r = GrowForArea(c, r, freeArea);
                    float inner = Round(2f * r);
                    r = inner * 0.5f;
                    s.InnerWidth = s.InnerHeight = inner;
                    s.Lining = Math.Max(MinLining, Round(LiningShare * inner)) + AnnulusGap;
                    s.OuterWidth = s.OuterHeight = inner + 2f * s.Lining;
                    s.CentreAbove = c;
                    s.FreeArea = AreaAbove(c, r);
                    break;
                }

                case TunnelShape.Horseshoe:
                case TunnelShape.FlatArch:
                {
                    // Vertical walls to the springing, a half-circle roof (a flat arch's half ellipse is lower); the floor at the deck's bottom.
                    float flat = shape == TunnelShape.FlatArch ? FlatArchRise : 1f;
                    float halfWidth = maxX;
                    float wallTop = WallTop(points, halfWidth, flat);
                    float innerHeight = wallTop + flat * halfWidth - minY;
                    float areaAbove = 2f * halfWidth * Math.Max(0f, wallTop) + (float)(Math.PI * halfWidth * halfWidth * flat * 0.5);
                    if (tallest > 0f && freeArea > areaAbove && halfWidth > 0f && innerHeight + (freeArea - areaAbove) / (2f * halfWidth) > tallest * 2f * halfWidth)
                    {
                        // The half width at which the area is reached with the height just that many times the width.
                        double a = 4.0 * tallest - 2.0 * flat + Math.PI * flat * 0.5;
                        halfWidth = Math.Max(halfWidth, (float)((-minY + Math.Sqrt(minY * (double)minY + a * freeArea)) / a));
                        wallTop = WallTop(points, halfWidth, flat);
                        innerHeight = wallTop + flat * halfWidth - minY;
                        areaAbove = 2f * halfWidth * Math.Max(0f, wallTop) + (float)(Math.PI * halfWidth * halfWidth * flat * 0.5);
                    }

                    if (freeArea > areaAbove && halfWidth > 0f)
                    {
                        float extra = (freeArea - areaAbove) / (2f * halfWidth);
                        innerHeight += extra;
                        areaAbove = freeArea;
                    }

                    s.InnerWidth = Round(2f * halfWidth);
                    s.InnerHeight = Round(innerHeight);
                    s.Lining = HorseshoeLining;
                    s.ArchRise = s.InnerWidth * 0.5f * flat;
                    s.OuterWidth = s.InnerWidth + 2f * s.Lining;
                    s.OuterHeight = s.InnerHeight + 2f * s.Lining;
                    s.CentreAbove = minY + s.InnerHeight * 0.5f;
                    s.FreeArea = areaAbove;
                    break;
                }

                default:
                {
                    float top = maxY;
                    if (tallest > 0f && freeArea > 0f && maxX > 0f && freeArea / (2f * maxX) - minY > tallest * 2f * maxX)
                    {
                        // The width at which the area is reached with the height just that many times the width.
                        float w = (float)((-minY + Math.Sqrt(minY * (double)minY + 4.0 * tallest * freeArea)) / (2.0 * tallest));
                        maxX = Math.Max(maxX, Math.Min(w, freeArea / top) * 0.5f);   // no wider than the trains' own height asks
                    }

                    if (freeArea > 0f && maxX > 0f)
                    {
                        top = Math.Max(top, freeArea / (2f * maxX));
                    }

                    s.InnerWidth = Round(2f * maxX);
                    s.InnerHeight = Round(top - minY);
                    s.Lining = BoxWall;
                    s.OuterWidth = s.InnerWidth + 2f * BoxWall;
                    s.OuterHeight = s.InnerHeight + 2f * BoxWall;
                    s.CentreAbove = minY + s.InnerHeight * 0.5f;
                    s.FreeArea = s.InnerWidth * top;
                    break;
                }
            }

            return s;
        }

        /// <summary>How high the walls of an arched bore go for its arch, half as wide as given, to clear every point.</summary>
        static float WallTop(List<(float x, float y)> points, float halfWidth, float flat)
        {
            float wallTop = 0f;
            foreach ((float x, float y) in points)
            {
                float rise = flat * (float)Math.Sqrt(Math.Max(0f, halfWidth * halfWidth - x * x));
                wallTop = Math.Max(wallTop, y - rise);
            }

            return wallTop;
        }

        /// <summary>Rise of a flat arch over its springing, a share of half its width (#1679).</summary>
        public const float FlatArchRise = 0.45f;

        /// <summary>Rounds a size up to the next 5 cm, as a designer would.</summary>
        static float Round(float metres) => (float)Math.Ceiling(metres * 20f - 1e-3f) / 20f;

        /// <summary>The smallest circle centred on the vertical axis holding every point and its mirror: (centre height, radius).</summary>
        public static (float centre, float radius) SmallestCircle(IReadOnlyList<(float x, float y)> points)
        {
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            foreach ((float _, float y) in points)
            {
                lo = Math.Min(lo, y);
                hi = Math.Max(hi, y);
            }

            float Radius(float c)
            {
                float r = 0f;
                foreach ((float x, float y) in points)
                {
                    r = Math.Max(r, x * x + (y - c) * (y - c));
                }

                return (float)Math.Sqrt(r);
            }

            // The radius is convex in the centre height: a fixed number of
            // golden-section steps, so every machine lands on the same answer.
            for (int i = 0; i < 80; i++)
            {
                float a = lo + (hi - lo) * 0.382f, b = lo + (hi - lo) * 0.618f;
                if (Radius(a) <= Radius(b)) hi = b;
                else lo = a;
            }

            float centre = (lo + hi) * 0.5f;
            return (centre, Radius(centre));
        }

        /// <summary>Area of a circle of radius r centred c above a level line, above that line.</summary>
        public static float AreaAbove(float c, float r)
        {
            float d = Math.Max(-r, Math.Min(r, c));
            // Segment below the line (the chord is d below the centre).
            double below = r * r * Math.Acos(d / r) - d * Math.Sqrt(Math.Max(0.0, r * (double)r - d * d));
            return (float)(Math.PI * r * r - below);
        }

        /// <summary>Grows a circle about its centre until the area above the running surface reaches <paramref name="area"/>.</summary>
        static float GrowForArea(float c, float r, float area)
        {
            if (area <= 0f || AreaAbove(c, r) >= area)
            {
                return r;
            }

            float lo = r, hi = r * 3f + 10f;
            for (int i = 0; i < 60; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (AreaAbove(c, mid) >= area) hi = mid;
                else lo = mid;
            }

            return hi;
        }

        /// <summary>The shape a dig method gives.</summary>
        public static TunnelShape ShapeOf(DigMethod method) => method switch
        {
            DigMethod.TunnelBoring => TunnelShape.Circular,
            DigMethod.Floating => TunnelShape.Circular,
            DigMethod.DrillAndBlast => TunnelShape.Horseshoe,
            _ => TunnelShape.Box,
        };
    }
}
