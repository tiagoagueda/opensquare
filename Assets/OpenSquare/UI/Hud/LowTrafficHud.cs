using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Traffic;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Low-traffic neighbourhoods (issue #735): the drawing tool in the roads menu with the kind of
    /// filter, and the map mode, whose legend lists the neighbourhoods: the traffic on their streets
    /// before and now, and a button that takes each away.
    /// </summary>
    static class LowTrafficHud
    {
        static MapLegend s_Legend;

        public static void Register(RoadTool road)
        {
            HudRegistry.Register(new HudTool
            {
                Id = "road.low-traffic", Group = "Roads", Order = 0, Name = "Low-traffic neighbourhood: keep through traffic out", Icon = IconKind.Road, LucideIcon = "trees",
                PutsUpBuildings = () => false,
                IsActive = () => road != null && road.CurrentMode == RoadTool.Mode.LowTraffic,
                Toggle = () => road.SetMode(road.CurrentMode == RoadTool.Mode.LowTraffic ? RoadTool.Mode.None : RoadTool.Mode.LowTraffic),
                Hint = () => road.Hint(),
            });

            void Option(string id, [Localised] string name, string icon, bool busGates, int place) => HudRegistry.Register(new HudMenuOption
            {
                Id = id, Group = "Roads", Row = "low-traffic", Order = place, Name = name, LucideIcon = icon,
                IsSelected = () => RoadTool.LowTrafficBusGates == busGates,
                Select = () =>
                {
                    RoadTool.LowTrafficBusGates = busGates;
                    if (road.CurrentMode != RoadTool.Mode.LowTraffic) road.SetMode(RoadTool.Mode.LowTraffic);
                },
            });

            Option("road.low-traffic.bollards", "Bollards, with bus gates only where bus lines run", "cylinder", false, 360);
            Option("road.low-traffic.bus-gates", "Bus gates on every filtered street", "bus-front", true, 361);

            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A map mode and the title of its legend: areas whose streets are closed to through traffic with bollards and bus gates
                Id = "low-traffic", Name = "Low-traffic neighbourhoods", Icon = IconKind.Road,
                IsShown = () => LowTrafficView.Shown,
                Show = shown => LowTrafficView.Shown = shown,
            });

            // Registered again (a new HUD): the old legend leaves the screen.
            s_Legend?.Root.RemoveFromHierarchy();
            // TRANSLATORS: A map mode and the title of its legend: areas whose streets are closed to through traffic with bollards and bus gates
            var legend = new MapLegend(IconKind.Road, "Low-traffic neighbourhoods", () => Close(road), lens: "low-traffic");
            s_Legend = legend;
            var list = new VisualElement();
            legend.AddBelow(list);
            string language = null;
            ColourPalette palette = ColourPalettes.Current;
            uint revision = uint.MaxValue;
            int looks = -1;
            LowTrafficSchemes of = null;

            void Refresh()
            {
                legend.Root.SetShown(LowTrafficView.Visible);
                if (!LowTrafficView.Visible || !MapSession.HasMap) return;
                LowTrafficSchemes schemes = MapSession.Current.LowTrafficSchemes;
                bool words = language != Translations.Language || palette != ColourPalettes.Current;
                if (words)
                {
                    language = Translations.Language;
                    palette = ColourPalettes.Current;
                    legend.SetEntries(new[]
                    {
                        // TRANSLATORS: A row of a map legend. Short text: keep the translation short too
                        new MapLegend.Entry { Colour = LowTrafficView.StreetColour, Name = Translations.T("No through traffic") },
                        // TRANSLATORS: A row of a map legend: bollards across a street. Short text: keep the translation short too
                        new MapLegend.Entry { Colour = LowTrafficView.BollardColour, Name = Translations.T("Bollards") },
                        // TRANSLATORS: A row of a map legend: a place only buses may drive through. Short text: keep the translation short too
                        new MapLegend.Entry { Colour = LowTrafficView.BusGateColour, Name = Translations.T("Bus gate") },
                    });
                }

                if (!words && of == schemes && revision == schemes.Revision && looks == LowTrafficView.Looks) return;
                of = schemes;
                revision = schemes.Revision;
                looks = LowTrafficView.Looks;
                List(list, schemes);
            }

            legend.Root.schedule.Execute(Refresh).Every(250);
            Refresh();
            HudRegistry.Register(new HudPanel { Id = "low-traffic.legend", Root = legend.Root });
        }

        static void List(VisualElement list, LowTrafficSchemes schemes)
        {
            list.Clear();
            foreach (LowTrafficScheme scheme in schemes.All)
            {
                LowTrafficView.Now.TryGetValue(scheme.Id, out StreetFlow now);
                VisualElement row = Ui.Box("os-row");
                row.name = "low-traffic." + scheme.Id;
                row.style.alignItems = Align.Center;
                // TRANSLATORS: Traffic on a street an hour, before and now. {0} is a number of vehicles; {1} is a number of vehicles
                Label flow = Ui.Raw(Translations.T("{0} → {1} an hour", Number(scheme.Before.Total), Number(now.Total)), "os-legend-name");
                flow.style.flexGrow = 1f;
                // TRANSLATORS: A tooltip of a low-traffic neighbourhood. {0} is its number; {1} to {4} are numbers of vehicles an hour; {5} is a number of filters
                flow.tooltip = Translations.T("Neighbourhood {0}. Vehicles an hour past a point of its streets, when it was made and now: {1} cars and vans, now {2}; {3} lorries and buses, now {4}. Filters: {5}.",
                    scheme.Id, Number(scheme.Before.Light), Number(now.Light), Number(scheme.Before.Heavy), Number(now.Heavy), scheme.Filters.Count);
                int id = scheme.Id;
                (float x, float z) = scheme.Middle;
                flow.RegisterCallback<PointerEnterEvent>(_ => LowTrafficView.Highlighted = id);
                flow.RegisterCallback<PointerLeaveEvent>(_ => LowTrafficView.Highlighted = 0);
                flow.RegisterCallback<ClickEvent>(_ => UnityEngine.Object.FindAnyObjectByType<RtsCameraController>()?.JumpTo(new float3(x, MapSession.GroundHeight(x, z), z)));
                row.Add(new Icon(FlowIcon(scheme.Before, now)).Classes("os-icon-sm"));
                row.Add(flow);
                var remove = new Button(() => CommandQueue.Enqueue(new RemoveLowTrafficSchemeCommand(id)))
                {
                    tooltip = Translations.T("Take this neighbourhood's filters away"),
                };
                remove.AddToClassList("os-icon-button");
                remove.Add(new Icon("trash-2").Classes("os-icon-sm"));
                row.Add(remove);
                list.Add(row);
            }
        }

        static string FlowIcon(StreetFlow before, StreetFlow now) => now.Total > before.Total ? "chevron-up" : "chevron-down";

        static string Number(float vehicles) => DisplayUnits.Number(math.round(vehicles), "#,0");

        static void Close(RoadTool road)
        {
            LowTrafficView.Shown = false;
            if (road != null && road.CurrentMode == RoadTool.Mode.LowTraffic) road.SetMode(RoadTool.Mode.None);
        }
    }
}
