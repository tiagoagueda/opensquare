using System;
using System.Linq;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Territory;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Places manager's Territory tab (issue #490): the governed municipality and each neighbour, with its
    /// residents and whether it is summed, governed in full or merged in, which was the console's <c>territory</c>.
    /// Proposing a merger goes through politics (<see cref="MergeNeighbourCommand"/>); annexing land is the Annex
    /// land tool's brush; governing a neighbour in full is god mode's (<see cref="GovernNeighbourCommand"/>), and the sides
    /// of the road and track in each one the scenario editor's and god mode's (<see cref="DrivingSideHud.AreaButtons"/>, #1729).
    /// </summary>
    public static class TerritoryView
    {
        const int RefreshMs = 2000;

        /// <summary>The tab's page: built now, and again when the neighbours change while it is shown.</summary>
        public static void Build(VisualElement into)
        {
            var page = Ui.Box("os-col", "os-territory");
            into.Add(page);
            string shown = null;
            void Fill()
            {
                string now = Signature();
                if (now == shown) return;
                shown = now;
                page.Clear();
                Rows(page, () => page.schedule.Execute(Fill).StartingIn(300)); // a click shows without waiting for the next refresh
            }

            Fill();
            page.schedule.Execute(Fill).Every(RefreshMs); // only while the tab is shown
        }

        static bool TryNeighbours(TerrainMap map, out NeighbourSet neighbours)
        {
            neighbours = NeighbourSession.Of(map);
            if (neighbours != null) return true;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return false;
            using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (q.CalculateEntityCount() != 1) return false;
            neighbours = NeighbourSession.For(map, map.Territory, q.GetSingleton<SimClock>().WorldSeed);
            return neighbours != null;
        }

        /// <summary>What the page shows, to build it again only when that changes.</summary>
        static string Signature()
        {
            if (!MapSession.HasMap) return string.Empty;
            TerrainMap map = MapSession.Current;
            var b = new StringBuilder();
            b.Append(GovernanceSession.LocalMay(Permissions.PoliticsTerritory)).Append(Translations.Language).Append(DrivingSideEdits.Allowed(GameSession.IsScenarioEditor));
            TryNeighbours(map, out NeighbourSet neighbours);
            foreach (Municipality m in map.Territory.All)
            {
                NeighbourMunicipality n = neighbours?.Find(m.Number);
                b.Append('|').Append(m.Number).Append(':').Append(n == null ? -1 : n.Population).Append(n != null && n.Governed).Append(m.Sides.GetHashCode());
            }

            return b.ToString();
        }

        static void Rows(VisualElement page, Action refresh)
        {
            if (!MapSession.HasMap)
            {
                page.Add(Ui.Text("No map is open.", "os-dim"));
                return;
            }

            TerrainMap map = MapSession.Current;
            TerritorySet territory = map.Territory;
            // TRANSLATORS: A text in the territory view. Short text: keep the translation short too
            string governed = TerritoryLayer.NameOf(map, TerritorySet.Governed) ?? Translations.T("the municipality");
            var top = Ui.Box("os-row");
            top.Add(new Icon(IconKind.Mayor).Classes("os-lead"));
            top.Add(Ui.Raw(governed, "os-politics-name", "os-grow"));
            if (territory.Kind == TerritoryKind.Whole) top.tooltip = Translations.T("Governed: the whole map.");
            page.Add(top);
            bool sides = DrivingSideEdits.Allowed(GameSession.IsScenarioEditor); // #1729
            if (sides && territory.GovernedMunicipality != null) page.Add(DrivingSideHud.AreaButtons(territory.GovernedMunicipality, refresh));

            TryNeighbours(map, out NeighbourSet neighbours);
            bool god = GameSetup.Current?.Has(Cheats.GodModeGovernment) ?? false;
            bool may = GovernanceSession.LocalMay(Permissions.PoliticsTerritory);
            bool any = false;
            foreach (Municipality m in territory.All.OrderBy(x => x.Number))
            {
                if (m.Number == TerritorySet.Governed) continue;
                any = true;
                byte number = m.Number;
                NeighbourMunicipality n = neighbours?.Find(number);
                var row = Ui.Box("os-row", "os-econ-line");
                row.Add(new Icon(IconKind.District).Classes("os-lead-sm"));
                // TRANSLATORS: A text in the territory view (element os-grow). Short text: keep the translation short too
                row.Add(Ui.Raw(string.IsNullOrEmpty(m.Name) ? Translations.T("Neighbouring municipality") : m.Name, "os-grow"));
                if (n == null)
                {
                    row.Add(Ui.Raw(Translations.T("merged into the municipality"), "os-small", "os-dim"));
                    page.Add(row);
                    if (sides) page.Add(DrivingSideHud.AreaButtons(m, refresh));
                    continue;
                }

                var people = Ui.Raw(DisplayUnits.Count(n.Population), "os-small");
                // TRANSLATORS: A tooltip in the territory view. Short text: keep the translation short too
                Ui.LocaliseTooltip(people, "Residents");
                row.Add(people);
                if (n.Governed)
                {
                    var full = new Icon(IconKind.Check) { tooltip = Translations.T("Governed, simulated in full") }.Classes("os-icon-sm");
                    full.pickingMode = PickingMode.Position;
                    row.Add(full);
                }
                else
                {
                    Button merge = Ui.IconButton(IconKind.Handshake, "Propose merging with it: its assembly and then politics decide", () => CommandQueue.Enqueue(new MergeNeighbourCommand(number)), "os-quiet");
                    merge.name = "territory.merge." + number;
                    merge.SetEnabled(may);
                    row.Add(merge);
                }

                if (god)
                {
                    bool govern = !n.Governed;
                    Button full = Ui.IconButton(govern ? IconKind.Eye : IconKind.EyeOff, govern ? "God mode: govern it and simulate it in full" : "God mode: sum it again",
                        () => CommandQueue.Enqueue(new GovernNeighbourCommand(number, govern)), "os-quiet");
                    full.name = "territory.govern." + number;
                    row.Add(full);
                }

                page.Add(row);
                if (sides) page.Add(DrivingSideHud.AreaButtons(m, refresh));
            }

            if (!any) page.Add(Ui.Text("The municipality is the whole map: there are no neighbours.", "os-dim", "os-wrap"));

            // Annexing land is drawn on the map with the Annex land tool's brush.
            HudTool annex = HudRegistry.Tools.FirstOrDefault(t => t.Id == "planning.annex");
            if (annex != null && any)
            {
                Button draw = Ui.Button("Annex land: brush over a neighbour's land", () => annex.Toggle(), "os-quiet");
                draw.name = "territory.annex";
                draw.SetEnabled(may);
                page.Add(draw);
            }
        }
    }
}
