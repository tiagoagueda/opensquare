using System;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The terminals' rules (issue #1416): the ruleset's
    /// <c>aerodrome_rules.terminals</c> sub-table, overridden by a region as
    /// <c>regions.&lt;name&gt;.terminals</c> (docs/AVIATION.md "Terminals").
    /// The rates are the research's [E] game defaults (IATA ADRM 9th edition via
    /// the PANYNJ terminal planning guidelines); the money is 2024 euros [E].
    /// </summary>
    public sealed partial class AerodromeRules
    {
        /// <summary>Passengers an hour a check-in desk, a bag drop, a security lane and a passport desk handle [E: 1.5 min a check-in, 40 s a passport].</summary>
        public double CheckInPaxPerHour = 40, BagDropPaxPerHour = 75, SecurityPaxPerHour = 180, PassportPaxPerHour = 75;

        /// <summary>
        /// Reclaim [E]: minutes a belt is busy with one flight, and the passengers of
        /// a flight a narrow belt takes in that time. A belt delivers 60 / minutes ×
        /// that many an hour; a wide belt (letter D and up) twice it, and a narrow
        /// belt half it when the design flight is bigger than it takes.
        /// </summary>
        public double ReclaimMinutes = 25;
        public int ReclaimNarrowMaxPax = 200;

        /// <summary>Minutes a gate lounge takes to board one aircraft load, and a bus gate [E].</summary>
        public double GateCycleMin = 45, BusGateCycleMin = 30;

        /// <summary>Walking from the hall to a gate, metres: preferred at most, and past this a people mover is needed (research: 250–300 m, 500–600 m with moving walkways).</summary>
        public double WalkPreferredM = 300, WalkLimitM = 600;

        /// <summary>How far a passenger bridge reaches from a contact stand's head to its gate lounge, metres (research: 15–40 m terminal, ≤ 45 m airside).</summary>
        public double BridgeReachM = 45;

        /// <summary>The share of a terminal building's floor its processors may take (the rest is circulation, offices, plant) [E].</summary>
        public double UsableFloorShare = 0.6;

        /// <summary>
        /// Shops and food (decision AT3): what the airport earns from each departing
        /// passenger at full provision, cents, and the floor that is full provision,
        /// m² per million passengers a year [E: about 1 000 m² a million].
        /// </summary>
        public long RetailCentsPerPax = 600;
        public double RetailM2PerMillion = 1_000;

        /// <summary>Landside (decision AT4): kerb a thousand busy-hour passengers need, metres (ACRP Report 40 [E]: 100–150), and the passengers an hour a car park space serves, both ways [E: 2 000 spaces a million originating passengers].</summary>
        public double KerbMPerThousand = 120, CarParkPaxPerHourPerSpace = 0.4;

        /// <summary>The share of road passengers who park, percent, how many days they stay, and the fee a day, cents [E].</summary>
        public double ParkSharePct = 25, ParkStayDays = 2.5;
        public long ParkingCentsPerDay = 1_500;

        /// <summary>
        /// The share of passengers a station at the terminal takes off the roads,
        /// percent (the mode share follows from what serves it, decision AT4): a
        /// railway station, a metro (underground) station, bus or coach stops by
        /// the kerb, and at most all together [E; the research's targets: rail
        /// under the terminal 30–60 %, Oslo 72 %, Zurich 46 %, US hubs 5–15 %].
        /// </summary>
        public double RailSharePct = 40, MetroSharePct = 25, BusSharePct = 8, TransitShareMaxPct = 70;

        /// <summary>Of a thousand passengers who land, how many stay at the hotels on the airport's land where it has any (issue #1451) [E].</summary>
        public double HotelGuestPermille = 20;

        /// <summary>The terminals' sub-table field names, as the ruleset writes them (<c>terminals.</c> and the name), in a fixed order.</summary>
        public static readonly string[] TerminalKeys =
        {
            "terminals.check_in_pax_h", "terminals.bag_drop_pax_h", "terminals.security_pax_h", "terminals.passport_pax_h", "terminals.reclaim_min",
            "terminals.reclaim_narrow_max_pax", "terminals.gate_cycle_min", "terminals.bus_gate_cycle_min", "terminals.walk_preferred_m", "terminals.walk_limit_m",
            "terminals.bridge_reach_m", "terminals.usable_floor_share", "terminals.retail_cents_per_pax", "terminals.retail_m2_per_million",
            "terminals.kerb_m_per_thousand", "terminals.car_park_pax_h_per_space", "terminals.park_share_pct", "terminals.park_stay_days",
            "terminals.parking_cents_per_day", "terminals.rail_share_pct", "terminals.metro_share_pct", "terminals.bus_share_pct", "terminals.transit_share_max_pct",
            "terminals.hotel_guest_permille",
        };

        /// <summary>Sets one of the terminals' fields by its name; false for a name that is not one of them.</summary>
        bool ApplyTerminals(string key, string value)
        {
            switch (key)
            {
                case "terminals.check_in_pax_h": CheckInPaxPerHour = Num(key, value, 1, 1_000); return true;
                case "terminals.bag_drop_pax_h": BagDropPaxPerHour = Num(key, value, 1, 1_000); return true;
                case "terminals.security_pax_h": SecurityPaxPerHour = Num(key, value, 1, 2_000); return true;
                case "terminals.passport_pax_h": PassportPaxPerHour = Num(key, value, 1, 1_000); return true;
                case "terminals.reclaim_min": ReclaimMinutes = Num(key, value, 1, 240); return true;
                case "terminals.reclaim_narrow_max_pax": ReclaimNarrowMaxPax = (int)Num(key, value, 1, 2_000); return true;
                case "terminals.gate_cycle_min": GateCycleMin = Num(key, value, 1, 600); return true;
                case "terminals.bus_gate_cycle_min": BusGateCycleMin = Num(key, value, 1, 600); return true;
                case "terminals.walk_preferred_m": WalkPreferredM = Num(key, value, 10, 10_000); return true;
                case "terminals.walk_limit_m": WalkLimitM = Num(key, value, 10, 10_000); return true;
                case "terminals.bridge_reach_m": BridgeReachM = Num(key, value, 5, 200); return true;
                case "terminals.usable_floor_share": UsableFloorShare = Num(key, value, 0.1, 1); return true;
                case "terminals.retail_cents_per_pax": RetailCentsPerPax = (long)Num(key, value, 0, 1_000_000); return true;
                case "terminals.retail_m2_per_million": RetailM2PerMillion = Num(key, value, 1, 100_000); return true;
                case "terminals.kerb_m_per_thousand": KerbMPerThousand = Num(key, value, 1, 10_000); return true;
                case "terminals.car_park_pax_h_per_space": CarParkPaxPerHourPerSpace = Num(key, value, 0, 100); return true;
                case "terminals.park_share_pct": ParkSharePct = Num(key, value, 0, 100); return true;
                case "terminals.park_stay_days": ParkStayDays = Num(key, value, 0.1, 60); return true;
                case "terminals.parking_cents_per_day": ParkingCentsPerDay = (long)Num(key, value, 0, 1_000_000); return true;
                case "terminals.rail_share_pct": RailSharePct = Num(key, value, 0, 100); return true;
                case "terminals.metro_share_pct": MetroSharePct = Num(key, value, 0, 100); return true;
                case "terminals.bus_share_pct": BusSharePct = Num(key, value, 0, 100); return true;
                case "terminals.transit_share_max_pct": TransitShareMaxPct = Num(key, value, 0, 100); return true;
                case "terminals.hotel_guest_permille": HotelGuestPermille = Num(key, value, 0, 1_000); return true;
                default: return false;
            }
        }
    }
}
