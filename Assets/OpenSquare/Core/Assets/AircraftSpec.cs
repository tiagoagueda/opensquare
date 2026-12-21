using System;
using System.Collections.Generic;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// An aircraft's airport data (issue #1415, decision AN1; docs/AVIATION.md
    /// "Aircraft data"): the asset's optional <c>[aircraft]</c> table. Every key
    /// may be left out: the airports then derive it from the model's size and
    /// the vehicle's other keys (<see cref="OpenSquare.Core.Air.AircraftDesign"/>).
    /// <code>
    /// [aircraft]
    /// code_letter = "C"          # ICAO A to F, or the FAA group I to VI; left out, from the wingspan (the model's width)
    /// omgws_m = 8.95             # outer main gear wheel span, metres
    /// tail_height_m = 11.8
    /// approach_kt = 136          # speed over the threshold
    /// wake = "M"                 # L, M, H or J
    /// fuselage_width_m = 3.95
    /// holds = 2                  # cargo holds served by loaders
    /// fuel_l_per_km = 4.3        # fuel burnt over a typical sector, litres a km
    /// refuel_l_per_min = 1250    # the most it takes on through its couplings
    /// field_length_m = 2100      # take-off field length at its maximum weight, sea level, standard day
    /// freighter = false
    /// # helicopters (issue #1423)
    /// d_m = 0.0                  # overall length, rotors turning
    /// rd_m = 0.0                 # rotor diameter
    /// heli_class = 0             # performance class 1, 2 or 3 it can fly
    /// # seaplanes (issue #1424)
    /// tod50_water_m = 0.0        # take-off distance over water to 50 ft
    /// min_depth_m = 0.0
    /// amphibian = false
    /// </code>
    /// Plain data, no Unity.
    /// </summary>
    public sealed class AircraftSpec
    {
        public const string Table = "aircraft";

        /// <summary>The keys the table takes, in the order they are written.</summary>
        public static readonly string[] Keys =
        {
            "code_letter", "omgws_m", "tail_height_m", "approach_kt", "wake", "fuselage_width_m", "holds", "fuel_l_per_km", "refuel_l_per_min",
            "field_length_m", "freighter", "d_m", "rd_m", "heli_class", "tod50_water_m", "min_depth_m", "amphibian",
        };

        /// <summary>Empty when not given.</summary>
        public string CodeLetter = string.Empty, Wake = string.Empty;

        /// <summary>0 when not given.</summary>
        public double OmgwsM, TailHeightM, ApproachKt, FuselageWidthM, FuelLitresPerKm, RefuelLitresPerMinute, FieldLengthM;

        public int Holds;
        public bool Freighter;

        public double DM, RdM;
        public int HeliClass;

        public double Tod50WaterM, MinDepthM;
        public bool Amphibian;

        /// <summary>Reads an asset's <c>[aircraft]</c> table; null when it has none. Throws <see cref="ModException"/> when it is wrong.</summary>
        public static AircraftSpec Read(string id, Dictionary<string, object> asset)
        {
            if (asset == null || !asset.TryGetValue(Table, out object o)) return null;
            if (!(o is Dictionary<string, object> t)) throw new ModException($"{id}: [aircraft] must be a table");
            var s = new AircraftSpec();
            foreach (KeyValuePair<string, object> kv in t)
            {
                switch (kv.Key)
                {
                    case "code_letter":
                        s.CodeLetter = Str(id, kv);
                        if (!OpenSquare.Core.Air.AerodromeCode.TryParseLetter(s.CodeLetter, out _)) throw new ModException($"{id}: [aircraft] code_letter must be A to F or I to VI");
                        break;
                    case "wake":
                        s.Wake = Str(id, kv);
                        if (!OpenSquare.Core.Air.AerodromeCode.TryParseWake(s.Wake, out _)) throw new ModException($"{id}: [aircraft] wake must be L, M, H or J");
                        break;
                    case "omgws_m": s.OmgwsM = Num(id, kv, 0, 20); break;
                    case "tail_height_m": s.TailHeightM = Num(id, kv, 0, 40); break;
                    case "approach_kt": s.ApproachKt = Num(id, kv, 0, 250); break;
                    case "fuselage_width_m": s.FuselageWidthM = Num(id, kv, 0, 12); break;
                    case "holds": s.Holds = (int)Num(id, kv, 0, 8); break;
                    case "fuel_l_per_km": s.FuelLitresPerKm = Num(id, kv, 0, 100); break;
                    case "refuel_l_per_min": s.RefuelLitresPerMinute = Num(id, kv, 0, 20_000); break;
                    case "field_length_m": s.FieldLengthM = Num(id, kv, 0, 6_000); break;
                    case "freighter": s.Freighter = Flag(id, kv); break;
                    case "d_m": s.DM = Num(id, kv, 0, 60); break;
                    case "rd_m": s.RdM = Num(id, kv, 0, 60); break;
                    case "heli_class": s.HeliClass = (int)Num(id, kv, 0, 3); break;
                    case "tod50_water_m": s.Tod50WaterM = Num(id, kv, 0, 10_000); break;
                    case "min_depth_m": s.MinDepthM = Num(id, kv, 0, 50); break;
                    case "amphibian": s.Amphibian = Flag(id, kv); break;
                    default: throw new ModException($"{id}: [aircraft] has no key '{kv.Key}' ({string.Join(", ", Keys)})");
                }
            }

            return s;
        }

        static double Num(string id, KeyValuePair<string, object> kv, double min, double max)
        {
            double v = kv.Value switch
            {
                long l => l,
                double d => d,
                _ => throw new ModException($"{id}: [aircraft] {kv.Key} must be a number"),
            };
            if (v < min || v > max) throw new ModException($"{id}: [aircraft] {kv.Key} must be {min} to {max}");
            return v;
        }

        static string Str(string id, KeyValuePair<string, object> kv) =>
            kv.Value as string ?? throw new ModException($"{id}: [aircraft] {kv.Key} must be text");

        static bool Flag(string id, KeyValuePair<string, object> kv) =>
            kv.Value as bool? ?? throw new ModException($"{id}: [aircraft] {kv.Key} must be true or false");

        /// <summary>Writes the table back (the asset editor's <see cref="AssetDefinition.ToToml"/>): only the keys given.</summary>
        public void Write(TomlWriter w)
        {
            w.Table(Table);
            if (CodeLetter.Length > 0) w.Set("code_letter", CodeLetter);
            if (OmgwsM > 0) w.Set("omgws_m", OmgwsM);
            if (TailHeightM > 0) w.Set("tail_height_m", TailHeightM);
            if (ApproachKt > 0) w.Set("approach_kt", ApproachKt);
            if (Wake.Length > 0) w.Set("wake", Wake);
            if (FuselageWidthM > 0) w.Set("fuselage_width_m", FuselageWidthM);
            if (Holds > 0) w.Set("holds", Holds);
            if (FuelLitresPerKm > 0) w.Set("fuel_l_per_km", FuelLitresPerKm);
            if (RefuelLitresPerMinute > 0) w.Set("refuel_l_per_min", RefuelLitresPerMinute);
            if (FieldLengthM > 0) w.Set("field_length_m", FieldLengthM);
            if (Freighter) w.Set("freighter", true);
            if (DM > 0) w.Set("d_m", DM);
            if (RdM > 0) w.Set("rd_m", RdM);
            if (HeliClass > 0) w.Set("heli_class", HeliClass);
            if (Tod50WaterM > 0) w.Set("tod50_water_m", Tod50WaterM);
            if (MinDepthM > 0) w.Set("min_depth_m", MinDepthM);
            if (Amphibian) w.Set("amphibian", true);
        }
    }
}
