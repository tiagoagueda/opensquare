using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Air
{
    /// <summary>Why a seaplane base takes no flights in an hour (issue #1439). Part of the save format (by value).</summary>
    public enum SeaplaneShut : byte
    {
        /// <summary>It is open.</summary>
        None = 0,

        /// <summary>The water is too low for the craft (low tide, a drawn-down lake).</summary>
        Shallow = 1,

        /// <summary>The waves are over the craft's limit.</summary>
        Waves = 2,

        /// <summary>The current is over the craft's limit.</summary>
        Current = 3,

        /// <summary>Fog or low cloud: seaplanes fly by sight.</summary>
        Weather = 4,
    }

    /// <summary>The water at a seaplane base (issue #1439): its waves, metres (significant height), and its current, knots.</summary>
    public readonly struct SeaplaneSea
    {
        public readonly double WaveM, CurrentKt;

        public SeaplaneSea(double waveM, double currentKt)
        {
            WaveM = waveM;
            CurrentKt = currentKt;
        }

        public static SeaplaneSea Calm => default;

        public override string ToString() => $"waves {WaveM:0.00} m, current {CurrentKt:0.0} kn";
    }

    /// <summary>What a base's water is like over the year, for the checks when it is built (issue #1439).</summary>
    public readonly struct SeaplaneClimate
    {
        /// <summary>The waves the year's mean wind raises, and the windiest month's, metres.</summary>
        public readonly double MeanWaveM, WorstWaveM;

        /// <summary>The strongest usual current (the river's yearly mean, or the spring tide's peak), knots.</summary>
        public readonly double CurrentKt;

        public SeaplaneClimate(double meanWaveM, double worstWaveM, double currentKt)
        {
            MeanWaveM = meanWaveM;
            WorstWaveM = worstWaveM;
            CurrentKt = currentKt;
        }
    }

    /// <summary>
    /// Waves and currents at a seaplane base (issue #1439; docs/AVIATION.md "Waves, currents and
    /// the water's level"). The map has no sea state of its own, so the waves are the wind's:
    /// the significant height the Shore Protection Manual's shallow-water formula (SMB) gives for
    /// the wind, the open water upwind of the base (the fetch) and its depth. The current is the
    /// river's (its flow over its section) or the tide's (the water a changing tide moves past).
    /// Plain arithmetic, the same on every machine.
    /// </summary>
    public static class SeaplaneWater
    {
        public const double Gravity = 9.81;

        /// <summary>Knots in a metre a second.</summary>
        public const double KnotsPerMs = 1.943844;

        /// <summary>Metres between the depth samples upwind.</summary>
        public const float FetchStepM = 100f;

        /// <summary>The main tide's angular speed (M2, 12.42 h), radians a second.</summary>
        public const double TideRadiansPerSecond = 2 * Math.PI / (12.4206 * 3600);

        /// <summary>Significant wave height, metres, that a wind of <paramref name="windMs"/> raises over <paramref name="fetchM"/> of water <paramref name="depthM"/> deep.</summary>
        public static double WaveHeight(double windMs, double fetchM, double depthM)
        {
            if (!(windMs > 0.1) || !(fetchM > 0) || !(depthM > 0)) return 0;
            double u2 = windMs * windMs;
            double byDepth = Math.Tanh(0.53 * Math.Pow(Gravity * depthM / u2, 0.75));
            double byFetch = Math.Tanh(0.0125 * Math.Pow(Gravity * fetchM / u2, 0.42) / byDepth);
            return 0.283 * u2 / Gravity * byDepth * byFetch;
        }

        /// <summary>
        /// The open water upwind of a point: how far it reaches, metres, and its mean depth.
        /// Walked towards where the wind comes from (<paramref name="windFromDeg"/>, clockwise from
        /// north) until land or <paramref name="openM"/>. Off the map (<paramref name="inside"/>
        /// false; null: everywhere is inside) the water is taken to go on as it was at the edge.
        /// </summary>
        public static double Fetch(float x, float z, double windFromDeg, Func<float, float, float> depthAt, Func<float, float, bool> inside, double openM, out double meanDepthM)
        {
            meanDepthM = 0;
            float here = depthAt?.Invoke(x, z) ?? 0f;
            if (!(here > 0f)) return 0;
            double yaw = windFromDeg * Math.PI / 180;
            float ux = (float)Math.Sin(yaw), uz = (float)Math.Cos(yaw);
            double sum = here, fetch = 0;
            int n = 1, steps = Math.Max(1, (int)(openM / FetchStepM));
            for (int i = 1; i <= steps; i++)
            {
                float px = x + ux * FetchStepM * i, pz = z + uz * FetchStepM * i;
                if (inside != null && !inside(px, pz))
                {
                    fetch = openM;
                    break;
                }

                float d = depthAt(px, pz);
                if (!(d > 0f)) break;
                sum += d;
                n++;
                fetch = i * (double)FetchStepM;
            }

            meanDepthM = sum / n;
            return Math.Max(FetchStepM * 0.5, fetch);
        }

        /// <summary>The waves at a point for a wind, metres.</summary>
        public static double WaveAt(float x, float z, double windMs, double windFromDeg, Func<float, float, float> depthAt, Func<float, float, bool> inside, SeaplaneRules rules = null)
        {
            double fetch = Fetch(x, z, windFromDeg, depthAt, inside, (rules ?? SeaplaneRules.Current).OpenFetchM, out double depth);
            return WaveHeight(windMs, fetch, depth);
        }

        /// <summary>A river's mean current, knots: its flow over its section.</summary>
        public static double RiverCurrentKt(double flowM3s, double widthM, double depthM) =>
            flowM3s > 0 && widthM > 0 ? flowM3s / (widthM * Math.Max(0.5, depthM)) * KnotsPerMs : 0;

        /// <summary>
        /// The tidal current, knots, where the water is <paramref name="depthM"/> deep and the tide
        /// rises or falls at <paramref name="riseMPerHour"/>: a progressive tide's speed
        /// (amplitude times the root of g over h, at the rate it changes now), at the share the
        /// rules give a harbour or a lagoon (<see cref="SeaplaneRules.TideCurrentShare"/>, an estimate).
        /// </summary>
        public static double TideCurrentKt(double riseMPerHour, double depthM, SeaplaneRules rules = null)
        {
            double amplitude = Math.Abs(riseMPerHour) / 3600 / TideRadiansPerSecond;
            return amplitude * Math.Sqrt(Gravity / Math.Max(1, depthM)) * (rules ?? SeaplaneRules.Current).TideCurrentShare * KnotsPerMs;
        }

        /// <summary>The strongest tidal current of a tide of <paramref name="amplitudeM"/> (half its range), knots.</summary>
        public static double PeakTideCurrentKt(double amplitudeM, double depthM, SeaplaneRules rules = null) =>
            TideCurrentKt(amplitudeM * TideRadiansPerSecond * 3600, depthM, rules);

        /// <summary>The waves a craft works in at most, metres: its own <c>max_wave_m</c>, else the rules'.</summary>
        public static double WaveLimitM(in SeaplaneNeeds needs, SeaplaneRules rules = null) => needs.MaxWaveM > 0 ? needs.MaxWaveM : (rules ?? SeaplaneRules.Current).WaveLimitM;

        /// <summary>The current it works in at most, knots: its own <c>max_current_kt</c>, else the rules'.</summary>
        public static double CurrentLimitKt(in SeaplaneNeeds needs, SeaplaneRules rules = null) => needs.MaxCurrentKt > 0 ? needs.MaxCurrentKt : (rules ?? SeaplaneRules.Current).CurrentLimitKt;

        /// <summary>
        /// The checks of the base's water over the year, added to <paramref name="found"/>: an ordinary
        /// day's waves over the design aircraft's limit refuse, the windiest month's warn; a current
        /// over its limit refuses, over <see cref="SeaplaneRules.CurrentPreferredKt"/> warns.
        /// </summary>
        public static void Check(in SeaplaneClimate sea, in SeaplaneNeeds design, List<AirportFinding> found, SeaplaneRules rules = null)
        {
            rules ??= SeaplaneRules.Current;
            double wave = WaveLimitM(design, rules), current = CurrentLimitKt(design, rules);
            if (sea.MeanWaveM > wave)
            {
                // TRANSLATORS: A check of the seaplane tool: on most days the wind raises waves the largest aircraft the base is built for cannot work in; {0} is the usual height of the waves, {1} the highest it takes, both distances.
                found.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("The water is too rough on most days: waves of {0}, and the aircraft takes {1}."), 0, Height(sea.MeanWaveM), Height(wave)));
            }
            else if (sea.WorstWaveM > wave)
            {
                // TRANSLATORS: A check of the seaplane tool: in the windiest month the waves are higher than the largest aircraft the base is built for can work in, so flights stop on those days; {0} is the usual height of the waves then, {1} the highest it takes, both distances.
                found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("The water is rough in the windiest month: waves of {0}, and the aircraft takes {1}."), 0, Height(sea.WorstWaveM), Height(wave)));
            }

            if (sea.CurrentKt > current)
            {
                // TRANSLATORS: A check of the seaplane tool: the current is too strong for seaplanes; {0} is its speed and {1} the most they take, both speeds.
                found.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("The current is too strong: {0}, and seaplanes take {1}."), 0, Speed(sea.CurrentKt), Speed(current)));
            }
            else if (sea.CurrentKt > rules.CurrentPreferredKt)
            {
                // TRANSLATORS: A check of the seaplane tool: the current makes docking hard; {0} is its speed and {1} the most recommended, both speeds.
                found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("The current is strong: {0}, and {1} or less is better for docking."), 0, Speed(sea.CurrentKt), Speed(rules.CurrentPreferredKt)));
            }
        }

        static string Speed(double knots) => DisplayUnits.Speed(knots * 1.852);

        static string Height(double metres) => DisplayUnits.Height(Math.Round(metres * 10) / 10);

        /// <summary>
        /// Whether a craft may work a base in the water and weather of this hour, or what stops it:
        /// the waves, the current, the sky (<paramref name="flyable"/>: false in fog or under low
        /// cloud), then the depth of an open waterlane now (<paramref name="depthNow"/>, with the tide).
        /// </summary>
        public static SeaplaneShut Now(SeaplaneBase b, in SeaplaneNeeds needs, long day, Func<float, float, float> depthNow, in SeaplaneSea sea, bool flyable = true, SeaplaneRules rules = null)
        {
            rules ??= SeaplaneRules.Current;
            if (sea.WaveM > WaveLimitM(needs, rules)) return SeaplaneShut.Waves;
            if (sea.CurrentKt > CurrentLimitKt(needs, rules)) return SeaplaneShut.Current;
            if (!flyable) return SeaplaneShut.Weather;
            return SeaplaneReview.Refusal(b, needs, day, depthNow, rules) != null ? SeaplaneShut.Shallow : SeaplaneShut.None;
        }

        /// <summary>What stopped the flights, for the lines' cards; null when nothing did. Marked for translation.</summary>
        public static string Describe(SeaplaneShut shut)
        {
            switch (shut)
            {
                // TRANSLATORS: Why a seaplane line lost flights: the tide or the lake was too low.
                case SeaplaneShut.Shallow: return Translations.Mark("Low water");
                // TRANSLATORS: Why a seaplane line lost flights: the waves were too high.
                case SeaplaneShut.Waves: return Translations.Mark("High waves");
                // TRANSLATORS: Why a seaplane line lost flights: the current was too strong.
                case SeaplaneShut.Current: return Translations.Mark("Strong current");
                // TRANSLATORS: Why a seaplane line lost flights: fog or low cloud (seaplanes fly by sight).
                case SeaplaneShut.Weather: return Translations.Mark("Fog or low cloud");
                default: return null;
            }
        }
    }
}
