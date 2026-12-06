using System;
using System.Collections.Generic;
using OpenSquare.Core.Sky;

namespace OpenSquare.Core.Utilities
{
    /// <summary>How well a wind serves a turbine, from the speed at its hub (the wind lens's legend and colours).</summary>
    public enum WindClass : byte
    {
        /// <summary>Under the cut-in speed: the rotor does not turn.</summary>
        Idle,
        /// <summary>Turning, under half power.</summary>
        Light,
        /// <summary>Half power or more, short of full.</summary>
        Good,
        /// <summary>Full power (rated speed up to the cut-out).</summary>
        Full,
        /// <summary>At or over the cut-out speed: stopped for safety.</summary>
        Stopped,
    }

    /// <summary>What a turbine would give where the cursor is, with the wakes it stands in and the ones it casts.</summary>
    public readonly struct WindSiteReading
    {
        /// <summary>Wind at its hub there, m/s, before any wake.</summary>
        public readonly float FreeSpeed;

        /// <summary>Share of that wind left after the turbines upwind, 0 to 1000.</summary>
        public readonly int WakePermille;

        /// <summary>Its own output, 0 (idle) to 1000 (rated), with the wake.</summary>
        public readonly int OutputPermille;

        /// <summary>Its own output in watts.</summary>
        public readonly long OutputWatts;

        /// <summary>What the turbines downwind lose to its wake, in watts.</summary>
        public readonly long TakenWatts;

        public WindSiteReading(float freeSpeed, int wakePermille, int outputPermille, long outputWatts, long takenWatts)
        {
            FreeSpeed = freeSpeed;
            WakePermille = wakePermille;
            OutputPermille = outputPermille;
            OutputWatts = outputWatts;
            TakenWatts = takenWatts;
        }

        /// <summary>The farm's gain from adding it: its output less what it takes from the others.</summary>
        public long NetWatts => OutputWatts - TakenWatts;
    }

    /// <summary>
    /// The maths of the wind lens (issue #836): the wind at a turbine's hub over the map, the typical wind of the
    /// climate, how well each speed serves a turbine, and what one more turbine would give and take. It builds on
    /// <see cref="WindFarms"/> so the lens and the turbines read the same figures. Plain C#.
    /// </summary>
    public static class WindMap
    {
        /// <summary>The lens's cells, metres.</summary>
        public const float CellMetres = 64f;

        /// <summary>Where the lens marks ground a turbine cannot take, as a cell value (below any wind).</summary>
        public const float Blocked = -1f;

        /// <summary>How far downwind a wake is drawn and counted, in rotor diameters.</summary>
        public const float WakeRotors = 10f;

        /// <summary>The year's typical wind: the climate's monthly means as one speed and the direction it mostly blows from.</summary>
        public static WeatherState Typical(Climate climate)
        {
            if (climate == null || climate.WindSpeed == null || climate.WindSpeed.Length == 0)
            {
                return WindFarms.StandInWind;
            }

            double sum = 0.0, vx = 0.0, vz = 0.0, days = 0.0;
            for (int m = 0; m < climate.WindSpeed.Length && m < Climate.DaysInMonth.Length; m++)
            {
                double speed = Math.Max(0f, float.IsNaN(climate.WindSpeed[m]) ? 0f : climate.WindSpeed[m]);
                double from = (climate.WindFrom != null && m < climate.WindFrom.Length && !float.IsNaN(climate.WindFrom[m]) ? climate.WindFrom[m] : 0f) * Math.PI / 180.0;
                double weight = Climate.DaysInMonth[m];
                sum += speed * weight;
                days += weight;
                vx += Math.Sin(from) * speed * weight;
                vz += Math.Cos(from) * speed * weight;
            }

            if (days <= 0.0)
            {
                return WindFarms.StandInWind;
            }

            double fromDegrees = Math.Abs(vx) + Math.Abs(vz) < 1e-9 ? 0.0 : Math.Atan2(vx, vz) * 180.0 / Math.PI;
            if (fromDegrees < 0.0)
            {
                fromDegrees += 360.0;
            }

            float mean = (float)(sum / days);
            return new WeatherState { WindSpeed = mean, WindGust = mean * 1.4f, WindFrom = (float)fromDegrees };
        }

        /// <summary>The turbine model the lens reads the wind for: the first onshore or offshore one in the catalogue; null if none.</summary>
        public static FacilityType Reference(bool sea)
        {
            List<FacilityType> models = WindFarms.ModelsFor(sea);
            return models.Count > 0 ? models[0] : null;
        }

        /// <summary>
        /// The lens's value for a place: the wind at the hub of a turbine of <paramref name="model"/> there, m/s
        /// (<see cref="WindFarms.HubSpeed"/>), with <paramref name="reliefMetres"/> the ground's height over its surroundings
        /// (<see cref="WindFarms.Relief"/>; ignored at sea).
        /// </summary>
        public static float SpeedAt(in WeatherState w, FacilityType model, float reliefMetres) => WindFarms.HubSpeed(w, model, reliefMetres);

        /// <summary>
        /// The cell value for the lens: <see cref="Blocked"/> where an offshore turbine's foundation cannot stand (the sea is
        /// deeper than <paramref name="offshore"/> allows), else the hub speed of the model for the ground there.
        /// </summary>
        public static float CellValue(in WeatherState w, FacilityType onshore, FacilityType offshore, bool sea, float depthMetres, float reliefMetres)
        {
            if (sea)
            {
                if (offshore != null && offshore.MaxWaterDepthM > 0f && depthMetres > offshore.MaxWaterDepthM)
                {
                    return Blocked;
                }

                return SpeedAt(w, offshore ?? onshore, 0f);
            }

            return SpeedAt(w, onshore, reliefMetres);
        }

        /// <summary>How well a hub wind serves a turbine (3 m/s starts it, 12 m/s gives full power, 25 m/s stops it).</summary>
        public static WindClass ClassOf(float hubSpeed)
        {
            if (float.IsNaN(hubSpeed) || hubSpeed < WindField.CutInSpeed) return WindClass.Idle;
            if (hubSpeed >= WindField.CutOutSpeed) return WindClass.Stopped;
            if (hubSpeed >= WindField.RatedSpeed) return WindClass.Full;
            return WindField.TurbinePower(hubSpeed) >= 0.5f ? WindClass.Good : WindClass.Light;
        }

        /// <summary>The colours of the lens, m/s to 0xRRGGBB: grey where nothing turns, then pale to deep green, and purple where the turbines stop.</summary>
        public static readonly (float speed, int rgb)[] RampStops =
        {
            (Blocked, 0x4A4A55), (-0.5f, 0x4A4A55), (0f, 0xC9D1D6), (WindField.CutInSpeed, 0xE3EBC4), (6f, 0xA6D9B0),
            (9f, 0x4FB58A), (WindField.RatedSpeed, 0x1E7F6E), (WindField.CutOutSpeed - 0.01f, 0x14564F), (WindField.CutOutSpeed, 0x6B1D5C),
        };

        // ---------------------------------------------------------------- wakes

        /// <summary>How long the wake of a turbine is drawn, metres.</summary>
        public static float WakeLength(float rotorDiameter) => WakeRotors * Math.Max(1f, rotorDiameter);

        /// <summary>Half the width of a turbine's wake <paramref name="downwind"/> metres behind it, on land or at sea.</summary>
        public static float WakeHalfWidth(float rotorDiameter, float downwind, bool offshore) =>
            Math.Max(1f, rotorDiameter) * 0.5f + (offshore ? WindFarms.WakeDecaySea : WindFarms.WakeDecayLand) * Math.Max(0f, downwind);

        /// <summary>The unit ground vector the wind blows towards (X east, Z north), from where it comes from in degrees.</summary>
        public static void Downwind(float fromDegrees, out float x, out float z)
        {
            double a = (float.IsNaN(fromDegrees) ? 0f : fromDegrees) * Math.PI / 180.0;
            x = (float)-Math.Sin(a);
            z = (float)-Math.Cos(a);
        }

        // ---------------------------------------------------------------- one more turbine

        /// <summary>
        /// What a turbine of <paramref name="candidate"/> would give at (<paramref name="x"/>, <paramref name="z"/>) among the
        /// <paramref name="sites"/> already standing (their <paramref name="types"/> and <paramref name="reliefs"/>): its own output
        /// with the wakes it stands in, and what the turbines downwind lose to the wake it would cast.
        /// </summary>
        public static WindSiteReading Assess(in WeatherState w, FacilityType candidate, float x, float z, float reliefMetres,
            IReadOnlyList<FacilityType> types, IReadOnlyList<WindTurbineSite> sites, IReadOnlyList<float> reliefs)
        {
            if (candidate == null)
            {
                return default;
            }

            int count = sites?.Count ?? 0;
            var allTypes = new List<FacilityType>(count + 1);
            var allSites = new List<WindTurbineSite>(count + 1);
            var allReliefs = new List<float>(count + 1);
            for (int i = 0; i < count; i++)
            {
                allTypes.Add(types[i]);
                allSites.Add(sites[i]);
                allReliefs.Add(reliefs != null && i < reliefs.Count ? reliefs[i] : 0f);
            }

            WindTurbineReading[] before = WindFarms.Readings(w, allTypes, allSites, allReliefs);
            allTypes.Add(candidate);
            allSites.Add(new WindTurbineSite(x, z, candidate.RotorDiameterM, WindFarms.IsOffshore(candidate)));
            allReliefs.Add(WindFarms.IsOffshore(candidate) ? 0f : reliefMetres);
            WindTurbineReading[] after = WindFarms.Readings(w, allTypes, allSites, allReliefs);

            long taken = 0;
            for (int i = 0; i < count; i++)
            {
                taken += Math.Max(0L, Watts(types[i], before[i].OutputPermille) - Watts(types[i], after[i].OutputPermille));
            }

            WindTurbineReading mine = after[count];
            return new WindSiteReading(mine.FreeSpeed, mine.WakePermille, mine.OutputPermille, Watts(candidate, mine.OutputPermille), taken);
        }

        static long Watts(FacilityType type, int permille) => type == null ? 0L : (long)type.Capacity * Math.Max(0, permille) / 1000L;
    }
}
