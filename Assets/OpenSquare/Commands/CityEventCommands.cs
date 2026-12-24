using OpenSquare.Core.Festivities;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Services;
using OpenSquare.Simulation.Services;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Lets one of the region's city events be held or not (issue #761), from
    /// its next day on. A municipal service's level, so it needs
    /// <see cref="Permissions.ServicesLevel"/>.
    /// </summary>
    public sealed class SetCityEventCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly string EventId;
        public readonly bool On;

        public bool Done { get; private set; }

        public SetCityEventCommand(string eventId, bool on)
        {
            EventId = eventId;
            On = on;
        }

        public string Permission => Permissions.ServicesLevel;

        public string Validate() => CommandLimits.Given("EventId", EventId);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (RegionCalendars.FindEvent(EventId) == null) return;
            CityEventSystem.Log(entityManager).SetOn(EventId, On);
            Done = true;
        }
    }

    /// <summary>
    /// Picks the square or park that holds a city event (issue #761); 0 lets
    /// the game pick. Refused for a place of a kind the event is not held in.
    /// </summary>
    public sealed class SetCityEventHostCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly string EventId;

        /// <summary>The service building's id, or 0.</summary>
        public readonly int HostId;

        public bool Done { get; private set; }

        /// <summary>Why it was refused (translatable, <see cref="Translations.Mark"/>), or null.</summary>
        public string Reason { get; private set; }

        public SetCityEventHostCommand(string eventId, int hostId)
        {
            EventId = eventId;
            HostId = hostId < 0 ? 0 : hostId;
        }

        public string Permission => Permissions.ServicesLevel;

        public string Validate() => CommandLimits.First(CommandLimits.Given("EventId", EventId), CommandLimits.Range("HostId", (long)HostId, 0, int.MaxValue));

        public void Apply(EntityManager entityManager, ulong tick)
        {
            CityEventSpec spec = RegionCalendars.FindEvent(EventId);
            if (spec == null) return;
            if (HostId > 0)
            {
                ServiceType type = ServiceBuildings.TryFind(entityManager, HostId, out _, out ServiceBuilding b) ? ServiceRegistry.Current.Find(b.TypeKey) : null;
                bool holds = false;
                foreach (string place in spec.Places) holds |= type != null && type.Holds == place;
                if (!holds)
                {
                    Reason = Translations.Mark("This event cannot be held there.");
                    return;
                }
            }

            CityEventSystem.Log(entityManager).SetHost(EventId, HostId);
            Done = true;
        }
    }
}
