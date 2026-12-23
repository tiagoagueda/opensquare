using System;
using System.Collections.Generic;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>Keys of the freight parts, as <c>freight_part_costs</c> names them.</summary>
    public static class FreightPartKeys
    {
        public const string YardTrack = "yard_track", FlatYard = "flat_yard", HumpCrest = "hump_crest", BowlTrack = "bowl_track",
            GantryRmg = "container_gantry_rmg", GantryRtg = "container_gantry_rtg", ReachStacker = "reach_stacker", ContainerPad = "container_pad",
            GoodsShed = "goods_shed", DockDoor = "dock_door", VehicleRamp = "vehicle_ramp", TrailerTransfer = "trailer_transfer", RollingRoadRamp = "rolling_road_ramp",
            TrailerPark = "trailer_park", LorryPark = "lorry_park", ParcelPlatform = "parcel_platform", Silo = "silo", FloodLoader = "flood_loader", TrackHopper = "track_hopper",
            RotaryDumper = "rotary_dumper", GrabCrane = "grab_crane", TankRack = "tank_rack", GasRack = "gas_rack", TankSteel = "tank_steel", TankStainless = "tank_stainless",
            TankCryogenic = "tank_cryogenic", Stockpile = "stockpile", TimberYard = "timber_yard", SteelHall = "steel_hall", LivestockRamp = "livestock_ramp", Pen = "pen",
            CarPark = "car_park", GateLane = "gate_lane";
    }

    /// <summary>
    /// Prices, upkeep, posts and noise of freight parts (#1363), the ruleset's <c>freight_part_costs</c> table: a loading
    /// place is the sum of its parts. At the 2024 EU level, the cost research's figures and estimates; posts are the
    /// research's jobs over four (a post worked all week is about four people), so jobs follow the hours a terminal keeps.
    /// Points, signals and ground frames are not here: <see cref="StationPricing"/> and <see cref="SignallingCosts"/> have them.
    /// </summary>
    public sealed class FreightPartCosts : PartCostTable
    {
        static FreightPartCosts s_Current;

        public static FreightPartCosts Current => s_Current ??= Default();

        /// <summary>Sets the prices (null: the game's own).</summary>
        public static void Set(FreightPartCosts costs) => s_Current = costs;

        /// <summary>Posts of a gate lane of a terminal without containers, trailers or a rolling road, in thousandths: papers only.</summary>
        public int SmallGatePostsMilli = 250;

        public static FreightPartCosts Default()
        {
            const double machine = 1, works = 0.1;
            var t = new FreightPartCosts();
            t.Add(FreightPartKeys.YardTrack, perM: 1_000, equipment: works, upkeep: 0.015);
            // A figure only: the shunters of a flat yard, each track.
            t.Add(FreightPartKeys.FlatYard, posts: 0.05f, noise: 105);
            // Always on duty, day and night (X13).
            t.Add(FreightPartKeys.HumpCrest, cost: 5_000_000, equipment: machine, upkeep: 0.015, posts: 12, noise: 120);
            t.Add(FreightPartKeys.BowlTrack, cost: 280_000, equipment: machine, upkeep: 0.015);
            t.Add(FreightPartKeys.GantryRmg, cost: 5_200_000, equipment: machine, upkeep: 0.035, posts: 1, noise: 97);
            t.Add(FreightPartKeys.GantryRtg, cost: 2_000_000, equipment: machine, upkeep: 0.04, posts: 1, noise: 100);
            t.Add(FreightPartKeys.ReachStacker, cost: 550_000, equipment: machine, upkeep: 0.09, posts: 1, noise: 107);
            t.Add(FreightPartKeys.ContainerPad, perM2: 200, equipment: works, upkeep: 0.01);
            t.Add(FreightPartKeys.GoodsShed, perM2: 700, equipment: works, upkeep: 0.015);
            t.Add(FreightPartKeys.DockDoor, cost: 25_000, equipment: works, upkeep: 0.015, posts: 0.5f, noise: 95);
            t.Add(FreightPartKeys.VehicleRamp, cost: 150_000, equipment: works, upkeep: 0.01, posts: 0.5f);
            t.Add(FreightPartKeys.TrailerTransfer, cost: 300_000, equipment: machine, upkeep: 0.03, posts: 0.1f, noise: 100);
            t.Add(FreightPartKeys.RollingRoadRamp, cost: 300_000, equipment: works, upkeep: 0.015, posts: 2, noise: 100);
            t.Add(FreightPartKeys.TrailerPark, perM2: 100, equipment: works, upkeep: 0.01, noise: 95);
            t.Add(FreightPartKeys.LorryPark, perM2: 100, equipment: works, upkeep: 0.01, noise: 95);
            t.Add(FreightPartKeys.ParcelPlatform, cost: 30_000, equipment: machine, upkeep: 0.03, posts: 0.25f, noise: 90);
            // A silo per tonne it holds, tanks per cubic metre: the volume is the size built.
            t.Add(FreightPartKeys.Silo, perM3: 150, equipment: works, upkeep: 0.015);
            t.Add(FreightPartKeys.FloodLoader, cost: 5_000_000, equipment: machine, upkeep: 0.035, posts: 1, noise: 100);
            t.Add(FreightPartKeys.TrackHopper, cost: 1_500_000, equipment: machine, upkeep: 0.035, posts: 0.5f, noise: 100);
            t.Add(FreightPartKeys.RotaryDumper, cost: 10_000_000, equipment: machine, upkeep: 0.035, posts: 1, noise: 110);
            t.Add(FreightPartKeys.GrabCrane, cost: 2_000_000, equipment: machine, upkeep: 0.04, posts: 1, noise: 105);
            t.Add(FreightPartKeys.TankRack, cost: 400_000, equipment: machine, upkeep: 0.012, posts: 0.125f, noise: 90);
            t.Add(FreightPartKeys.GasRack, cost: 800_000, equipment: machine, upkeep: 0.012, posts: 0.125f, noise: 90);
            t.Add(FreightPartKeys.TankSteel, perM3: 200, equipment: works, upkeep: 0.012);
            t.Add(FreightPartKeys.TankStainless, perM3: 860, equipment: works, upkeep: 0.012);
            t.Add(FreightPartKeys.TankCryogenic, perM3: 6_000, equipment: works, upkeep: 0.012);
            t.Add(FreightPartKeys.Stockpile, perM2: 50, equipment: works, upkeep: 0.01);
            t.Add(FreightPartKeys.TimberYard, perM2: 60, equipment: works, upkeep: 0.01, posts: 1, noise: 105);
            t.Add(FreightPartKeys.SteelHall, perM2: 1_100, equipment: works, upkeep: 0.015, posts: 1, noise: 108);
            t.Add(FreightPartKeys.LivestockRamp, cost: 60_000, equipment: works, upkeep: 0.01, posts: 0.5f, noise: 95);
            t.Add(FreightPartKeys.Pen, perM2: 250, equipment: works, upkeep: 0.01);
            t.Add(FreightPartKeys.CarPark, perM2: 60, equipment: works, upkeep: 0.01);
            t.Add(FreightPartKeys.GateLane, cost: 25_000, equipment: works, upkeep: 0.015, posts: 1);
            return t;
        }

        public FreightPartCosts Clone()
        {
            var c = new FreightPartCosts { SmallGatePostsMilli = SmallGatePostsMilli };
            CopyPartsTo(c);
            return c;
        }

        /// <summary>The part each position of a kind of place is, and the part its ground is; either may be empty.</summary>
        static (string position, string ground) PartsOf(LoadingPlaceKind kind) => kind switch
        {
            LoadingPlaceKind.ContainerGantry => (FreightPartKeys.GantryRmg, string.Empty),
            LoadingPlaceKind.ContainerPad => (FreightPartKeys.ReachStacker, FreightPartKeys.ContainerPad),
            LoadingPlaceKind.ContainerPlatform => (FreightPartKeys.ReachStacker, FreightPartKeys.ContainerPad),
            LoadingPlaceKind.TrailerTransfer => (FreightPartKeys.TrailerTransfer, string.Empty),
            LoadingPlaceKind.RollingRoadRamp => (FreightPartKeys.RollingRoadRamp, string.Empty),
            LoadingPlaceKind.GoodsDockRail => (string.Empty, FreightPartKeys.GoodsShed),
            LoadingPlaceKind.GoodsDockRoad => (FreightPartKeys.DockDoor, string.Empty),
            LoadingPlaceKind.VehicleRamp => (FreightPartKeys.VehicleRamp, string.Empty),
            LoadingPlaceKind.BulkLoader => (FreightPartKeys.FloodLoader, string.Empty),
            LoadingPlaceKind.BulkPit => (FreightPartKeys.TrackHopper, string.Empty),
            LoadingPlaceKind.RotaryDumper => (FreightPartKeys.RotaryDumper, string.Empty),
            LoadingPlaceKind.BulkGrab => (FreightPartKeys.GrabCrane, string.Empty),
            LoadingPlaceKind.TankRack => (FreightPartKeys.TankRack, string.Empty),
            LoadingPlaceKind.GasRack => (FreightPartKeys.GasRack, string.Empty),
            LoadingPlaceKind.TimberYard => (string.Empty, FreightPartKeys.TimberYard),
            LoadingPlaceKind.SteelHall => (string.Empty, FreightPartKeys.SteelHall),
            LoadingPlaceKind.LivestockRamp => (FreightPartKeys.LivestockRamp, string.Empty),
            LoadingPlaceKind.ParcelPlatform => (FreightPartKeys.ParcelPlatform, string.Empty),
            _ => (string.Empty, string.Empty),
        };

        static string PartOf(FreightStorageKind kind, TankProduct product) => kind switch
        {
            FreightStorageKind.ContainerStack => FreightPartKeys.ContainerPad,
            FreightStorageKind.Stockpile => FreightPartKeys.Stockpile,
            FreightStorageKind.Silo => FreightPartKeys.Silo,
            FreightStorageKind.Tank => product == TankProduct.Food ? FreightPartKeys.TankStainless : FreightPartKeys.TankSteel,
            FreightStorageKind.GasTank => FreightPartKeys.TankCryogenic,
            FreightStorageKind.Shed => FreightPartKeys.GoodsShed,
            FreightStorageKind.CarPark => FreightPartKeys.CarPark,
            FreightStorageKind.LogDeck => FreightPartKeys.TimberYard,
            FreightStorageKind.Pen => FreightPartKeys.Pen,
            FreightStorageKind.TrailerPark => FreightPartKeys.TrailerPark,
            FreightStorageKind.LorryPark => FreightPartKeys.LorryPark,
            _ => string.Empty,
        };

        (long cents, long upkeep) Sum(string position, int positions, string ground, float area)
        {
            long cents = 0, upkeep = 0;
            if (position.Length > 0)
            {
                PartCost p = Part(position);
                long each = p.PriceCents(PartMeasure.One);
                cents += each * positions;
                upkeep += p.UpkeepCentsPerYear(each) * positions;
            }

            if (ground.Length > 0)
            {
                PartCost p = Part(ground);
                long price = p.PriceCents(new PartMeasure(area: area));
                cents += price;
                upkeep += p.UpkeepCentsPerYear(price);
            }

            return (cents, upkeep);
        }

        /// <summary>A place's price in the game's region, cents, before the markup for design (<see cref="Marked"/>).</summary>
        public long PlaceCents(LoadingPlaceKind kind, float length, float width, PlaceFlags flags) =>
            PlaceCents(kind, length, width, FreightPlaceRules.Current.Of(kind)?.Positions(length) ?? 1);

        /// <summary>The same with its positions given (a declared part's, or a dock's doors).</summary>
        public long PlaceCents(LoadingPlaceKind kind, float length, float width, int positions)
        {
            (string position, string ground) = PartsOf(kind);
            return Sum(position, positions, ground, length * width).cents;
        }

        /// <summary>A place's upkeep a year, cents: the share of its price, without any markup.</summary>
        public long PlaceUpkeepCents(LoadingPlaceKind kind, float length, float width, int positions)
        {
            (string position, string ground) = PartsOf(kind);
            return Sum(position, positions, ground, length * width).upkeep;
        }

        /// <summary>A store's price, cents, before the markup: a drawn one by its area, a silo or tank by its <paramref name="size"/> (tonnes or m³, one of <see cref="StorageRule.Steps"/>).</summary>
        public long StorageCents(FreightStorageKind kind, float areaM2, int size, TankProduct product)
        {
            string key = PartOf(kind, product);
            return key.Length == 0 ? 0 : Part(key).PriceCents(new PartMeasure(area: areaM2, volume: size));
        }

        public long StorageUpkeepCents(FreightStorageKind kind, float areaM2, int size, TankProduct product)
        {
            string key = PartOf(kind, product);
            return key.Length == 0 ? 0 : Part(key).UpkeepCentsPerYear(StorageCents(kind, areaM2, size, product));
        }

        /// <summary>Yard track, cents, before the markup.</summary>
        public long YardTrackCents(float metres) => Part(FreightPartKeys.YardTrack).PriceCents(new PartMeasure(length: metres));

        // What sorting adds to a track: the crest with its machines, or a bowl track's brakes.
        static string PartOf(FreightTrackRole role) => role switch
        {
            FreightTrackRole.Hump => FreightPartKeys.HumpCrest,
            FreightTrackRole.Bowl => FreightPartKeys.BowlTrack,
            _ => string.Empty,
        };

        /// <summary>
        /// What a role adds to the price of one track however long it is, cents, before the markup: a hump and the tracks
        /// of its bowl have machines, other roles nothing. Once a track, not once a segment.
        /// </summary>
        public long RoleCents(FreightTrackRole role)
        {
            string key = PartOf(role);
            return key.Length == 0 ? 0 : Part(key).PriceCents(PartMeasure.One);
        }

        /// <summary>What a role adds to a track's upkeep a year, cents.</summary>
        public long RoleUpkeepCents(FreightTrackRole role)
        {
            string key = PartOf(role);
            return key.Length == 0 ? 0 : Part(key).UpkeepCentsPerYear(RoleCents(role));
        }

        /// <summary>A whole track with its role, cents, before the markup.</summary>
        public long TrackCents(FreightTrackRole role, float metres) => YardTrackCents(metres) + RoleCents(role);

        /// <summary>Its upkeep a year, cents.</summary>
        public long TrackUpkeepCents(FreightTrackRole role, float metres) =>
            Part(FreightPartKeys.YardTrack).UpkeepCentsPerYear(YardTrackCents(metres)) + RoleUpkeepCents(role);

        public long GateCents(int lanes) => Part(FreightPartKeys.GateLane).PriceCents(PartMeasure.One) * Math.Max(1, lanes);

        /// <summary>The price with design and supervision, and with works between trains where a timetabled line uses the track (S6).</summary>
        public static long Marked(long cents, bool liveLine)
        {
            SignallingCosts s = SignallingCosts.Current;
            return cents + cents * (s.DesignMarkupBp + (liveLine ? s.LiveLineMarkupBp : 0)) / 10_000;
        }

        /// <summary>People on duty at a place while the terminal is open.</summary>
        public float PostsOf(LoadingPlaceKind kind, int positions)
        {
            (string position, string ground) = PartsOf(kind);
            return positions * ((position.Length > 0 ? Part(position).Posts : 0f) + (ground.Length > 0 ? Part(ground).Posts : 0f));
        }

        /// <summary>The sound power of a place at work, dB(A), its positions together; 0 for a silent one.</summary>
        public float NoiseOf(LoadingPlaceKind kind, int positions)
        {
            (string position, string ground) = PartsOf(kind);
            float one = Math.Max(position.Length > 0 ? Part(position).AverageNoiseDb : 0f, ground.Length > 0 ? Part(ground).AverageNoiseDb : 0f);
            return one <= 0f ? 0f : one + 10f * (float)Math.Log10(Math.Max(1, positions));
        }

        public float NoiseOf(FreightStorageKind kind) => kind == FreightStorageKind.TrailerPark || kind == FreightStorageKind.LorryPark ? Part(PartOf(kind, TankProduct.None)).AverageNoiseDb : 0f;

        /// <summary>Several sources as one, dB(A): their energies added.</summary>
        public static float AddNoise(IEnumerable<float> levels)
        {
            double sum = 0;
            foreach (float l in levels)
            {
                if (l > 0f) sum += Math.Pow(10, l / 10.0);
            }

            return sum <= 0 ? 0f : (float)(10 * Math.Log10(sum));
        }
    }
}
