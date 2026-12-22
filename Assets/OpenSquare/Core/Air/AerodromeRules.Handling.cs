using System;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The ruleset's <c>aerodrome_rules.handling</c> table (issue #1417 follow-up;
    /// docs/AVIATION.md "Ground handling"): apron roads, ground vehicle yards,
    /// handlers and their fees. The ruleset hands its fields over as
    /// <c>handling.&lt;field&gt;</c>, and a region may override any of them in its
    /// own <c>handling</c> table. Values marked [E] are the handling research's
    /// estimates.
    /// </summary>
    public sealed partial class AerodromeRules
    {
        // ---------------------------------------------------------------- apron roads (decision AG3)

        /// <summary>Whether a stand without an apron road at its head or tail does not open (decision AG3: required).</summary>
        public bool HandlingRoadRequired = true;

        /// <summary>The smallest letter whose stands need an apron road: airliner stands; a light aircraft's apron is served across the apron itself [E].</summary>
        public CodeLetter HandlingRoadLetter = CodeLetter.C;

        /// <summary>How far the stand's head (its staging strip) or tail may be from an apron road's centre line, metres [E].</summary>
        public double HandlingRoadReachM = 30;

        /// <summary>The ground vehicles' speed on apron roads and, within the stand, km/h (handling research: 25, and 10 near aircraft).</summary>
        public double HandlingRoadSpeedKmh = 25, HandlingStandSpeedKmh = 10;

        // ---------------------------------------------------------------- yards (decision AG4)

        /// <summary>Stands a ground vehicle yard serves unless it says otherwise ("road serves N": about 60 × 40 m for 10 stands [E]).</summary>
        public int HandlingYardStands = 10;

        /// <summary>How far a yard's gate may be from an apron road, metres [E].</summary>
        public double HandlingYardReachM = 40;

        /// <summary>Electric vehicles a charging bay keeps going (1 charger per 2–3 e-tractors overnight [E]).</summary>
        public double HandlingVehiclesPerCharger = 2.5;

        /// <summary>Diesel for the ground vehicles, cents a litre, and how far a vehicle drives a year, km [E].</summary>
        public long HandlingDieselCentsPerLitre = 150;

        public double HandlingKmPerVehicleYear = 6_000;

        /// <summary>A yard's fleet's yearly upkeep, basis points of its price [E].</summary>
        public int HandlingFleetUpkeepBp = 800;

        // ---------------------------------------------------------------- handlers (decision AC7)

        /// <summary>The handling fee for a turn, cents a seat, and how much more a twin-aisle's costs (narrow-body €600–1 500, wide-body 2–4 times [E]).</summary>
        public long HandlingFeeCentsPerSeat = 550;

        public double HandlingWideBodyFactor = 1.5;

        /// <summary>What a licensed private handler pays the airport, basis points of its fees [E].</summary>
        public int HandlingLicenceFeeBp = 1_000;

        /// <summary>
        /// Handlers an airport should have above <see cref="HandlingMinHandlersPassengers"/>
        /// a year (0: no rule). EU Directive 96/67 asks for at least two in its
        /// restricted categories above 2 M passengers: the default ruleset's EU
        /// region sets 2. Below it the checks warn; they never refuse.
        /// </summary>
        public int HandlingMinHandlers;

        public long HandlingMinHandlersPassengers = 2_000_000;

        /// <summary>The field names of the handling table, as the ruleset gives them (<c>handling.</c> and the name; docs/AVIATION.md lists them).</summary>
        public static readonly string[] HandlingKeys =
        {
            "handling.road_required", "handling.road_letter", "handling.road_reach_m", "handling.road_speed_kmh", "handling.stand_speed_kmh",
            "handling.yard_stands", "handling.yard_reach_m", "handling.vehicles_per_charger", "handling.diesel_cents_per_litre",
            "handling.km_per_vehicle_year", "handling.fleet_upkeep_bp", "handling.fee_cents_per_seat", "handling.wide_body_factor",
            "handling.licence_fee_bp", "handling.min_handlers", "handling.min_handlers_passengers",
        };

        /// <summary>Sets one handling field (<see cref="HandlingKeys"/>); false when the name is none of them.</summary>
        bool ApplyHandling(string key, string value)
        {
            switch (key)
            {
                case "handling.road_required": HandlingRoadRequired = Bool(key, value); return true;
                case "handling.road_letter":
                    if (!AerodromeCode.TryParseLetter((value ?? "").Trim(), out CodeLetter letter)) throw new FormatException($"aerodrome_rules: '{key}' must be a code letter, a to f");
                    HandlingRoadLetter = letter;
                    return true;
                case "handling.road_reach_m": HandlingRoadReachM = Num(key, value, 1, 500); return true;
                case "handling.road_speed_kmh": HandlingRoadSpeedKmh = Num(key, value, 1, 80); return true;
                case "handling.stand_speed_kmh": HandlingStandSpeedKmh = Num(key, value, 1, 80); return true;
                case "handling.yard_stands": HandlingYardStands = (int)Num(key, value, 1, 200); return true;
                case "handling.yard_reach_m": HandlingYardReachM = Num(key, value, 1, 500); return true;
                case "handling.vehicles_per_charger": HandlingVehiclesPerCharger = Num(key, value, 0.5, 20); return true;
                case "handling.diesel_cents_per_litre": HandlingDieselCentsPerLitre = (long)Num(key, value, 0, 100_000); return true;
                case "handling.km_per_vehicle_year": HandlingKmPerVehicleYear = Num(key, value, 0, 200_000); return true;
                case "handling.fleet_upkeep_bp": HandlingFleetUpkeepBp = (int)Num(key, value, 0, 10_000); return true;
                case "handling.fee_cents_per_seat": HandlingFeeCentsPerSeat = (long)Num(key, value, 0, 1_000_000); return true;
                case "handling.wide_body_factor": HandlingWideBodyFactor = Num(key, value, 0.1, 10); return true;
                case "handling.licence_fee_bp": HandlingLicenceFeeBp = (int)Num(key, value, 0, 10_000); return true;
                case "handling.min_handlers": HandlingMinHandlers = (int)Num(key, value, 0, 10); return true;
                case "handling.min_handlers_passengers": HandlingMinHandlersPassengers = (long)Num(key, value, 0, 1_000_000_000); return true;
                default: return false;
            }
        }
    }
}
