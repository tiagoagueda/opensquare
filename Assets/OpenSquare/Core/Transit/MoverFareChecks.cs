using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Fare checks on monorail, ferry, cable car and funicular lines (#1554): the same three modes as bus and rail lines
    /// (<see cref="LineFareCheck"/>), their defaults in the region's <c>platforms.fares</c>. Their stations and piers bring
    /// their own gates or validators with them, so they count as fitted, but a monorail station the player put gates or
    /// validators in goes by those (checked: monorail stations have no staff of their own yet, #1540). On board, "past the driver" is past the crew: cabins and
    /// driverless trains have none. Unity-free.
    /// </summary>
    public static class MoverFareChecks
    {
        /// <summary>The modes whose lines take these checks.</summary>
        public static bool Has(TransitMode mode) =>
            mode == TransitMode.Monorail || mode == TransitMode.Ferry || mode == TransitMode.CableCar || mode == TransitMode.Funicular;

        /// <summary>Doorways a vehicle needs a validator at to be checked "at every door": two a monorail car, a ferry's two gangways, a cabin's door, a funicular car's two.</summary>
        public static int Doors(TransitMode mode, int cars = 1) =>
            mode == TransitMode.Monorail ? 2 * Math.Max(1, cars) : mode == TransitMode.CableCar ? 1 : 2;

        /// <summary>Why a line cannot take a check (English, marked), or null: without a crew on board nobody checks at the door.</summary>
        public static string Refusal(in LineFareCheck check, bool crewed)
        {
            if (!check.IsSet) return FareChecks.NotAMode;
            return !crewed && check.Equals(LineFareCheck.FrontDoor) ? NoCrew : null;
        }

        /// <summary>
        /// A new line's check: its mode's in the region; at every door where that is past a crew it has not, and past the
        /// crew where it is gates but the line stops in the <paramref name="street"/> (a street funicular has no station).
        /// </summary>
        public static LineFareCheck Default(TransitMode mode, bool crewed, bool street = false, FareCheckRules rules = null)
        {
            LineFareCheck check = FareChecks.Default(mode, rules);
            if (street && check.Equals(LineFareCheck.Gates)) check = LineFareCheck.FrontDoor;
            return Refusal(check, crewed) != null ? LineFareCheck.AllDoors : check;
        }

        /// <summary>How the line is checked at one of its stations: by the gates or validators the player put there, else as fitted.</summary>
        public static FareCheckAt At(in LineFareCheck check, in StopFareEquipment station) =>
            FareChecks.At(check, station.Gates || station.Validators ? station : StopFareEquipment.Unknown.WithOverride(station.Override));

        /// <summary>The line's evasion, basis points: the mean over its stations; with none given, all fitted. 0 for a line of an older save.</summary>
        public static int EvasionBp(LineFareCheck check, IReadOnlyList<StopFareEquipment> stations = null, FareCheckRules rules = null)
        {
            if (!check.IsSet) return 0;
            var calls = new List<FareCheckAt>();
            if (stations != null)
            {
                foreach (StopFareEquipment s in stations) calls.Add(At(check, s));
            }

            if (calls.Count == 0) calls.Add(At(check, StopFareEquipment.Unknown));
            return FareChecks.LineEvasionBp(calls, rules);
        }

        /// <summary>What the validators on <paramref name="vehicles"/> vehicles cost a year, cents (<see cref="FareChecks.ValidatorYearlyCents"/>).</summary>
        public static long YearlyCents(in LineFareCheck check, TransitMode mode, int vehicles, int cars = 1, PriceFactors factors = null, StationPartCosts costs = null) =>
            Math.Max(0, vehicles) * FareChecks.ValidatorYearlyCents(check, Doors(mode, cars), factors, costs);

        public static readonly string NoCrew = Translations.Mark("These vehicles have no crew on board: check fares at every door.");
    }
}
