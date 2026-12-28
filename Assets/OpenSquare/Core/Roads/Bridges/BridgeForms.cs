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
        /// <summary>Viaducts and girders.</summary>
        Beam,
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

        All = Foot | Road | Tram | Rail | HighSpeed | Maglev | Tube,
    }

    /// <summary>
    /// What one design can do and costs. The game's own are <see cref="Defaults"/>; a ruleset's <c>bridges.forms</c>
    /// table changes them (docs/RULESETS.md). A new design is one entry of <see cref="BridgeForm"/>, one of these, its
    /// name and glyph, and a drawing function (docs/ROADS.md, "A new bridge design"). Plain data, no Unity types.
    /// </summary>
    public sealed class BridgeFormSpec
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

        /// <summary>Price of a square metre of deck at a short span, euros, and the share it rises by at the longest span.</summary>
        public double CostPerSquareMetre;
        public double LongSpanShare = 0.5;

        /// <summary>
        /// The deck's depth from the road to its underside at mid-span: the span divided by <see cref="DepthRatio"/>
        /// (0: the same at any span), at least <see cref="DepthLeast"/> and at most <see cref="DepthMost"/> metres.
        /// </summary>
        public float DepthRatio, DepthLeast = 1.5f, DepthMost = float.PositiveInfinity;

        /// <summary>The same over the piers, for a haunched deck (0: as at mid-span).</summary>
        public float PierDepthRatio;

        /// <summary>An arch's rise from its springings to its crown: the span divided by this.</summary>
        public float RiseRatio;

        /// <summary>A main cable's sag under its towers' tops: the span divided by this.</summary>
        public float SagRatio;

        /// <summary>The height of its pylons or towers over the deck, as a share of the span.</summary>
        public float TowerShare;

        public BridgePierForm Pier;

        public BridgeMaterial Material, PierMaterial;

        /// <summary>Days to set its site up; 0 where the road works' own table for the family holds.</summary>
        public int SetupDays;

        /// <summary>Upkeep of a new bridge, cents a square metre of deck a year; 0 where the family's holds.</summary>
        public long UpkeepCents;

        /// <summary>The first year it can be built in; 0 for always.</summary>
        public int FirstYear;

        /// <summary>What it may carry.</summary>
        public BridgeLoads Carries = BridgeLoads.All;

        /// <summary>It carries only a road that is straight over its span (<see cref="BridgeRules.StraightWithin"/>).</summary>
        public bool StraightOnly;

        /// <summary>The game may pick it by itself, where it is the cheapest that fits.</summary>
        public bool Auto;

        public BridgeFormSpec(string key, BridgeType family, BridgeForm form = BridgeForm.Standard)
        {
            Key = key;
            Family = family;
            Form = form;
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

        public float SagAt(float span) => SagRatio > 0f ? span / SagRatio : 0f;

        /// <summary>How far apart its piers stand where they may stand anywhere and the deck is <paramref name="height"/> metres up.</summary>
        public float Spacing(BridgeRules rules, float height)
        {
            if (ViaductSpacing) return Math.Min(rules.SpacingAt(height), MaxSpan);
            return Math.Min(MaxSpan, FixedSpacing ? MainSpan : Math.Max(rules.SpacingAt(height), MainSpan));
        }

        /// <summary>Whether it may carry this traffic (<see cref="BridgeLoads.None"/>: not known, yes).</summary>
        public bool MayCarry(BridgeLoads loads) => (loads & ~Carries) == 0;

        public override string ToString() => Key;

        /// <summary>Everything but an evacuated tube, which cannot be opened, and a maglev, whose guideway has no movable joint.</summary>
        const BridgeLoads Opening = BridgeLoads.All & ~(BridgeLoads.Maglev | BridgeLoads.Tube);

        /// <summary>The game's own designs, the families' first ones before any other.</summary>
        public static BridgeFormSpec[] Defaults() => new[]
        {
            new BridgeFormSpec("viaduct", BridgeType.Viaduct)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 50f, MainSpan = 30f, ViaductSpacing = true, CostPerSquareMetre = 2_500.0, LongSpanShare = 0.0, Auto = true,
            },
            new BridgeFormSpec("girder", BridgeType.Girder)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 260f, MainSpan = 80f, CostPerSquareMetre = 3_800.0, DepthRatio = 40f, PierDepthRatio = 20f, Auto = true,
            },
            new BridgeFormSpec("arch", BridgeType.Arch)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 550f, MainSpan = 150f, CostPerSquareMetre = 5_500.0, RiseRatio = 6f, Auto = true,
            },
            new BridgeFormSpec("cable_stayed", BridgeType.CableStayed)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 1_100f, MainSpan = 300f, CostPerSquareMetre = 7_000.0, DepthLeast = 2.5f, TowerShare = 0.22f, Auto = true,
            },
            new BridgeFormSpec("suspension", BridgeType.Suspension)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 2_000f, MainSpan = 600f, CostPerSquareMetre = 9_500.0, DepthRatio = 120f, DepthLeast = 3f, DepthMost = 8f,
                TowerShare = 0.11f, SagRatio = 10f, Material = BridgeMaterial.PaintedSteel, Auto = true,
            },
            new BridgeFormSpec("bascule", BridgeType.Bascule)
            {
                Fill = BridgeFill.Channel, MaxSpan = 100f, MainSpan = 60f, CostPerSquareMetre = 12_000.0, DepthRatio = 35f, Material = BridgeMaterial.PaintedSteel, Carries = Opening,
            },
            new BridgeFormSpec("swing", BridgeType.Swing)
            {
                Fill = BridgeFill.Channel, MaxSpan = 160f, MainSpan = 80f, CostPerSquareMetre = 10_000.0, DepthRatio = 35f, Material = BridgeMaterial.PaintedSteel, Carries = Opening,
            },
            new BridgeFormSpec("vertical_lift", BridgeType.VerticalLift)
            {
                Fill = BridgeFill.Channel, MaxSpan = 170f, MainSpan = 100f, CostPerSquareMetre = 13_000.0, DepthRatio = 35f, Material = BridgeMaterial.PaintedSteel, Carries = Opening,
            },
        };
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

        public BridgeWish(BridgeStyle style, BridgeForm form = BridgeForm.Standard, BridgePierForm pier = BridgePierForm.Auto,
            BridgeLoads loads = BridgeLoads.None, int year = 0)
        {
            Style = style;
            Form = form;
            Pier = pier;
            Loads = loads;
            Year = year;
            AsBefore = false;
        }

        /// <summary>The design asked for, null where the game picks.</summary>
        public readonly BridgeFormSpec Chosen(BridgeRules rules) => Style.Type() is BridgeType type ? rules.FormOf(type, Form) : null;
    }
}
