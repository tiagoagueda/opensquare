using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Routing;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The journey planner on the toolbar and its card (issue #717;
    /// <see cref="JourneyPlannerTool"/>): two buttons say whether the traveller
    /// has a car and a bike, then a row per way of making the trip with its
    /// picture, a bar as long as it takes and the share of residents who would
    /// choose it. The name, minutes and money show on mouse-over; the way under
    /// the pointer is drawn on the map. A way that rides a line opens into its
    /// legs on a click (public transport's are open to begin with), each line
    /// a chip that opens the line.
    /// </summary>
    public static class JourneyPlannerCard
    {
        const string PanelId = "journey";

        static PanelFrame s_Frame;

        /// <summary>The ways whose legs are shown.</summary>
        static readonly HashSet<TripMode> s_Open = new HashSet<TripMode> { TripMode.PublicTransport };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Frame = null;
            s_Open.Clear();
            s_Open.Add(TripMode.PublicTransport);
        }

        public static void Register(JourneyPlannerTool tool)
        {
            // Registered again (a new HUD or language): the old card leaves the screen.
            s_Frame?.Close();
            s_Frame?.Root.RemoveFromHierarchy();
            s_Frame?.Dispose();
            s_Frame = null;
            if (tool == null) return;

            tool.PickBuilding = (em, ray, distance) =>
                BuildingInspector.Instance.TryPick(em, ray, distance, out InspectTarget target, out _) ? target.Entity : Entity.Null;
            tool.SetTraveller(UserSettings.Current.JourneyCar, UserSettings.Current.JourneyBike);

            HudRegistry.Register(new HudTool
            {
                // Looking only: no office is needed.
                Id = "planning.journey", Group = "Planning", Order = 26, Name = "Journey planner: how residents would go from here to there", Icon = IconKind.Road,
                IsActive = () => tool != null && tool.Armed,
                Toggle = () => tool.Arm(!tool.Armed),
                Hint = () => tool.Hint(),
            });

            // TRANSLATORS: Title of the card that shows how a resident could go from one place to another. Short text: keep the translation short too
            var frame = new PanelFrame(PanelId, HudSlot.Selected, IconKind.Road, "Journey planner", pinnable: false);
            s_Frame = frame;
            frame.SetHelp();

            void Has(bool hasCar, bool hasBike)
            {
                UserSettings.Current.JourneyCar = hasCar;
                UserSettings.Current.JourneyBike = hasBike;
                UserSettings.Current.Save();
                tool.SetTraveller(hasCar, hasBike);
            }

            Button car = Ui.IconButton(IconKind.Traffic, "The traveller has a car", () => Has(!tool.HasCar, tool.HasBike));
            car.name = "journey.car";
            Button bike = Ui.IconButton(IconKind.Traffic, "The traveller has a bike", () => Has(tool.HasCar, !tool.HasBike));
            bike.name = "journey.bike";
            bike.Q<Icon>().GlyphName = "bike";
            frame.Body.Add(Ui.Box("os-row", "os-journey-who").With(new Icon(IconKind.Person).Classes("os-lead-sm"), car, bike));

            var list = Ui.Box("os-col");
            frame.Body.Add(list);
            var blocks = new List<(TripMode mode, VisualElement head)>();

            void Mark()
            {
                TripMode? drawn = tool.Drawn;
                foreach ((TripMode mode, VisualElement head) in blocks) head.SetSelected(drawn == mode);
            }

            void Show()
            {
                car.SetSelected(tool.HasCar);
                bike.SetSelected(tool.HasBike);
                list.Clear();
                blocks.Clear();
                QuotedTrip quote = tool.Quote;
                list.SetShown(quote != null);
                if (quote == null) return;
                float longest = JourneyRows.LongestSeconds(quote.Rows);
                World world = World.DefaultGameObjectInjectionWorld;
                Dictionary<int, LineLook> looks = TransitLineLooks.All(world.EntityManager);
                TransitGraph graph = world.GetExistingSystemManaged<TransitDemandSystem>()?.LinesNow();
                foreach (JourneyRow r in quote.Rows)
                {
                    JourneyRow row = r;
                    VisualElement head = Head(row, longest);
                    blocks.Add((row.Mode, head));
                    var block = Ui.Box("os-col").With(head);
                    list.Add(block);
                    if (!row.Available) continue;
                    block.RegisterCallback<PointerEnterEvent>(_ =>
                    {
                        tool.Point(row.Mode);
                        Mark();
                    });
                    block.RegisterCallback<PointerLeaveEvent>(_ =>
                    {
                        tool.Point(null);
                        Mark();
                    });

                    RouteResult route = RouteOf(quote, row.Mode);
                    if (route == null) continue;
                    VisualElement legs = Legs(route, world, graph, looks);
                    legs.SetShown(s_Open.Contains(row.Mode));
                    block.Add(legs);
                    head.RegisterCallback<ClickEvent>(_ =>
                    {
                        if (!s_Open.Remove(row.Mode)) s_Open.Add(row.Mode);
                        legs.SetShown(s_Open.Contains(row.Mode));
                    });
                }

                Mark();
            }

            bool shown = false;
            void Follow()
            {
                if (tool == null || s_Frame != frame || tool.Armed == shown) return;
                shown = tool.Armed;
                if (shown)
                {
                    Show();
                    frame.Open();
                }
                else
                {
                    frame.Close();
                }
            }

            // Closed by its button, or by another panel taking the slot: the tool goes with it.
            frame.Closed += () =>
            {
                shown = false;
                if (tool != null) tool.Arm(false);
            };
            tool.Changed += () =>
            {
                if (s_Frame == frame && shown) Show();
            };
            frame.Root.schedule.Execute(Follow).Every(150);
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = frame.Root });
        }

        /// <summary>The trip a way rides lines on, or null.</summary>
        static RouteResult RouteOf(QuotedTrip quote, TripMode mode) => mode switch
        {
            TripMode.PublicTransport => quote.Transit,
            TripMode.ParkAndRide => quote.ParkAndRide.Route,
            TripMode.BikeAndRide => quote.BikeAndRide.Route,
            _ => null,
        };

        /// <summary>A way's row: its picture, its time as a bar and the share who would go so.</summary>
        static VisualElement Head(in JourneyRow row, float longest)
        {
            VisualElement head = Ui.Box("os-row", "os-journey-row");
            head.name = "journey.row." + PanelFrame.KebabCase(row.Mode.ToString());   // for scripted runs (-osuiscript)
            head.Add(new Icon(JourneyModes.Glyph(row.Mode)));
            var fill = Ui.Box("os-journey-fill");
            fill.style.width = Length.Percent(row.Available && longest > 0f ? Mathf.Clamp(100f * row.Seconds / longest, 2f, 100f) : 0f);
            head.Add(Ui.Box("os-journey-track").With(fill));
            head.Add(Ui.Raw(row.Available ? DisplayUnits.Permille(Mathf.RoundToInt(row.Share * 100f) * 10) : string.Empty, "os-journey-share"));
            head.EnableInClassList("os-journey-off", !row.Available);
            head.tooltip = row.Available
                // TRANSLATORS: Mouse-over text of a way of making a trip. {0} is the way (On foot, Own car), {1} the minutes door to door, {2} what the traveller pays, {3} the share of residents who would choose it
                ? Translations.T("{0}: {1} min door to door, {2}. {3} of residents would go this way.", JourneyModes.Name(row.Mode),
                    DisplayUnits.Number(JourneyModes.Minutes(row.Seconds)), MunicipalBudget.Money(row.Cents), DisplayUnits.Permille(Mathf.RoundToInt(row.Share * 1000f)))
                : JourneyModes.Name(row.Mode) + "\n" + JourneyModes.Why(row.Refusal);
            return head;
        }

        /// <summary>The stretches of a trip in order: pictures with minutes, the lines as chips.</summary>
        static VisualElement Legs(RouteResult route, World world, TransitGraph graph, Dictionary<int, LineLook> looks)
        {
            VisualElement legs = Ui.Box("os-row", "os-wrap-items", "os-journey-legs");
            foreach (JourneyLeg l in JourneyLegs.Of(route))
            {
                JourneyLeg leg = l;
                VisualElement piece = Ui.Box("os-row", "os-journey-leg");
                if (leg.Kind == JourneyLegKind.Ride)
                {
                    looks.TryGetValue(leg.Line, out LineLook look);
                    piece.Add(LineChips.Of(look, leg.Line));
                }
                else
                {
                    piece.Add(new Icon(leg.Kind == JourneyLegKind.Wait ? "hourglass" : leg.Kind == JourneyLegKind.Bike ? "bike" : leg.Kind == JourneyLegKind.Drive ? "car" : "footprints"));
                }

                // TRANSLATORS: Minutes a stretch of a trip takes, on the journey planner's card. {0} is a whole number
                Label minutes = Ui.Raw(Translations.T("{0} min", DisplayUnits.Number(JourneyModes.Minutes(leg.Seconds))), "os-dim");
                piece.Add(minutes);
                if (leg.Kind == JourneyLegKind.Wait || leg.Kind == JourneyLegKind.Ride)
                {
                    // Stops' names are addresses, searched for: only when asked. The chip keeps its own tooltip.
                    (leg.Kind == JourneyLegKind.Wait ? piece : minutes).RegisterCallback<PointerEnterEvent>(e =>
                    {
                        var on = (VisualElement)e.currentTarget;
                        if (string.IsNullOrEmpty(on.tooltip)) on.tooltip = Where(leg, world, graph);
                    });
                }

                legs.Add(piece);
            }

            return legs;
        }

        static string Where(in JourneyLeg leg, World world, TransitGraph graph)
        {
            string from = NameOf(leg.BoardStop, world, graph);
            if (leg.Kind == JourneyLegKind.Wait)
            {
                // TRANSLATORS: Mouse-over text of a wait on the journey planner's card. {0} is a stop's or station's name
                return from == null ? string.Empty : Translations.T("Wait at {0}", from);
            }

            string to = NameOf(leg.AlightStop, world, graph);
            return from == null || to == null ? string.Empty : from + " \u2192 " + to;
        }

        static string NameOf(long stop, World world, TransitGraph graph)
        {
            TransitGraph.Stop s = graph?.StopOf(stop);
            return s == null ? null : LineChips.StopName(world, s.Hub, s.X, s.Z);
        }
    }
}
