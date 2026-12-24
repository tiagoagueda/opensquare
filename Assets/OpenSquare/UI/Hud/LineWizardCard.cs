using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The line wizard's part of the HUD: the choice of how lines are drawn, beside the kinds of line; the card of the
    /// line proposed (issue #715), a picture and a figure each for its stops, length, round, vehicles, price and the
    /// riders that would pay for it, what they are on mouse-over, and a button that builds it all; and the numbers on
    /// the suggested lines (issue #716), which say what each would do on mouse-over and load it on a click.
    /// </summary>
    public static class LineWizardCard
    {
        const string PanelId = "line-wizard";

        static PanelFrame s_Frame;
        static VisualElement s_Badges;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Frame = null;
            s_Badges = null;
        }

        public static void Register(TransportTool tool, string group)
        {
            // Registered again (a new HUD or language): the old ones leave the screen.
            s_Frame?.Close();
            s_Frame?.Root.RemoveFromHierarchy();
            s_Frame?.Dispose();
            s_Frame = null;
            s_Badges?.RemoveFromHierarchy();
            s_Badges = null;
            if (tool == null) return;

            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.bus.line.mode.wizard", Group = group, Row = "line drawing", Order = 0,
                Name = Translations.Mark("Line wizard: click where the line starts and ends, and its stops are proposed"), LucideIcon = "route",
                IsSelected = () => tool.WizardOn,
                Select = () => tool.SelectDrawing(TransportTool.LineDrawing.Wizard),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.bus.line.mode.stops", Group = group, Row = "line drawing", Order = 1,
                Name = Translations.Mark("Stop by stop: click each stop of the line in order"), LucideIcon = "map-pin",
                IsSelected = () => tool.Is(TransportTool.Mode.Line) && !tool.WizardOn,
                Select = () => tool.SelectDrawing(TransportTool.LineDrawing.Stops),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.bus.line.mode.suggest", Group = group, Row = "line drawing", Order = 2,
                Name = Translations.Mark("Suggested bus lines: where many people commute and no line takes them"), LucideIcon = "lightbulb",
                IsSelected = () => tool.WizardOn && tool.ShowSuggestions,
                Select = tool.ToggleSuggestions,
            });

            Card(tool);
            Badges(tool);
        }

        static void Card(TransportTool tool)
        {
            // TRANSLATORS: Title of the card of the bus, tram or train line about to be built. Short text: keep the translation short too
            var frame = new PanelFrame(PanelId, HudSlot.Selected, IconKind.BusLine, "New line", pinnable: false);
            s_Frame = frame;
            frame.SetHelp();
            int shown = -1;

            void Follow()
            {
                if (tool == null || s_Frame != frame) return;
                WizardPlan plan = tool.Plan;
                if (plan == null)
                {
                    shown = -1;
                    if (frame.IsOpen) frame.Close();
                    return;
                }

                // Closed by its button it stays away until the proposal changes.
                if (shown == tool.PlanChanges) return;
                shown = tool.PlanChanges;
                Fill(frame, tool, plan);
                if (!frame.IsOpen) frame.Open();
            }

            frame.Root.schedule.Execute(Follow).Every(100);
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = frame.Root });
        }

        static void Fill(PanelFrame frame, TransportTool tool, WizardPlan plan)
        {
            VisualElement body = frame.Body;
            body.Clear();
            // A line that cannot run has no vehicle, and so no kind of its own yet.
            TransitMode? kind = plan.Vehicle != null ? plan.Mode : tool.LineKind;
            frame.SetTitle(IconKind.BusLine, kind.HasValue ? Translations.T(LineKinds.Name(kind.Value)) : Translations.T("New line"));
            if (plan.Reason != null) body.Add(Ui.Raw(Translations.T(plan.Reason), "os-line-wizard-reason"));
            WizardFigures figures = plan.Figures;
            if (figures != null)
            {
                var tiles = Ui.Box("os-row", "os-wrap-items");
                body.Add(tiles);

                int made = NewStops(plan), stand = Stops(plan) - made;
                // TRANSLATORS: Mouse-over text of a proposed line. {0} is the number of its stops both ways, {1} how many of them stand already, {2} how many it would build
                tiles.Add(PlanFigure("map-pin", DisplayUnits.Count(made + stand), Translations.N(made + stand,
                    "{0} stop: {1} already there, {2} to build.", "{0} stops: {1} already there, {2} to build.",
                    DisplayUnits.Count(made + stand), DisplayUnits.Count(stand), DisplayUnits.Count(made)), "stops"));
                tiles.Add(PlanFigure("ruler", DisplayUnits.Kilometres(figures.RoundKm * 1000.0), Translations.T("There and back."), "length"));

                string minutes = DisplayUnits.Number(math.ceil(figures.RoundSeconds / 60.0));
                // TRANSLATORS: Minutes a stretch of a trip takes, on the journey planner's card. {0} is a whole number
                tiles.Add(PlanFigure("clock", Translations.T("{0} min", minutes), Translations.T("A vehicle's round, with its stops and its rest at each end."), "round"));

                // TRANSLATORS: Mouse-over text of a proposed line's vehicles. {0} is the vehicle's name, {1} the bays free in the depot
                tiles.Add(PlanFigure("bus", DisplayUnits.Count(figures.Vehicles), Translations.T("Vehicles: {0}. Bays free in the depot: {1}. [ and ] change how many.",
                    Translations.T(plan.Vehicle.Name), DisplayUnits.Count(plan.FreeBays)), "vehicles"));

                // TRANSLATORS: Mouse-over text of a proposed line's price. {0} is what its new stops cost, {1} what its vehicles cost
                tiles.Add(PlanFigure("coins", MunicipalBudget.Money(figures.TotalCents), Translations.T("To pay now: stops {0}, vehicles {1}.",
                    MunicipalBudget.Money(figures.StopsCents), MunicipalBudget.Money(figures.VehiclesCents)), "price"));

                if (figures.BreakEvenRiders >= 0)
                    tiles.Add(PlanFigure("users", DisplayUnits.Count(figures.BreakEvenRiders), Translations.T("Riders a weekday whose fares would pay for running it."), "riders"));
            }

            Button build = Ui.IconButton(IconKind.None, "Build the line and its new stops (Enter)", () => tool.ConfirmWizard(), "os-primary");
            build.name = "line-wizard.build"; // for scripted runs (-osuiscript)
            build.Q<Icon>().GlyphName = "check";
            build.SetEnabled(plan.Ready);
            VisualElement depot = null;
            if (!plan.DepotFails && plan.Depot != Entity.Null)
            {
                TransportFacilityType type = DepotType(plan.Depot);
                // TRANSLATORS: Mouse-over text of a proposed line's depot. {0} is the kind of depot
                depot = PlanFigure("warehouse", string.Empty, Translations.T("Runs from the depot marked on the map: {0}. Click another depot to change it.", type == null ? string.Empty : Translations.T(type.Name)), "depot");
            }

            body.Add(Ui.Box("os-row", "os-line-wizard-end").With(depot, build));
        }

        static TransportFacilityType DepotType(Entity depot)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || !world.EntityManager.Exists(depot) || !world.EntityManager.HasComponent<TransportFacility>(depot)) return null;
            return TransportCatalog.Type(world.EntityManager.GetComponentData<TransportFacility>(depot).Type.ToString());
        }

        /// <summary>The line's stops, each counted once though both ways call there.</summary>
        static int Stops(WizardPlan plan) => plan.Stops.Out.Count + plan.Stops.Back.Count(b => !plan.Stops.Out.Exists(o => LineWizard.Same(o, b)));

        static int NewStops(WizardPlan plan) => plan.Stops.Out.Count(s => s.IsNew) + plan.Stops.Back.Count(b => b.IsNew && !plan.Stops.Out.Exists(o => LineWizard.Same(o, b)));

        static VisualElement PlanFigure(string glyph, string value, string tooltip, string name)
        {
            VisualElement tile = Ui.Box("os-row", "os-line-wizard-tile");
            tile.name = "line-wizard." + name;
            tile.tooltip = tooltip;
            return tile.With(new Icon(glyph), Ui.Raw(value));
        }

        /// <summary>A number at the middle of each suggested line.</summary>
        static void Badges(TransportTool tool)
        {
            VisualElement layer = Ui.Box("os-district-labels");
            s_Badges = layer;
            layer.pickingMode = PickingMode.Ignore;
            layer.style.position = Position.Absolute;
            layer.style.left = layer.style.top = layer.style.right = layer.style.bottom = 0;
            // Under the toolbar and the panels.
            layer.RegisterCallback<AttachToPanelEvent>(_ => layer.schedule.Execute(() => layer.SendToBack()));
            var badges = new List<(VisualElement badge, float3 at)>();
            int shown = -1;

            void Place()
            {
                if (tool == null || s_Badges != layer) return;
                bool on = tool.SuggestionsShown;
                layer.SetShown(on);
                if (!on) return;
                if (shown != tool.SuggestionChanges)
                {
                    shown = tool.SuggestionChanges;
                    layer.Clear();
                    badges.Clear();
                    tool.PointSuggestion(-1);
                    for (int i = 0; i < tool.Suggestions.Count; i++)
                    {
                        int index = i;
                        SuggestedLine line = tool.Suggestions[i];
                        Label badge = Ui.Raw(DisplayUnits.Number(i + 1), "os-district-label", "os-suggestion");
                        badge.name = "line-suggestion." + (i + 1); // for scripted runs (-osuiscript)
                        badge.style.position = Position.Absolute;
                        badge.tooltip = TransportTool.Words(line) + "\n" + MunicipalBudget.Money(line.Plan.Figures.TotalCents);
                        badge.RegisterCallback<PointerEnterEvent>(_ => tool.PointSuggestion(index));
                        badge.RegisterCallback<PointerLeaveEvent>(_ => tool.PointSuggestion(-1));
                        badge.RegisterCallback<ClickEvent>(_ => tool.LoadSuggestion(index));
                        layer.Add(badge);
                        IReadOnlyList<float3> way = line.Plan.Out;
                        var measure = new WayMeasure(way);
                        badges.Add((badge, measure.At(measure.Length * 0.5f)));
                    }
                }

                Camera camera = Camera.main;
                if (camera == null || layer.panel == null) return;
                foreach ((VisualElement badge, float3 at) in badges)
                {
                    Vector3 viewport = camera.WorldToViewportPoint(at);
                    bool visible = viewport.z > 0f && viewport.x > 0f && viewport.x < 1f && viewport.y > 0f && viewport.y < 1f;
                    badge.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                    if (!visible) continue;
                    Vector2 local = layer.WorldToLocal(RuntimePanelUtils.CameraTransformWorldToPanel(layer.panel, at, camera));
                    badge.style.left = local.x - 12f;
                    badge.style.top = local.y - 12f;
                }
            }

            layer.schedule.Execute(Place).Every(0);
            HudRegistry.Register(new HudPanel { Id = "line-suggestions", Root = layer });
        }
    }
}
