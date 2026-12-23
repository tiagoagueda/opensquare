using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The home standard map mode (issue #660; docs/design/LAND.md "Home
    /// standards"): how well the homes round each place are served and looked
    /// after, from bare to fine. It only reads the city, and the district
    /// panel's average comes from the same map (<see cref="Current"/>).
    /// </summary>
    public static class HomeStandardOverlay
    {
        /// <summary>The map mode's id, which the building card opens.</summary>
        public const string Id = "home-standard";

        /// <summary>Real seconds a built map is used before it is built again.</summary>
        const float RefreshSeconds = 5f;

        static LayerLens<HomeStandardMap> s_Lens;
        static HomeStandardMap s_Map;
        static World s_For;
        static float s_BuiltAt = float.MinValue;

        public static void Register()
        {
            s_Lens ??= new LayerLens<HomeStandardMap>
            {
                Id = "home-standard", Icon = IconKind.Home, LayerName = HomeStandardMap.LayerName, CellMetres = HomeStandardMap.CellMetres,
                Data = Current,
                Paint = (map, layer) => map.Paint(layer),
                Ramp = _ => HomeStandardMap.Ramp(),
                Entries = Entries,
                Note = Note,
            };
            // TRANSLATORS: A map mode: how well homes are served and looked after. Short text: keep the translation short too
            s_Lens.ListAs("Home standard");
        }

        /// <summary>The city's homes by standard, counted again when the last count is older than <see cref="RefreshSeconds"/>.</summary>
        public static HomeStandardMap Current(EntityManager em)
        {
            if (s_Map == null || s_For != em.World || Time.realtimeSinceStartup - s_BuiltAt >= RefreshSeconds)
            {
                s_Map = new HomeStandardMap(Spots(em));
                s_For = em.World;
                s_BuiltAt = Time.realtimeSinceStartup;
            }

            return s_Map;
        }

        static List<HomeStandardSpot> Spots(EntityManager em)
        {
            var spots = new List<HomeStandardSpot>();
            using EntityQuery query = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<HomeStandard>() },
                None = new[] { ComponentType.ReadOnly<UnderDemolition>() },
            });
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            using NativeArray<HomeStandard> standards = query.ToComponentDataArray<HomeStandard>(Allocator.Temp);
            for (int i = 0; i < buildings.Length; i++)
            {
                float2 at = buildings[i].Footprint.Centre;
                spots.Add(new HomeStandardSpot(at.x, at.y, buildings[i].Homes, standards[i].Level));
            }

            return spots;
        }

        static IEnumerable<MapLegend.Entry> Entries(HomeStandardMap map, NumberRamp ramp)
        {
            for (int level = HomeStandards.Top; level >= 0; level--)
            {
                yield return new MapLegend.Entry
                {
                    Colour = NumberLegend.ColourOf(ramp.Rgb(HomeStandardMap.Painted(level))),
                    Name = Translations.T(HomeStandards.NameOf((HomeLevel)level)),
                };
            }

            yield return new MapLegend.Entry { Colour = UiColours.Clear, Name = Translations.T("Nobody lives here") };
        }

        /// <summary>An average level as the interface writes it: "3.2 of 5".</summary>
        public static string MeanText(double mean) =>
            // TRANSLATORS: How well homes are served, on average. {0} is the average level, such as 3.2; {1} is the highest level, 5
            double.IsNaN(mean) ? "–" : Translations.T("{0} of {1}", mean.ToString("0.0", Translations.Culture), HomeStandards.Top);

        static string Note(HomeStandardMap map, float2 at)
        {
            if (map.City.Homes == 0) return Translations.T("No homes have been looked at yet.");
            HomeStandardArea here = map.At(at.x, at.y);
            string place = here.Homes == 0
                // TRANSLATORS: A text in the home standard map mode. {0} is a length
                ? Translations.T("Where the camera looks: nobody lives within {0}.", DisplayUnits.Length(HomeStandardMap.Radius))
                // TRANSLATORS: A text in the home standard map mode. {0} is the average level, such as "3.2 of 5"; {1} is a number of homes
                : Translations.T("Where the camera looks: {0} on average ({1} homes).", MeanText(here.Mean), DisplayUnits.Count(here.Homes));
            // TRANSLATORS: A text in the home standard map mode. {0} is the average level, such as "3.2 of 5"
            return place + "\n" + Translations.T("City: {0}. Click a building to see what its homes need.", MeanText(map.City.Mean));
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Lens = null;
            s_Map = null;
            s_For = null;
            s_BuiltAt = float.MinValue;
        }
    }
}
