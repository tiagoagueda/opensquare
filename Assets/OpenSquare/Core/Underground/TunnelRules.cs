using System;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// How a tunnel's bores are arranged: everything in one bore, or one bore
    /// per direction joined by cross-passages. Part of the save format.
    /// </summary>
    public enum TunnelLayout : byte
    {
        /// <summary>The game picks: one bore for small roads and lines, twin bores for big or long ones.</summary>
        Auto,

        /// <summary>Every lane or track in one bore.</summary>
        SingleBore,

        /// <summary>One bore per direction, cross-passages between them for escape.</summary>
        TwinBore,
    }

    /// <summary>The outline of a tunnel's inside.</summary>
    public enum TunnelShape : byte
    {
        /// <summary>A round bore lined with segments, from a tunnel boring machine.</summary>
        Circular,

        /// <summary>A rectangular concrete box: cut and cover, and immersed tube elements.</summary>
        Box,

        /// <summary>An arched horseshoe sprayed with concrete: drill and blast in rock.</summary>
        Horseshoe,

        /// <summary>A wide, flattened arch for many lanes or for stations in rock (#1679).</summary>
        FlatArch,
    }

    /// <summary>What a tunnel's cross-section carries besides its lanes and tracks, or how it stacks them (#1679). Part of the save format: append only.</summary>
    public enum TunnelForm : byte
    {
        /// <summary>The game picks: a service bore for very long railways, plain bores otherwise.</summary>
        Auto,

        /// <summary>Bores for the road or track alone.</summary>
        Plain,

        /// <summary>A small third bore between or beside the others, for rescue, ventilation and maintenance (Channel Tunnel).</summary>
        ServiceBore,

        /// <summary>A wide box shared with other lines beside it (road and rail, Øresund).</summary>
        SharedBox,

        /// <summary>One bore with a carriageway over the other (A86 Duplex, Eurasia Tunnel).</summary>
        DoubleDeck,

        /// <summary>One wide flattened arch.</summary>
        FlatArch,
    }

    /// <summary>What keeps a floating tunnel in place (#1679). Part of the save format: append only.</summary>
    public enum TunnelMooring : byte
    {
        None,
        /// <summary>Lighter than water, held down by cables anchored in the sea floor.</summary>
        Tethers,
        /// <summary>Heavier than water, hung from floats at the surface.</summary>
        Pontoons,
    }

    /// <summary>Equipment beyond the standard set (#1679). Part of the save format: append only.</summary>
    [Flags]
    public enum TunnelFittings : byte
    {
        None = 0,
        /// <summary>Ducts between twin bores that let the air pushed by trains across.</summary>
        ReliefDucts = 1,
        /// <summary>Chilled water pipes along long, busy railway tunnels.</summary>
        Cooling = 2,
        /// <summary>
        /// Not equipment but room (#1763): the bores of a railway are dug for car shuttles and rolling roads, whose
        /// wagons are wider and taller than any loading gauge. Asked for before it is dug; a tunnel never gets it later.
        /// </summary>
        WideShuttles = 4,
    }

    /// <summary>
    /// The engineering and safety rules of tunnels: limits, the spacing of
    /// safety equipment, bore sizing allowances, prices of the fit-out and the
    /// speed limit inside. Defaults follow the EU road tunnel directive
    /// (2004/54/EC) and the rail tunnel TSI (SRT); a ruleset's
    /// <c>tunnels</c> table may replace any of them. Lengths in metres, money
    /// in euro cents, power in kilowatts.
    /// </summary>
    public sealed class TunnelRules
    {
        static TunnelRules s_Current;

        /// <summary>The rules of the game in progress; the defaults until a ruleset sets them. Never null.</summary>
        public static TunnelRules Current
        {
            get => s_Current ??= new TunnelRules();
            set => s_Current = value;
        }

        // ---- limits -------------------------------------------------------

        /// <summary>Steepest grade of a road inside a tunnel (the directive allows 5 %, more only where nothing else fits).</summary>
        public float RoadMaxGrade = 0.05f;

        /// <summary>A railway's short ramp may be at most this many times as steep as its line's own limit (#1763): an estimate.</summary>
        public float RailShortRampTimes = 2f;

        /// <summary>Steepest short ramp of a railway on rubber tyres: the steepest of Lausanne's metro line m2 (#1763).</summary>
        public float RubberShortMaxGrade = 0.12f;

        /// <summary>
        /// Ground over a road's or railway's box right under a street (#1763), metres: the street's own surface and what
        /// carries it, as over a path's underpass (<see cref="TunnelLineProfiles.PathCover"/>).
        /// </summary>
        public float UnderpassCover = 0.6f;

        /// <summary>Longest road tunnel that can be built at all.</summary>
        public float RoadMaxLength = 25_000f;

        /// <summary>Longest road tunnel carrying traffic both ways in one bore; longer ones need twin bores.</summary>
        public float SingleBoreTwoWayMaxLength = 10_000f;

        /// <summary>Lanes each way above which a road always gets twin bores.</summary>
        public int SingleBoreMaxLanesEachWay = 1;

        /// <summary>Rail tunnels longer than this get twin single-track bores when the layout is left to the game.</summary>
        public float RailTwinBoreFrom = 15_000f;

        /// <summary>Railways with more tracks than this get twin bores when the layout is left to the game, half the tracks in each (#1763). The ruleset's <c>tunnels.rail_single_bore_max_tracks</c>.</summary>
        public int RailSingleBoreMaxTracks = 2;

        // ---- safety and equipment ----------------------------------------

        /// <summary>Tunnels at least this long are lit inside, day and night; shorter ones only at the portals' shade.</summary>
        public float LightingFrom = 100f;

        /// <summary>Tunnels at least this long need mechanical ventilation (jet fans).</summary>
        public float MechanicalVentilationFrom = 500f;

        /// <summary>Distance between pairs of jet fans along a ventilated bore.</summary>
        public float JetFanSpacing = 120f;

        /// <summary>Longest stretch ventilated from the portals alone; longer tunnels need shafts.</summary>
        public float VentilationShaftFrom = 4_000f;

        /// <summary>Distance between ventilation shafts.</summary>
        public float VentilationShaftSpacing = 3_000f;

        /// <summary>Tunnels at least this long need emergency exits.</summary>
        public float EmergencyExitsFrom = 500f;

        /// <summary>Most distance between emergency exits (cross-passages, or exits to the surface or to an escape gallery).</summary>
        public float EmergencyExitSpacing = 500f;

        /// <summary>Distance between emergency stations (telephone, two extinguishers).</summary>
        public float EmergencyStationSpacing = 150f;

        /// <summary>Two-way tunnels at least this long without a hard shoulder need emergency lay-bys, this far apart.</summary>
        public float LayByFrom = 1_500f;
        public float LayBySpacing = 1_000f;

        /// <summary>Ground left between twin bores, in outside diameters, per ground class (soil, soft rock, hard rock).</summary>
        public float[] PillarDiameters = { 1.0f, 0.75f, 0.5f };

        /// <summary>Least ground over an immersed tube's roof on the river or sea bed (backfill and rock armour).</summary>
        public float ImmersedTubeCover = 1.5f;

        /// <summary>Least rock over a tunnel blasted under water.</summary>
        public float SubseaRockCover = 25f;

        // ---- sizing allowances -------------------------------------------

        /// <summary>Walkway beside the carriageway or track, and the headroom over it.</summary>
        public float WalkwayWidth = 1.0f;
        public float WalkwayHeadroom = 2.25f;

        /// <summary>Space over the clear height for lights, signs and cables; jet fans need more where fitted.</summary>
        public float EquipmentSpace = 0.5f;
        public float JetFanSpace = 1.2f;

        /// <summary>Hard strip each side of the carriageway in a road tunnel.</summary>
        public float RoadEdgeStrip = 0.5f;

        /// <summary>A railway's contact wire runs this much lower in a tunnel than in the open. The ruleset's <c>tunnels.overhead_reduction</c>.</summary>
        public float OverheadReductionInTunnel = 0.4f;

        /// <summary>
        /// What a rail bore leaves round the widest and tallest body of the line's loading gauge (#1763,
        /// <see cref="Rail.RailRules.LoadingGaugeOf"/>), in all across and above: an estimate, for a train's sway. The
        /// ruleset's <c>tunnels.loading_gauge_room</c>.
        /// </summary>
        public float LoadingGaugeRoom = 0.2f;

        /// <summary>
        /// The wagons a bore for car shuttles and rolling roads is dug for (#1763), metres: the Channel Tunnel's are
        /// 4.1 m wide and 5.6 m high. The ruleset's <c>tunnels.wide_shuttle_width</c> and <c>wide_shuttle_height</c>.
        /// </summary>
        public float WideShuttleWidth = 4.1f;
        public float WideShuttleHeight = 5.6f;

        /// <summary>
        /// Most height of a box or an arch for its width where the air of fast trains asks for more room (#1763): beyond
        /// it the bore grows wider and taller together, not into a tall slot. The ruleset's <c>tunnels.rail_height_to_width</c>.
        /// </summary>
        public float RailHeightToWidth = 1f;

        /// <summary>Depth of the track slab or road deck below the running surface.</summary>
        public float RailTrackBed = 0.7f;
        public float RoadDeck = 0.5f;

        /// <summary>
        /// Least free cross-section of a rail tunnel above the rails for the air
        /// pushed by trains, by design speed: rows of (km/h, single-track m²,
        /// double-track m²), interpolated.
        /// </summary>
        public float[,] RailFreeArea =
        {
            { 120f, 0f, 0f },
            { 160f, 28f, 50f },
            { 200f, 35f, 65f },
            { 250f, 42f, 75f },
            { 300f, 55f, 90f },
            { 350f, 70f, 110f },
            { 600f, 120f, 132f },   // maglev (#1679): the least for a 12 kPa limit on the train's body at 600 km/h
        };

        // ---- by what runs inside (#1679) ----------------------------------

        /// <summary>The rules of each use of tunnels, by <see cref="TunnelUse"/>.</summary>
        public TunnelUseRules[] Uses = TunnelUses.Defaults();

        public TunnelUseRules For(TunnelUse use) => Uses[(int)use];

        /// <summary>A metre of entrance hood for fast trains, for a 12 m wide bore.</summary>
        public long HoodPerMetreCents = 6_000_000;

        /// <summary>What happens in tunnels over the years: train fires, leaks, breakdowns, heat, drag, works (#1679).</summary>
        public TunnelRunningRules Running = new TunnelRunningRules();

        /// <summary>The utility lines a tunnel can carry (#1745): the room of a bore, what may share it and what a later change costs. The ruleset's <c>tunnels.lines</c>.</summary>
        public BoreLineRules Lines = new BoreLineRules();

        /// <summary>The overhead line fixed to the roof (#1757): the room each design needs, its supports, its speed limit and what fitting it costs. The ruleset's <c>tunnels.overhead</c>.</summary>
        public TunnelOverheadRules Overhead = new TunnelOverheadRules();

        /// <summary>Where mouths stand and how the line comes to them (#1763): the slopes a mouth goes straight into, and what changing one costs. The ruleset's <c>tunnels.mouths</c>.</summary>
        public TunnelMouthRules Mouths = new TunnelMouthRules();

        /// <summary>
        /// Relief ducts between twin railway bores, a metre of tunnel (not of bore): an estimate. The Channel Tunnel
        /// has one 2 m wide every 250 m; at a quarter of a cross-passage's price and some 30 m long, about €450 000 each.
        /// </summary>
        public long ReliefDuctPerMetreCents = 200_000;

        /// <summary>
        /// Chilled water pipes and their plants, a metre of tunnel (not of bore): the Channel Tunnel's cooling cost about
        /// €240 million in today's money for 50 km (Cooling Post, 2016-17).
        /// </summary>
        public long CoolingPerMetreCents = 475_000;

        // ---- forms and floating tunnels (#1679) -----------------------------

        /// <summary>
        /// Main and high-speed lines at least this long get a service bore when the form is left to the game. The
        /// Channel Tunnel (50 km) has one; Gotthard, Lötschberg and Guadarrama (28 to 57 km) went without, with
        /// cross-passages alone: the choice of 30 km is the game's.
        /// </summary>
        public float RailServiceBoreFrom = 30_000f;

        /// <summary>Inside of the service bore: 4.8 m in the Channel Tunnel, beside running bores of 7.6 m.</summary>
        public float ServiceBoreInner = 4.8f;

        /// <summary>Inside width of the service passage between the cells of a box.</summary>
        public float ServiceCellWidth = 3f;

        /// <summary>The service bore's own machine and shafts, and each metre dug and fitted out: estimates, at the price of soft rock for its 5.4 m outside.</summary>
        public long ServiceBoreSetupCents = 1_000_000_000;
        public long ServiceBorePerMetreCents = 2_200_000;

        /// <summary>
        /// Clear height over each deck of a two-deck tunnel, and how much lower the vehicles let in are: Istanbul's
        /// Eurasia Tunnel lets in 2.8 m; the A86 Duplex west of Paris, with 2.55 m clear, only 2 m.
        /// </summary>
        public float DoubleDeckClearance = 3f;
        public float DoubleDeckMargin = 0.2f;

        /// <summary>The upper deck, stairs between the decks and doubled systems, a metre of tunnel: an estimate.</summary>
        public long DoubleDeckPerMetreCents = 800_000;

        /// <summary>Speed limit with two decks (both real ones have 70 km/h).</summary>
        public int DoubleDeckSpeedLimitKmh = 70;

        /// <summary>Widest flat arch inside, and what its support adds to the digging, basis points: estimates.</summary>
        public float FlatArchMaxSpan = 25f;
        public int FlatArchPremiumBp = 2_000;

        /// <summary>Deepest water an immersed tube is sunk in (Marmaray, 60 m: the deepest built).</summary>
        public float ImmersedMaxWaterDepth = 60f;

        /// <summary>Floating tunnels are for water at least this deep: the Eurasia Tunnel is bored 106 m under the surface.</summary>
        public float FloatingFromWaterDepth = 100f;

        /// <summary>Water left over a floating tunnel for ships (Norway's studies put it 20 to 30 m under the surface), and between it and the bed.</summary>
        public float FloatingShipDepth = 25f;
        public float FloatingBedClearance = 5f;

        /// <summary>Longest piece between the ground a tunnel is bored in and open water, supported on the bed: an estimate.</summary>
        public float FloatingMaxLandfall = 400f;

        /// <summary>Deepest water cables are anchored in; deeper, it hangs from floats. An estimate.</summary>
        public float FloatingTetherMaxWater = 600f;

        /// <summary>Divers, cables, floats and their renewal, a metre afloat a year: an estimate.</summary>
        public long FloatingUpkeepPerMetreYearCents = 300_000;

        // ---- prices and running -------------------------------------------

        /// <summary>Fit-out of every metre of bore: lighting, drainage, cables, fire main, signs.</summary>
        public long FitOutPerMetreCents = 400_000;

        /// <summary>One pair of jet fans, installed.</summary>
        public long JetFanPairCents = 25_000_000;

        /// <summary>A ventilation shaft: the head building, plus each metre of depth.</summary>
        public long ShaftHeadCents = 300_000_000;
        public long ShaftPerMetreDeepCents = 3_000_000;

        /// <summary>A cross-passage between twin bores, for each metre of its length.</summary>
        public long CrossPassagePerMetreCents = 6_000_000;

        /// <summary>An exit stair shaft to the surface, plus each metre of depth (single bores on land).</summary>
        public long ExitShaftCents = 80_000_000;
        public long ExitShaftPerMetreDeepCents = 2_000_000;

        /// <summary>A parallel escape gallery, a metre (single bores under water or too deep for stairs).</summary>
        public long EscapeGalleryPerMetreCents = 2_500_000;

        /// <summary>Exits deeper than this are not stairs to the surface; the single bore gets an escape gallery instead.</summary>
        public float ExitShaftMaxDepth = 30f;

        /// <summary>An emergency lay-by.</summary>
        public long LayByCents = 150_000_000;

        /// <summary>A portal: headwall, wing walls, the sun screens of the lighting threshold, and its control building.</summary>
        public long PortalCents = 250_000_000;

        /// <summary>Upkeep of a metre of bore a year (inspection, cleaning, lamps), before energy.</summary>
        public long UpkeepPerMetreYearCents = 15_000;

        /// <summary>Lighting power: inside, per metre of bore; and the bright threshold zone at each portal.</summary>
        public float LightingKwPerMetre = 0.05f;
        public float ThresholdZoneKw = 120f;

        /// <summary>
        /// The road <see cref="ThresholdZoneKw"/> is for: its speed, km/h, and the lanes that go in at a mouth.
        /// A slower or narrower road needs a shorter, dimmer and narrower bright zone (#1679).
        /// </summary>
        public int ThresholdZoneKmh = 120;
        public int ThresholdZoneLanes = 4;

        /// <summary>The least of <see cref="ThresholdZoneKw"/> a slow road's mouth still gets for its speed.</summary>
        public const float ThresholdZoneLeast = 0.1f;

        /// <summary>
        /// Power of the bright zone at one mouth of a road of this speed with this many lanes going in, kW.
        /// The zone is as long as the stopping distance and brighter the faster drivers come, so it goes
        /// with the square of the speed, and with the width lit. A speed of 0 is not known: the full zone.
        /// </summary>
        public float ThresholdZoneKwFor(float speedKmh, int lanes)
        {
            float bySpeed = 1f;
            if (speedKmh > 0f && ThresholdZoneKmh > 0)
            {
                float share = speedKmh / ThresholdZoneKmh;
                bySpeed = Math.Min(1f, Math.Max(ThresholdZoneLeast, share * share));
            }

            float byWidth = Math.Max(1, lanes) / (float)Math.Max(1, ThresholdZoneLanes);
            return ThresholdZoneKw * bySpeed * byWidth;
        }

        /// <summary>Power of one pair of jet fans and of a shaft's fans while running.</summary>
        public float JetFanPairKw = 60f;
        public float ShaftFansKw = 600f;

        /// <summary>Share of the time the ventilation runs, in basis points (traffic peaks, fires, tests).</summary>
        public int VentilationDutyBp = 1_500;

        // ---- traffic -------------------------------------------------------

        /// <summary>Highest speed in a road tunnel, by kind of tunnel, in km/h: one-way bores, two-way bores.</summary>
        public int OneWaySpeedLimitKmh = 100;
        public int TwoWaySpeedLimitKmh = 80;

        /// <summary>Lane changes are not allowed in road tunnels (solid lines).</summary>
        public bool NoLaneChanges = true;

        /// <summary>Gap drivers keep in a tunnel, as a share of the open-road gap, in basis points (they keep further apart).</summary>
        public int HeadwayBp = 12_000;

        // ---- dangerous goods, fires and maintenance (issue #235) -----------

        /// <summary>
        /// The dangerous-goods category (ADR 1.9.5, <see cref="TunnelDangerousGoods"/>) of a road
        /// tunnel that has none of its own: under water; from <see cref="AdrVeryLongFrom"/>; from
        /// <see cref="AdrLongFrom"/>; shorter.
        /// </summary>
        public TunnelAdr AdrUnderWater = TunnelAdr.E;
        public float AdrVeryLongFrom = 5_000f;
        public TunnelAdr AdrVeryLong = TunnelAdr.D;
        public float AdrLongFrom = 1_000f;
        public TunnelAdr AdrLong = TunnelAdr.C;
        public TunnelAdr AdrShort = TunnelAdr.A;

        /// <summary>Fires a hundred million vehicle-kilometres in road tunnels: of cars and vans, and of lorries and buses (PIARC: 1 to 2, and about 8).</summary>
        public double CarFiresPer100MVehicleKm = 1.5;
        public double LorryFiresPer100MVehicleKm = 8.0;

        /// <summary>Of lorry fires, the share that become major, basis points: in tunnels open to goods that burn fiercely (A to C), and in those closed to them (D, E).</summary>
        public int MajorFireShareBp = 300;
        public int MajorFireShareRestrictedBp = 100;

        /// <summary>Hours a car fire and a small lorry fire close the tunnel (putting it out, clearing, cleaning, checks).</summary>
        public float CarFireClosureHours = 2f;
        public float LorryFireClosureHours = 8f;

        /// <summary>Lining a major fire damages in a ventilated tunnel, metres (twice that without jet fans).</summary>
        public float MajorFireDamage = 200f;

        /// <summary>Repairs after a major fire: days to set up, days a metre of damaged lining, and the price a metre (lining, equipment, clean-up).</summary>
        public int MajorFireRepairDays = 30;
        public float MajorFireRepairDaysPerMetre = 0.2f;
        public long MajorFireRepairPerMetreCents = 3_000_000;

        /// <summary>Days between a tunnel's maintenance closures (cleaning, tests, inspection); 0 for none.</summary>
        public int MaintenanceIntervalDays = 365;

        /// <summary>Days a maintenance closure takes a kilometre of tunnel (at least one).</summary>
        public float MaintenanceDaysPerKm = 1f;

        /// <summary>The rail free area needed at a design speed, single or double track, interpolated in <see cref="RailFreeArea"/>.</summary>
        public float FreeAreaFor(float speedKmh, int tracks)
        {
            int col = tracks >= 2 ? 2 : 1;
            int rows = RailFreeArea.GetLength(0);
            if (rows == 0 || speedKmh <= RailFreeArea[0, 0])
            {
                return rows == 0 ? 0f : RailFreeArea[0, col];
            }

            for (int r = 1; r < rows; r++)
            {
                if (speedKmh <= RailFreeArea[r, 0])
                {
                    float t = (speedKmh - RailFreeArea[r - 1, 0]) / (RailFreeArea[r, 0] - RailFreeArea[r - 1, 0]);
                    return RailFreeArea[r - 1, col] + t * (RailFreeArea[r, col] - RailFreeArea[r - 1, col]);
                }
            }

            return RailFreeArea[rows - 1, col];
        }

        public float PillarFor(DigClass ground) =>
            PillarDiameters[Math.Min(PillarDiameters.Length - 1, (int)ground)];

        public TunnelRules Clone()
        {
            var copy = (TunnelRules)MemberwiseClone();
            copy.PillarDiameters = (float[])PillarDiameters.Clone();
            copy.RailFreeArea = (float[,])RailFreeArea.Clone();
            copy.Uses = Array.ConvertAll(Uses, u => u.Clone());
            copy.Running = Running.Clone();
            copy.Lines = Lines.Clone();
            copy.Overhead = Overhead.Clone();
            copy.Mouths = Mouths.Clone();
            return copy;
        }
    }
}
