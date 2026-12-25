using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Where a line's riders board when its fares are checked on board (#1549): past the driver at the front door, or at
    /// every door (a validator at each). Append only: saved with the line.
    /// </summary>
    public enum FareBoarding : byte
    {
        /// <summary>Not on board (the line checks at the stop), or not chosen.</summary>
        Unset,
        FrontDoor,
        AllDoors,
    }

    /// <summary>
    /// A line's fare check (#1549): through gates at its stations, at validators at its stops, or on board (with
    /// <see cref="Boarding"/>). <see cref="Legacy"/> (unset) is a line of a save from before it, which behaves as it always
    /// did: no evasion, no validators to pay for, today's boarding.
    /// </summary>
    public readonly struct LineFareCheck : IEquatable<LineFareCheck>
    {
        public readonly StationFare Mode;
        public readonly FareBoarding Boarding;

        /// <summary>A check; on board without a boarding boards at every door; off board has none.</summary>
        public LineFareCheck(StationFare mode, FareBoarding boarding = FareBoarding.Unset)
        {
            Mode = mode > StationFare.OnBoard ? StationFare.Unset : mode;
            Boarding = Mode != StationFare.OnBoard ? FareBoarding.Unset
                : boarding == FareBoarding.FrontDoor ? FareBoarding.FrontDoor : FareBoarding.AllDoors;
        }

        public static readonly LineFareCheck Legacy = default;
        public static readonly LineFareCheck Gates = new LineFareCheck(StationFare.Gates);
        public static readonly LineFareCheck Validators = new LineFareCheck(StationFare.Validators);
        public static readonly LineFareCheck FrontDoor = new LineFareCheck(StationFare.OnBoard, FareBoarding.FrontDoor);
        public static readonly LineFareCheck AllDoors = new LineFareCheck(StationFare.OnBoard, FareBoarding.AllDoors);

        /// <summary>Set for the line (not an old save's line).</summary>
        public bool IsSet => Mode != StationFare.Unset;
        public bool OnBoard => Mode == StationFare.OnBoard;

        /// <summary>From saved bytes; values a newer build wrote read as <see cref="Legacy"/>.</summary>
        public static LineFareCheck FromBytes(byte mode, byte boarding) =>
            mode > (byte)StationFare.OnBoard || boarding > (byte)FareBoarding.AllDoors ? Legacy : new LineFareCheck((StationFare)mode, (FareBoarding)boarding);

        public bool Equals(LineFareCheck other) => Mode == other.Mode && Boarding == other.Boarding;
        public override bool Equals(object obj) => obj is LineFareCheck o && Equals(o);
        public override int GetHashCode() => (int)Mode * 8 + (int)Boarding;
        public override string ToString() => OnBoard ? $"OnBoard/{Boarding}" : Mode.ToString();
    }

    /// <summary>
    /// What a stop offers a line's fare check (#1549): whether the game knows (a drawn station: its parts; an old station
    /// or a street stop: not known, and taken as fitted, as before), its ticket gates and validators, whether its gates are
    /// checked now (staffed, D5, #1512), and the fare mode the player set for this line at this station (the station's
    /// per-line fare, B4; <see cref="StationFare.Unset"/>: the line's own).
    /// </summary>
    public readonly struct StopFareEquipment
    {
        public readonly bool Known;
        public readonly bool Gates;
        public readonly bool Validators;
        public readonly bool GatesChecked;
        public readonly StationFare Override;

        public StopFareEquipment(bool gates, bool validators, bool gatesChecked = true, StationFare overrideMode = StationFare.Unset)
            : this(true, gates, validators, gatesChecked, overrideMode)
        {
        }

        StopFareEquipment(bool known, bool gates, bool validators, bool gatesChecked, StationFare overrideMode)
        {
            Known = known;
            Gates = known && gates;
            Validators = known && validators;
            GatesChecked = !known || gatesChecked;
            Override = overrideMode > StationFare.OnBoard ? StationFare.Unset : overrideMode;
        }

        /// <summary>A stop the game has no parts for: an old station or an old street stop (taken as fitted).</summary>
        public static readonly StopFareEquipment Unknown = default;

        /// <summary>The same stop with the line's mode set at this station (B4).</summary>
        public StopFareEquipment WithOverride(StationFare mode) => new StopFareEquipment(Known, Gates, Validators, GatesChecked, mode);

        /// <summary>
        /// A drawn street stop (#1557) for a line with this check: it has validators or none, and never gates, so a line
        /// checked at gates elsewhere is checked at the stop's validators, as closed systems do at their open stops.
        /// </summary>
        public static StopFareEquipment AtStreetStop(in LineFareCheck line, bool validators) =>
            new StopFareEquipment(false, validators, true, line.Mode == StationFare.Gates ? StationFare.Validators : StationFare.Unset);
    }

    /// <summary>How a line's riders are checked at one stop (#1549). Append only (the station card shows a picture per value).</summary>
    public enum FareCheckAt : byte
    {
        /// <summary>A line from an old save: as before (no evasion, the stop's and vehicle's own boarding).</summary>
        Legacy,
        /// <summary>Through the station's ticket gates, staffed.</summary>
        Gates,
        /// <summary>The gates stand open: the station is unstaffed or closed (D5, #1512).</summary>
        GatesOpen,
        /// <summary>At validators at the stop (an open system: inspections).</summary>
        Validators,
        /// <summary>The line checks at the stop, but the station has neither the gates nor the validators it needs.</summary>
        Unchecked,
        /// <summary>On board, past the driver at the front door.</summary>
        OnBoardFront,
        /// <summary>On board, at a validator at every door.</summary>
        OnBoardAll,
    }

    /// <summary>
    /// Fare checks per line, Unity-free (#1549, #1512): the defaults by mode and region (<see cref="FareCheckRules"/>,
    /// <c>platforms.fares</c>), how a line is checked at each stop, what that does to boarding (<see cref="DwellModel"/>),
    /// to fare evasion and to what the on-board validators cost.
    /// <para>
    /// Mixed lines at one station: a station has the parts any line checking at the stop needs (<see cref="Needs"/>); a
    /// station with gates checks every line calling there at them, whatever the line's own mode; a line checking at the
    /// stop where the station lacks its part goes unchecked there (warned on the station card).
    /// </para>
    /// </summary>
    public static class FareChecks
    {
        /// <summary>Years an on-board validator lasts: its price is spread over them (estimate; card readers are renewed with the fare system).</summary>
        public const int ValidatorLifeYears = 10;

        /// <summary>A line's default check for its mode, by the region's rules.</summary>
        public static LineFareCheck Default(TransitMode mode, FareCheckRules rules = null) => (rules ?? PlatformRules.Current.Fares).Default(mode);

        /// <summary>
        /// How a line is checked at a stop: a station with gates checks everyone at them (open while unstaffed); a stop whose
        /// own boarding is off board (a bus rapid transit station's gates, #421) counts as gated; else by the line's mode (or
        /// this station's override): at the stop with the part it needs (unknown stops are taken as fitted), or on board.
        /// </summary>
        public static FareCheckAt At(in LineFareCheck line, in StopFareEquipment stop, bool stopOffBoard = false)
        {
            if (!line.IsSet) return FareCheckAt.Legacy;
            if (stop.Known && stop.Gates) return stop.GatesChecked ? FareCheckAt.Gates : FareCheckAt.GatesOpen;
            if (stopOffBoard) return FareCheckAt.Gates;
            if (Judge(line, stop).IsRefused) return FareCheckAt.Unchecked;
            switch (ModeAt(line, stop))
            {
                case StationFare.Gates:
                    return FareCheckAt.Gates;
                case StationFare.Validators:
                    return FareCheckAt.Validators;
                default:
                    return line.Boarding == FareBoarding.FrontDoor ? FareCheckAt.OnBoardFront : FareCheckAt.OnBoardAll;
            }
        }

        /// <summary>The line's mode at this stop: the station's setting for it where there is one, else the line's own.</summary>
        public static StationFare ModeAt(in LineFareCheck line, in StopFareEquipment stop) =>
            stop.Override != StationFare.Unset ? stop.Override : line.Mode;

        /// <summary>Whether the stop's station lacks a part the line needs there (<see cref="StationPartChecks.JudgeFares"/>): refused when so.</summary>
        public static Judgement Judge(in LineFareCheck line, in StopFareEquipment stop)
        {
            if (!line.IsSet || !stop.Known || stop.Gates) return Judgement.Ok;
            return StationPartChecks.JudgeFares(ModeAt(line, stop), stop.Gates, stop.Validators);
        }

        /// <summary>The parts a station needs for the lines checking at it (their modes there): gates, validators.</summary>
        public static (bool gates, bool validators) Needs(IEnumerable<StationFare> modes)
        {
            bool gates = false, validators = false;
            if (modes == null) return (false, false);
            foreach (StationFare m in modes)
            {
                gates |= m == StationFare.Gates;
                validators |= m == StationFare.Validators;
            }

            return (gates, validators);
        }

        // ---- mixed fleets (#1577) -------------------------------------------------------------------------

        /// <summary>
        /// How one vehicle of a line is checked where the line is checked <paramref name="at"/> (#1577): on a line checked past
        /// the driver, a vehicle without one boards at every door, with a validator at each; the driven ones keep the check.
        /// </summary>
        public static FareCheckAt ForVehicle(FareCheckAt at, TransitVehicleType type) =>
            at == FareCheckAt.OnBoardFront && type != null && type.Autonomous ? FareCheckAt.OnBoardAll : at;

        /// <summary>A line's check as one of its vehicles has it (#1577): past the driver, or at every door on a vehicle without one.</summary>
        public static LineFareCheck ForVehicle(in LineFareCheck check, TransitVehicleType type) =>
            check.Equals(LineFareCheck.FrontDoor) && type != null && type.Autonomous ? LineFareCheck.AllDoors : check;

        // ---- evasion (#1512) ------------------------------------------------------------------------------

        /// <summary>Share of riders who do not pay where they are checked this way, basis points (0 for an old save's line).</summary>
        public static int EvasionBp(FareCheckAt at, FareCheckRules rules = null)
        {
            rules ??= PlatformRules.Current.Fares;
            int bp = at switch
            {
                FareCheckAt.Gates => rules.EvasionGatesBp,
                FareCheckAt.GatesOpen => rules.EvasionGatesBp + StationStaffing.EvasionBonusBp,
                FareCheckAt.Validators => rules.EvasionValidatorsBp,
                FareCheckAt.Unchecked => rules.EvasionUncheckedBp,
                FareCheckAt.OnBoardFront => rules.EvasionFrontDoorBp,
                FareCheckAt.OnBoardAll => rules.EvasionAllDoorsBp,
                _ => 0,
            };
            return Math.Max(0, Math.Min(10_000, bp));
        }

        /// <summary>A line's evasion: the mean over its calls (fares are paid where a journey starts, at any of them); 0 with none.</summary>
        public static int LineEvasionBp(IEnumerable<FareCheckAt> calls, FareCheckRules rules = null)
        {
            if (calls == null) return 0;
            long sum = 0;
            int n = 0;
            foreach (FareCheckAt at in calls)
            {
                sum += EvasionBp(at, rules);
                n++;
            }

            return n == 0 ? 0 : (int)((sum + n / 2) / n);
        }

        /// <summary>
        /// A mixed line's evasion (#1577): the mean of its vehicles', each checked as <see cref="ForVehicle(FareCheckAt, TransitVehicleType)"/>
        /// says. With no vehicle given, the calls' own.
        /// </summary>
        public static int LineEvasionBp(IReadOnlyList<FareCheckAt> calls, IEnumerable<TransitVehicleType> vehicles, FareCheckRules rules = null)
        {
            if (calls == null) return 0;
            int driven = 0, driverless = 0;
            if (vehicles != null)
            {
                foreach (TransitVehicleType t in vehicles)
                {
                    if (t != null && t.Autonomous) driverless++;
                    else driven++;
                }
            }

            int own = LineEvasionBp(calls, rules);
            if (driverless == 0) return own;
            var everyDoor = new List<FareCheckAt>(calls.Count);
            foreach (FareCheckAt at in calls) everyDoor.Add(at == FareCheckAt.OnBoardFront ? FareCheckAt.OnBoardAll : at);
            int n = driven + driverless;
            return (int)(((long)own * driven + (long)LineEvasionBp(everyDoor, rules) * driverless + n / 2) / n);
        }

        /// <summary>What fares of <paramref name="cents"/> bring in when <paramref name="evasionBp"/> of riders do not pay.</summary>
        public static long Collected(long cents, int evasionBp)
        {
            if (cents <= 0 || evasionBp <= 0) return cents;
            if (evasionBp >= 10_000) return 0;
            return cents - (long)Math.Round(cents * (double)evasionBp / 10_000.0);
        }

        // ---- boarding (the dwell, #1368) ------------------------------------------------------------------

        /// <summary>
        /// Seconds per boarding as a share of a vehicle's <see cref="TransitVehicleType.BoardSeconds"/>, and whether every door
        /// boards. A vehicle that boards at the front (a bus: its figure is paying at the driver) boards at
        /// <see cref="DwellModel.OffBoardFareFactor"/> where fares are checked off board, at
        /// <see cref="DwellModel.OnBoardAllDoorFactor"/> at validators at every door, and at its own figure past the driver.
        /// A vehicle that boards at every door (trains, wide-door vehicles: its figure is off board) takes the same ratios
        /// over its own. Null for <see cref="FareCheckAt.Legacy"/>: the dwell keeps today's rule.
        /// </summary>
        public static (float factor, bool everyDoor)? Boarding(FareCheckAt at, bool allDoorVehicle)
        {
            float offBoard = DwellModel.OffBoardFareFactor;
            float baseline = allDoorVehicle ? offBoard : 1f;
            switch (at)
            {
                case FareCheckAt.Legacy:
                    return null;
                case FareCheckAt.OnBoardFront:
                    return (1f / baseline, false);
                case FareCheckAt.OnBoardAll:
                    return (DwellModel.OnBoardAllDoorFactor / baseline, true);
                default:
                    return (offBoard / baseline, true);
            }
        }

        // ---- on-board validators (cost and upkeep) --------------------------------------------------------

        /// <summary>Validators a vehicle of <paramref name="doors"/> doorways a side carries for the check: one by the driver, one at each door, none off board.</summary>
        public static int ValidatorsPerVehicle(in LineFareCheck line, int doors) =>
            !line.OnBoard ? 0 : line.Boarding == FareBoarding.FrontDoor ? 1 : Math.Max(1, doors);

        /// <summary>What a vehicle's validators cost, cents: each the price of a station validator (<c>station_part_costs.validator</c>), made regional.</summary>
        public static long ValidatorCents(in LineFareCheck line, int doors, PriceFactors factors = null, StationPartCosts costs = null)
        {
            int n = ValidatorsPerVehicle(line, doors);
            return n == 0 ? 0 : n * StationPricing.PartCents(StationPartKeys.Validator, PartMeasure.One, 0, factors, costs);
        }

        /// <summary>A vehicle's validators a year, cents: their price over <see cref="ValidatorLifeYears"/> and their upkeep.</summary>
        public static long ValidatorYearlyCents(in LineFareCheck line, int doors, PriceFactors factors = null, StationPartCosts costs = null)
        {
            long price = ValidatorCents(line, doors, factors, costs);
            if (price <= 0) return 0;
            return price / ValidatorLifeYears + StationPricing.PartUpkeepCentsPerYear(StationPartKeys.Validator, price, factors, costs);
        }

        /// <summary>The validators of a line's vehicles a year, cents (#1577): each by its own doors, and at every door where it has no driver.</summary>
        public static long FleetValidatorYearlyCents(in LineFareCheck line, IEnumerable<TransitVehicleType> vehicles, PriceFactors factors = null, StationPartCosts costs = null)
        {
            if (!line.OnBoard || vehicles == null) return 0;
            long total = 0;
            foreach (TransitVehicleType t in vehicles)
            {
                if (t != null) total += ValidatorYearlyCents(ForVehicle(line, t), t.Doors, factors, costs);
            }

            return total;
        }

        /// <summary>Why a line cannot take a check (English, marked), or null: freight carries no riders; a vehicle without a driver has nobody at the front door.</summary>
        public static string Refusal(in LineFareCheck check, TransitVehicleType type)
        {
            if (!check.IsSet) return NotAMode;
            if (type == null) return null;
            if (TransitSystems.Of(type.Mode).Freight) return NoRiders;
            if (check.OnBoard && check.Boarding == FareBoarding.FrontDoor && type.Autonomous) return NoDriver;
            return null;
        }

        public static readonly string NotAMode = Translations.Mark("Choose how the line's fares are checked.");
        public static readonly string NoRiders = Translations.Mark("Freight trains carry no riders.");
        public static readonly string NoDriver = Translations.Mark("These vehicles have no driver: riders cannot board past one.");
    }

    /// <summary>
    /// The fare-check rules of a region (#1549, the <c>platforms.fares</c> table, docs/RULESETS.md "Platforms"): each mode's
    /// default check (<c>gates</c>, <c>validators</c>, <c>on_board_front</c>, <c>on_board_all</c>) and the share of riders
    /// who do not pay under each (estimates). Regions change them like every other platform field.
    /// </summary>
    public sealed class FareCheckRules
    {
        /// <summary>The ruleset's words for a check, in <see cref="CheckOfWord"/>'s order.</summary>
        public static readonly string[] Words = { "gates", "validators", "on_board_front", "on_board_all" };

        /// <summary>The <c>fares</c> keys for each mode's default, with the modes they set.</summary>
        public static readonly (string key, TransitMode[] modes)[] ModeKeys =
        {
            ("bus", new[] { TransitMode.Bus }),
            ("trolleybus", new[] { TransitMode.Trolleybus }),
            ("coach", new[] { TransitMode.Coach }),
            ("tram", new[] { TransitMode.Tram }),
            ("light_rail", new[] { TransitMode.LightRail }),
            ("metro", new[] { TransitMode.Metro }),
            ("commuter", new[] { TransitMode.CommuterRail }),
            ("main_line", new[] { TransitMode.HeavyRail }),
            ("high_speed", new[] { TransitMode.HighSpeedRail }),
            ("rack", new[] { TransitMode.RackRailway }),
            ("maglev", new[] { TransitMode.Maglev }),
            ("vacuum_tube", new[] { TransitMode.VacuumTube }),
            // Lines of their own kinds (#1554, MoverFareChecks).
            ("monorail", new[] { TransitMode.Monorail }),
            ("ferry", new[] { TransitMode.Ferry }),
            ("cable_car", new[] { TransitMode.CableCar }),
            ("funicular", new[] { TransitMode.Funicular }),
        };

        LineFareCheck[] m_Defaults = new LineFareCheck[32];

        /// <summary>Shares of riders who do not pay, basis points (estimates: Paris RATP and German proof-of-payment figures).</summary>
        public int EvasionGatesBp = 200;
        public int EvasionValidatorsBp = 600;
        public int EvasionFrontDoorBp = 300;
        public int EvasionAllDoorsBp = 1_000;
        public int EvasionUncheckedBp = 3_000;

        /// <summary>Seconds each rider takes at shut ticket gates on the way in: a short queue and the tap or ticket (#1520, estimate).</summary>
        public float GateSeconds = 4f;

        public FareCheckRules()
        {
            foreach ((string _, TransitMode[] modes) in ModeKeys)
            {
                foreach (TransitMode m in modes) m_Defaults[(int)m] = LineFareCheck.Gates;
            }

            Set(TransitMode.Bus, LineFareCheck.FrontDoor);
            Set(TransitMode.Trolleybus, LineFareCheck.FrontDoor);
            Set(TransitMode.Coach, LineFareCheck.FrontDoor);
            Set(TransitMode.Tram, LineFareCheck.AllDoors);
            Set(TransitMode.LightRail, LineFareCheck.Validators);
            Set(TransitMode.RackRailway, LineFareCheck.Validators);
        }

        /// <summary>A mode's default check; modes without one (on-demand, freight…) are checked on board at every door.</summary>
        public LineFareCheck Default(TransitMode mode)
        {
            int i = (int)mode;
            LineFareCheck c = i >= 0 && i < m_Defaults.Length ? m_Defaults[i] : LineFareCheck.Legacy;
            return c.IsSet ? c : LineFareCheck.AllDoors;
        }

        public void Set(TransitMode mode, LineFareCheck check)
        {
            int i = (int)mode;
            if (i >= 0 && i < m_Defaults.Length) m_Defaults[i] = check;
        }

        /// <summary>The check a ruleset word names (<see cref="Words"/>); <see cref="LineFareCheck.Legacy"/> for another word.</summary>
        public static LineFareCheck CheckOfWord(string word) => word switch
        {
            "gates" => LineFareCheck.Gates,
            "validators" => LineFareCheck.Validators,
            "on_board_front" => LineFareCheck.FrontDoor,
            "on_board_all" => LineFareCheck.AllDoors,
            _ => LineFareCheck.Legacy,
        };

        /// <summary>The ruleset word of a check.</summary>
        public static string WordOf(in LineFareCheck check) =>
            check.Mode == StationFare.Gates ? "gates" : check.Mode == StationFare.Validators ? "validators"
            : check.Boarding == FareBoarding.FrontDoor ? "on_board_front" : "on_board_all";

        public FareCheckRules Clone()
        {
            var c = (FareCheckRules)MemberwiseClone();
            c.m_Defaults = (LineFareCheck[])m_Defaults.Clone();
            return c;
        }
    }
}
