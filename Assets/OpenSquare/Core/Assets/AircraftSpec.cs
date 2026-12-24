using System;
using System.Collections.Generic;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// An aircraft's airport data (issue #1415, decision AN1; docs/AVIATION.md
    /// "Aircraft data", docs/ASSETS.md "Aircraft data"): the asset's
    /// <c>[vehicle_aircraft]</c> table, as the generators of #1425 write it. Every
    /// key may be left out: the airports then derive it from the model's size
    /// and the vehicle's other keys (<see cref="OpenSquare.Core.Air.AircraftDesign"/>).
    /// The wingspan is the model's <c>width_m</c>.
    /// <code>
    /// [vehicle_aircraft]
    /// code_letter = "C"          # ICAO A to F, or the FAA group I to VI
    /// omgws_m = 8.95             # outer main gear wheel span, metres
    /// omgws_band = 3             # its band, 1 to 4
    /// tail_height_m = 11.8
    /// approach_speed_kt = 136    # speed over the threshold
    /// wake_category = "M"        # L, M, H or J
    /// length_m = 37.57
    /// fuselage_width_m = 3.95
    /// boarding_doors = 2         # doors a stand serves
    /// holds = 2                  # cargo holds served by loaders
    /// fuel_l_per_km = 4.3        # litres a km over a typical sector
    /// # the airports' own, which the base assets leave out
    /// refuel_l_per_min = 1250    # the most it takes on through its couplings
    /// field_length_m = 2100      # take-off field length at its maximum weight, sea level, standard day
    /// freighter = false
    /// # helicopters (issue #1423)
    /// d_m = 13.7                 # overall length, rotors turning
    /// rd_m = 11.0                # rotor diameter
    /// ucw_m = 2.2                # undercarriage width
    /// perf_class_capable = true  # can fly performance class 1
    /// perf_class = 1
    /// rtod_m = 120.0             # rejected take-off distance
    /// # seaplanes (issue #1424)
    /// tod50_water_m = 490.0      # take-off distance over water to 50 ft
    /// min_depth_m = 1.2
    /// max_wave_m = 0.3
    /// max_current_kt = 6         # left out: the ruleset's limit (issue #1439)
    /// amphibian = false
    /// </code>
    /// Plain data, no Unity.
    /// </summary>
    public sealed class AircraftSpec
    {
        public const string Table = "vehicle_aircraft";

        /// <summary>The keys the table takes, in the order they are written.</summary>
        public static readonly string[] Keys =
        {
            "code_letter", "omgws_m", "omgws_band", "tail_height_m", "approach_speed_kt", "wake_category", "length_m", "fuselage_width_m",
            "boarding_doors", "holds", "fuel_l_per_km", "refuel_l_per_min", "field_length_m", "freighter",
            "d_m", "rd_m", "ucw_m", "perf_class_capable", "perf_class", "rtod_m",
            "tod50_water_m", "min_depth_m", "max_wave_m", "max_current_kt", "amphibian",
        };

        /// <summary>Empty when not given.</summary>
        public string CodeLetter = string.Empty, Wake = string.Empty;

        /// <summary>0 when not given.</summary>
        public double OmgwsM, TailHeightM, ApproachKt, LengthM, FuselageWidthM, FuelLitresPerKm, RefuelLitresPerMinute, FieldLengthM;

        public int OmgwsBand, BoardingDoors, Holds;
        public bool Freighter;

        public double DM, RdM, UcwM, RtodM;
        public bool PerfClassCapable;
        public int PerfClass;

        public double Tod50WaterM, MinDepthM, MaxWaveM, MaxCurrentKt;
        public bool Amphibian;

        /// <summary>Reads an asset's <c>[vehicle_aircraft]</c> table; null when it has none. Throws <see cref="ModException"/> when it is wrong.</summary>
        public static AircraftSpec Read(string id, Dictionary<string, object> asset)
        {
            if (asset == null || !asset.TryGetValue(Table, out object o)) return null;
            if (!(o is Dictionary<string, object> t)) throw new ModException($"{id}: [{Table}] must be a table");
            var s = new AircraftSpec();
            foreach (KeyValuePair<string, object> kv in t)
            {
                switch (kv.Key)
                {
                    case "code_letter":
                        s.CodeLetter = Str(id, kv);
                        if (!OpenSquare.Core.Air.AerodromeCode.TryParseLetter(s.CodeLetter, out _)) throw new ModException($"{id}: [{Table}] code_letter must be A to F or I to VI");
                        break;
                    case "wake_category":
                        s.Wake = Str(id, kv);
                        if (!OpenSquare.Core.Air.AerodromeCode.TryParseWake(s.Wake, out _)) throw new ModException($"{id}: [{Table}] wake_category must be L, M, H or J");
                        break;
                    case "omgws_m": s.OmgwsM = Num(id, kv, 0, 20); break;
                    case "omgws_band": s.OmgwsBand = (int)Num(id, kv, 1, 4); break;
                    case "tail_height_m": s.TailHeightM = Num(id, kv, 0, 40); break;
                    case "approach_speed_kt": s.ApproachKt = Num(id, kv, 0, 250); break;
                    case "length_m": s.LengthM = Num(id, kv, 0, 120); break;
                    case "fuselage_width_m": s.FuselageWidthM = Num(id, kv, 0, 40); break;
                    case "boarding_doors": s.BoardingDoors = (int)Num(id, kv, 0, 12); break;
                    case "holds": s.Holds = (int)Num(id, kv, 0, 8); break;
                    case "fuel_l_per_km": s.FuelLitresPerKm = Num(id, kv, 0, 100); break;
                    case "refuel_l_per_min": s.RefuelLitresPerMinute = Num(id, kv, 0, 20_000); break;
                    case "field_length_m": s.FieldLengthM = Num(id, kv, 0, 6_000); break;
                    case "freighter": s.Freighter = Flag(id, kv); break;
                    case "d_m": s.DM = Num(id, kv, 0, 60); break;
                    case "rd_m": s.RdM = Num(id, kv, 0, 60); break;
                    case "ucw_m": s.UcwM = Num(id, kv, 0, 20); break;
                    case "perf_class_capable": s.PerfClassCapable = Flag(id, kv); break;
                    case "perf_class": s.PerfClass = (int)Num(id, kv, 0, 3); break;
                    case "rtod_m": s.RtodM = Num(id, kv, 0, 5_000); break;
                    case "tod50_water_m": s.Tod50WaterM = Num(id, kv, 0, 10_000); break;
                    case "min_depth_m": s.MinDepthM = Num(id, kv, 0, 50); break;
                    case "max_wave_m": s.MaxWaveM = Num(id, kv, 0, 10); break;
                    case "max_current_kt": s.MaxCurrentKt = Num(id, kv, 0, 30); break;
                    case "amphibian": s.Amphibian = Flag(id, kv); break;
                    default: throw new ModException($"{id}: [{Table}] has no key '{kv.Key}' ({string.Join(", ", Keys)})");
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
                _ => throw new ModException($"{id}: [{Table}] {kv.Key} must be a number"),
            };
            if (v < min || v > max) throw new ModException($"{id}: [{Table}] {kv.Key} must be {min} to {max}");
            return v;
        }

        static string Str(string id, KeyValuePair<string, object> kv) =>
            kv.Value as string ?? throw new ModException($"{id}: [{Table}] {kv.Key} must be text");

        static bool Flag(string id, KeyValuePair<string, object> kv) =>
            kv.Value as bool? ?? throw new ModException($"{id}: [{Table}] {kv.Key} must be true or false");

        /// <summary>Writes the table back (the asset editor's <see cref="AssetDefinition.ToToml"/>): only the keys given.</summary>
        public void Write(TomlWriter w)
        {
            w.Table(Table);
            if (CodeLetter.Length > 0) w.Set("code_letter", CodeLetter);
            if (OmgwsM > 0) w.Set("omgws_m", OmgwsM);
            if (OmgwsBand > 0) w.Set("omgws_band", OmgwsBand);
            if (TailHeightM > 0) w.Set("tail_height_m", TailHeightM);
            if (ApproachKt > 0) w.Set("approach_speed_kt", ApproachKt);
            if (Wake.Length > 0) w.Set("wake_category", Wake);
            if (LengthM > 0) w.Set("length_m", LengthM);
            if (FuselageWidthM > 0) w.Set("fuselage_width_m", FuselageWidthM);
            if (BoardingDoors > 0) w.Set("boarding_doors", BoardingDoors);
            if (Holds > 0) w.Set("holds", Holds);
            if (FuelLitresPerKm > 0) w.Set("fuel_l_per_km", FuelLitresPerKm);
            if (RefuelLitresPerMinute > 0) w.Set("refuel_l_per_min", RefuelLitresPerMinute);
            if (FieldLengthM > 0) w.Set("field_length_m", FieldLengthM);
            if (Freighter) w.Set("freighter", true);
            if (DM > 0) w.Set("d_m", DM);
            if (RdM > 0) w.Set("rd_m", RdM);
            if (UcwM > 0) w.Set("ucw_m", UcwM);
            if (PerfClassCapable) w.Set("perf_class_capable", true);
            if (PerfClass > 0) w.Set("perf_class", PerfClass);
            if (RtodM > 0) w.Set("rtod_m", RtodM);
            if (Tod50WaterM > 0) w.Set("tod50_water_m", Tod50WaterM);
            if (MinDepthM > 0) w.Set("min_depth_m", MinDepthM);
            if (MaxWaveM > 0) w.Set("max_wave_m", MaxWaveM);
            if (MaxCurrentKt > 0) w.Set("max_current_kt", MaxCurrentKt);
            if (Amphibian) w.Set("amphibian", true);
        }
    }
}
