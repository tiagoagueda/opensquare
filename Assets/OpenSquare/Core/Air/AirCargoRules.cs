using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The ruleset's <c>aerodrome_rules.cargo</c> table (issue #1421; docs/AVIATION.md
    /// "Air cargo"): what cargo sheds, their rooms, truck docks and freighter
    /// stands handle, cost, employ and take to build. The ruleset hands its fields
    /// over as <c>cargo.&lt;field&gt;</c> and a region may override any of them in its
    /// own <c>cargo</c> table. Every field and its range is in <see cref="Fields"/>.
    /// [E] an estimate from the research, [G] the game's own.
    /// </summary>
    public sealed class AirCargoRules
    {
        /// <summary>The prefix of the field names in <see cref="AerodromeRules.Apply"/>.</summary>
        public const string Prefix = "cargo.";

        // ---------------------------------------------------------------- what the parts handle

        /// <summary>Tonnes a year a m² of shed handles by its grade: worked by hand, with racks, automated; and a high-bay store.</summary>
        public double ShedManualT = 5, ShedStandardT = 10, ShedAutomatedT = 17, HighBayT = 20;

        /// <summary>Tonnes a year a truck dock handles at a shed of standard grade (another grade by its own rate against the standard's), and at a sort hub, where whole trailers of parcels empty onto belts [G].</summary>
        public double TruckDockT = 1_400, HubDockT = 5_000;

        /// <summary>Advice only: m² of shed a truck dock is enough for.</summary>
        public double M2PerTruckDock = 140;

        /// <summary>Lorry bays a truck dock should have, and the number under which the checks warn.</summary>
        public double LorryBaysPerDock = 1.2, LorryBaysPerDockMin = 1.0;

        /// <summary>From this share of its capacity in use a shed warns, and from this one it is full and slows.</summary>
        public double UseWarn = 0.9, UseFull = 1.0;

        /// <summary>Containers and pallets (ULDs) an hour every 5 m of a shed's airside face passes [E], the tonnes in one [G], and the hours a day the airside works [G].</summary>
        public double UldPerHourPer5M = 1, UldT = 2.5, AirsideHours = 16;

        // ---------------------------------------------------------------- the flights

        /// <summary>A freighter's time on its stand, minutes: a single-aisle, and one of code D and up.</summary>
        public double FreighterTurnMinNarrow = 75, FreighterTurnMinWide = 150;

        /// <summary>What a freighter carries, tonnes, where its type does not say (the estimate of <see cref="AirportCargo.LiftOf"/>) [E].</summary>
        public double FreighterTNarrow = 22, FreighterTWide = 100;

        /// <summary>What a passenger plane's hold carries besides the bags, tonnes: a single-aisle (2 to 3), a twin-aisle (15 to 25).</summary>
        public double BellyTNarrow = 2.5, BellyTWide = 20;

        /// <summary>How far a contact freighter stand's head may be from a cargo building before the checks warn, metres.</summary>
        public double StandToShedMaxM = 60;

        // ---------------------------------------------------------------- express

        /// <summary>Parcels an hour a sort hub of each size sorts, the hours of its sort a day [G], and a parcel's weight, kg.</summary>
        public double HubParcelsSmall = 20_000, HubParcelsMedium = 60_000, HubParcelsLarge = 150_000, SortHoursPerDay = 5, KgPerParcel = 4;

        /// <summary>The share of an integrator's movements flown in its night wave [G], and the days without a hub, a freighter stand or night operations after which it leaves [G].</summary>
        public double MovementsShareNight = 0.5, IntegratorLeaveDays = 90;

        // ---------------------------------------------------------------- customs and fuel

        /// <summary>Whether goods over a border need a bonded zone in a shed.</summary>
        public bool NeedsBonded = true;

        /// <summary>The share of the trade by air beyond the neighbouring regions that stays inside the country, and so needs no bonded zone (#1693) [G]. The economy knows the country and the world beyond as one.</summary>
        public double DomesticShare = 0.25;

        /// <summary>How far a tank rack for trains may be from the fuel farm it fills, metres [G].</summary>
        public double RailFuelRackM = 500;

        // ---------------------------------------------------------------- prices, whole euros

        /// <summary>A shed, euros a m² by its grade, and what a high-bay store adds to it, percent [G].</summary>
        public double ShedManualEur = 1_500, ShedStandardEur = 1_500, ShedAutomatedEur = 3_200, HighBayPremiumPct = 30;

        /// <summary>The rooms, euros a m² [G].</summary>
        public double ColdRoomEur = 2_500, DangerousRoomEur = 2_500, AnimalCentreEur = 2_000, VaultEur = 4_000, BondedZoneEur = 500;

        /// <summary>A sort hub, a mail centre and a paved lorry yard, euros a m²; a truck dock and a freighter stand, euros each.</summary>
        public double SortHubEur = 3_000, MailCentreEur = 2_500, LorryYardEur = 150, TruckDockEur = 25_000, FreighterStandEur = 1_500_000;

        /// <summary>
        /// What the airport earns [G]: rent, euros a m² of cargo building a year; its share of the cargo firms'
        /// handling, euros a tonne; a freighter's landing and its handling, euros a tonne of what it can carry.
        /// </summary>
        public double RentEur = 60, FeeEurT = 25, FreighterLandingEurT = 25, FreighterHandlingEurT = 20;

        // ---------------------------------------------------------------- jobs [G]

        /// <summary>Posts for every 1 000 m² of shed by its grade, in a room, a vault, a mail centre, at a truck dock, in a lorry yard, and in a sort hub of each size (the integrator's).</summary>
        public double JobsManual = 7, JobsStandard = 10, JobsAutomated = 9, JobsRoom = 3, JobsVault = 6, JobsMailCentre = 20, JobsTruckDock = 1, JobsLorryYard = 2,
            JobsHubSmall = 200, JobsHubMedium = 600, JobsHubLarge = 1_500;

        // ---------------------------------------------------------------- build days [G]

        /// <summary>Days to build: a shed (and for each 100 m² of it, at most in all), and the other parts.</summary>
        public double DaysShed = 180, DaysShedPer100M2 = 1, DaysShedMax = 600, DaysHighBay = 120, DaysRoom = 60, DaysVault = 90, DaysBondedZone = 14, DaysSortHub = 365,
            DaysMailCentre = 180, DaysTruckDocks = 30, DaysLorryYard = 45;

        // ---------------------------------------------------------------- by name

        /// <summary>One field of the table: its name, its range, and how it is read and set.</summary>
        public sealed class RuleField
        {
            public readonly string Key;
            public readonly double Min, Max;
            public readonly Func<AirCargoRules, double> Get;
            public readonly Action<AirCargoRules, double> Set;

            /// <summary>Whether it is a yes or no (0 or 1, written true or false).</summary>
            public readonly bool YesNo;

            internal RuleField(string key, double min, double max, Func<AirCargoRules, double> get, Action<AirCargoRules, double> set, bool yesNo = false)
            {
                Key = key;
                Min = min;
                Max = max;
                Get = get;
                Set = set;
                YesNo = yesNo;
            }
        }

        /// <summary>Every field of the table, in a fixed order (docs/AVIATION.md lists them).</summary>
        public static readonly IReadOnlyList<RuleField> Fields = new[]
        {
            new RuleField("shed_manual_t_m2_year", 0, 1_000, r => r.ShedManualT, (r, v) => r.ShedManualT = v),
            new RuleField("shed_standard_t_m2_year", 0.1, 1_000, r => r.ShedStandardT, (r, v) => r.ShedStandardT = v),
            new RuleField("shed_automated_t_m2_year", 0, 1_000, r => r.ShedAutomatedT, (r, v) => r.ShedAutomatedT = v),
            new RuleField("high_bay_t_m2_year", 0, 1_000, r => r.HighBayT, (r, v) => r.HighBayT = v),
            new RuleField("t_per_truck_dock_year", 0, 100_000, r => r.TruckDockT, (r, v) => r.TruckDockT = v),
            new RuleField("t_per_hub_dock_year", 0, 100_000, r => r.HubDockT, (r, v) => r.HubDockT = v),
            new RuleField("m2_per_truck_dock", 1, 100_000, r => r.M2PerTruckDock, (r, v) => r.M2PerTruckDock = v),
            new RuleField("lorry_bays_per_dock", 0, 20, r => r.LorryBaysPerDock, (r, v) => r.LorryBaysPerDock = v),
            new RuleField("lorry_bays_per_dock_min", 0, 20, r => r.LorryBaysPerDockMin, (r, v) => r.LorryBaysPerDockMin = v),
            new RuleField("use_warn", 0, 10, r => r.UseWarn, (r, v) => r.UseWarn = v),
            new RuleField("use_full", 0.01, 10, r => r.UseFull, (r, v) => r.UseFull = v),
            new RuleField("uld_per_hour_per_5m", 0, 100, r => r.UldPerHourPer5M, (r, v) => r.UldPerHourPer5M = v),
            new RuleField("uld_t", 0.1, 20, r => r.UldT, (r, v) => r.UldT = v),
            new RuleField("airside_hours", 0, 24, r => r.AirsideHours, (r, v) => r.AirsideHours = v),
            new RuleField("freighter_turn_min_narrow", 1, 1_440, r => r.FreighterTurnMinNarrow, (r, v) => r.FreighterTurnMinNarrow = v),
            new RuleField("freighter_turn_min_wide", 1, 1_440, r => r.FreighterTurnMinWide, (r, v) => r.FreighterTurnMinWide = v),
            new RuleField("freighter_t_narrow", 0, 300, r => r.FreighterTNarrow, (r, v) => r.FreighterTNarrow = v),
            new RuleField("freighter_t_wide", 0, 300, r => r.FreighterTWide, (r, v) => r.FreighterTWide = v),
            new RuleField("belly_t_narrow", 0, 100, r => r.BellyTNarrow, (r, v) => r.BellyTNarrow = v),
            new RuleField("belly_t_wide", 0, 100, r => r.BellyTWide, (r, v) => r.BellyTWide = v),
            new RuleField("stand_to_shed_max_m", 0, 10_000, r => r.StandToShedMaxM, (r, v) => r.StandToShedMaxM = v),
            new RuleField("sort_hub_parcels_hour_small", 0, 1_000_000, r => r.HubParcelsSmall, (r, v) => r.HubParcelsSmall = v),
            new RuleField("sort_hub_parcels_hour_medium", 0, 1_000_000, r => r.HubParcelsMedium, (r, v) => r.HubParcelsMedium = v),
            new RuleField("sort_hub_parcels_hour_large", 0, 1_000_000, r => r.HubParcelsLarge, (r, v) => r.HubParcelsLarge = v),
            new RuleField("sort_hours_day", 0, 24, r => r.SortHoursPerDay, (r, v) => r.SortHoursPerDay = v),
            new RuleField("kg_per_parcel", 0.1, 100, r => r.KgPerParcel, (r, v) => r.KgPerParcel = v),
            new RuleField("movements_share_night", 0, 1, r => r.MovementsShareNight, (r, v) => r.MovementsShareNight = v),
            new RuleField("integrator_leave_days", 0, 10_000, r => r.IntegratorLeaveDays, (r, v) => r.IntegratorLeaveDays = v),
            new RuleField("needs_bonded", 0, 1, r => r.NeedsBonded ? 1 : 0, (r, v) => r.NeedsBonded = v != 0, true),
            new RuleField("domestic_share", 0, 1, r => r.DomesticShare, (r, v) => r.DomesticShare = v),
            new RuleField("rail_fuel_rack_m", 0, 20_000, r => r.RailFuelRackM, (r, v) => r.RailFuelRackM = v),
            new RuleField("shed_manual_eur_m2", 0, 100_000, r => r.ShedManualEur, (r, v) => r.ShedManualEur = v),
            new RuleField("shed_standard_eur_m2", 0, 100_000, r => r.ShedStandardEur, (r, v) => r.ShedStandardEur = v),
            new RuleField("shed_automated_eur_m2", 0, 100_000, r => r.ShedAutomatedEur, (r, v) => r.ShedAutomatedEur = v),
            new RuleField("high_bay_premium_pct", 0, 1_000, r => r.HighBayPremiumPct, (r, v) => r.HighBayPremiumPct = v),
            new RuleField("cold_room_eur_m2", 0, 100_000, r => r.ColdRoomEur, (r, v) => r.ColdRoomEur = v),
            new RuleField("dangerous_room_eur_m2", 0, 100_000, r => r.DangerousRoomEur, (r, v) => r.DangerousRoomEur = v),
            new RuleField("animal_centre_eur_m2", 0, 100_000, r => r.AnimalCentreEur, (r, v) => r.AnimalCentreEur = v),
            new RuleField("vault_eur_m2", 0, 100_000, r => r.VaultEur, (r, v) => r.VaultEur = v),
            new RuleField("bonded_zone_eur_m2", 0, 100_000, r => r.BondedZoneEur, (r, v) => r.BondedZoneEur = v),
            new RuleField("sort_hub_eur_m2", 0, 100_000, r => r.SortHubEur, (r, v) => r.SortHubEur = v),
            new RuleField("mail_centre_eur_m2", 0, 100_000, r => r.MailCentreEur, (r, v) => r.MailCentreEur = v),
            new RuleField("lorry_yard_eur_m2", 0, 100_000, r => r.LorryYardEur, (r, v) => r.LorryYardEur = v),
            new RuleField("truck_dock_eur", 0, 100_000_000, r => r.TruckDockEur, (r, v) => r.TruckDockEur = v),
            new RuleField("freighter_stand_eur", 0, 1_000_000_000, r => r.FreighterStandEur, (r, v) => r.FreighterStandEur = v),
            new RuleField("rent_eur_m2_year", 0, 100_000, r => r.RentEur, (r, v) => r.RentEur = v),
            new RuleField("fee_eur_t", 0, 100_000, r => r.FeeEurT, (r, v) => r.FeeEurT = v),
            new RuleField("freighter_landing_eur_t", 0, 100_000, r => r.FreighterLandingEurT, (r, v) => r.FreighterLandingEurT = v),
            new RuleField("freighter_handling_eur_t", 0, 100_000, r => r.FreighterHandlingEurT, (r, v) => r.FreighterHandlingEurT = v),
            new RuleField("jobs_manual_per_1000_m2", 0, 1_000, r => r.JobsManual, (r, v) => r.JobsManual = v),
            new RuleField("jobs_standard_per_1000_m2", 0, 1_000, r => r.JobsStandard, (r, v) => r.JobsStandard = v),
            new RuleField("jobs_automated_per_1000_m2", 0, 1_000, r => r.JobsAutomated, (r, v) => r.JobsAutomated = v),
            new RuleField("jobs_room", 0, 10_000, r => r.JobsRoom, (r, v) => r.JobsRoom = v),
            new RuleField("jobs_vault", 0, 10_000, r => r.JobsVault, (r, v) => r.JobsVault = v),
            new RuleField("jobs_mail_centre", 0, 10_000, r => r.JobsMailCentre, (r, v) => r.JobsMailCentre = v),
            new RuleField("jobs_truck_dock", 0, 1_000, r => r.JobsTruckDock, (r, v) => r.JobsTruckDock = v),
            new RuleField("jobs_lorry_yard", 0, 10_000, r => r.JobsLorryYard, (r, v) => r.JobsLorryYard = v),
            new RuleField("jobs_sort_hub_small", 0, 100_000, r => r.JobsHubSmall, (r, v) => r.JobsHubSmall = v),
            new RuleField("jobs_sort_hub_medium", 0, 100_000, r => r.JobsHubMedium, (r, v) => r.JobsHubMedium = v),
            new RuleField("jobs_sort_hub_large", 0, 100_000, r => r.JobsHubLarge, (r, v) => r.JobsHubLarge = v),
            new RuleField("days_shed", 0, 10_000, r => r.DaysShed, (r, v) => r.DaysShed = v),
            new RuleField("days_shed_per_100_m2", 0, 1_000, r => r.DaysShedPer100M2, (r, v) => r.DaysShedPer100M2 = v),
            new RuleField("days_shed_max", 1, 10_000, r => r.DaysShedMax, (r, v) => r.DaysShedMax = v),
            new RuleField("days_high_bay", 1, 10_000, r => r.DaysHighBay, (r, v) => r.DaysHighBay = v),
            new RuleField("days_room", 1, 10_000, r => r.DaysRoom, (r, v) => r.DaysRoom = v),
            new RuleField("days_vault", 1, 10_000, r => r.DaysVault, (r, v) => r.DaysVault = v),
            new RuleField("days_bonded_zone", 1, 10_000, r => r.DaysBondedZone, (r, v) => r.DaysBondedZone = v),
            new RuleField("days_sort_hub", 1, 10_000, r => r.DaysSortHub, (r, v) => r.DaysSortHub = v),
            new RuleField("days_mail_centre", 1, 10_000, r => r.DaysMailCentre, (r, v) => r.DaysMailCentre = v),
            new RuleField("days_truck_docks", 1, 10_000, r => r.DaysTruckDocks, (r, v) => r.DaysTruckDocks = v),
            new RuleField("days_lorry_yard", 1, 10_000, r => r.DaysLorryYard, (r, v) => r.DaysLorryYard = v),
        };

        public AirCargoRules Clone() => (AirCargoRules)MemberwiseClone();

        /// <summary>Sets one field by its name (without the prefix) from its text; throws <see cref="FormatException"/> for an unknown name or a value out of range.</summary>
        public void Apply(string key, string value)
        {
            foreach (RuleField f in Fields)
            {
                if (f.Key != key) continue;
                string text = (value ?? "").Trim();
                if (f.YesNo)
                {
                    bool yes = text == "1" || string.Equals(text, "true", StringComparison.OrdinalIgnoreCase);
                    if (!yes && text != "0" && !string.Equals(text, "false", StringComparison.OrdinalIgnoreCase)) throw new FormatException($"aerodrome_rules: 'cargo.{key}' must be true or false");
                    f.Set(this, yes ? 1 : 0);
                    return;
                }

                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || double.IsNaN(v)) throw new FormatException($"aerodrome_rules: 'cargo.{key}' must be a number, not \"{value}\"");
                if (v < f.Min || v > f.Max) throw new FormatException($"aerodrome_rules: 'cargo.{key}' must be {f.Min.ToString(CultureInfo.InvariantCulture)} to {f.Max.ToString(CultureInfo.InvariantCulture)}");
                f.Set(this, v);
                return;
            }

            var keys = new List<string>();
            foreach (RuleField f in Fields) keys.Add(f.Key);
            throw new FormatException($"aerodrome_rules.cargo has no field '{key}' (one of: {string.Join(", ", keys)})");
        }

        // ---------------------------------------------------------------- by grade

        /// <summary>A shed's tonnes a m² a year by its grade.</summary>
        public double ShedT(CargoGrade grade) => grade == CargoGrade.Manual ? ShedManualT : grade == CargoGrade.Automated ? ShedAutomatedT : ShedStandardT;

        /// <summary>A shed's euros a m² by its grade.</summary>
        public double ShedEur(CargoGrade grade) => grade == CargoGrade.Manual ? ShedManualEur : grade == CargoGrade.Automated ? ShedAutomatedEur : ShedStandardEur;

        /// <summary>A shed's posts for every 1 000 m² by its grade.</summary>
        public double ShedJobs(CargoGrade grade) => grade == CargoGrade.Manual ? JobsManual : grade == CargoGrade.Automated ? JobsAutomated : JobsStandard;

        /// <summary>A truck dock's tonnes a year at a shed of a grade.</summary>
        public double DockT(CargoGrade grade) => TruckDockT * ShedT(grade) / ShedStandardT;

        /// <summary>A sort hub's parcels an hour by its size (0 to 2).</summary>
        public double HubParcels(int size) => size <= 0 ? HubParcelsSmall : size == 1 ? HubParcelsMedium : HubParcelsLarge;

        /// <summary>A sort hub's posts by its size (0 to 2).</summary>
        public double HubJobs(int size) => size <= 0 ? JobsHubSmall : size == 1 ? JobsHubMedium : JobsHubLarge;

        /// <summary>A room's euros a m².</summary>
        public double RoomEur(AirportPartKind room) => room switch
        {
            AirportPartKind.ColdRoom => ColdRoomEur,
            AirportPartKind.DangerousGoodsRoom => DangerousRoomEur,
            AirportPartKind.AnimalCentre => AnimalCentreEur,
            AirportPartKind.Vault => VaultEur,
            AirportPartKind.BondedZone => BondedZoneEur,
            _ => 0,
        };
    }

    /// <summary>The <c>cargo</c> sub-table (issue #1421).</summary>
    public sealed partial class AerodromeRules
    {
        /// <summary>Air cargo: sheds, rooms, truck docks, freighter stands (<c>aerodrome_rules.cargo</c>).</summary>
        public AirCargoRules Cargo = new AirCargoRules();
    }
}
