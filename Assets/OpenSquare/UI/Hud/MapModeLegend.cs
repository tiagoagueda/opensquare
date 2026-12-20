using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Territory;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Hosts a map mode's legend (<see cref="MapLegend"/>) as a HUD panel: up
    /// while the map mode is on, with one row per colour the map mode draws
    /// (issue #479). The rows are read when the map mode comes on, so a new
    /// map (its own neighbours) and a new language are followed. The map
    /// mode's own registration stays where it is.
    /// </summary>
    public static class MapModeLegend
    {
        /// <summary>One row: the colour the map mode draws, and its name (already translated).</summary>
        public static MapLegend.Entry Row(Color colour, string name) => new MapLegend.Entry { Colour = colour, Name = name };

        /// <summary>Registers the legend's panel and keeps it up while <paramref name="shown"/> is true.</summary>
        public static void Host(MapLegend legend, string panelId, Func<bool> shown, Func<IEnumerable<MapLegend.Entry>> rows)
        {
            legend.Root.SetShown(false);
            HudRegistry.Register(new HudPanel { Id = panelId, Root = legend.Root });
            bool was = false;
            legend.Root.schedule.Execute(() =>
            {
                bool on = shown();
                if (on && !was) legend.SetEntries(rows());
                was = on;
                legend.Root.SetShown(on);
            }).Every(250);
        }

        /// <summary>The deposits of the resources map mode: each kind in its colour, most valuable first.</summary>
        public static IEnumerable<MapLegend.Entry> ResourceRows() =>
            GeologyUnits.ByValue.Select(kind => Row(GeologyLayer.Colour(kind), Translations.T(GeologyUnits.Label(kind))));

        /// <summary>The protected areas map mode: the kind a cell shows first (nature, then heritage, then flood plain).</summary>
        public static IEnumerable<MapLegend.Entry> ProtectedRows() => new[]
        {
            // TRANSLATORS: A row in a panel in the map mode legend. Short text: keep the translation short too
            Row(ProtectedAreas.Colour(ProtectedKind.Nature), Translations.T("Nature reserve")),
            // TRANSLATORS: A row in a panel in the map mode legend. Short text: keep the translation short too
            Row(ProtectedAreas.Colour(ProtectedKind.Heritage), Translations.T("Heritage")),
            // TRANSLATORS: A row in a panel in the map mode legend. Short text: keep the translation short too
            Row(ProtectedAreas.Colour(ProtectedKind.FloodPlain), Translations.T("Flood plain")),
        };

        /// <summary>The municipality map mode: the governed municipality, then each neighbour in its own colour.</summary>
        public static IEnumerable<MapLegend.Entry> TerritoryRows()
        {
            if (!MapSession.HasMap) yield break;
            TerrainMap map = MapSession.Current;
            // TRANSLATORS: A row in a panel in the map mode legend. Short text: keep the translation short too
            yield return Row(TerritoryLayer.Colour(TerritorySet.Governed), Translations.T("Your municipality"));
            foreach (Municipality m in map.Territory.All)
            {
                if (!TerritorySet.IsNeighbour(m.Number)) continue;
                // TRANSLATORS: A row in a panel in the map mode legend. Short text: keep the translation short too
                yield return Row(TerritoryLayer.Colour(m.Number), TerritoryLayer.NameOf(map, m.Number) ?? Translations.T("Neighbour"));
            }
        }
    }
}
