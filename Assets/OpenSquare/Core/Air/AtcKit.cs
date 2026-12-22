using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Sky;

namespace OpenSquare.Core.Air
{
    /// <summary>Who controls an airport's traffic (decision AC8). Not saved: it follows from the open parts.</summary>
    public enum AtcTier : byte
    {
        /// <summary>A windsock and a radio: an uncontrolled field, by sight and by day only.</summary>
        Windsock = 0,

        /// <summary>An AFIS unit: information, no clearances; instrument approaches and night where the rules allow.</summary>
        Afis = 1,

        /// <summary>A control tower: the full runway rate, instrument approaches, night.</summary>
        Tower = 2,

        /// <summary>A remote tower: a camera mast at the field, the controllers at a centre elsewhere; as a tower.</summary>
        RemoteTower = 3,
    }

    /// <summary>What a runway end's kit lets planes fly down to (decision AC10). Not saved: it follows from the parts.</summary>
    public enum ApproachCategory : byte
    {
        Visual = 0,
        NonPrecision = 1,
        CatI = 2,
        CatII = 3,
        CatIII = 4,
    }

    /// <summary>What the weather (or the night) leaves open at a runway end now (decision AX1).</summary>
    public enum RunwayWeather : byte
    {
        /// <summary>Arrivals and departures.</summary>
        Open = 0,

        /// <summary>Below the landing minima: arrivals hold, then divert; departures still go.</summary>
        BelowLanding = 1,

        /// <summary>Below the take-off minima too: departures wait at their stands.</summary>
        BelowTakeOff = 2,

        /// <summary>Night, and the airport does not work at night: no arrivals come, departures wait.</summary>
        Night = 3,
    }

    /// <summary>
    /// What the flights ask of an airport's air traffic control each step (issue
    /// #1418): whether a runway end is open in today's weather and light, and the
    /// gap between arrivals there. <see cref="AirTraffic.Gate"/>; null keeps every
    /// end open at <see cref="FlightPlans.ArrivalSpacingS"/>. Not saved: worked out
    /// from the airports, the weather and the time of day.
    /// </summary>
    public interface IRunwayGate
    {
        RunwayWeather Weather(long airfieldId, int runway, bool fromA);

        /// <summary>Seconds between arrivals touching down there.</summary>
        double ArrivalGapS(long airfieldId, int runway, bool fromA);
    }

    /// <summary>The weather as the approach minima read it: the visibility (standing in for RVR) and the ceiling, metres.</summary>
    public readonly struct AtcWeather
    {
        public readonly double VisibilityM, CeilingM;

        public AtcWeather(double visibilityM, double ceilingM)
        {
            VisibilityM = visibilityM;
            CeilingM = ceilingM;
        }

        /// <summary>Clear skies: nothing closes.</summary>
        public static AtcWeather Fine => new AtcWeather(50_000, double.PositiveInfinity);

        /// <summary>
        /// From the map's weather: its visibility, and a ceiling where cloud covers
        /// more than half the sky (broken or overcast), at about 125 m for each
        /// degree between the air and its dew point (the usual rule of thumb);
        /// in fog, the fog's top (a tenth of the visibility, at least 15 m).
        /// </summary>
        public static AtcWeather From(in WeatherState w)
        {
            double vis = w.Visibility > 0 ? w.Visibility : 50_000;
            if (w.IsFoggy) return new AtcWeather(vis, Math.Max(15, vis * 0.1));
            if (!(w.CloudCover > 0.5f)) return new AtcWeather(vis, double.PositiveInfinity);
            double spread = Math.Max(0, w.Temperature - DewPoint(w.Temperature, w.Humidity));
            return new AtcWeather(vis, Math.Max(30, 125 * spread));
        }

        /// <summary>The dew point, °C (the Magnus formula).</summary>
        public static double DewPoint(double celsius, double humidity)
        {
            const double a = 17.62, b = 243.12;
            double rh = Math.Max(0.01, Math.Min(1.0, humidity));
            double g = Math.Log(rh) + a * celsius / (b + celsius);
            return b * g / (a - g);
        }

        public override string ToString() => $"visibility {VisibilityM:0} m, ceiling {(double.IsInfinity(CeilingM) ? "none" : CeilingM.ToString("0") + " m")}";
    }

    /// <summary>
    /// A row of air traffic control's table of runway ends (decision AC10),
    /// keyed by (<see cref="PartId"/>, <see cref="End"/>) as the layout's runway
    /// ends are (#1419's <c>RunwayEnd</c>, which keeps the end's place, heading,
    /// designator and declared approach): what the end's kit gives, its minima
    /// and what is missing. Worked out (<see cref="AtcStatus.Of"/>), never saved.
    /// </summary>
    public struct RunwayEndAtc
    {
        /// <summary>The runway's part id, and the end (0: A, 1: B): the key, as the runway end's.</summary>
        public int PartId, End;

        /// <summary>The best its installed kit gives, no better than declared.</summary>
        public ApproachCategory Category;

        /// <summary>Landing minima: the decision height (or minimum descent height) and the visibility, metres; the take-off visibility.</summary>
        public double DecisionHeightM, VisibilityM, TakeOffVisibilityM;

        /// <summary>Guidance: an ILS at this end (with its critical areas), a GBAS station (none), PAPI, the approach lights' grade, the RVR sensors.</summary>
        public bool Ils, Gbas, Papi;
        public int LightsGrade, RvrSensors;

        /// <summary>The first thing missing for the declared category (English, translated when shown; empty: none).</summary>
        public string Missing;
    }

    /// <summary>
    /// An airport of parts' air traffic control on a day (issue #1418; decisions
    /// AC1, AC8, AC10, AX1, AX2): its tier, what it may do (instrument, night),
    /// its surveillance, every runway end's approach category and minima, the
    /// arrival gap and the movement rate's cap. Worked out from the open parts and
    /// the survey (<see cref="AtcSurvey"/>, the city round it); not saved.
    /// </summary>
    public sealed class AtcStatus
    {
        public AtcTier Tier;

        /// <summary>Whether instrument approaches may be flown, and whether it works at night (its tier, and a lit windsock).</summary>
        public bool Instrument, Night;

        /// <summary>A lit windsock is open (needed at night).</summary>
        public bool LitWindsock;

        /// <summary>Surveillance: a radar (and whether wind turbines clutter it, unmitigated), ADS-B/MLAT, a ground radar; a met station.</summary>
        public bool Radar, RadarCluttered, Adsb, GroundRadar, Met;

        /// <summary>Runway movements an hour the tier allows at most (0: no cap), before staffing.</summary>
        public int TierCap;

        public readonly List<RunwayEndAtc> Ends = new List<RunwayEndAtc>();

        /// <summary>The gap between arrivals in good weather, seconds (decision AC1: by the surveillance).</summary>
        public double BaseGapS;

        AtcRules m_Rules;

        public AtcRules Rules => m_Rules ?? AerodromeRules.Current.Atc;

        /// <summary>The status of <paramref name="plan"/>'s parts open on <paramref name="day"/> (<see cref="long.MinValue"/>: all), with what <paramref name="survey"/> found round it (null: nothing).</summary>
        public static AtcStatus Of(AirportPlan plan, long day, AtcSurvey survey = null, AtcRules rules = null)
        {
            AtcRules r = rules ?? AerodromeRules.Current.Atc;
            var s = new AtcStatus { m_Rules = r };
            if (plan == null) return s;
            bool Open(AirportPart p) => day == long.MinValue || p.IsOpenOn(day);
            bool tower = false, remote = false, afis = false, gbas = false, vor = false;
            foreach (AirportPart p in plan.Parts)
            {
                if (!Open(p)) continue;
                switch (p.Kind)
                {
                    case AirportPartKind.Tower: tower = true; break;
                    case AirportPartKind.RemoteTowerMast: remote = true; break;
                    case AirportPartKind.AfisUnit: afis = true; break;
                    case AirportPartKind.Windsock: s.LitWindsock |= p.Value > 0; break;
                    case AirportPartKind.Gbas: gbas = true; break;
                    case AirportPartKind.Vor: vor = true; break;
                    case AirportPartKind.MetStation: s.Met = true; break;
                    case AirportPartKind.SurveillanceRadar:
                        s.Radar = true;
                        if (survey != null && survey.TurbinesNearRadar && !p.Has(AtcParts.Mitigated)) s.RadarCluttered = true;
                        break;
                    case AirportPartKind.AdsbMlat: s.Adsb = true; break;
                    case AirportPartKind.GroundRadar: s.GroundRadar = true; break;
                }
            }

            // A radar every turbine clutters gives no radar separation; another mitigated radar still does.
            if (s.RadarCluttered)
            {
                foreach (AirportPart p in plan.Of(AirportPartKind.SurveillanceRadar))
                {
                    if (Open(p) && p.Has(AtcParts.Mitigated)) s.RadarCluttered = false;
                }
            }

            s.Tier = tower ? AtcTier.Tower : remote ? AtcTier.RemoteTower : afis ? AtcTier.Afis : AtcTier.Windsock;
            bool controlled = s.Tier == AtcTier.Tower || s.Tier == AtcTier.RemoteTower;
            s.Instrument = controlled || (s.Tier == AtcTier.Afis && r.AfisInstrument);
            s.Night = s.LitWindsock && (controlled || (s.Tier == AtcTier.Afis && r.AfisNight));
            s.TierCap = controlled ? 0 : s.Tier == AtcTier.Afis ? r.AfisMovements : r.WindsockMovements;

            bool radar = s.Radar && !s.RadarCluttered, adsb = s.Adsb && r.AdsbSeparation;
            s.BaseGapS = radar && s.Adsb ? r.CloseGapS : radar || adsb ? r.SurveillanceGapS : r.ProceduralGapS;

            foreach (AirportPart runway in plan.Of(AirportPartKind.Runway))
            {
                if (!Open(runway)) continue;
                for (int end = 0; end < 2; end++) s.Ends.Add(EndOf(plan, runway, end, Open, s, gbas, vor, controlled, survey, r));
            }

            return s;
        }

        static RunwayEndAtc EndOf(AirportPlan plan, AirportPart runway, int end, Func<AirportPart, bool> open, AtcStatus s, bool gbas, bool vor, bool controlled,
            AtcSurvey survey, AtcRules r)
        {
            ApproachKind declared = runway.Approach(end);
            var e = new RunwayEndAtc { PartId = runway.Id, End = end, Gbas = gbas, Missing = string.Empty };
            bool rnav = false;
            foreach (AirportPart p in plan.Parts)
            {
                if (!open(p) || !AtcParts.Serves(p, runway, end, plan)) continue;
                switch (p.Kind)
                {
                    case AirportPartKind.Ils: e.Ils = true; break;
                    case AirportPartKind.RnavProcedure: rnav = true; break;
                    case AirportPartKind.Papi: e.Papi = true; break;
                    case AirportPartKind.ApproachLights: e.LightsGrade = Math.Max(e.LightsGrade, Math.Max(1, Math.Min(3, p.Value))); break;
                    case AirportPartKind.RvrSensors: e.RvrSensors += Math.Max(1, Math.Min(3, p.Value)); break;
                }
            }

            bool nonPrecisionKit = s.Met && (rnav || vor || gbas || e.Ils);
            bool precisionKit = s.Met && (e.Ils || gbas);
            ApproachCategory cat = ApproachCategory.Visual;
            if (!s.Instrument)
            {
                // TRANSLATORS: Why a runway end cannot use its instrument approach: an uncontrolled field has no air traffic service for it.
                if (declared != ApproachKind.Visual) e.Missing = Translations.Mark("Instrument approaches need an AFIS unit or a tower.");
            }
            else if (declared == ApproachKind.Precision && precisionKit)
            {
                cat = ApproachCategory.CatI;
                if (e.LightsGrade >= AtcParts.CatIILights && e.RvrSensors >= 2 && controlled)
                {
                    cat = ApproachCategory.CatII;
                    if (e.Ils && e.RvrSensors >= 3 && s.GroundRadar) cat = ApproachCategory.CatIII;
                }
            }
            else if (declared != ApproachKind.Visual && nonPrecisionKit)
            {
                cat = ApproachCategory.NonPrecision;
            }

            if (e.Missing.Length == 0 && declared != ApproachKind.Visual)
            {
                // TRANSLATORS: Why a runway end cannot use its instrument approach: it needs the weather station's observations.
                if (!s.Met) e.Missing = Translations.Mark("An instrument approach needs a weather station.");
                // TRANSLATORS: Why a runway end declared for precision approaches flies only a lesser one.
                else if (declared == ApproachKind.Precision && !precisionKit) e.Missing = Translations.Mark("A precision approach needs an ILS at this end or a GBAS station.");
                // TRANSLATORS: Why a runway end declared for instrument approaches flies none.
                else if (cat == ApproachCategory.Visual) e.Missing = Translations.Mark("An instrument approach needs an RNAV procedure, a VOR, an ILS or a GBAS station.");
            }

            e.Category = cat;
            switch (cat)
            {
                case ApproachCategory.CatIII:
                    e.DecisionHeightM = r.CatIIIDhM;
                    e.VisibilityM = r.CatIIIRvrM;
                    break;
                case ApproachCategory.CatII:
                    e.DecisionHeightM = r.CatIIDhM;
                    e.VisibilityM = r.CatIIRvrM;
                    break;
                case ApproachCategory.CatI:
                    e.DecisionHeightM = r.CatIDhM;
                    e.VisibilityM = e.LightsGrade >= AtcParts.CatILights ? r.CatIRvrM : e.LightsGrade > 0 ? r.CatISimpleLightsRvrM : r.CatINoLightsRvrM;
                    break;
                case ApproachCategory.NonPrecision:
                    e.DecisionHeightM = r.NonPrecisionDhM;
                    e.VisibilityM = e.LightsGrade > 0 ? r.NonPrecisionLitVisibilityM : r.NonPrecisionVisibilityM;
                    break;
                default:
                    e.DecisionHeightM = r.VisualCeilingM;
                    e.VisibilityM = r.VisualVisibilityM;
                    break;
            }

            // A building through the soft layer raises the minima (decision AC5), never above the visual ones.
            double raise = survey?.RaiseOf(runway.Id, end) ?? 0;
            if (raise > 0 && cat != ApproachCategory.Visual) e.DecisionHeightM = Math.Min(r.VisualCeilingM, e.DecisionHeightM + raise);
            bool lvp = e.RvrSensors >= 2 && e.LightsGrade >= AtcParts.CatIILights && controlled;
            e.TakeOffVisibilityM = !s.Instrument ? r.VisualVisibilityM : lvp ? r.TakeOffLvpRvrM : r.TakeOffRvrM;
            return e;
        }

        /// <summary>The end of runway part <paramref name="runwayId"/> (0: the first), or a visual end when there is none.</summary>
        public RunwayEndAtc End(int runwayId, int end)
        {
            foreach (RunwayEndAtc e in Ends)
            {
                if ((runwayId <= 0 || e.PartId == runwayId) && e.End == end) return e;
            }

            AtcRules r = Rules;
            return new RunwayEndAtc { PartId = runwayId, End = end, DecisionHeightM = r.VisualCeilingM, VisibilityM = r.VisualVisibilityM, TakeOffVisibilityM = r.VisualVisibilityM, Missing = string.Empty };
        }

        /// <summary>What the weather (and the night) leaves open at an end (decision AX1).</summary>
        public RunwayWeather Weather(int runwayId, int end, in AtcWeather w, bool night)
        {
            if (night && !Night) return RunwayWeather.Night;
            RunwayEndAtc e = End(runwayId, end);
            if (w.VisibilityM < e.TakeOffVisibilityM) return RunwayWeather.BelowTakeOff;
            if (w.VisibilityM < e.VisibilityM || w.CeilingM < e.DecisionHeightM) return RunwayWeather.BelowLanding;
            // At night an end needs PAPI or an instrument approach's guidance to land.
            if (night && !e.Papi && e.Category == ApproachCategory.Visual) return RunwayWeather.BelowLanding;
            return RunwayWeather.Open;
        }

        /// <summary>
        /// The gap between arrivals at an end now, seconds (decision AC1): the
        /// surveillance's, a share more in instrument conditions, at least the ILS's
        /// low-visibility gap below CAT I on an ILS (not on GBAS), and more again in
        /// fog without a ground radar.
        /// </summary>
        public double GapS(int runwayId, int end, in AtcWeather w)
        {
            AtcRules r = Rules;
            double gap = BaseGapS > 0 ? BaseGapS : r.ProceduralGapS;
            if (w.VisibilityM < r.VisualVisibilityM || w.CeilingM < r.VisualCeilingM) gap *= 1 + r.InstrumentGapShare;
            RunwayEndAtc e = End(runwayId, end);
            if (w.VisibilityM < r.CatIRvrM && e.Ils && !e.Gbas) gap = Math.Max(gap, r.LowVisibilityIlsGapS);
            if (w.VisibilityM < r.GroundRadarVisibilityM && !GroundRadar) gap += r.NoGroundRadarFogGapS;
            return gap;
        }

        /// <summary>
        /// A runway rate of <paramref name="fullRate"/> movements an hour as this
        /// control allows it: no more than its tier's cap, and with understaffed
        /// posts (<paramref name="staffing"/>, the share filled) down linearly to the
        /// tier below's rate (a tower to the AFIS rate, an AFIS unit to the windsock's).
        /// </summary>
        public int RateOf(int fullRate, double staffing = 1)
        {
            AtcRules r = Rules;
            int rate = TierCap > 0 ? Math.Min(fullRate, TierCap) : fullRate;
            if (Tier == AtcTier.Windsock) return rate;
            double share = Math.Max(0, Math.Min(1, staffing));
            int floor = Tier == AtcTier.Afis ? r.WindsockMovements : r.AfisMovements;
            if (rate <= floor) return rate;
            return (int)Math.Round(floor + (rate - floor) * share);
        }
    }

    /// <summary>
    /// The flights' gate for the city's airports (issue #1418): each airport of
    /// parts' <see cref="AtcStatus"/>, the weather and whether it is night. An old
    /// airport (no status) stays open at the old gap. Pure; the simulation sets
    /// the weather and the night each step.
    /// </summary>
    public sealed class AtcGate : IRunwayGate
    {
        readonly Dictionary<long, AtcStatus> m_Status = new Dictionary<long, AtcStatus>();
        readonly Dictionary<long, int[]> m_RunwayIds = new Dictionary<long, int[]>();

        public AtcWeather Weather = AtcWeather.Fine;
        public bool IsNight;

        public void Clear()
        {
            m_Status.Clear();
            m_RunwayIds.Clear();
        }

        /// <summary>Sets an airport's status (null: an old airport, or none), and the part ids of the flights' runways in their order (null: the first runway part).</summary>
        public void Set(long airfieldId, AtcStatus status, int[] runwayPartIds = null)
        {
            if (status == null)
            {
                m_Status.Remove(airfieldId);
                m_RunwayIds.Remove(airfieldId);
                return;
            }

            m_Status[airfieldId] = status;
            m_RunwayIds[airfieldId] = runwayPartIds ?? Array.Empty<int>();
        }

        public AtcStatus StatusOf(long airfieldId) => m_Status.TryGetValue(airfieldId, out AtcStatus s) ? s : null;

        int RunwayPart(long airfieldId, int runway) =>
            m_RunwayIds.TryGetValue(airfieldId, out int[] ids) && runway >= 0 && runway < ids.Length ? ids[runway] : 0;

        RunwayWeather IRunwayGate.Weather(long airfieldId, int runway, bool fromA)
        {
            AtcStatus s = StatusOf(airfieldId);
            if (s == null) return RunwayWeather.Open;
            return s.Weather(RunwayPart(airfieldId, runway), fromA ? 0 : 1, Weather, IsNight);
        }

        public double ArrivalGapS(long airfieldId, int runway, bool fromA)
        {
            AtcStatus s = StatusOf(airfieldId);
            return s == null ? FlightPlans.ArrivalSpacingS : s.GapS(RunwayPart(airfieldId, runway), fromA ? 0 : 1, Weather);
        }
    }
}
