using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A station's staffing, as the game reads it (#1377, #1394). Saved as a byte on the station: append only.
    /// </summary>
    public enum StationStaffState : byte
    {
        /// <summary>Not worked out yet, or no line calls there.</summary>
        None = 0,
        /// <summary>Somebody is on duty while the station is open: assisted step-free works, gates are checked.</summary>
        Staffed = 1,
        /// <summary>Nobody is on duty: trains call, gates stand open (D5), assisted boarding is left to the train's crew (X9).</summary>
        Unstaffed = 2,
        /// <summary>An underground station with nobody on duty and no driverless supervision: closed to the public (D3).</summary>
        Closed = 3,
    }

    /// <summary>One region of the <c>station_staff</c> table (#1519): its countries and their full-time hours a year.</summary>
    public sealed class StationStaffRegion
    {
        public string Key = string.Empty;
        public string[] Countries = Array.Empty<string>();
        public int FteHours = 1650;
    }

    /// <summary>
    /// The ruleset's station staffing and running rules (#1377; docs/RULESETS.md "Station staff"), the <c>station_staff</c>
    /// table: full-time hours a year, the skill mix of the staff, how long before the first call a station opens, the
    /// cleaners' and guards' employment, the area each cleaning post covers, the manager rule, the old stations' flat jobs
    /// and the energy the area draws. Defaults are the staffing research's (#1346 comment 36436, estimates).
    /// </summary>
    public sealed class StationStaffRules
    {
        static StationStaffRules s_Current;
        static StationStaffRules s_RegionalFrom;
        static StationStaffRules s_Regional;
        static string s_RegionalCountry;

        /// <summary>The rules of the game in progress, with the full-time hours of its country (<see cref="GameSetup.RailCountry"/>, #1519); never null.</summary>
        public static StationStaffRules Current
        {
            get
            {
                StationStaffRules rules = s_Current ??= new StationStaffRules();
                string country = GameSetup.Current?.RailCountry ?? string.Empty;
                if (country.Length == 0 || rules.m_Regions.Count == 0) return rules;
                if (!ReferenceEquals(s_RegionalFrom, rules) || !string.Equals(s_RegionalCountry, country, StringComparison.Ordinal))
                {
                    s_Regional = rules.ForCountry(country);
                    s_RegionalFrom = rules;
                    s_RegionalCountry = country;
                }

                return s_Regional;
            }
            set => s_Current = value;
        }

        List<StationStaffRegion> m_Regions = new List<StationStaffRegion>();

        public IReadOnlyList<StationStaffRegion> Regions => m_Regions;

        /// <summary>Sets the regions; throws <see cref="ArgumentException"/> for a country in two of them.</summary>
        public void SetRegions(IEnumerable<StationStaffRegion> regions)
        {
            var list = new List<StationStaffRegion>(regions);
            var countries = new HashSet<string>(StringComparer.Ordinal);
            foreach (StationStaffRegion r in list)
            {
                foreach (string c in r.Countries)
                {
                    if (!countries.Add(c)) throw new ArgumentException($"country '{c}' is in two station staff regions");
                }
            }

            m_Regions = list;
        }

        /// <summary>The rules with a country's full-time hours; these rules when it is in no region.</summary>
        public StationStaffRules ForCountry(string country)
        {
            string c = Rail.RailRules.CleanCountry(country);
            StationStaffRegion region = c.Length == 0 ? null : m_Regions.Find(r => Array.IndexOf(r.Countries, c) >= 0);
            if (region == null) return this;
            StationStaffRules own = Clone();
            own.FteHours = region.FteHours;
            return own;
        }

        /// <summary>One full-time job's hours a year in the region (D1): EU 1650; a ruleset sets its country's.</summary>
        public int FteHours = 1650;

        /// <summary>Skill mix of the station staff in milli: cleaners, security and platform staff; ticket and customer staff and technicians; supervisors and controllers; managers (X7).</summary>
        public int[] SkillsMilli = { 450, 400, 120, 30 };

        /// <summary>A station opens this long before the first call and shuts at the last (D2), minutes.</summary>
        public int OpenBeforeFirstMinutes = 30;

        /// <summary>Contract cleaning and guarding (D4): paid as upkeep and no jobs, instead of city jobs.</summary>
        public bool ContractCleaning;

        /// <summary>Open platform and concourse m² one cleaning post covers; enclosed hall m² likewise (research §6.2).</summary>
        public int CleaningM2PerPostOpen = 6000;
        public int CleaningM2PerPostEnclosed = 2000;

        /// <summary>A station with this many posts or more also has a manager (one job, office hours).</summary>
        public float ManagerFromPosts = 4f;

        /// <summary>Riders a day for each extra counter post and each security post (the staffing research's scaling table).</summary>
        public int PassengersPerExtraCounter = 20_000;
        public int PassengersPerSecurityPost = 30_000;

        /// <summary>Jobs an old underground station hires when its type sets none (X10; the rail stations and the tube's have their own).</summary>
        public int LegacyUndergroundJobs = 10;

        /// <summary>Energy a year per m² of open platform, of enclosed hall and of underground area, kWh (research §6.1; underground is × <see cref="CoolingFactorBp"/>).</summary>
        public int KwhPerM2Open = 20;
        public int KwhPerM2Enclosed = 100;
        public int KwhPerM2Underground = 200;

        /// <summary>Cooling and ventilation on underground area: 10 000 temperate, 20 000 to 30 000 hot climates (basis points).</summary>
        public int CoolingFactorBp = 10_000;

        public StationStaffRules Clone()
        {
            var c = (StationStaffRules)MemberwiseClone();
            c.SkillsMilli = (int[])SkillsMilli.Clone();
            return c;
        }
    }

    /// <summary>What a station is made of, as its staff and running costs see it (#1377).</summary>
    public sealed class StationStaffInput
    {
        /// <summary>Parts by their <c>station_part_costs</c> key, with how many of each.</summary>
        public readonly Dictionary<string, int> Parts = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Open platform area, m²; enclosed area (halls, concourses, buildings), m².</summary>
        public float OpenAreaM2;
        public float EnclosedAreaM2;

        /// <summary>It is carried in a box underground: its area draws underground energy and it closes unstaffed (D3).</summary>
        public bool Underground;

        /// <summary>Riders a day, where known (0: none counted, no extra counters or guards).</summary>
        public int PassengersPerDay;

        public void Add(string key, int count = 1)
        {
            if (count <= 0 || string.IsNullOrEmpty(key)) return;
            Parts.TryGetValue(key, out int n);
            Parts[key] = n + count;
        }

        public int Count(string key) => Parts.TryGetValue(key, out int n) ? n : 0;
    }

    /// <summary>A station's posts and jobs (D1).</summary>
    public readonly struct StationStaffPlan
    {
        /// <summary>People on duty at once while open, from the parts and the area.</summary>
        public readonly float Posts;

        /// <summary>People on the payroll: posts × hours a year ÷ the region's full-time hours, and a manager.</summary>
        public readonly int Jobs;

        /// <summary>It has a staff point or a control room: somebody is on duty. Gate posts and the rest are hired only then (choice).</summary>
        public readonly bool Staffed;

        /// <summary>Cleaning posts paid as upkeep instead of jobs (D4; 0 when cleaners are city jobs).</summary>
        public readonly float ContractPosts;

        public StationStaffPlan(float posts, int jobs, bool staffed, float contractPosts)
        {
            Posts = posts;
            Jobs = jobs;
            Staffed = staffed;
            ContractPosts = contractPosts;
        }
    }

    /// <summary>When a station is open: from before the first call to the last, each kind of day (D2).</summary>
    public readonly struct StationOpening
    {
        /// <summary>Open and close minutes of a weekday, a Saturday and a Sunday (0, 0: no service). Close may pass 1440 (service after midnight).</summary>
        public readonly int WeekdayOpen, WeekdayClose, SaturdayOpen, SaturdayClose, SundayOpen, SundayClose;

        public StationOpening(int wo, int wc, int so, int sc, int uo, int uc)
        {
            WeekdayOpen = wo;
            WeekdayClose = wc;
            SaturdayOpen = so;
            SaturdayClose = sc;
            SundayOpen = uo;
            SundayClose = uc;
        }

        /// <summary>Some line calls on some day.</summary>
        public bool Any => WeekdayClose > WeekdayOpen || SaturdayClose > SaturdayOpen || SundayClose > SundayOpen;

        /// <summary>Hours open in a year: 261 weekdays, 52 Saturdays and 52 Sundays (holidays count as Sundays in play; the year is rounded).</summary>
        public double HoursPerYear =>
            (261.0 * Math.Max(0, WeekdayClose - WeekdayOpen) + 52.0 * Math.Max(0, SaturdayClose - SaturdayOpen) + 52.0 * Math.Max(0, SundayClose - SundayOpen)) / 60.0;

        /// <summary>The hours staff work (<see cref="PublicPost.Hours"/>): the weekday's, or the longest day's when it has none; every day it opens.</summary>
        public OpeningHours StaffHours()
        {
            if (!Any) return OpeningHours.Always;
            int open = WeekdayOpen, close = WeekdayClose;
            if (close <= open)
            {
                open = SaturdayOpen;
                close = SaturdayClose;
            }

            if (close <= open)
            {
                open = SundayOpen;
                close = SundayClose;
            }

            if (close - open >= OpeningHours.MinutesPerDay) return OpeningHours.Always;
            int closeOfDay = close > OpeningHours.MinutesPerDay ? close - OpeningHours.MinutesPerDay : close;
            if (closeOfDay == 0) closeOfDay = OpeningHours.MinutesPerDay;
            int days = 0;
            if (WeekdayClose > WeekdayOpen) days |= OpeningHours.Weekdays;
            if (SaturdayClose > SaturdayOpen) days |= 1 << 5;
            if (SundayClose > SundayOpen) days |= 1 << 6;
            return new OpeningHours(open, closeOfDay, (byte)days);
        }
    }

    /// <summary>
    /// Station staff and fares (#1377, #1394): posts per part turned into jobs by the hours the lines call, the staffed,
    /// unstaffed and closed states, the gates and assisted-boarding rules that follow from them. Unity-free.
    /// </summary>
    public static class StationStaffing
    {
        /// <summary>Lifts and escalators work whatever the staffing in version 1 (D7); a ruleset may change this later.</summary>
        public const bool LiftsNeedStaff = false;

        /// <summary>Hours an old station's flat jobs work when no line is known to call there: 05:00 to 01:00 every day.</summary>
        public static OpeningHours DefaultHours => new OpeningHours(5 * 60, 60, OpeningHours.EveryDay);

        /// <summary>
        /// When a station is open, from the timetables of the lines calling there: the earliest first departure minus
        /// <see cref="StationStaffRules.OpenBeforeFirstMinutes"/> to the latest end of service, for each kind of day.
        /// (A line's stop times are its first departure's plus the run, which the game does not keep per stop; the
        /// line's own span is used: the staff stand ready from before the first train.)
        /// </summary>
        public static StationOpening Opening(IEnumerable<Timetable> timetables, StationStaffRules rules = null)
        {
            rules ??= StationStaffRules.Current;
            var open = new int[3];
            var close = new int[3];
            for (int d = 0; d < 3; d++) open[d] = int.MaxValue;
            if (timetables != null)
            {
                foreach (Timetable t in timetables)
                {
                    if (t == null) continue;
                    for (int d = 0; d < 3; d++)
                    {
                        foreach (ServicePeriod p in t.Periods((ServiceDay)d))
                        {
                            if (p.HeadwaySeconds <= 0) continue;
                            open[d] = Math.Min(open[d], p.StartMinute);
                            close[d] = Math.Max(close[d], p.EndMinute);
                        }
                    }
                }
            }

            for (int d = 0; d < 3; d++)
            {
                if (close[d] <= 0 || open[d] == int.MaxValue)
                {
                    open[d] = 0;
                    close[d] = 0;
                }
                else
                {
                    open[d] = Math.Max(0, open[d] - Math.Max(0, rules.OpenBeforeFirstMinutes));
                }
            }

            return new StationOpening(open[(int)ServiceDay.Weekday], close[(int)ServiceDay.Weekday], open[(int)ServiceDay.Saturday],
                close[(int)ServiceDay.Saturday], open[(int)ServiceDay.Sunday], close[(int)ServiceDay.Sunday]);
        }

        /// <summary>
        /// A station's posts and jobs (D1): its parts' posts (gate posts only where somebody is on duty), cleaning by area,
        /// extra counters and guards by riders, and a manager from four posts; jobs by the hours it is open.
        /// </summary>
        public static StationStaffPlan Plan(StationStaffInput input, in StationOpening opening, StationStaffRules rules = null, StationPartCosts costs = null)
        {
            rules ??= StationStaffRules.Current;
            costs ??= StationPartCosts.Current;
            int onDuty = input.Count(StationPartKeys.StaffPoint) + input.Count(StationPartKeys.ControlRoom);
            bool staffed = onDuty > 0;

            double posts = 0;
            foreach (KeyValuePair<string, int> p in input.Parts)
            {
                if (!costs.Has(p.Key)) continue;
                float perPart = costs.Part(p.Key).Posts;
                if (perPart <= 0f) continue;
                bool isDuty = p.Key == StationPartKeys.StaffPoint || p.Key == StationPartKeys.ControlRoom;
                if (!isDuty && !staffed) continue;   // gate posts and the like are hired with the staff point
                posts += perPart * p.Value;
            }

            if (staffed)
            {
                if (input.PassengersPerDay > 0 && rules.PassengersPerExtraCounter > 0) posts += input.PassengersPerDay / (double)rules.PassengersPerExtraCounter;
                if (input.PassengersPerDay > 0 && rules.PassengersPerSecurityPost > 0) posts += input.PassengersPerDay / (double)rules.PassengersPerSecurityPost;
            }

            double cleaning = 0;
            if (rules.CleaningM2PerPostOpen > 0) cleaning += input.OpenAreaM2 / rules.CleaningM2PerPostOpen;
            if (rules.CleaningM2PerPostEnclosed > 0) cleaning += input.EnclosedAreaM2 / rules.CleaningM2PerPostEnclosed;

            double hours = opening.HoursPerYear;
            double fte = Math.Max(1, rules.FteHours);
            double cityPosts = posts + (rules.ContractCleaning ? 0 : cleaning);

            int jobs = (int)Math.Round(cityPosts * hours / fte, MidpointRounding.AwayFromZero);
            if (cityPosts >= rules.ManagerFromPosts && rules.ManagerFromPosts > 0f && hours > 0) jobs += 1;
            if (hours <= 0) jobs = 0;
            return new StationStaffPlan((float)cityPosts, jobs, staffed, rules.ContractCleaning ? (float)cleaning : 0f);
        }

        /// <summary>What a ruleset with contract cleaning pays a year for the cleaning posts, cents, at <paramref name="centsPerPostYear"/> (the wage bill of a post: jobs a post needs × a wage; the caller knows the labour market).</summary>
        public static long ContractCleaningCents(in StationStaffPlan plan, long centsPerPostYear) =>
            (long)Math.Round(plan.ContractPosts * (double)centsPerPostYear);

        /// <summary>A year's wages of one contract cleaning post (#1519): the jobs it takes over the station's open hours, each at <paramref name="monthlyWageCents"/> (the labour market's basic wage).</summary>
        public static long CleaningPostCentsPerYear(in StationOpening opening, long monthlyWageCents, StationStaffRules rules = null) =>
            (long)Math.Round(opening.HoursPerYear / Math.Max(1, (rules ?? StationStaffRules.Current).FteHours) * 12.0 * Math.Max(0, monthlyWageCents));

        /// <summary>The jobs an old station hires (X10): its type's own, else the underground ones' flat figure; 0 for none.</summary>
        public static int LegacyJobs(int typeJobs, bool belowGround, StationStaffRules rules = null)
        {
            rules ??= StationStaffRules.Current;
            if (typeJobs > 0) return typeJobs;
            return belowGround ? Math.Max(0, rules.LegacyUndergroundJobs) : 0;
        }

        /// <summary>
        /// A station's state (D3, D5, X9): staffed when it has people on duty (and, when the economy knows, somebody is
        /// hired: <paramref name="workers"/> 0); else unstaffed, or closed when it is underground and no line there is
        /// driverless with remote supervision. <paramref name="hasService"/> false: no line calls, nothing to judge.
        /// </summary>
        public static StationStaffState State(in StationStaffPlan plan, int workers, bool underground, bool driverlessService, bool hasService)
        {
            if (!hasService) return StationStaffState.None;
            bool hired = workers < 0 || plan.Jobs <= 0 || workers > 0;
            if (plan.Staffed && hired) return StationStaffState.Staffed;
            return underground && !driverlessService ? StationStaffState.Closed : StationStaffState.Unstaffed;
        }

        /// <summary>An old station's state: it hires its flat jobs, so it is staffed while somebody is hired (X10). With nobody it is
        /// unstaffed but never closed, underground or not: old stations stay open as they always were until converted (Tiago, 22 Dec 2026).</summary>
        public static StationStaffState LegacyState(int jobs, int workers, bool underground, bool driverlessService, bool hasService)
        {
            if (!hasService) return StationStaffState.None;
            bool hired = jobs > 0 && (workers < 0 || workers > 0);
            return hired ? StationStaffState.Staffed : StationStaffState.Unstaffed;
        }

        /// <summary>Whether a line's gates are checked at a station: not while it is unstaffed or closed (D5); evasion rises (<see cref="EvasionBonusBp"/>).</summary>
        public static bool GatesChecked(StationStaffState state) => state == StationStaffState.Staffed || state == StationStaffState.None;

        /// <summary>Extra fare evasion while a gated line's gates stand open (D5), share of riders in basis points; the fares code adds it to its own.</summary>
        public const int EvasionBonusBp = 1_500;

        /// <summary>Whether the station is shut to the public (D3).</summary>
        public static bool IsClosed(StationStaffState state) => state == StationStaffState.Closed;

        /// <summary>
        /// Whether assisted step-free boarding is available at a call (X9): the station is staffed, or the line has a guard or
        /// conductor and the region lets the train's crew assist (<c>onboard_assist</c>). Lifts do not depend on it (D7).
        /// </summary>
        public static bool AssistAvailable(StationStaffState state, bool lineHasCrew, bool onboardAssist) =>
            state == StationStaffState.Staffed || (onboardAssist && lineHasCrew);

        /// <summary>The people a ruleset's skill mix gives a number of jobs, by skill level.</summary>
        public static int[] Split(int jobs, StationStaffRules rules = null) => AirportCharges.Split(jobs, (rules ?? StationStaffRules.Current).SkillsMilli);

        /// <summary>
        /// The energy a station draws in a year, kWh: its parts' power × duty × hours open, and its area (open, enclosed,
        /// underground with the cooling factor).
        /// </summary>
        public static double EnergyKwhPerYear(StationStaffInput input, in StationOpening opening, StationStaffRules rules = null, StationPartCosts costs = null)
        {
            rules ??= StationStaffRules.Current;
            costs ??= StationPartCosts.Current;
            double kwh = 0;
            double hours = opening.HoursPerYear;
            foreach (KeyValuePair<string, int> p in input.Parts)
            {
                if (!costs.Has(p.Key)) continue;
                PartCost c = costs.Part(p.Key);
                if (c.PowerKw <= 0f) continue;
                kwh += c.PowerKw * (c.DutyBp / 10_000.0) * hours * p.Value;
            }

            double area = input.OpenAreaM2 + input.EnclosedAreaM2;
            if (input.Underground) kwh += area * rules.KwhPerM2Underground * rules.CoolingFactorBp / 10_000.0;
            else kwh += input.OpenAreaM2 * rules.KwhPerM2Open + input.EnclosedAreaM2 * rules.KwhPerM2Enclosed;
            return kwh;
        }
    }

    /// <summary>
    /// The stations on the city's budget (#1377, docs/TRANSIT.md "Station staff"), as <see cref="Transport.PortBudget"/>
    /// has the ports: each station's staff is a public employer on the labour market, and the stations cost their
    /// parts' upkeep (no staff share, X11), their staff's wages and their energy every month, as the recurring cost
    /// <see cref="UpkeepId"/>. Old stations' own upkeep stays with the transport facilities'.
    /// </summary>
    public static class StationBudget
    {
        public const string UpkeepId = "transport.stations";

        /// <summary>Station posts carry ids from here (plus the station's or old facility's persistent id), below the airports'.</summary>
        public const int PostIdBase = 1 << 26;

        /// <summary>Largest id a station's number may add to <see cref="PostIdBase"/>.</summary>
        public const int PostIdLimit = (1 << 27) - PostIdBase;

        public static int PostId(ulong persistentId) => PostIdBase + (int)(persistentId % (ulong)PostIdLimit);

        /// <summary>One station's posts for the labour market; none when it has no jobs.</summary>
        public static bool TryPost(ulong persistentId, MapPoint position, int jobs, OpeningHours hours, StationStaffRules rules, out PublicPost post)
        {
            post = default;
            if (jobs <= 0) return false;
            post = new PublicPost { Id = PostId(persistentId), Position = position, Posts = StationStaffing.Split(jobs, rules), Hours = hours };
            return true;
        }

        /// <summary>The stations' monthly cost, cents: a year of upkeep, contract cleaning and energy over twelve, and the wages of the staff (<paramref name="wages"/> by post id; null: none known) of <paramref name="postIds"/>.</summary>
        public static long MonthlyCents(long yearlyUpkeepCents, long yearlyEnergyCents, IEnumerable<int> postIds, Func<int, long> wages)
        {
            long monthlyWages = 0;
            if (wages != null && postIds != null)
            {
                foreach (int id in postIds) monthlyWages += wages(id);
            }

            return (yearlyUpkeepCents + yearlyEnergyCents) / 12 + monthlyWages;
        }

        /// <summary>A year of energy, cents, at the ruleset's one electricity price (E4).</summary>
        public static long EnergyCents(double kwh) => (long)Math.Round(kwh * EnergyPrices.ElectricityCentsPerKwh);
    }
}
