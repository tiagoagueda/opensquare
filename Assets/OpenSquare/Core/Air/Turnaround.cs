using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>The ground vehicle pools of an airport (issue #1417 version 1, decision AS6): counted, drawn only. Part of the save format (by value).</summary>
    public enum GroundPool : byte
    {
        Tug = 0,
        BaggageTrain = 1,
        HoldLoader = 2,
        BeltLoader = 3,
        Catering = 4,
        Bus = 5,
        Stairs = 6,

        /// <summary>Hydrant dispensers (the refuellers are the bowser bays' own).</summary>
        FuelDispenser = 7,

        /// <summary>Cabin service: a cleaning van with the toilet and water trucks (drawn only, decision AG1).</summary>
        Cleaning = 8,

        // The follow-up's agents that hold up no task of the graph (issue #1417): counted, priced and drawn.
        Ambulift = 9,
        DeIcer = 10,
        FollowMe = 11,
    }

    /// <summary>The steps of a turnaround (decision AC12), in the order they are listed.</summary>
    public enum TurnTask : byte
    {
        Deplane,
        Unload,
        Fuel,
        Cater,
        Clean,
        Load,
        Board,
        Close,
    }

    /// <summary>One step of a worked-out turnaround: when it starts and ends, minutes after the plane stops, and how long of that it waited for a vehicle.</summary>
    public readonly struct TurnStep
    {
        public readonly TurnTask Task;
        public readonly double Start, End, Waited;

        public TurnStep(TurnTask task, double start, double end, double waited)
        {
            Task = task;
            Start = start;
            End = end;
            Waited = waited;
        }

        public double Minutes => End - Start;
    }

    /// <summary>How a stand is fuelled (decision AF5).</summary>
    public enum FuelSupply : byte
    {
        /// <summary>A hydrant pit at the stand, and a dispenser: about 4 000 L a minute.</summary>
        Hydrant,

        /// <summary>A refueller from the airport's bowser bay: 2 500 L a minute, 40 m³ a trip.</summary>
        Bowser,

        /// <summary>Neither: a road tanker from outside the airport, 1 000 L a minute and a wait for it [E].</summary>
        Outside,
    }

    /// <summary>
    /// A turnaround as a task graph (issue #1417 version 1, decision AC12;
    /// docs/AVIATION.md "Turnaround"): deplane, unload, fuel, cater, clean, load,
    /// board and close; off-block is when the last ends (the critical path). The
    /// rates are the Airbus planning manuals' (handling research): deplaning 20
    /// passengers a minute a door (25 for twin-aisles), boarding 12 (15), bridges
    /// on 2 (3) minutes, catering trolleys 0.9 (1.5) minutes each, containers 1.5
    /// minutes each way. Fuelling overlaps the passengers when the region allows
    /// it (AG2); otherwise it waits for deplaning and boarding waits for it. The
    /// vehicles are only counted (AS6): a task whose pool's vehicles are all busy
    /// with other turns waits, never fails. Checks: an ATR 72 turns in about 25
    /// minutes, an A320 at a contact stand in about 40 (full service, one bridge),
    /// an A350 in 65 to 70. Pure arithmetic, the same on every machine.
    /// </summary>
    public static class Turnaround
    {
        /// <summary>Seats filled (as the capacity reckons), percent.</summary>
        public const int LoadFactorPct = Airports.LoadFactorPct;

        /// <summary>Seats up to which a plane's holds take loose bags by belt loader rather than containers by hold loader (a regional turboprop's).</summary>
        public const int SmallSeats = 100;

        /// <summary>A task whose pool has no vehicle at all waits this long for one from elsewhere, minutes [E].</summary>
        public const double NoVehicleWaitMin = 15;

        /// <summary>What the turn of an aircraft at a stand comes to.</summary>
        public sealed class Plan
        {
            public readonly List<TurnStep> Steps = new List<TurnStep>();

            /// <summary>Minutes from on-block to off-block (the critical path), de-icing at the stand included.</summary>
            public double Minutes;

            /// <summary>Minutes held for de-icing at the stand (no pad, frost days).</summary>
            public double DeIcingMinutes;

            /// <summary>Litres of fuel taken on.</summary>
            public double FuelLitres;

            public TurnStep Step(TurnTask task)
            {
                foreach (TurnStep s in Steps)
                {
                    if (s.Task == task) return s;
                }

                return default;
            }
        }

        /// <summary>The goods of a freighter's turn (issue #1421): the tonnes that come off and go on, and what the sheds pass over their front in an hour (0: no shed holds it back), and the other freighters at their stands now, which share it.</summary>
        public struct FreightWork
        {
            public double InT, OutT, ShedTPerHour;
            public int Others;
        }

        /// <summary>
        /// Minutes a freighter's goods take one way: with a full load both ways the turn is the
        /// rules' (<see cref="AirCargoRules.FreighterTurnMinNarrow"/>, <see cref="AirCargoRules.FreighterTurnMinWide"/>),
        /// with less its share of it, and never faster than the sheds take or give the goods, shared by the freighters at work.
        /// </summary>
        static double FreightMinutes(double tonnes, AircraftDesign d, in FreightWork work, double equipment, AerodromeRules r)
        {
            if (!(tonnes > 0)) return 0;
            double full = AirportCargo.HoldKg(d, r) / 1_000.0, turn = d.Letter >= CodeLetter.D ? r.Cargo.FreighterTurnMinWide : r.Cargo.FreighterTurnMinNarrow;
            double minutes = Math.Max(0, turn - equipment) * 0.5 * (full > 0 ? Math.Min(1, tonnes / full) : 1);
            return work.ShedTPerHour > 0 ? Math.Max(minutes, tonnes / work.ShedTPerHour * 60 * (Math.Max(0, work.Others) + 1)) : minutes;
        }

        /// <summary>What the turn's place gives: the stand, how it is fuelled, the vehicles, and the others turning round there now.</summary>
        public struct Setting
        {
            /// <summary>How its passengers board (<see cref="AirportTerminals.BoardsAs"/>: a contact stand whose bridges reach no gate as a remote one).</summary>
            public StandKind Stand;

            /// <summary>The plane stands nose-in whichever way its passengers board (<see cref="GroundVehicles.NoseIn"/>), so a tug pushes it back (issue #1455). A setting without it goes by <see cref="Stand"/>.</summary>
            public bool NoseIn;

            public int Bridges;
            public FuelSupply Fuel;

            /// <summary>Vehicles in each pool (by <see cref="GroundPool"/>); null: enough of every kind.</summary>
            public int[] Pools;

            /// <summary>Refuellers at the airport's bowser bays.</summary>
            public int Refuellers;

            /// <summary>Other planes turning round at the airport now.</summary>
            public int Busy;

            /// <summary>The year's frost days (decision AR5) and whether the airport has a de-icing pad.</summary>
            public double FrostDays;
            public bool DeIcingPad;

            /// <summary>A freighter's goods, when they are known (issue #1421); null: its whole load both ways, by the loaders alone.</summary>
            public FreightWork? Freight;
        }

        /// <summary>The sector a flight of this design flies, km (the rules' short, medium or long sector by its size).</summary>
        public static double SectorKm(AircraftDesign d, AerodromeRules rules)
        {
            if (d.Letter >= CodeLetter.D) return rules.SectorLongKm;
            return d.Seats > 0 && d.Seats <= 100 ? rules.SectorShortKm : rules.SectorMediumKm;
        }

        /// <summary>Litres a departure takes on: its burn over its sector, half again for reserves and the way back, and 300 L to taxi [E: the cargo-fuel research's 0.035 L a seat-km is the same order].</summary>
        public static double FuelUplift(AircraftDesign d, AerodromeRules rules) => d.FuelLitresPerKm * SectorKm(d, rules) * 1.5 + 300;

        /// <summary>Works out the turn of <paramref name="d"/> in <paramref name="setting"/> under <paramref name="rules"/> (null: the rules in force).</summary>
        public static Plan Work(AircraftDesign d, in Setting setting, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            var plan = new Plan();
            if (d == null) return plan;
            bool wide = d.Letter >= CodeLetter.D;
            double pax = d.Seats * LoadFactorPct / 100.0;
            int[] pools = setting.Pools;
            int busy = Math.Max(0, setting.Busy);
            Setting s = setting;

            // The wait for a vehicle of a pool, for a task of so many minutes: none while a vehicle is free;
            // else half a task for each round of turns ahead of it (the others are part way through).
            double Wait(GroundPool pool, double minutes, int need = 1)
            {
                if (pools == null) return 0;
                int have = (int)pool < pools.Length ? pools[(int)pool] : 0;
                if (pool == GroundPool.FuelDispenser && s.Fuel == FuelSupply.Bowser) have = s.Refuellers;
                if (have <= 0) return NoVehicleWaitMin;
                int rounds = Math.Max(0, ((busy + 1) * need - 1) / have);
                return rounds * minutes * 0.5;
            }

            // Doors and how passengers reach them.
            bool contact = s.Stand == StandKind.Contact || s.Stand == StandKind.Mars;
            int doors = contact ? Math.Max(1, Math.Min(Math.Max(1, s.Bridges), d.Doors)) : Math.Min(2, Math.Max(1, d.Doors));
            if (!contact && pools != null && (int)GroundPool.Stairs < pools.Length && pools[(int)GroundPool.Stairs] <= 0) doors = 1; // the aircraft's own airstair
            double equipIn = wide ? 3 : 2, equipOut = wide ? 3 : 1.5;
            double outRate = wide ? 25 : contact ? 20 : 18, inRate = wide ? 15 : 12, lastPax = wide ? 4 : 2;
            double bus = s.Stand == StandKind.Remote ? 6 : 0;   // loading the bus and the drive to the terminal [E]

            // Deplane, then clean.
            double deplaneMin = pax > 0 ? pax / (doors * outRate) + bus : 0;
            double deplaneWait = contact || (d.Freighter && s.Freight.HasValue) ? 0 : Wait(s.Stand == StandKind.Remote ? GroundPool.Bus : GroundPool.Stairs, deplaneMin, s.Stand == StandKind.Remote ? Math.Max(1, (int)Math.Ceiling(pax / 110)) : 1);
            double deplaneStart = equipIn + deplaneWait, deplaneEnd = deplaneStart + deplaneMin;
            plan.Steps.Add(new TurnStep(TurnTask.Deplane, deplaneStart, deplaneEnd, deplaneWait));

            double cleanMin = d.Seats > 0 ? Math.Max(4, d.Seats * 0.065) : 0;
            double cleanWait = cleanMin > 0 ? Wait(GroundPool.Cleaning, cleanMin) : 0;
            double cleanStart = deplaneEnd + cleanWait, cleanEnd = cleanStart + cleanMin;
            plan.Steps.Add(new TurnStep(TurnTask.Clean, cleanStart, cleanEnd, cleanWait));

            // Catering after deplaning: one truck at two doors for a single-aisle, three at once for a twin-aisle (the busiest door sets the pace).
            double trolleys = d.Seats * (wide ? 0.13 : 0.061);
            double caterMin = d.Seats > 0 ? (wide ? 5 + trolleys * 1.5 * 0.56 + 3 : 2 + trolleys * 0.9 + 2) : 0;
            double caterWait = caterMin > 0 ? Wait(GroundPool.Catering, caterMin, wide ? 3 : 1) : 0;
            double caterStart = deplaneEnd + caterWait, caterEnd = caterStart + caterMin;
            plan.Steps.Add(new TurnStep(TurnTask.Cater, caterStart, caterEnd, caterWait));

            // The holds: unload from the start, load after; containers (pallets on a freighter) 1.5 minutes each way, a loader at each hold.
            double units = d.Freighter ? d.CargoTonnes / 4 : d.Seats * 0.04;
            double each = d.Freighter ? 2.6 : 1.5;
            int holds = Math.Max(1, d.Holds);
            double holdMin = 2 + units * each / holds;
            // Containers need a hold loader at each hold; a small plane's loose bags go up a belt loader.
            bool containers = d.Freighter || d.Seats > SmallSeats;
            double unloadWait = (containers ? Wait(GroundPool.HoldLoader, holdMin, holds) : Wait(GroundPool.BeltLoader, holdMin)) + Wait(GroundPool.BaggageTrain, holdMin);
            double unloadMin = holdMin, loadMin = holdMin;
            if (d.Freighter && s.Freight.HasValue)
            {
                FreightWork goods = s.Freight.Value;
                unloadMin = FreightMinutes(goods.InT, d, goods, equipIn + equipOut, r);
                loadMin = FreightMinutes(goods.OutT, d, goods, equipIn + equipOut, r);
            }

            double unloadStart = equipIn + unloadWait, unloadEnd = unloadStart + unloadMin;
            plan.Steps.Add(new TurnStep(TurnTask.Unload, unloadStart, unloadEnd, unloadWait));
            double loadStart = unloadEnd, loadEnd = loadStart + loadMin;
            plan.Steps.Add(new TurnStep(TurnTask.Load, loadStart, loadEnd, 0));

            // Fuel: from the hydrant, a refueller or a tanker from outside; with passengers on board only where the region allows (AG2).
            double litres = FuelUplift(d, r);
            plan.FuelLitres = litres;
            double supply = s.Fuel == FuelSupply.Hydrant ? 4_000 : s.Fuel == FuelSupply.Bowser ? 2_500 : 1_000;
            double flow = Math.Max(100, Math.Min(supply, d.RefuelLitresPerMinute));
            double connect = wide ? 16 : 2.5;
            double trips = s.Fuel == FuelSupply.Bowser ? Math.Max(0, Math.Ceiling(litres / 40_000) - 1) * 20 : 0;
            double fuelMin = litres / flow + connect + trips + (s.Fuel == FuelSupply.Outside ? 10 : 0);
            double fuelWait = s.Fuel == FuelSupply.Outside ? 0 : Wait(GroundPool.FuelDispenser, fuelMin);
            double fuelStart = (r.FuelWithPassengers ? equipIn : deplaneEnd) + fuelWait, fuelEnd = fuelStart + fuelMin;
            plan.Steps.Add(new TurnStep(TurnTask.Fuel, fuelStart, fuelEnd, fuelWait));

            // Board once cleaned and catered (and fuelled, where fuel may not overlap the passengers), then close.
            double boardReady = Math.Max(cleanEnd, caterEnd);
            if (!r.FuelWithPassengers) boardReady = Math.Max(boardReady, fuelEnd);
            double boardMin = pax > 0 ? pax / (doors * inRate) + lastPax + bus : 0;
            double boardEnd = boardReady + boardMin;
            plan.Steps.Add(new TurnStep(TurnTask.Board, boardReady, boardEnd, 0));

            double closeReady = Math.Max(Math.Max(boardEnd, loadEnd), fuelEnd);
            double closeMin = equipOut;
            // A tug pushes back from a nose-in stand (contact, MARS), also from one that boards by bus (issue #1455); walk-out and remote stands are power-in, power-out.
            double tugWait = contact || s.NoseIn ? Wait(GroundPool.Tug, 5) : 0;
            double closeEnd = closeReady + closeMin + tugWait;
            plan.Steps.Add(new TurnStep(TurnTask.Close, closeReady, closeEnd, tugWait));

            plan.DeIcingMinutes = RunwayPerformance.DeIcingDelayMinutes(s.FrostDays, s.DeIcingPad, r);
            plan.Minutes = closeEnd + plan.DeIcingMinutes;
            plan.Steps.Sort((a, b) => a.Task.CompareTo(b.Task));
            return plan;
        }
    }
}
