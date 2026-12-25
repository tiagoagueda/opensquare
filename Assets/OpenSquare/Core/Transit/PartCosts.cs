using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenSquare.Core.Transit
{
    /// <summary>How much room a part takes beside a platform edge (A10): none, a small obstacle (column, bench, sign) or a large one (stairs, escalator, lift, kiosk).</summary>
    public enum ObstacleClass : byte
    {
        None,
        Small,
        Large,
    }

    /// <summary>The size of one part as built, for its price: length along it, area, rise, volume (whatever its prices are per; the rest 0).</summary>
    public readonly struct PartMeasure
    {
        public readonly float Length;
        public readonly float Area;
        public readonly float Rise;
        public readonly float Volume;

        public PartMeasure(float length = 0f, float area = 0f, float rise = 0f, float volume = 0f)
        {
            Length = length;
            Area = area;
            Rise = rise;
            Volume = volume;
        }

        public static readonly PartMeasure One = default;
    }

    /// <summary>
    /// What one part costs (#1385): its price at the 2024 EU level as a fixed sum plus sums per metre, m², metre of rise
    /// and m³ (cents); the share of it that is equipment (the rest is civil works, <see cref="PriceFactors"/>); its upkeep
    /// as a share of the price a year and in cents a year; the posts it needs staffed while open (D1: jobs = posts × hours
    /// ÷ full-time hours); its sound power and the share of time it sounds; its power; its footprint and the obstacle it is.
    /// </summary>
    public sealed class PartCost
    {
        public string Key = string.Empty;
        public long FixedCents;
        public long PerMetreCents;
        public long PerSquareMetreCents;
        public long PerMetreRiseCents;
        public long PerCubicMetreCents;
        /// <summary>Share of the price that is equipment, basis points (10 000: all of it).</summary>
        public int EquipmentShareBp;
        /// <summary>Upkeep a year as a share of the price, basis points, plus a fixed sum a year in cents.</summary>
        public int UpkeepBp;
        public long UpkeepYearCents;
        /// <summary>People on duty at once while the station is open (D1).</summary>
        public float Posts;
        /// <summary>A-weighted sound power, dB(A); 0 is silent.</summary>
        public float NoiseDb;
        /// <summary>Share of the time it runs or sounds, basis points (10 000: always).</summary>
        public int DutyBp = 10_000;
        /// <summary>Electric power while running, kW.</summary>
        public float PowerKw;
        /// <summary>Footprint on the platform, m (0: from the drawn size or the rise).</summary>
        public float Length;
        public float Width;
        public ObstacleClass Obstacle;

        public PartCost Clone() => (PartCost)MemberwiseClone();

        /// <summary>The price at the EU level, cents.</summary>
        public long BaseCents(in PartMeasure m) =>
            FixedCents
            + (long)Math.Round(PerMetreCents * (double)m.Length)
            + (long)Math.Round(PerSquareMetreCents * (double)m.Area)
            + (long)Math.Round(PerMetreRiseCents * (double)m.Rise)
            + (long)Math.Round(PerCubicMetreCents * (double)m.Volume);

        /// <summary>The price in the region of <paramref name="factors"/> (the defaults when null), cents.</summary>
        public long PriceCents(in PartMeasure m, PriceFactors factors = null, CostFamily family = CostFamily.Civil) =>
            (factors ?? PriceFactors.Current).Apply(BaseCents(m), EquipmentShareBp, family);

        /// <summary>Upkeep a year, cents, for a part built for <paramref name="priceCents"/>: the share of its price and the fixed sum (made regional).</summary>
        public long UpkeepCentsPerYear(long priceCents, PriceFactors factors = null, CostFamily family = CostFamily.Civil) =>
            priceCents * UpkeepBp / 10_000 + (factors ?? PriceFactors.Current).Apply(UpkeepYearCents, EquipmentShareBp, family);

        /// <summary>The sound power averaged over time (a bell ringing a tenth of the time counts 10 dB less), dB(A); 0 for a silent part.</summary>
        public float AverageNoiseDb => NoiseDb <= 0f || DutyBp <= 0 ? 0f : NoiseDb + 10f * (float)Math.Log10(Math.Min(10_000, DutyBp) / 10_000.0);

        /// <summary>
        /// How far from the part its time-averaged noise falls to <paramref name="levelDb"/> dB(A), m: a point source over hard
        /// ground with the game's 0.04 dB/m excess attenuation, L = Lw − 10·log10(2πr²) − 0.04 r (cost research §2.5).
        /// 0 when it is never that loud.
        /// </summary>
        public float NoiseRadius(float levelDb)
        {
            float lw = AverageNoiseDb;
            if (lw <= 0f) return 0f;
            double At(double r) => lw - 10.0 * Math.Log10(2.0 * Math.PI * r * r) - 0.04 * r;
            if (At(1.0) <= levelDb) return 0f;
            double lo = 1.0, hi = 1.0;
            while (At(hi) > levelDb && hi < 100_000.0) hi *= 2.0;
            for (int i = 0; i < 60; i++)
            {
                double mid = (lo + hi) / 2.0;
                if (At(mid) > levelDb) lo = mid;
                else hi = mid;
            }

            return (float)((lo + hi) / 2.0);
        }
    }

    /// <summary>A table of part prices keyed by part (<c>station_part_costs.lift</c>); the game's defaults for every part it knows.</summary>
    public abstract class PartCostTable
    {
        readonly Dictionary<string, PartCost> m_Parts = new Dictionary<string, PartCost>(StringComparer.Ordinal);
        readonly List<string> m_Keys = new List<string>();

        /// <summary>Every part the table prices, in the game's order.</summary>
        public IReadOnlyList<string> Keys => m_Keys;

        public bool Has(string key) => m_Parts.ContainsKey(key);

        /// <summary>A part's costs; throws for a part the table does not price.</summary>
        public PartCost Part(string key) => m_Parts.TryGetValue(key, out PartCost p) ? p : throw new KeyNotFoundException($"no part '{key}'");

        public void SetPart(PartCost part)
        {
            if (!m_Parts.ContainsKey(part.Key)) m_Keys.Add(part.Key);
            m_Parts[part.Key] = part;
        }

        protected void CopyPartsTo(PartCostTable other)
        {
            foreach (string key in m_Keys) other.SetPart(m_Parts[key].Clone());
        }

        /// <summary>A part at 2024 EU prices: euros in, cents kept; shares as fractions.</summary>
        protected void Add(string key, double cost = 0, double perM = 0, double perM2 = 0, double perRise = 0, double perM3 = 0,
            double equipment = 0, double upkeep = 0, double upkeepYear = 0, float posts = 0, float noise = 0, double duty = 1,
            float powerKw = 0, float length = 0, float width = 0, ObstacleClass obstacle = ObstacleClass.None)
        {
            SetPart(new PartCost
            {
                Key = key,
                FixedCents = (long)Math.Round(cost * 100),
                PerMetreCents = (long)Math.Round(perM * 100),
                PerSquareMetreCents = (long)Math.Round(perM2 * 100),
                PerMetreRiseCents = (long)Math.Round(perRise * 100),
                PerCubicMetreCents = (long)Math.Round(perM3 * 100),
                EquipmentShareBp = (int)Math.Round(equipment * 10_000),
                UpkeepBp = (int)Math.Round(upkeep * 10_000),
                UpkeepYearCents = (long)Math.Round(upkeepYear * 100),
                Posts = posts,
                NoiseDb = noise,
                DutyBp = (int)Math.Round(duty * 10_000),
                PowerKw = powerKw,
                Length = length,
                Width = width,
                Obstacle = obstacle,
            });
        }
    }

    /// <summary>
    /// Prices of station parts (#1385, #1362), from the ruleset's <c>station_part_costs</c> table; the defaults are the
    /// cost research's (#1346, estimates marked there), at the 2024 EU level. Upkeep has no staff share: posts are paid
    /// wages on top (X11). The underground systems per metre leave signalling out (X6): it comes from
    /// <see cref="SignallingCosts"/>.
    /// </summary>
    public sealed class StationPartCosts : PartCostTable
    {
        static StationPartCosts s_Current;

        public static StationPartCosts Current
        {
            get => s_Current ??= Default();
            set => s_Current = value;
        }

        /// <summary>A platform's edge and deck prices by its height (mm, factor in basis points), ascending; between two, interpolated.</summary>
        public (int mm, int factorBp)[] HeightFactors = { (300, 6_000), (550, 10_000), (760, 11_500), (920, 12_500), (1100, 13_000) };

        /// <summary>Track moved apart for an island, priced as this share of the kind's track and wire price per metre (basis points).</summary>
        public int SpreadTrackRelayBp = 12_000;

        public static StationPartCosts Default()
        {
            var t = new StationPartCosts();
            // The platform itself: edge wall, coping, tactile strip, lights, drainage and cables per metre; fill or deck per m²;
            // the station's announcements sound from it (95 dB(A), about a tenth of the day).
            t.Add(StationPartKeys.Platform, perM: 2_500, perM2: 1_000, upkeep: 0.01, noise: 95, duty: 0.1);
            t.Add(StationPartKeys.EndRamp, cost: 40_000, upkeep: 0.01);
            t.Add(StationPartKeys.EndBarrier, cost: 3_000, upkeep: 0.02, obstacle: ObstacleClass.Small);
            t.Add(StationPartKeys.MiniHigh, cost: 60_000, upkeep: 0.01, length: 10, width: 2, obstacle: ObstacleClass.Large);
            t.Add(StationPartKeys.Canopy, perM2: 800, upkeep: 0.015, obstacle: ObstacleClass.Small);
            t.Add(StationPartKeys.Bench, cost: 1_500, upkeep: 0.05, length: 2, width: 0.6f, obstacle: ObstacleClass.Small);
            t.Add(StationPartKeys.Footbridge, cost: 500_000, perM2: 6_000, upkeep: 0.008);
            t.Add(StationPartKeys.Underpass, cost: 300_000, perM: 35_000, upkeep: 0.008);
            t.Add(StationPartKeys.Stairs, perRise: 6_400, upkeep: 0.01, width: 1.9f, obstacle: ObstacleClass.Large);
            t.Add(StationPartKeys.Escalator, cost: 250_000, perRise: 40_000, equipment: 0.8, upkeepYear: 30_000, powerKw: 7, width: 1.6f, obstacle: ObstacleClass.Large);
            t.Add(StationPartKeys.Lift, cost: 350_000, perRise: 60_000, equipment: 0.6, upkeepYear: 15_000, powerKw: 10, duty: 0.08, length: 2.8f, width: 1.8f, obstacle: ObstacleClass.Large);
            t.Add(StationPartKeys.Ramp, perM2: 1_200, upkeep: 0.01, obstacle: ObstacleClass.Large);
            t.Add(StationPartKeys.FootCrossing, cost: 250_000, equipment: 0.6, upkeep: 0.05, noise: 100, duty: 0.1);
            t.Add(StationPartKeys.Concourse, perM2: 4_000, upkeep: 0.015);
            t.Add(StationPartKeys.ConcourseOverTracks, perM2: 6_500, upkeep: 0.015);
            t.Add(StationPartKeys.Building, perM2: 3_000, upkeep: 0.015);
            t.Add(StationPartKeys.StreetEntranceStairs, cost: 400_000, upkeep: 0.01);
            t.Add(StationPartKeys.StreetEntrance, cost: 1_500_000, equipment: 0.4, upkeep: 0.01);
            t.Add(StationPartKeys.TicketGate, cost: 40_000, equipment: 1, upkeep: 0.08, posts: 0.1f, width: 0.9f);
            t.Add(StationPartKeys.Validator, cost: 4_000, equipment: 1, upkeep: 0.08, width: 0.3f, length: 0.3f, obstacle: ObstacleClass.Small);
            t.Add(StationPartKeys.TicketMachine, cost: 25_000, equipment: 1, upkeepYear: 4_000, powerKw: 0.3f, width: 0.8f, length: 0.6f, obstacle: ObstacleClass.Small);
            t.Add(StationPartKeys.StaffPoint, cost: 50_000, upkeepYear: 3_000, posts: 1, obstacle: ObstacleClass.Large);
            t.Add(StationPartKeys.ControlRoom, cost: 250_000, equipment: 0.5, upkeepYear: 10_000, posts: 1);
            t.Add(StationPartKeys.ScreenDoorsHalf, perM: 15_000, equipment: 0.8, upkeep: 0.05);
            t.Add(StationPartKeys.ScreenDoorsFull, perM: 30_000, equipment: 0.8, upkeep: 0.05);
            t.Add(StationPartKeys.Airlock, cost: 10_000_000, equipment: 0.6, upkeep: 0.02);
            t.Add(StationPartKeys.VacuumPlant, cost: 20_000_000, equipment: 0.8, upkeep: 0.02);
            t.Add(StationPartKeys.StationBox, perM3: 600, upkeep: 0.008);
            t.Add(StationPartKeys.Cavern, perM3: 900, upkeep: 0.008);
            t.Add(StationPartKeys.StationSystems, perM: 45_000, equipment: 0.7, upkeep: 0.015);
            t.Add(StationPartKeys.ViaductWidening, perM2: 3_750, upkeep: 0.008);
            // The ground a platform beside track in a cutting takes from the slope (#1398), at the game's earthworks price
            // (Terraformer.GameCostPerCubicMetre, what a road pays for its cuttings).
            t.Add(StationPartKeys.Cutting, perM3: 400, upkeep: 0.002);
            return t;
        }

        /// <summary>The factor on a platform's edge and deck for its height, basis points: interpolated between the listed heights, the end ones beyond.</summary>
        public int HeightFactorBp(int mm)
        {
            if (HeightFactors.Length == 0) return 10_000;
            if (mm <= HeightFactors[0].mm) return HeightFactors[0].factorBp;
            for (int i = 1; i < HeightFactors.Length; i++)
            {
                (int hi, int fHi) = HeightFactors[i];
                if (mm > hi) continue;
                (int lo, int fLo) = HeightFactors[i - 1];
                return fLo + (int)Math.Round((fHi - fLo) * (mm - lo) / (double)Math.Max(1, hi - lo));
            }

            return HeightFactors[HeightFactors.Length - 1].factorBp;
        }

        /// <summary>A platform's price, cents: edge and deck for its length and width, by its height, made regional.</summary>
        public long PlatformCents(float length, float width, int heightMm, PriceFactors factors = null)
        {
            long cents = Part(StationPartKeys.Platform).PriceCents(new PartMeasure(length, length * width), factors);
            return cents * HeightFactorBp(heightMm) / 10_000;
        }

        public StationPartCosts Clone()
        {
            var c = new StationPartCosts { HeightFactors = ((int, int)[])HeightFactors.Clone(), SpreadTrackRelayBp = SpreadTrackRelayBp };
            CopyPartsTo(c);
            return c;
        }
    }

    /// <summary>
    /// Prices of street stop parts (#1385, phase 4), from the ruleset's <c>street_stop_costs</c> table: new or redrawn
    /// stops cost their parts (about €0.1–0.3 M); old stops stay free (C11). The tram stop signal is a priced part (T1).
    /// </summary>
    public sealed class StreetStopCosts : PartCostTable
    {
        static StreetStopCosts s_Current;

        public static StreetStopCosts Current
        {
            get => s_Current ??= Default();
            set => s_Current = value;
        }

        public static StreetStopCosts Default()
        {
            var t = new StreetStopCosts();
            t.Add(StreetStopKeys.Pole, cost: 2_000, upkeepYear: 150, obstacle: ObstacleClass.Small);
            t.Add(StreetStopKeys.Shelter, cost: 12_000, upkeepYear: 600, length: 4, width: 1.5f, obstacle: ObstacleClass.Large);
            t.Add(StreetStopKeys.Bench, cost: 1_500, upkeep: 0.05, length: 2, width: 0.6f, obstacle: ObstacleClass.Small);
            t.Add(StreetStopKeys.BoardingKerb, perM: 600, upkeep: 0.02);
            t.Add(StreetStopKeys.TramPlatform, perM: 1_500, perM2: 400, upkeep: 0.02);
            t.Add(StreetStopKeys.IslandExtra, perM: 800, upkeep: 0.02);
            t.Add(StreetStopKeys.SignalledCrossing, cost: 120_000, equipment: 0.6, upkeep: 0.05, noise: 90, duty: 0.1);
            t.Add(StreetStopKeys.Zebra, cost: 5_000, upkeep: 0.05);
            t.Add(StreetStopKeys.Ramp, cost: 15_000, upkeep: 0.02);
            t.Add(StreetStopKeys.DroppedKerb, cost: 3_000, upkeep: 0.02);
            t.Add(StreetStopKeys.RaisedRoad, perM2: 250, upkeep: 0.02);
            t.Add(StreetStopKeys.TramStopSignal, cost: 40_000, equipment: 0.6, upkeep: 0.03);
            t.Add(StreetStopKeys.BusBay, cost: 150_000, upkeep: 0.02);
            t.Add(StreetStopKeys.BayPaving, perM2: 150, upkeep: 0.02);
            t.Add(StreetStopKeys.Canopy, perM2: 800, upkeep: 0.015, obstacle: ObstacleClass.Small);
            t.Add(StreetStopKeys.Markings, perM: 20, upkeep: 0.1);
            t.Add(StreetStopKeys.Validator, cost: 4_000, equipment: 1, upkeep: 0.08, length: 0.3f, width: 0.3f, obstacle: ObstacleClass.Small); // as a station's (#1557)
            return t;
        }

        public StreetStopCosts Clone()
        {
            var c = new StreetStopCosts();
            CopyPartsTo(c);
            return c;
        }
    }

    /// <summary>
    /// Signalling and line connection prices (#1378, rules only in phase 1), from the ruleset's <c>signalling_costs</c>
    /// table. Charged on station and yard track only (S1); every item follows the civil factor (X7); estimates ±50 %,
    /// tuned in play (S3); no control-centre jobs (S8).
    /// </summary>
    public sealed class SignallingCosts : PartCostTable
    {
        static SignallingCosts s_Current;

        public static SignallingCosts Current
        {
            get => s_Current ??= Default();
            set => s_Current = value;
        }

        /// <summary>A relay interlocking (before about 1985) costs this share of a computer one, to build and to keep (basis points).</summary>
        public int RelayInterlockingBp = 13_000;
        /// <summary>A turnout's price as a share of its track's price per metre × its length (X5: track hardware only; the point end is a part).</summary>
        public int TurnoutTrackFactorBp = 25_000;
        /// <summary>Turnout upkeep a year, share of its price (S5).</summary>
        public int TurnoutUpkeepBp = 300;
        /// <summary>Design on every signalling job, and the extra where the work is on a line with timetabled service (S6).</summary>
        public int DesignMarkupBp = 2_000;
        public int LiveLineMarkupBp = 3_000;
        /// <summary>Road level crossings: a half barrier up to this line speed, a full barrier where the rules ask (S7), km/h.</summary>
        public float HalfBarrierMaxSpeedKmh = 160f;
        /// <summary>A move through a ground-frame connection holds the main line this long (S2), s.</summary>
        public float GroundFrameHoldSeconds = 240f;
        /// <summary>The switches of a station or yard and this far beyond its footprint form one interlocking, m.</summary>
        public float InterlockingReach = 500f;

        public static SignallingCosts Default()
        {
            var t = new SignallingCosts();
            t.Add(SignallingKeys.Interlocking, cost: 1_500_000, upkeep: 0.03);
            t.Add(SignallingKeys.MainSignal, cost: 200_000, upkeep: 0.03);
            t.Add(SignallingKeys.DistantSignal, cost: 120_000, upkeep: 0.03);
            t.Add(SignallingKeys.ShuntingSignal, cost: 60_000, upkeep: 0.03);
            t.Add(SignallingKeys.PointEnd, cost: 250_000, upkeep: 0.04);
            t.Add(SignallingKeys.Section, cost: 40_000, upkeep: 0.03);
            t.Add(SignallingKeys.TrapPoint, cost: 60_000, upkeep: 0.04);
            t.Add(SignallingKeys.GroundFrame, cost: 150_000, upkeep: 0.03);
            t.Add(SignallingKeys.YardPointMotor, cost: 60_000, upkeep: 0.04);
            t.Add(SignallingKeys.LevelCrossingHalf, cost: 350_000, upkeepYear: 3_000, noise: 100, duty: 0.1);
            t.Add(SignallingKeys.LevelCrossingFull, cost: 900_000, upkeepYear: 3_000, noise: 100, duty: 0.1);
            t.Add(SignallingKeys.OhleOverTurnout, cost: 40_000, upkeep: 0.03);
            t.Add(SignallingKeys.EtcsLevel1, perM: 65, upkeep: 0.03);
            t.Add(SignallingKeys.EtcsLevel2, perM: 110, upkeep: 0.03);
            t.Add(SignallingKeys.EtcsInterlocking, cost: 500_000, upkeep: 0.03);
            // S4: metro moving block folded into new metro track (about €4,250 a metre, up from €3,500): the share, per metre of track.
            t.Add(SignallingKeys.Cbtc, perM: 750, upkeep: 0.03);
            return t;
        }

        /// <summary>A signalling item's price with the markups (S6), cents, made regional by the civil factor (X7).</summary>
        public long ItemCents(string key, in PartMeasure m, bool liveLine, PriceFactors factors = null)
        {
            long cents = Part(key).PriceCents(m, factors, CostFamily.Signalling);
            return cents + cents * (DesignMarkupBp + (liveLine ? LiveLineMarkupBp : 0)) / 10_000;
        }

        public SignallingCosts Clone()
        {
            var c = new SignallingCosts
            {
                RelayInterlockingBp = RelayInterlockingBp,
                TurnoutTrackFactorBp = TurnoutTrackFactorBp,
                TurnoutUpkeepBp = TurnoutUpkeepBp,
                DesignMarkupBp = DesignMarkupBp,
                LiveLineMarkupBp = LiveLineMarkupBp,
                HalfBarrierMaxSpeedKmh = HalfBarrierMaxSpeedKmh,
                GroundFrameHoldSeconds = GroundFrameHoldSeconds,
                InterlockingReach = InterlockingReach,
            };
            CopyPartsTo(c);
            return c;
        }
    }

    /// <summary>The station parts' keys in <c>station_part_costs</c> (the plan's StationPart list and the works around them).</summary>
    public static class StationPartKeys
    {
        public const string Platform = "platform";
        public const string EndRamp = "end_ramp";
        public const string EndBarrier = "end_barrier";
        public const string MiniHigh = "mini_high";
        public const string Canopy = "canopy";
        public const string Bench = "bench";
        public const string Footbridge = "footbridge";
        public const string Underpass = "underpass";
        public const string Stairs = "stairs";
        public const string Escalator = "escalator";
        public const string Lift = "lift";
        public const string Ramp = "ramp";
        public const string FootCrossing = "foot_crossing";
        public const string Concourse = "concourse";
        public const string ConcourseOverTracks = "concourse_over_tracks";
        public const string Building = "building";
        public const string StreetEntranceStairs = "street_entrance_stairs";
        public const string StreetEntrance = "street_entrance";
        public const string TicketGate = "ticket_gate";
        public const string Validator = "validator";
        public const string TicketMachine = "ticket_machine";
        public const string StaffPoint = "staff_point";
        public const string ControlRoom = "control_room";
        public const string ScreenDoorsHalf = "screen_doors_half";
        public const string ScreenDoorsFull = "screen_doors_full";
        public const string Airlock = "airlock";
        public const string VacuumPlant = "vacuum_plant";
        public const string StationBox = "station_box";
        public const string Cavern = "cavern";
        public const string StationSystems = "station_systems";
        public const string ViaductWidening = "viaduct_widening";
        /// <summary>Ground cut from a slope for a platform (#1398), per mÂ³.</summary>
        public const string Cutting = "cutting";
    }

    /// <summary>The street stop parts' keys in <c>street_stop_costs</c>.</summary>
    public static class StreetStopKeys
    {
        public const string Pole = "pole";
        public const string Shelter = "shelter";
        public const string Bench = "bench";
        public const string BoardingKerb = "boarding_kerb";
        public const string TramPlatform = "tram_platform";
        public const string IslandExtra = "island_extra";
        public const string SignalledCrossing = "signalled_crossing";
        public const string Zebra = "zebra";
        public const string Ramp = "ramp";
        public const string DroppedKerb = "dropped_kerb";
        public const string RaisedRoad = "raised_road";
        public const string TramStopSignal = "tram_stop_signal";
        public const string BusBay = "bus_bay";
        public const string BayPaving = "bay_paving";
        public const string Canopy = "canopy";
        public const string Markings = "markings";
        public const string Validator = "validator";
    }

    /// <summary>The signalling items' keys in <c>signalling_costs</c> (#1378).</summary>
    public static class SignallingKeys
    {
        public const string Interlocking = "interlocking";
        public const string MainSignal = "main_signal";
        public const string DistantSignal = "distant_signal";
        public const string ShuntingSignal = "shunting_signal";
        public const string PointEnd = "point_end";
        public const string Section = "section";
        public const string TrapPoint = "trap_point";
        public const string GroundFrame = "ground_frame";
        public const string YardPointMotor = "yard_point_motor";
        public const string LevelCrossingHalf = "level_crossing_half";
        public const string LevelCrossingFull = "level_crossing_full";
        public const string OhleOverTurnout = "ohle_over_turnout";
        public const string EtcsLevel1 = "etcs_l1";
        public const string EtcsLevel2 = "etcs_l2";
        public const string EtcsInterlocking = "etcs_interlocking";
        public const string Cbtc = "cbtc";
    }
}
