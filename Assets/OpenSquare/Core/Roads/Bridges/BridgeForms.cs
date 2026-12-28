using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// The design of a span within its structural family (<see cref="BridgeType"/>), issue #1765: what it looks like and
    /// what it can do and costs (<see cref="BridgeFormSpec"/>). Part of the save format: append only. The numbers mean
    /// nothing else; no rule may compare them.
    /// </summary>
    public enum BridgeForm : byte
    {
        /// <summary>Its family's own first design, as every bridge was before there were others.</summary>
        Standard = 0,

        /// <summary>A solid concrete slab without beams.</summary>
        ConcreteSlab = 1,

        /// <summary>A concrete frame: the slab and its legs are one, deeper at the corners.</summary>
        RigidFrame = 2,

        /// <summary>Prestressed beams joined to their abutments, without joints.</summary>
        IntegralBeam = 3,

        /// <summary>Steel plate girders under a concrete slab.</summary>
        PlateGirder = 4,

        /// <summary>A railway between two plate girders.</summary>
        HalfThroughGirder = 5,

        /// <summary>A concrete box of one depth, cast in place.</summary>
        BoxGirder = 6,

        /// <summary>A concrete box deeper over its piers, built out from them piece by piece.</summary>
        CantileverBox = 7,

        /// <summary>A concrete box of precast pieces, set span by span.</summary>
        SegmentalBox = 8,

        /// <summary>The road on top of steel trusses.</summary>
        DeckTruss = 9,

        /// <summary>The road between two low trusses, open above.</summary>
        PonyTruss = 10,

        /// <summary>The road through two trusses joined overhead.</summary>
        ThroughTruss = 11,

        /// <summary>Two decks, on the top and on the bottom chords.</summary>
        DoubleDeckTruss = 12,

        /// <summary>Trusses deepest over the piers, reaching out to a span hung between them.</summary>
        CantileverTruss = 13,

        /// <summary>Short girders on braced steel towers.</summary>
        SteelTrestle = 14,

        /// <summary>Short timber spans on rows of posts.</summary>
        TimberTrestle = 15,

        /// <summary>Steel panels pinned together beside the road (Bailey).</summary>
        PanelBridge = 16,

        /// <summary>Timber beams, sawn or glued.</summary>
        TimberBeam = 17,

        /// <summary>Timber trusses under a roof.</summary>
        CoveredBridge = 18,

        /// <summary>Trusses of glued timber.</summary>
        GlulamTruss = 19,

        /// <summary>Arches of glued timber under the road.</summary>
        GlulamArch = 20,

        /// <summary>Stone vaults, one or a row.</summary>
        StoneArch = 21,

        /// <summary>A row of brick vaults on tall piers.</summary>
        BrickArch = 22,

        /// <summary>A slender concrete arch under the road, with columns.</summary>
        ConcreteDeckArch = 23,

        /// <summary>Steel ribs under the road, with columns.</summary>
        SteelDeckArch = 24,

        /// <summary>An arch that springs below the deck and rises through it.</summary>
        HalfThroughArch = 25,

        /// <summary>An arch over the deck, held together by it, with upright hangers.</summary>
        TiedArch = 26,

        /// <summary>A tied arch whose hangers cross each other.</summary>
        NetworkArch = 27,

        /// <summary>A concrete trough that carries a canal.</summary>
        CanalBridgeConcrete = 28,

        /// <summary>A steel trough that carries a canal.</summary>
        CanalBridgeSteel = 29,

        /// <summary>Soil and plants over a road or railway, for animals.</summary>
        GreenBridge = 30,

        /// <summary>Low towers and flat stays that help a deep girder.</summary>
        Extradosed = 31,

        /// <summary>Stays from one pylon.</summary>
        OnePylon = 32,

        /// <summary>A row of equal spans, each held by the stays of the pylons between them.</summary>
        SeveralPylons = 33,

        /// <summary>A suspension bridge whose cables end on its own deck.</summary>
        SelfAnchored = 34,

        /// <summary>A light deck for people on foot, hung from two cables.</summary>
        SuspensionFootbridge = 35,

        /// <summary>A thin concrete band hung between its abutments.</summary>
        StressRibbon = 36,

        /// <summary>A road on pontoons.</summary>
        Floating = 37,

        /// <summary>A road on pontoons, with a part that draws back for boats.</summary>
        FloatingDraw = 38,

        /// <summary>One leaf that tips up.</summary>
        SingleBascule = 39,

        /// <summary>A leaf that rolls back on its rounded heel.</summary>
        RollingBascule = 40,

        /// <summary>Two arms that turn away from each other.</summary>
        DoubleSwing = 41,

        /// <summary>A deck that slides back.</summary>
        Retractable = 42,

        /// <summary>A deck that folds up in three pieces.</summary>
        Folding = 43,

        /// <summary>A footbridge that rolls up.</summary>
        Curling = 44,

        /// <summary>A curved footbridge that turns about its banks.</summary>
        Tilt = 45,
    }

    /// <summary>How a design a player chose fills a crossing.</summary>
    public enum BridgeFill : byte
    {
        /// <summary>Every span is of this design (a viaduct, girders, rows of arches).</summary>
        EverySpan,

        /// <summary>One main span over the longest gap; the rest are the cheapest that fit.</summary>
        OneMain,

        /// <summary>Main spans one after another along the free water or valley, with side spans at the ends.</summary>
        SeveralMains,

        /// <summary>The span over the navigation channel, which opens; the rest are the cheapest that fit.</summary>
        Channel,
    }

    /// <summary>The families the bridge menu shows first, each opening onto its designs. Not saved.</summary>
    public enum BridgeGroup : byte
    {
        /// <summary>Viaducts, girders and slabs, on piers, towers, posts or pontoons.</summary>
        Beam,

        /// <summary>Trusses of steel or timber.</summary>
        Truss,
        Arch,
        CableStayed,
        Suspension,

        /// <summary>Spans that open for boats.</summary>
        Movable,
    }

    /// <summary>What a span or a pier is built of, for how it is drawn.</summary>
    public enum BridgeMaterial : byte
    {
        Concrete,
        PaintedSteel,
        WeatheringSteel,
        Stone,
        Brick,
        Timber,
    }

    /// <summary>What a design's piers look like. Part of the save format: append only.</summary>
    public enum BridgePierForm : byte
    {
        /// <summary>As the span's design has it (<see cref="BridgeFormSpec.Pier"/>); where that says nothing either, a wall, or two columns and a cap beam under a wide deck.</summary>
        Auto = 0,

        /// <summary>One wall across the road.</summary>
        Wall,

        /// <summary>Two columns with a cap beam.</summary>
        TwinColumn,

        /// <summary>One column whose head reaches out under the deck.</summary>
        Hammerhead,

        /// <summary>Two legs leaning apart from one foot.</summary>
        V,

        /// <summary>One column that parts into two arms.</summary>
        Y,

        /// <summary>Two columns outside what passes between them, with a beam across.</summary>
        Portal,

        /// <summary>One tall pier, wider at its foot.</summary>
        Tapered,

        /// <summary>A braced steel tower on four legs.</summary>
        SteelTower,

        /// <summary>A row of timber posts, the outer ones leaning, with braces.</summary>
        TimberBent,
    }

    /// <summary>What a road or track on a bridge carries, for the designs that may carry it.</summary>
    [Flags]
    public enum BridgeLoads : ushort
    {
        /// <summary>Not known: any design may be taken.</summary>
        None = 0,

        /// <summary>People on foot and cycles only.</summary>
        Foot = 1,

        /// <summary>Cars, lorries, buses and trolleybuses.</summary>
        Road = 2,

        /// <summary>Trams and light rail.</summary>
        Tram = 4,

        /// <summary>Metros, commuter trains, main lines and freight.</summary>
        Rail = 8,

        /// <summary>High-speed trains.</summary>
        HighSpeed = 16,

        Maglev = 32,

        /// <summary>A vacuum tube.</summary>
        Tube = 64,

        /// <summary>The water of a canal, on a bridge of its own (<c>CanalBridges</c>).</summary>
        Canal = 128,

        /// <summary>The beams of a monorail, laid on the bridge's deck (<see cref="LineBridgePlanner"/>).</summary>
        Monorail = 256,

        /// <summary>A funicular's rails and cable. A design for trains carries it too, unless it opens (<see cref="BridgeFormSpec.MayCarry"/>).</summary>
        Funicular = 512,

        /// <summary>Everything that runs on the ground.</summary>
        Ground = Foot | Road | Tram | Rail | HighSpeed,

        /// <summary>Everything the game's roads, tracks and lines carry.</summary>
        All = Foot | Road | Tram | Rail | HighSpeed | Maglev | Tube | Monorail | Funicular,
    }

    /// <summary>Where the ribs of an arch may be.</summary>
    public enum BridgeArchPlace : byte
    {
        /// <summary>Under the deck where there is room, else over it.</summary>
        Either,

        /// <summary>Under the deck only.</summary>
        Under,

        /// <summary>Over the deck only.</summary>
        Over,
    }

    /// <summary>
    /// What one design can do and costs. The game's own are <see cref="Defaults"/> (BridgeFormTable.cs); a ruleset's <c>bridges.forms</c>
    /// table changes them (docs/RULESETS.md). A new design is one entry of <see cref="BridgeForm"/>, one of these, its
    /// name and glyph, and a drawing function (docs/ROADS.md, "A new bridge design"). Plain data, no Unity types.
    /// </summary>
    public sealed partial class BridgeFormSpec
    {
        /// <summary>Its name in a ruleset and in the console, in snake case.</summary>
        public readonly string Key;

        /// <summary>Its family: what clearance, foundations, upkeep and shared decks go by.</summary>
        public readonly BridgeType Family;

        public readonly BridgeForm Form;

        /// <summary>Where the menu shows it; its family's unless the design says otherwise.</summary>
        public BridgeGroup Group;

        /// <summary>Its glyph in core.pictures (Tools/assets/glyph_shapes.py): by its key.</summary>
        public string Glyph => "os-bridge-" + Key.Replace('_', '-');

        public BridgeFill Fill;

        /// <summary>The longest span, and the one a chosen design takes where nothing forces another, metres.</summary>
        public float MaxSpan, MainSpan;

        /// <summary>The piers of a row of spans stand as a plain viaduct's (<see cref="BridgeRules.SpacingAt"/>) up to its longest span; else at least its usual span apart.</summary>
        public bool ViaductSpacing;

        /// <summary>The usual span is kept however tall the piers are.</summary>
        public bool FixedSpacing;

        /// <summary>For main spans: a side span's length as a share of the main span; 0 where the design asks for none.</summary>
        public float SideShare;

        /// <summary>
        /// Price of a square metre of deck at a short span, euros; 0 where <see cref="PriceRatio"/> gives it. And the
        /// share it rises by at the longest span.
        /// </summary>
        public double CostPerSquareMetre;
        public double LongSpanShare = 0.5;

        /// <summary>Its price as a multiple of the plain viaduct's (docs/RULESETS.md, "Where the figures of the bridges are from").</summary>
        public double PriceRatio;

        /// <summary>Its price is already that of what it carries (a footbridge's), so <see cref="BridgeRules.LoadFactor"/> does not count.</summary>
        public bool PricedForItsUse;

        /// <summary>
        /// The deck's depth from the road to its underside at mid-span: the span divided by <see cref="DepthRatio"/>
        /// (0: the same at any span), at least <see cref="DepthLeast"/> and at most <see cref="DepthMost"/> metres.
        /// </summary>
        public float DepthRatio, DepthLeast = 1.5f, DepthMost = float.PositiveInfinity;

        /// <summary>The same over the piers, for a haunched deck (0: as at mid-span).</summary>
        public float PierDepthRatio;

        /// <summary>An arch's rise from its springings to its crown: the span divided by this.</summary>
        public float RiseRatio;

        /// <summary>
        /// How deep an arch's ribs are at the crown: the span divided by this, and a quarter more where they are trusses
        /// (<see cref="TrussRibsFrom"/>). 0: not counted in what passes under it, as in a family's first design and in vaults.
        /// </summary>
        public float RibRatio;

        /// <summary>The share of an arch's rise that is under the road, for one that rises through the deck.</summary>
        public float BelowShare;

        /// <summary>A main cable's sag under its towers' tops: the span divided by this.</summary>
        public float SagRatio;

        /// <summary>The height of its pylons or towers over the deck, as a share of the span.</summary>
        public float TowerShare;

        /// <summary>
        /// The height of trusses or girders beside the deck over the road: the span divided by <see cref="HeightRatio"/>
        /// (0: nothing stands over the road), at least <see cref="HeightLeast"/> metres.
        /// </summary>
        public float HeightRatio, HeightLeast;

        /// <summary>The span divided by <see cref="HeightRatio"/> is the whole height of what stands beside the deck, from the deck's underside, not what is over the road.</summary>
        public bool HeightFromUnder;

        /// <summary>
        /// For a row of girders on braced towers: the short span over each tower, metres, between two of the usual span
        /// (<see cref="BridgeDesigner"/>); 0 for spans of one length.
        /// </summary>
        public float TowerSpan;

        /// <summary>
        /// The least width of its deck, metres, however narrow the way on it: a planted bridge for animals; 0: as wide as its
        /// way. So far only the drawing asks (<see cref="HalfOf"/>).
        /// </summary>
        public float LeastWidth;

        /// <summary>Half the width of its deck under a way of this half width.</summary>
        public float HalfOf(float wayHalf) => Math.Max(wayHalf, LeastWidth * 0.5f);

        /// <summary>How far a covered bridge's roof rises over its trusses, metres.</summary>
        public const float RoofRise = 2.4f;

        /// <summary>Where an arch's ribs may be.</summary>
        public BridgeArchPlace Place;

        /// <summary>The widest road it carries and the longest bridge of it from one abutment to the other, metres; 0 for no limit.</summary>
        public float MostWidth, MostLength;

        public BridgePierForm Pier;

        public BridgeMaterial Material, PierMaterial;

        /// <summary>Days to set its site up; 0 where the road works' own table for the family holds.</summary>
        public int SetupDays;

        /// <summary>Upkeep of a new bridge, cents a square metre of deck a year; 0 where <see cref="UpkeepPercent"/> or, without that, the family's holds.</summary>
        public long UpkeepCents;

        /// <summary>The same as a share of its price, per cent a year; 0 where the family's holds.</summary>
        public double UpkeepPercent;

        /// <summary>Years it lasts; 0 where the upkeep rules' own hold.</summary>
        public int LifeYears;

        /// <summary>The first year it can be built in; 0 for always.</summary>
        public int FirstYear;

        /// <summary>What it may carry.</summary>
        public BridgeLoads Carries = BridgeLoads.All;

        /// <summary>It carries only a road that is straight over its span (<see cref="BridgeRules.StraightWithin"/>).</summary>
        public bool StraightOnly;

        /// <summary>It carries only a road that bows over its span, wholly beside the line between its ends (<see cref="MovableMotion.Bows"/>): a tilting bridge.</summary>
        public bool BentOnly;

        /// <summary>Seconds a span that opens takes to open, and to shut; 0 where its kind's own hold (<see cref="MovableBridgeSite.Of"/>).</summary>
        public int MoveSeconds;

        /// <summary>The game may pick it by itself, where it is the cheapest that fits and <see cref="Pick"/> holds.</summary>
        public bool Auto;

        /// <summary>It has a drawing of its own. Without one it looks as its family's first design does, and neither the menu nor the game's own pick offers it.</summary>
        public bool Drawn;

        /// <summary>The road and track tools show it: it is drawn, and roads or tracks may run on it (a canal's trough is not theirs).</summary>
        public bool Offered => Drawn && (Carries & BridgeLoads.All) != 0;

        public BridgeFormSpec(string key, BridgeType family, BridgeForm form = BridgeForm.Standard)
        {
            Key = key;
            Family = family;
            Form = form;
            Auto = PickOf(key, out Pick);
            Group = family.IsMovable() ? BridgeGroup.Movable : family switch
            {
                BridgeType.Arch => BridgeGroup.Arch,
                BridgeType.CableStayed => BridgeGroup.CableStayed,
                BridgeType.Suspension => BridgeGroup.Suspension,
                _ => BridgeGroup.Beam,
            };
        }

        public BridgeFormSpec Clone() => (BridgeFormSpec)MemberwiseClone();

        /// <summary>The deck's depth at mid-span, metres.</summary>
        public float DepthAt(float span) => DepthRatio > 0f ? Math.Max(DepthLeast, Math.Min(DepthMost, span / DepthRatio)) : DepthLeast;

        /// <summary>The deck's depth over its piers, metres.</summary>
        public float DepthOverPier(float span) => PierDepthRatio > 0f ? Math.Max(DepthLeast, Math.Min(DepthMost, span / PierDepthRatio)) : DepthAt(span);

        public float RiseAt(float span) => RiseRatio > 0f ? span / RiseRatio : 0f;

        /// <summary>Steel ribs under the road are trusses over this span, metres (1,000 ft: docs/RULESETS.md).</summary>
        public const float TrussRibsFrom = 305f;

        /// <summary>Whether its ribs are trusses at this span.</summary>
        public bool TrussRibsAt(float span) => Form == BridgeForm.SteelDeckArch && span > TrussRibsFrom;

        /// <summary>How deep an arch's ribs are at the crown, metres.</summary>
        public float RibAt(float span) => RibRatio > 0f ? span / RibRatio * (TrussRibsAt(span) ? 1.25f : 1f) : 0f;

        public float SagAt(float span) => SagRatio > 0f ? span / SagRatio : 0f;

        /// <summary>How far the deck itself hangs below the road's line at mid-span, metres: a stress ribbon's sag, 0 for any other design.</summary>
        public float HangAt(float span) => Form == BridgeForm.StressRibbon ? SagAt(span) : 0f;

        /// <summary>
        /// How far trusses or girders beside the deck reach over the road, metres: storeys of panels as high as
        /// <see cref="HeightLeast"/> each, and a covered bridge with its roof.
        /// </summary>
        public float HeightAt(float span)
        {
            if (HeightRatio <= 0f && HeightLeast <= 0f) return 0f;
            if (Form == BridgeForm.PanelBridge) return BridgePanels.Of(span).Storeys * HeightLeast - BridgePanels.Foot;
            float over = HeightRatio > 0f ? span / HeightRatio - (HeightFromUnder ? DepthAt(span) : 0f) : 0f;
            return Math.Max(HeightLeast, over) + (Form == BridgeForm.CoveredBridge ? RoofRise : 0f);
        }

        /// <summary>How far apart its piers stand where they may stand anywhere and the deck is <paramref name="height"/> metres up.</summary>
        public float Spacing(BridgeRules rules, float height)
        {
            if (ViaductSpacing) return Math.Min(rules.SpacingAt(height), MaxSpan);
            return Math.Min(MaxSpan, FixedSpacing ? MainSpan : Math.Max(rules.SpacingAt(height), MainSpan));
        }

        /// <summary>Whether it may carry this traffic (<see cref="BridgeLoads.None"/>: not known, yes).</summary>
        public bool MayCarry(BridgeLoads loads)
        {
            BridgeLoads carries = Carries;
            if ((carries & BridgeLoads.Rail) != 0 && !Family.IsMovable()) carries |= BridgeLoads.Funicular; // rails are rails; its cable cannot part
            return (loads & ~carries) == 0;
        }

        /// <summary>Whether arches, trusses, girders or a planted verge stand beside its way at the edge, so that no second deck can be built onto it there. <paramref name="above"/>: an arch over the deck.</summary>
        public bool HoldsEdge(bool above) => (Family == BridgeType.Arch && above) || HeightRatio > 0f || HeightLeast > 0f || LeastWidth > 0f || Form == BridgeForm.HalfThroughGirder;

        public override string ToString() => Key;
    }

    /// <summary>What a player, an import or a command asks of a road's bridges. All zero: the game picks (#1765).</summary>
    public struct BridgeWish
    {
        public BridgeStyle Style;

        /// <summary>The design within the style's family; not read for <see cref="BridgeStyle.Auto"/>.</summary>
        public BridgeForm Form;

        /// <summary>The piers' form; <see cref="BridgePierForm.Auto"/>: the design's own.</summary>
        public BridgePierForm Pier;

        /// <summary>What the bridges carry; <see cref="BridgeLoads.None"/> where that is not known.</summary>
        public BridgeLoads Loads;

        /// <summary>The year they are built in; 0 where that does not count.</summary>
        public int Year;

        /// <summary>
        /// The game picks among the families' first designs only, as before there were others: for a road saved without
        /// its spans, which keeps looking as it did.
        /// </summary>
        public bool AsBefore;

        /// <summary>The game may take a span that opens by itself, where no other clears the ships: for a road the player draws.</summary>
        public bool MayOpen;

        public BridgeWish(BridgeStyle style, BridgeForm form = BridgeForm.Standard, BridgePierForm pier = BridgePierForm.Auto,
            BridgeLoads loads = BridgeLoads.None, int year = 0)
        {
            Style = style;
            Form = form;
            Pier = pier;
            Loads = loads;
            Year = year;
            AsBefore = false;
            MayOpen = false;
        }

        /// <summary>The design asked for, null where the game picks.</summary>
        public readonly BridgeFormSpec Chosen(BridgeRules rules) => Style.Type() is BridgeType type ? rules.FormOf(type, Form) : null;

        /// <summary>Half the width of the deck of the design asked for, under a way <paramref name="wayHalf"/> metres wide each side: a planted deck is wider than its path.</summary>
        public readonly float DeckHalf(float wayHalf, BridgeRules rules) => Chosen(rules)?.HalfOf(wayHalf) ?? wayHalf;
    }
}
