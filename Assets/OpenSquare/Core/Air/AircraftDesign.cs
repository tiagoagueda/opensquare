using System;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What an airport built from parts needs to know of an aircraft (issue
    /// #1415, decision AN1; docs/AVIATION.md "Aircraft data"): its code letter,
    /// main gear, tail, approach speed, wake, size for the fire category, doors,
    /// holds and fuel. From the asset's <c>[vehicle_aircraft]</c> table
    /// (<see cref="AircraftSpec"/>) where it gives a key, else derived from the
    /// model's size, its seats and its speeds, so a mod that gives none still
    /// works. Plain values, the same on every machine.
    /// </summary>
    public sealed class AircraftDesign
    {
        public CodeLetter Letter;

        /// <summary>Wingspan and overall length, metres.</summary>
        public double SpanM, LengthM;

        public double OmgwsM, TailHeightM, FuselageWidthM;

        /// <summary>Speed over the threshold, knots.</summary>
        public double ApproachKt;

        public WakeCategory Wake;

        /// <summary>Seats, and the passenger doors used to deplane and board (a bridge serves one each).</summary>
        public int Seats, Doors;

        /// <summary>Cargo holds served by loaders.</summary>
        public int Holds;

        public double CargoTonnes;
        public bool Freighter;

        /// <summary>Fuel burnt over a typical sector, litres a km, and the most it takes on a minute, litres.</summary>
        public double FuelLitresPerKm, RefuelLitresPerMinute;

        /// <summary>Take-off field length at its maximum weight, at sea level on a standard day, metres.</summary>
        public double FieldLengthM;

        /// <summary>Whether it burns avgas (a piston aircraft) rather than jet fuel.</summary>
        public bool Avgas;

        /// <summary>The rescue and fire-fighting category it needs (Annex 14 Table 9-1).</summary>
        public int FireCategory => AerodromeCode.FireCategory(LengthM, FuselageWidthM);

        /// <summary>The main-gear band (<see cref="AerodromeCode.OmgwsBand"/>).</summary>
        public int OmgwsBand => AerodromeCode.OmgwsBand(OmgwsM);

        /// <summary>The ICAO code, as "4C": the number from its field length, the letter from its span.</summary>
        public string Code => AerodromeCode.NumberOfLength(FieldLengthM).ToString(System.Globalization.CultureInfo.InvariantCulture) + Letter;

        /// <summary>The crosswind it takes, knots (from its field length, <see cref="AerodromeCode.CrosswindLimitKt"/>).</summary>
        public double CrosswindLimitKt(AerodromeRules rules = null) => AerodromeCode.CrosswindLimitKt(FieldLengthM, rules);

        /// <summary>
        /// Fills in what the data leaves out (all [E]):
        /// the letter from the span; the main gear from the letter's typical;
        /// the tail at 0.3 × the length; the fuselage 1 m and 7.5 % of the length
        /// (1.2 to 7.2 m); the wake from the letter; doors 1 up to 100 seats, 2 up
        /// to 250, else 4; holds 1 up to 100 seats, 2 up to 250, else 3; fuel
        /// 0.024 L a seat-km and 0.6 L a km (a freighter 0.09 L a tonne-km and
        /// 1 L a km); refuelling 1 250 L a minute up to C, 2 500 for D, 4 000 for
        /// E, 5 000 for F. Checks: an ATR 72 comes out 3C, wake M, category 5; an
        /// A320 4C, M, 6; a 777-300ER 4E, H, 9.
        /// </summary>
        public static AircraftDesign Derive(double spanM, double lengthM, int seats, double cargoTonnes, double approachKt, double fieldLengthM,
            int doors, AircraftSpec spec)
        {
            var d = new AircraftDesign
            {
                SpanM = spanM > 0 ? spanM : 34,
                LengthM = spec != null && spec.LengthM > 0 ? spec.LengthM : lengthM > 0 ? lengthM : 38,
                Seats = Math.Max(0, seats),
                CargoTonnes = Math.Max(0, cargoTonnes),
            };
            d.Letter = spec != null && AerodromeCode.TryParseLetter(spec.CodeLetter, out CodeLetter given) ? given : AerodromeCode.LetterOfSpan(d.SpanM);
            d.OmgwsM = spec != null && spec.OmgwsM > 0 ? spec.OmgwsM : AerodromeCode.DefaultOmgws(d.Letter);
            d.TailHeightM = spec != null && spec.TailHeightM > 0 ? spec.TailHeightM : Math.Round(d.LengthM * 0.3, 1);
            d.FuselageWidthM = spec != null && spec.FuselageWidthM > 0 ? spec.FuselageWidthM : Math.Max(1.2, Math.Min(7.2, Math.Round(1.0 + d.LengthM * 0.075, 2)));
            d.ApproachKt = spec != null && spec.ApproachKt > 0 ? spec.ApproachKt : approachKt > 0 ? approachKt : 130;
            d.Wake = spec != null && AerodromeCode.TryParseWake(spec.Wake, out WakeCategory w) ? w : AerodromeCode.DefaultWake(d.Letter, d.SpanM);
            d.Freighter = spec?.Freighter ?? false;
            if (!d.Freighter && d.Seats == 0 && d.CargoTonnes > 0) d.Freighter = true;
            int size = d.Seats > 0 ? d.Seats : (int)Math.Round(d.CargoTonnes * 3);
            d.Doors = spec != null && spec.BoardingDoors > 0 ? spec.BoardingDoors : doors > 0 ? doors : size <= 100 ? 1 : size <= 250 ? 2 : 4;
            d.Holds = spec != null && spec.Holds > 0 ? spec.Holds : size <= 100 ? 1 : size <= 250 ? 2 : 3;
            d.FuelLitresPerKm = spec != null && spec.FuelLitresPerKm > 0 ? spec.FuelLitresPerKm
                : d.Freighter ? Math.Round(0.09 * d.CargoTonnes + 1.0, 2) : Math.Round(0.024 * d.Seats + 0.6, 2);
            d.RefuelLitresPerMinute = spec != null && spec.RefuelLitresPerMinute > 0 ? spec.RefuelLitresPerMinute
                : d.Letter <= CodeLetter.C ? 1_250 : d.Letter == CodeLetter.D ? 2_500 : d.Letter == CodeLetter.E ? 4_000 : 5_000;
            d.FieldLengthM = spec != null && spec.FieldLengthM > 0 ? spec.FieldLengthM : fieldLengthM > 0 ? fieldLengthM : 1_800;
            return d;
        }

        /// <summary>The design of an airport planning class (<see cref="AircraftCategory"/>, core.transport's aircraft.toml), with no asset data.</summary>
        public static AircraftDesign Of(AircraftCategory c) =>
            c == null ? null : Derive(c.SpanM, c.LengthM, c.Seats, c.CargoTonnes, c.ApproachKmh / 1.852, c.TakeOffRunM, c.Doors, c.Spec);

        /// <summary>The design of a flying plane's type (<see cref="AircraftType"/>), from its asset's data.</summary>
        public static AircraftDesign Of(AircraftType t) =>
            t == null ? null : Derive(t.Wingspan, t.Length, t.Seats, t.CargoTonnes, t.ApproachSpeed * 3600 / 1852, t.FieldLengthM, t.Doors, t.Spec);
    }
}
