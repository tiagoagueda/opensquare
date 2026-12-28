namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// The game's own bridge designs (#1765). The first of each family has the figures the game had before; every figure of
    /// the others is sourced, with its citation, its sum and how sure it is in docs/RULESETS.md, "Where the figures of
    /// the bridges are from". One that has no source stays out of the game.
    /// </summary>
    public sealed partial class BridgeFormSpec
    {
        /// <summary>
        /// Everything but an evacuated tube, which cannot be opened, a maglev and a monorail, whose beams have no movable
        /// joint over a span that opens, and a funicular, whose cable runs through.
        /// </summary>
        const BridgeLoads Opening = BridgeLoads.All & ~(BridgeLoads.Maglev | BridgeLoads.Tube | BridgeLoads.Monorail | BridgeLoads.Funicular);

        /// <summary>Everything on the ground but high-speed trains, and roads and paths without rails.</summary>
        const BridgeLoads Slow = BridgeLoads.Ground & ~BridgeLoads.HighSpeed, Light = BridgeLoads.Foot | BridgeLoads.Road;

        /// <summary>The game's own designs, the families' first ones before any other. The menu shows them in this order.</summary>
        public static BridgeFormSpec[] Defaults() => new[]
        {
            new BridgeFormSpec("viaduct", BridgeType.Viaduct)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 50f, MainSpan = 30f, ViaductSpacing = true, CostPerSquareMetre = 2_500.0, LongSpanShare = 0.0, Auto = true, Drawn = true,
            },
            new BridgeFormSpec("girder", BridgeType.Girder)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 260f, MainSpan = 80f, CostPerSquareMetre = 3_800.0, DepthRatio = 40f, PierDepthRatio = 20f, Auto = true, Drawn = true,
            },
            new BridgeFormSpec("arch", BridgeType.Arch)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 550f, MainSpan = 150f, CostPerSquareMetre = 5_500.0, RiseRatio = 6f, Auto = true, Drawn = true,
            },
            new BridgeFormSpec("cable_stayed", BridgeType.CableStayed)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 1_100f, MainSpan = 300f, CostPerSquareMetre = 7_000.0, DepthLeast = 2.5f, TowerShare = 0.22f, Auto = true, Drawn = true,
            },
            new BridgeFormSpec("suspension", BridgeType.Suspension)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 2_000f, MainSpan = 600f, CostPerSquareMetre = 9_500.0, DepthRatio = 120f, DepthLeast = 3f, DepthMost = 8f,
                TowerShare = 0.11f, SagRatio = 10f, Material = BridgeMaterial.PaintedSteel, Auto = true, Drawn = true,
            },
            new BridgeFormSpec("bascule", BridgeType.Bascule)
            {
                Fill = BridgeFill.Channel, MaxSpan = 100f, MainSpan = 60f, CostPerSquareMetre = 12_000.0, DepthRatio = 35f, Material = BridgeMaterial.PaintedSteel, Carries = Opening, Drawn = true,
            },
            new BridgeFormSpec("swing", BridgeType.Swing)
            {
                Fill = BridgeFill.Channel, MaxSpan = 160f, MainSpan = 80f, CostPerSquareMetre = 10_000.0, DepthRatio = 35f, Material = BridgeMaterial.PaintedSteel, Carries = Opening, Drawn = true,
            },
            new BridgeFormSpec("vertical_lift", BridgeType.VerticalLift)
            {
                Fill = BridgeFill.Channel, MaxSpan = 170f, MainSpan = 100f, CostPerSquareMetre = 13_000.0, DepthRatio = 35f, Material = BridgeMaterial.PaintedSteel, Carries = Opening, Drawn = true,
            },

            // Slabs, frames and beams.
            new BridgeFormSpec("concrete_slab", BridgeType.Viaduct, BridgeForm.ConcreteSlab)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 18f, MainSpan = 12f, PriceRatio = 1.12, LongSpanShare = 0.0, UpkeepPercent = 0.8, LifeYears = 70,
                Carries = Slow, DepthRatio = 25f, DepthLeast = 0.5f, Drawn = true,
            },
            new BridgeFormSpec("rigid_frame", BridgeType.Viaduct, BridgeForm.RigidFrame)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 21f, MainSpan = 16f, PriceRatio = 1.085, LongSpanShare = 0.0, UpkeepPercent = 0.6, LifeYears = 70,
                Carries = Slow, DepthRatio = 28f, PierDepthRatio = 15f, DepthLeast = 0.5f, FirstYear = 1922, SetupDays = 230, Pier = BridgePierForm.Wall, Drawn = true,
            },
            new BridgeFormSpec("integral_beam", BridgeType.Viaduct, BridgeForm.IntegralBeam)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 50f, MainSpan = 30f, PriceRatio = 0.835, LongSpanShare = 0.0, UpkeepPercent = 0.6, LifeYears = 70,
                Carries = Light, ViaductSpacing = true, MostLength = 183f, Drawn = true,
            },
            new BridgeFormSpec("plate_girder", BridgeType.Girder, BridgeForm.PlateGirder)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 122f, MainSpan = 55f, PriceRatio = 1.143, LongSpanShare = 0.0, UpkeepPercent = 1.2, LifeYears = 70,
                Carries = BridgeLoads.Ground, DepthRatio = 40f, PierDepthRatio = 20f, FirstYear = 1846, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("half_through_girder", BridgeType.Girder, BridgeForm.HalfThroughGirder)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 50f, MainSpan = 28f, PriceRatio = 1.143, LongSpanShare = 0.0, UpkeepPercent = 1.5, LifeYears = 100,
                Carries = BridgeLoads.Rail, DepthLeast = 1.3f, HeightRatio = 12f, HeightLeast = 0.3f, HeightFromUnder = true, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("box_girder", BridgeType.Girder, BridgeForm.BoxGirder)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 76f, MainSpan = 53f, PriceRatio = 1.143, LongSpanShare = 0.0, UpkeepPercent = 1.3, LifeYears = 70,
                Carries = BridgeLoads.Ground, DepthRatio = 25f, Drawn = true,
            },
            new BridgeFormSpec("cantilever_box", BridgeType.Girder, BridgeForm.CantileverBox)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 213f, MainSpan = 137f, PriceRatio = 2.25, LongSpanShare = 0.0, UpkeepPercent = 1.3, LifeYears = 70,
                DepthRatio = 50f, PierDepthRatio = 20f, FirstYear = 1952, Drawn = true,
            },
            new BridgeFormSpec("segmental_box", BridgeType.Girder, BridgeForm.SegmentalBox)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 38f, MainSpan = 31f, PriceRatio = 1.143, LongSpanShare = 0.0, UpkeepPercent = 1.3, LifeYears = 70,
                Carries = BridgeLoads.Ground, DepthRatio = 21f, Drawn = true,
            },
            new BridgeFormSpec("steel_trestle", BridgeType.Girder, BridgeForm.SteelTrestle)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 30.12f, MainSpan = 24.4f, PriceRatio = 1.73, LongSpanShare = 0.0, UpkeepPercent = 1.5, LifeYears = 100,
                Carries = BridgeLoads.Foot | BridgeLoads.Rail, FixedSpacing = true, TowerSpan = 12.2f, DepthRatio = 8.9f, FirstYear = 1882, Material = BridgeMaterial.PaintedSteel,
                PierMaterial = BridgeMaterial.PaintedSteel, Pier = BridgePierForm.SteelTower, Drawn = true,
            },
            new BridgeFormSpec("timber_trestle", BridgeType.Viaduct, BridgeForm.TimberTrestle)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 9f, MainSpan = 6f, PriceRatio = 0.75, LongSpanShare = 0.0, UpkeepPercent = 1.3, LifeYears = 40,
                Carries = Light | BridgeLoads.Rail, FixedSpacing = true, DepthRatio = 18.8f, DepthLeast = 0.5f, Material = BridgeMaterial.Timber,
                PierMaterial = BridgeMaterial.Timber, Pier = BridgePierForm.TimberBent, Drawn = true,
            },
            new BridgeFormSpec("timber_beam", BridgeType.Viaduct, BridgeForm.TimberBeam)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 24f, MainSpan = 14f, PriceRatio = 0.75, LongSpanShare = 0.0, UpkeepPercent = 1.3, LifeYears = 50,
                Carries = Light, DepthRatio = 18.8f, DepthLeast = 0.5f, Material = BridgeMaterial.Timber, Drawn = true,
            },
            new BridgeFormSpec("green_bridge", BridgeType.Viaduct, BridgeForm.GreenBridge)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 25.25f, MainSpan = 25f, PriceRatio = 0.381, LongSpanShare = 0.0, UpkeepPercent = 0.6, LifeYears = 70,
                Carries = BridgeLoads.Foot, PricedForItsUse = true, LeastWidth = 20f, FirstYear = 1950, SetupDays = 470, Drawn = true,
            },
            new BridgeFormSpec("canal_bridge_concrete", BridgeType.Girder, BridgeForm.CanalBridgeConcrete)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 40f, MainSpan = 36f, PriceRatio = 1.28, LongSpanShare = 0.0, UpkeepPercent = 1.3, LifeYears = 70,
                Carries = BridgeLoads.Canal, PricedForItsUse = true, DepthRatio = 9f, FirstYear = 1914, SetupDays = 1_400, Pier = BridgePierForm.TwinColumn, Drawn = true,
            },
            new BridgeFormSpec("canal_bridge_steel", BridgeType.Girder, BridgeForm.CanalBridgeSteel)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 106.2f, MainSpan = 45f, PriceRatio = 3.33, LongSpanShare = 0.0, UpkeepPercent = 1.5, LifeYears = 100,
                Carries = BridgeLoads.Canal, PricedForItsUse = true, DepthRatio = 13f, SetupDays = 310, Pier = BridgePierForm.Wall,
                Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("stress_ribbon", BridgeType.Girder, BridgeForm.StressRibbon)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 101f, MainSpan = 85f, PriceRatio = 1.62, LongSpanShare = 0.0, UpkeepPercent = 1.3, LifeYears = 70,
                Carries = BridgeLoads.Foot, PricedForItsUse = true, DepthRatio = 248f, DepthLeast = 0.4f, SagRatio = 50f, FirstYear = 1965, Drawn = true,
            },
            new BridgeFormSpec("floating", BridgeType.Viaduct, BridgeForm.Floating)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 120f, MainSpan = 113f, PriceRatio = 2.71, LongSpanShare = 0.0, LifeYears = 75,
                Carries = Light, DepthRatio = 21f, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },

            // Trusses.
            new BridgeFormSpec("deck_truss", BridgeType.Girder, BridgeForm.DeckTruss)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 213f, MainSpan = 152f, PriceRatio = 1.286, LongSpanShare = 0.0, UpkeepPercent = 1.2, LifeYears = 70,
                Group = BridgeGroup.Truss, Carries = BridgeLoads.Ground, DepthRatio = 10f, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("pony_truss", BridgeType.Girder, BridgeForm.PonyTruss)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 30f, MainSpan = 22f, PriceRatio = 1.31, LongSpanShare = 0.0, UpkeepPercent = 1.2, LifeYears = 75,
                Group = BridgeGroup.Truss, Carries = Light | BridgeLoads.Rail, HeightRatio = 9f, MostWidth = 15f, StraightOnly = true, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("through_truss", BridgeType.Girder, BridgeForm.ThroughTruss)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 213f, MainSpan = 45f, PriceRatio = 1.286, LongSpanShare = 0.0, UpkeepPercent = 1.2, LifeYears = 70,
                Group = BridgeGroup.Truss, Carries = Slow, HeightRatio = 10f, HeightLeast = 7.6f, StraightOnly = true, SetupDays = 180,
                Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("double_deck_truss", BridgeType.Girder, BridgeForm.DoubleDeckTruss)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 150f, MainSpan = 137f, PriceRatio = 1.286, LongSpanShare = 0.0, UpkeepPercent = 1.2, LifeYears = 70,
                Group = BridgeGroup.Truss, Carries = Slow, DepthRatio = 11f, StraightOnly = true, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("cantilever_truss", BridgeType.Girder, BridgeForm.CantileverTruss)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 549f, MainSpan = 440f, PriceRatio = 1.286, UpkeepPercent = 1.2, LifeYears = 70,
                Group = BridgeGroup.Truss, Carries = Slow, LongSpanShare = 0.5, HeightRatio = 5.1f, HeightLeast = 7.6f, SideShare = 0.36f, FirstYear = 1890,
                StraightOnly = true, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("panel_bridge", BridgeType.Girder, BridgeForm.PanelBridge)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 61f, MainSpan = 35f, PriceRatio = 0.959, LongSpanShare = 0.0, UpkeepPercent = 1.5, LifeYears = 75,
                Group = BridgeGroup.Truss, Carries = Light, HeightLeast = 1.5f, MostWidth = 9.15f, StraightOnly = true, SetupDays = 45, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("covered_bridge", BridgeType.Girder, BridgeForm.CoveredBridge)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 51f, MainSpan = 43f, PriceRatio = 1.1, LongSpanShare = 0.0, UpkeepPercent = 2.0, LifeYears = 60,
                Group = BridgeGroup.Truss, Carries = Light, HeightRatio = 5.5f, HeightLeast = 6.1f, HeightFromUnder = true, FirstYear = 1820, StraightOnly = true, SetupDays = 585,
                Material = BridgeMaterial.Timber, PierMaterial = BridgeMaterial.Stone, Drawn = true,
            },
            new BridgeFormSpec("glulam_truss", BridgeType.Girder, BridgeForm.GlulamTruss)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 71f, MainSpan = 49f, PriceRatio = 0.857, LongSpanShare = 0.0, UpkeepPercent = 1.3, LifeYears = 80,
                Group = BridgeGroup.Truss, Carries = Light, HeightRatio = 10f, HeightLeast = 7.6f, FirstYear = 1995, StraightOnly = true, Material = BridgeMaterial.Timber, Drawn = true,
            },

            // Arches.
            new BridgeFormSpec("stone_arch", BridgeType.Arch, BridgeForm.StoneArch)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 40f, MainSpan = 16f, PriceRatio = 1.75, LongSpanShare = 0.0, UpkeepPercent = 0.6, LifeYears = 130,
                Carries = Slow, RiseRatio = 5f, Place = BridgeArchPlace.Under, Material = BridgeMaterial.Stone, PierMaterial = BridgeMaterial.Stone, Drawn = true,
            },
            new BridgeFormSpec("brick_arch", BridgeType.Arch, BridgeForm.BrickArch)
            {
                Fill = BridgeFill.EverySpan, MaxSpan = 19.2f, MainSpan = 18.1f, PriceRatio = 1.75, LongSpanShare = 0.0, UpkeepPercent = 0.6, LifeYears = 130,
                Carries = Slow, FixedSpacing = true, RiseRatio = 2.17f, Place = BridgeArchPlace.Under, SetupDays = 485, Material = BridgeMaterial.Brick,
                PierMaterial = BridgeMaterial.Brick, Drawn = true,
            },
            new BridgeFormSpec("concrete_deck_arch", BridgeType.Arch, BridgeForm.ConcreteDeckArch)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 150f, MainSpan = 95f, PriceRatio = 1.92, LongSpanShare = 0.0, UpkeepPercent = 0.5, LifeYears = 110,
                Carries = BridgeLoads.Ground, RiseRatio = 6f, RibRatio = 72f, Place = BridgeArchPlace.Under, Drawn = true,
            },
            new BridgeFormSpec("steel_deck_arch", BridgeType.Arch, BridgeForm.SteelDeckArch)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 549f, MainSpan = 305f, PriceRatio = 1.429, LongSpanShare = 0.0, UpkeepPercent = 1.2, LifeYears = 70,
                Carries = Slow, RiseRatio = 5.6f, RibRatio = 60f, Place = BridgeArchPlace.Under, FirstYear = 1874, SetupDays = 260, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("half_through_arch", BridgeType.Arch, BridgeForm.HalfThroughArch)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 400f, MainSpan = 242f, PriceRatio = 2.42, LongSpanShare = 0.0, UpkeepPercent = 1.2, LifeYears = 70,
                Carries = Slow, RiseRatio = 4.5f, RibRatio = 100f, BelowShare = 0.4f, Place = BridgeArchPlace.Over, StraightOnly = true, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("tied_arch", BridgeType.Arch, BridgeForm.TiedArch)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 274f, MainSpan = 205f, PriceRatio = 2.42, LongSpanShare = 0.0, UpkeepPercent = 1.2, LifeYears = 70,
                Carries = Slow, RiseRatio = 5f, RibRatio = 105f, Place = BridgeArchPlace.Over, FirstYear = 1849, StraightOnly = true, SetupDays = 660, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("network_arch", BridgeType.Arch, BridgeForm.NetworkArch)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 170f, MainSpan = 125f, PriceRatio = 2.42, LongSpanShare = 0.0, UpkeepPercent = 1.2, LifeYears = 70,
                Carries = Slow, RiseRatio = 5.7f, RibRatio = 150f, Place = BridgeArchPlace.Over, FirstYear = 1964, StraightOnly = true, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("glulam_arch", BridgeType.Arch, BridgeForm.GlulamArch)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 61f, MainSpan = 42f, PriceRatio = 0.857, LongSpanShare = 0.0, UpkeepPercent = 1.3, LifeYears = 80,
                Carries = Light, RiseRatio = 6f, RibRatio = 45f, Place = BridgeArchPlace.Under, FirstYear = 1948, Material = BridgeMaterial.Timber, Drawn = true,
            },

            // Cables.
            new BridgeFormSpec("extradosed", BridgeType.CableStayed, BridgeForm.Extradosed)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 183f, MainSpan = 134f, PriceRatio = 1.87, LongSpanShare = 0.0, UpkeepPercent = 1.1, LifeYears = 75,
                Carries = Slow, DepthRatio = 50f, PierDepthRatio = 30f, DepthLeast = 2.5f, TowerShare = 0.13f, FirstYear = 1994, Drawn = true,
            },
            new BridgeFormSpec("one_pylon", BridgeType.CableStayed, BridgeForm.OnePylon)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 303f, MainSpan = 244f, PriceRatio = 2.8, LongSpanShare = 0.0,
                Carries = BridgeLoads.Ground, DepthRatio = 127f, DepthLeast = 2.5f, TowerShare = 0.38f, Drawn = true,
            },
            new BridgeFormSpec("several_pylons", BridgeType.CableStayed, BridgeForm.SeveralPylons)
            {
                Fill = BridgeFill.SeveralMains, MaxSpan = 650f, MainSpan = 496f, PriceRatio = 2.8, LongSpanShare = 0.0,
                Carries = BridgeLoads.Ground, DepthLeast = 2.5f, TowerShare = 0.25f, SideShare = 0.6f, Drawn = true,
            },
            new BridgeFormSpec("self_anchored", BridgeType.Suspension, BridgeForm.SelfAnchored)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 328f, MainSpan = 219f, PriceRatio = 2.94, LongSpanShare = 0.0, UpkeepPercent = 1.5, LifeYears = 100,
                Carries = Slow, DepthRatio = 95f, DepthLeast = 3f, SagRatio = 6.5f, TowerShare = 0.165f, FirstYear = 1859, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("suspension_footbridge", BridgeType.Suspension, BridgeForm.SuspensionFootbridge)
            {
                Fill = BridgeFill.OneMain, MaxSpan = 120f, MainSpan = 85f, PriceRatio = 1.49, LongSpanShare = 0.0, UpkeepPercent = 2.5, LifeYears = 50,
                Carries = BridgeLoads.Foot, PricedForItsUse = true, DepthLeast = 0.5f, SagRatio = 9.5f, TowerShare = 0.115f, StraightOnly = true,
                Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },

            // Bridges that open.
            new BridgeFormSpec("single_bascule", BridgeType.Bascule, BridgeForm.SingleBascule)
            {
                Fill = BridgeFill.Channel, MaxSpan = 61f, MainSpan = 32f, PriceRatio = 5.0, LongSpanShare = 0.0, MoveSeconds = 70, LifeYears = 75,
                Carries = Opening, DepthRatio = 35f, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("rolling_bascule", BridgeType.Bascule, BridgeForm.RollingBascule)
            {
                Fill = BridgeFill.Channel, MaxSpan = 61f, MainSpan = 30f, PriceRatio = 5.0, LongSpanShare = 0.0, MoveSeconds = 116, LifeYears = 120,
                Carries = Opening, DepthRatio = 35f, FirstYear = 1893, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("double_swing", BridgeType.Swing, BridgeForm.DoubleSwing)
            {
                Fill = BridgeFill.Channel, MaxSpan = 340f, MainSpan = 235f, PriceRatio = 4.0, LongSpanShare = 0.0, MoveSeconds = 720,
                Carries = Opening, DepthRatio = 35f, HeightRatio = 5.67f, StraightOnly = true, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("retractable", BridgeType.Bascule, BridgeForm.Retractable)
            {
                Fill = BridgeFill.Channel, MaxSpan = 50f, MainSpan = 35f, PriceRatio = 5.0, LongSpanShare = 0.0, MoveSeconds = 60,
                Carries = Light, DepthRatio = 35f, StraightOnly = true, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("folding", BridgeType.Bascule, BridgeForm.Folding)
            {
                Fill = BridgeFill.Channel, MaxSpan = 26f, MainSpan = 26f, PriceRatio = 5.0, LongSpanShare = 0.0, MoveSeconds = 120,
                Carries = BridgeLoads.Foot, PricedForItsUse = true, DepthRatio = 35f, DepthLeast = 0.5f, FirstYear = 1891, StraightOnly = true, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("curling", BridgeType.Bascule, BridgeForm.Curling)
            {
                Fill = BridgeFill.Channel, MaxSpan = 12f, MainSpan = 12f, PriceRatio = 5.0, LongSpanShare = 0.0, MoveSeconds = 150,
                Carries = BridgeLoads.Foot, PricedForItsUse = true, DepthRatio = 35f, DepthLeast = 0.5f, FirstYear = 2004, StraightOnly = true, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("tilt", BridgeType.Bascule, BridgeForm.Tilt)
            {
                Fill = BridgeFill.Channel, MaxSpan = 105f, MainSpan = 105f, PriceRatio = 5.0, LongSpanShare = 0.0, MoveSeconds = 240,
                Carries = BridgeLoads.Foot, PricedForItsUse = true, DepthRatio = 248f, DepthLeast = 0.5f, BentOnly = true, FirstYear = 2001, Material = BridgeMaterial.PaintedSteel, Drawn = true,
            },
            new BridgeFormSpec("floating_draw", BridgeType.Bascule, BridgeForm.FloatingDraw)
            {
                Fill = BridgeFill.Channel, MaxSpan = 183f, MainSpan = 183f, PriceRatio = 2.71, LongSpanShare = 0.0, LifeYears = 75,
                Carries = Light, DepthRatio = 35f, Material = BridgeMaterial.PaintedSteel, StraightOnly = true, Drawn = true,
            },
        };
    }
}
