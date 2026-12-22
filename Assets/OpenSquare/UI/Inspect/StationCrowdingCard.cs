using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>
    /// The crowding warning on a station's card (#1399, A14): one row, shown only while a platform of the station is
    /// crowded (0.45 to 0.28 m² a person: boarding is slower) or full (below 0.28 m²: nobody more goes onto it; they wait in
    /// the concourse or leave). The people are counted by <see cref="StopQueues.Load"/>; an old station's platform has no limit, so no row.
    /// </summary>
    public static class StationCrowdingCard
    {
        public static void Fill(EntityManager em, Entity station, InspectView view)
        {
            if (station == Entity.Null || !em.Exists(station) || !em.HasComponent<Station>(station)) return;
            BusService buses = TransportSystem.Of(em.World)?.Buses;
            if (buses == null) return;
            CrowdingBand worst = CrowdingBand.Comfortable;
            int inConcourse = 0;
            List<Entity> platforms = StationQueries.PlatformsOf(em, station);
            foreach (Entity platform in platforms)
            {
                PlatformLoad? load = buses.Queues.Load((long)PersistentIds.Of(em, platform));
                if (load == null) continue;
                if (load.Value.Band > worst) worst = load.Value.Band;
                inConcourse += load.Value.InConcourse;
            }

            if (worst == CrowdingBand.Crowded)
            {
                // TRANSLATORS: A warning on a station's card: a platform has too many people waiting. Short text: keep the translation short too
                view.Row(IconKind.Warning, Translations.T("Crowded platform"),
                    // TRANSLATORS: The reason under "Crowded platform". {0} is an area, such as "0.45 m²"
                    Translations.T("Less than {0} a person on the busiest part of a platform: boarding is slower. Widen it, add stairs or run more trains",
                        DisplayUnits.PersonArea(PlatformRules.Current.Crowding.Slow)), FactTone.Warning);
            }
            else if (worst == CrowdingBand.Full)
            {
                // TRANSLATORS: A warning on a station's card: a platform is full. Short text: keep the translation short too
                view.Row(IconKind.Warning, Translations.T("Platform full"),
                    inConcourse > 0
                        // TRANSLATORS: The reason under "Platform full". {0} is an area, such as "0.28 m²"
                        ? Translations.T("Less than {0} a person on a platform: nobody more goes onto it, they wait in the concourse. Widen it, add stairs or run more trains",
                            DisplayUnits.PersonArea(PlatformRules.Current.Crowding.Full))
                        // TRANSLATORS: The reason under "Platform full". {0} is an area, such as "0.28 m²"
                        : Translations.T("Less than {0} a person on a platform: nobody more goes onto it, they leave. Widen it, add a concourse or run more trains",
                            DisplayUnits.PersonArea(PlatformRules.Current.Crowding.Full)), FactTone.Bad);
            }
        }
    }
}
