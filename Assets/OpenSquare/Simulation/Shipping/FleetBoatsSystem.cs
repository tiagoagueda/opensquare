using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Simulation.Shipping
{
    /// <summary>
    /// The fleets whose ships are boats on the water (issue #955): the ferry
    /// lines' vessels (<see cref="Ferries"/>, saved with the boats by
    /// <see cref="ShippingSaveSection"/>) and the sea services' cargo ships
    /// (<see cref="SeaFreightBoats"/>, whose fleet the freight carrier keeps).
    /// </summary>
    public static class FleetBoats
    {
        /// <summary>The ferry lines' vessels.</summary>
        public static readonly FerryBoats Ferries = new FerryBoats();

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Ferries.Clear();
    }

    /// <summary>
    /// Each movement tick, after the boats have moved (<see cref="ShippingSystem"/>),
    /// tells the fleets where their boats got to and sends them on (issue
    /// #955): the cargo ships' fleet advances with its boats
    /// (<see cref="TrafficFreightCarrier.StepSeaBoats"/>), and the ferry lines'
    /// vessels keep their timetables (<see cref="FerryBoats.Step"/>), the lines
    /// read again when they change and once a game minute (whether each runs now).
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(ShippingSystem))]
    public partial class FleetBoatsSystem : SystemBase
    {
        readonly List<FerryBoats.Line> m_Lines = new List<FerryBoats.Line>();
        uint m_FerryVersion = uint.MaxValue;
        long m_Minute = long.MinValue;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            if (!MapSession.HasMap || !ShippingSession.HasNetwork)
            {
                return;
            }

            SimClock clock = SystemAPI.GetSingleton<SimClock>();

            // The cargo ships: their fleet hears where its boats are and sends them on.
            World.GetExistingSystemManaged<TrafficSystem>()?.Freight?.StepSeaBoats(clock.Tick);

            // The ferry lines' vessels.
            KeepLines(clock.CalendarMs);
            FleetBoats.Ferries.Step(ShippingSession.Traffic, m_Lines, clock.Tick);
        }

        /// <summary>The ferry lines as their vessels need them: read again when they change, and each game minute (a loaded game, whether each runs now).</summary>
        void KeepLines(long calendarMs)
        {
            EntityManager em = EntityManager;
            uint version = FerryEditor.Version(em);
            long minutes = calendarMs / GameCalendar.MsPerMinute;
            if (version == m_FerryVersion && minutes == m_Minute)
            {
                return;
            }

            m_FerryVersion = version;
            m_Minute = minutes;
            m_Lines.Clear();
            long day = GameCalendar.DayNumber(calendarMs);
            int minute = (int)((calendarMs - day * GameCalendar.MsPerDay) / GameCalendar.MsPerMinute);
            ServiceDay serviceDay = Timetable.DayOf((int)day, Core.People.PublicHolidayCalendar.Current.IsHoliday((int)day));
            foreach ((Entity e, FerryLine line) in FerryEditor.Lines(em))
            {
                FerryType type = FerryCatalog.Type(line.TypeId);
                if (type == null)
                {
                    continue;
                }

                FerryRoute route = FerryEditor.Route(em, e);
                if (route.Piers < 2)
                {
                    continue;
                }

                Timetable timetable = FerryEditor.TimetableOf(em, e, type);
                m_Lines.Add(new FerryBoats.Line
                {
                    Number = line.Number,
                    Type = type,
                    Route = route,
                    Vessels = FerryService.Vessels(type, route.SectionMetres, timetable),
                    Running = timetable.HeadwayAt(serviceDay, minute) > 0,
                });
            }
        }
    }
}
