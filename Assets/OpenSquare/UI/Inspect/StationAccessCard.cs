using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Stations;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The accessibility mark on a station's card (#1391, plan P5): one row with a pictogram and a word, the reason on
    /// mouse-over. Worked out by <see cref="StationWalks.RefreshMarks"/> from the walk graph and the boarding at each
    /// platform. The stop card shows it for an old station's facility; the station tool's card calls <see cref="Fill"/>
    /// for a drawn station.
    /// </summary>
    public static class StationAccessCard
    {
        /// <summary>The row for <paramref name="station"/>'s mark; nothing while it is not worked out.</summary>
        public static void Fill(EntityManager em, Entity station, InspectView view)
        {
            if (station == Entity.Null || !em.Exists(station) || !em.HasComponent<Station>(station)) return;
            switch (em.GetComponentData<Station>(station).Access)
            {
                case StationAccess.StepFree:
                    // TRANSLATORS: The accessibility mark on a station's card. Short text: keep the translation short too
                    view.Row(IconKind.CheckCircle, Translations.T("Step-free"),
                        Translations.T("Every platform has a step-free way from the street, and the trains board level"), FactTone.Good);
                    break;
                case StationAccess.Assisted:
                    // TRANSLATORS: The accessibility mark on a station's card: step-free with a ramp put out by staff or the train's crew. Short text: keep the translation short too
                    view.Row(IconKind.CheckCircle, Translations.T("Step-free, assisted"),
                        Translations.T("Every platform has a step-free way from the street; where the trains do not board level, staff or the crew put out a ramp, which takes about a minute"));
                    break;
                case StationAccess.Partial:
                    // TRANSLATORS: The accessibility mark on a station's card. Short text: keep the translation short too
                    view.Row(IconKind.Warning, Translations.T("Partly step-free"),
                        Translations.T("Some platforms have no step-free way from the street, or their trains do not board level: add lifts or ramps"), FactTone.Warning);
                    break;
                case StationAccess.Steps:
                    // TRANSLATORS: The accessibility mark on a station's card. Short text: keep the translation short too
                    view.Row(IconKind.Warning, Translations.T("Not step-free"),
                        Translations.T("No platform has a step-free way from the street: people who need one go elsewhere. Add lifts or ramps"), FactTone.Bad);
                    break;
            }
        }

        /// <summary>
        /// "Convert to preset" on an old station's card (#1396, A4, X3): one picture button, its name on mouse-over, shown
        /// while a preset rebuilds the station's type and it is not converted yet (<see cref="LegacyStations.CanConvert"/>).
        /// Free and not undone; sends a <see cref="ConvertStationCommand"/>.
        /// </summary>
        public static void FillConvert(EntityManager em, Entity facility, InspectView view)
        {
            if (!LegacyStations.CanConvert(em, facility)) return;
            Unity.Mathematics.float3 at = em.GetComponentData<Simulation.Transport.TransportFacility>(facility).Position;
            var button = new Button(() => CommandQueue.Enqueue(new ConvertStationCommand(at, 2f)));
            button.AddToClassList("os-icon-button");
            button.Add(new Icon(IconKind.Building));
            // TRANSLATORS: A button's tooltip on an old station's card: rebuilds it from platforms and station parts (free). Short text: keep the translation short too
            button.tooltip = Translations.T("Rebuild from station parts (free)");
            var row = Ui.Box("os-row", "os-inspect-row");
            row.Add(button);
            view.Add(row);
        }

        /// <summary>The station an old facility stands for (its legacy platforms' station), or null.</summary>
        public static Entity StationOfFacility(EntityManager em, Entity facility)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Station>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (em.GetComponentData<Station>(e).Facility == facility) return e;
            }

            return Entity.Null;
        }
    }
}
