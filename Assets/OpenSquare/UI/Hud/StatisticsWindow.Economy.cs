using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.UI.Economy;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Economy tab's two snapshots of now, each with a button to its map mode: the residents working in the
    /// neighbouring towns (issue #682) and the firms that need help, by kind of need (issue #753).
    /// No history is kept for them, so nothing is saved.
    /// </summary>
    public sealed partial class StatisticsWindow
    {
        /// <summary>Most towns given a tile of their own.</summary>
        const int OutCommuterTowns = 8;

        /// <summary>A tile whose tooltip is already text, not a string to look up (names of towns, kinds of need).</summary>
        static void NamedTile(VisualElement row, IconKind icon, string value, string tooltip)
        {
            var stat = Ui.Box("os-stat", "os-econ-stat");
            stat.Add(new Icon(icon));
            stat.Add(Ui.Raw(value, "os-stat-value"));
            stat.tooltip = tooltip;
            row.Add(stat);
        }

        static void ShowOnMap(VisualElement body, string lensId)
        {
            HudOverlay lens = HudRegistry.Overlays.FirstOrDefault(o => o.Id == lensId);
            if (lens == null) return;
            Button show = Ui.Button("Show on the map", () => InspectPanel.ShowLens(lens), "os-frame-action");
            show.name = "stats-lens-" + lensId;
            body.Add(show);
        }

        void FillEconomyLenses(VisualElement body, EconomyWorld world)
        {
            List<OutCommuterRegion> towns = world.OutCommutersByRegion();
            Heading(body, IconKind.Residents, "Residents working in other towns");
            if (towns.Count == 0)
            {
                Note(body, "Nobody from the city works in another town.");
            }
            else
            {
                VisualElement row = Stats(body);
                NamedTile(row, IconKind.Residents, DisplayUnits.Count(towns.Sum(t => t.Workers)), Translations.T("Residents working in other towns"));
                foreach (OutCommuterRegion t in towns.Take(OutCommuterTowns))
                {
                    string name = t.RegionId >= 0 && t.RegionId < world.Regions.Count ? world.Regions[t.RegionId].Name : string.Empty;
                    NamedTile(row, IconKind.Transport, DisplayUnits.Count(t.Workers), name);
                }

                ShowOnMap(body, "out-commuters");
            }

            List<FirmNeed> needs = world.FirmsInNeed(int.MaxValue);
            Heading(body, IconKind.Warning, "Firms that need help");
            if (needs.Count == 0)
            {
                Note(body, "No firm is short of workers or customers.");
                return;
            }

            int[] counts = FirmNeedLists.CountByKind(needs);
            VisualElement kinds = Stats(body);
            foreach (FirmNeedKind kind in System.Enum.GetValues(typeof(FirmNeedKind)))
            {
                if (counts[(int)kind] == 0) continue;
                NamedTile(kinds, EconomyPanels.NeedIcon(kind), DisplayUnits.Count(counts[(int)kind]), EconomyPanels.NeedKindName(kind));
            }

            ShowOnMap(body, "firms-in-need");
        }
    }
}
