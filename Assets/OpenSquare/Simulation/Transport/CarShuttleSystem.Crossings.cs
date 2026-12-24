using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class CarShuttleSystem
    {
        /// <summary>Ticks between two looks at the through traffic (five seconds: an hour of the calendar at a month an hour).</summary>
        public const int CrossingTicks = 5 * SimConstants.TicksPerSecond;

        /// <summary>A drive from the map edge to a terminal, for the queue to expect: metres of road a metre, and metres a second.</summary>
        const float RoadDetour = 1.3f, RoadSpeed = 22f;

        /// <summary>The through traffic from beyond the map over the crossing the shuttles serve (issue #1414, saved, <see cref="CrossingSaveSection"/>).</summary>
        public CrossingDemand Crossings { get; } = new CrossingDemand();

        readonly List<CrossingStart> m_CrossingStarts = new List<CrossingStart>();
        readonly List<(int line, ShuttleVehicle kind, bool booked)> m_CrossingsAtGate = new List<(int, ShuttleVehicle, bool)>();
        readonly Dictionary<(int line, int from), int> m_OnTheWay = new Dictionary<(int, int), int>();

        // The day the season's weights were last worked out for, and those weights.
        int m_CrossingDay = int.MinValue;
        CrossingMoment m_Moment;

        // The vehicles that got to a terminal pay and are counted.
        void SettleCrossings(BusService buses, int scale)
        {
            m_CrossingsAtGate.Clear();
            Journeys.TakeCrossings(m_CrossingsAtGate);
            foreach ((int number, ShuttleVehicle kind, bool booked) in m_CrossingsAtGate)
            {
                if (!booked)
                {
                    Crossings.TurnedAway(kind, scale);
                    continue;
                }

                // Its place stands for as many vehicles as the train does for trains, and each pays (#1581).
                Crossings.CheckedIn(kind, scale);
                Records.Carry(kind, scale);
                buses?.ChargeFare(number, CarriedVehicles.FareCents(Shuttles.FareOf(Shuttles.Find(number), kind), 1, scale));
            }

            Records.Crossed(Crossings.Month, Crossings.ThisMonth);
        }

        // Those that got to a terminal since the last step; then every few seconds more set off.
        void KeepCrossings(in SimClock clock, BusService buses)
        {
            int scale = TimeScale;
            SettleCrossings(buses, scale);
            if (clock.Tick % (ulong)CrossingTicks != 0) return;
            CrossingDemandRules rules = Shuttles.Rules.Crossing;
            if (rules != null && rules.Any) KeepCrossingDay((int)clock.DayNumber);
            m_Moment.CalendarMs = clock.CalendarMs;
            m_Moment.TimeScale = scale;
            m_Moment.Tick = clock.Tick;
            m_Moment.TicksPerSecond = SimConstants.TicksPerSecond;
            m_OnTheWay.Clear();
            foreach (ShuttleJourney j in Journeys.Journeys.Values)
            {
                if (j.Leg != ShuttleLeg.ToTerminal) continue;
                m_OnTheWay.TryGetValue((j.Line, j.From), out int n);
                m_OnTheWay[(j.Line, j.From)] = n + j.Count;
            }

            m_CrossingStarts.Clear();
            Crossings.Step(Shuttles, rules, m_Moment, OnTheWay, m_CrossingStarts);
            foreach (CrossingStart s in m_CrossingStarts)
            {
                ShuttleLine line = Shuttles.Find(s.Line);
                if (line == null || !m_Ends.TryGetValue(s.Line, out var ends)) continue;
                Journeys.StartCrossing(Shuttles, s.Kind, s.Line, s.From, EdgeOf(line, s.From), s.From == 0 ? ends.gate0 : ends.gate1, line.Beyond == s.From, EdgeOf(line, 1 - s.From), clock.Tick);
            }

            // Those with no road to drive are at the terminal already: settled now, so nothing is left over for a save.
            SettleCrossings(buses, scale);
        }

        void KeepCrossingDay(int day)
        {
            if (day == m_CrossingDay) return;
            m_CrossingDay = day;
            Core.Sky.Climate climate = Core.Sky.SkySession.Climate;
            bool southern = TourismSeason.Southern(Core.Sky.SkySession.Latitude);
            bool holiday = SchoolCalendar.Current.IsSchoolHoliday(day);
            m_Moment.LeisureDay = CrossingSeason.DayWeight(false, day, climate, southern, holiday);
            m_Moment.LorryDay = CrossingSeason.DayWeight(true, day, climate, southern, holiday);
            (m_Moment.LeisureYear, m_Moment.LorryYear) = CrossingSeason.YearWeights(GameCalendar.YearOf(day * GameCalendar.MsPerDay), climate, southern,
                d => SchoolCalendar.Current.IsSchoolHoliday(d));
        }

        (int vehicles, float seconds) OnTheWay(int number, int from)
        {
            m_OnTheWay.TryGetValue((number, from), out int vehicles);
            if (vehicles == 0) return (0, 0f);
            ShuttleLine line = Shuttles.Find(number);
            float2 gate = from == 0 ? new float2(line.X0, line.Z0) : new float2(line.X1, line.Z1);
            float seconds = EdgeOf(line, from) is float2 edge ? math.distance(edge, gate) * RoadDetour / RoadSpeed : 0f;
            return (vehicles, seconds);
        }

        /// <summary>
        /// Where the through traffic of an end of a line comes onto the map and leaves it: the nearest road out of the map
        /// that is nearer to this end than to the other. Null when there is none, or the end is itself beyond the map: the
        /// traffic is then first seen, and last seen, at the terminal.
        /// </summary>
        static float2? EdgeOf(ShuttleLine line, int end)
        {
            EconomyWorld economy = EconomySession.Current;
            if (economy == null || line.Beyond == end) return null;
            float2 here = end == 0 ? new float2(line.X0, line.Z0) : new float2(line.X1, line.Z1);
            float2 there = end == 0 ? new float2(line.X1, line.Z1) : new float2(line.X0, line.Z0);
            float2? best = null;
            float nearest = float.PositiveInfinity;
            foreach (ExternalLink l in economy.Links)
            {
                // A one-way road out brings nobody in, as for the people from outside (OutsideVisitorSystem).
                if (l.View.Mode != TransportMode.Road || l.View.CommutersPerDay < 0) continue;
                var at = new float2(l.View.Position.X, l.View.Position.Z);
                float d = math.distancesq(at, here);
                if (d >= nearest || d >= math.distancesq(at, there)) continue;
                nearest = d;
                best = at;
            }

            return best;
        }
    }
}
