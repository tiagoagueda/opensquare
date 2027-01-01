using System;
using System.Globalization;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Territory;
using OpenSquare.Presentation.Tools;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The driving-side brush in the roads menu (issue #1729): the brush, its four choices as pictures (left, right, the
    /// other than the map's, the map's) and its size; and an area's choices, a button for each kind of network, for the
    /// Territory tab (<see cref="TerritoryView"/>). Shown only in the scenario editor and in god mode, and taken off the
    /// toolbar when the game leaves them.
    /// </summary>
    public static class DrivingSideHud
    {
        const string ToolId = "sides.brush", Group = "Roads", Row = "driving-sides";

        /// <summary>The picture of a choice.</summary>
        public static string Glyph(DrivingSide side) => side switch
        {
            DrivingSide.Left => GameIcons.SideLeft,
            DrivingSide.Right => GameIcons.SideRight,
            DrivingSide.Reverse => "arrow-left-right",
            _ => GameIcons.SideDefault,
        };

        /// <summary>The name of a choice on mouse-over (English, marked for translation).</summary>
        public static string Name(DrivingSide side) => side switch
        {
            // TRANSLATORS: Mouse-over of a picture button: traffic drives on the left. Short text: keep the translation short too
            DrivingSide.Left => Translations.Mark("Keep left"),
            // TRANSLATORS: Mouse-over of a picture button: traffic drives on the right. Short text: keep the translation short too
            DrivingSide.Right => Translations.Mark("Keep right"),
            // TRANSLATORS: Mouse-over of a picture button: traffic drives on the other side than is usual in the area (municipality) the road is in. Short text: keep the translation short too
            DrivingSide.Reverse => Translations.Mark("The other side than the area's"),
            // TRANSLATORS: Mouse-over of a picture button: traffic drives on the side that is usual in the area (municipality) the road is in. Short text: keep the translation short too
            _ => Translations.Mark("The area's side"),
        };

        static string Name(SideNetwork network) => network switch
        {
            SideNetwork.HeavyRail => Translations.Mark("Heavy rail"),
            SideNetwork.LightRail => Translations.Mark("Light rail"),
            SideNetwork.Tram => Translations.Mark("Tram"),
            SideNetwork.Metro => Translations.Mark("Metro"),
            _ => Translations.Mark("Roads"),
        };

        static string Glyph(SideNetwork network) => network switch
        {
            SideNetwork.HeavyRail => "train-front",
            SideNetwork.LightRail => "cable-car",
            SideNetwork.Tram => "tram-front",
            SideNetwork.Metro => "train-front-tunnel",
            _ => "car",
        };

        public static void Register(DrivingSideTool tool)
        {
            if (tool == null) return;
            tool.AvailableChanged = () => Offer(tool);
            Offer(tool);

            bool Active() => tool != null && tool.Active;
            for (int i = 0; i < DrivingSideEdits.Choices.Length; i++)
            {
                DrivingSide side = DrivingSideEdits.Choices[i];
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "sides.brush." + DrivingSideEdits.Word(side), Group = Group, Row = Row, Order = 360 + i, Name = Name(side),
                    LucideIcon = Glyph(side), Shown = Active, IsSelected = () => tool.Side == side, Select = () => tool.Side = side,
                });
            }

            HudRegistry.Register(new HudMenuOption
            {
                Id = "sides.brush.smaller", Group = Group, Row = Row, Order = 365, Name = "Smaller brush ([)", LucideIcon = "minus", Shown = Active,
                Select = () => tool.ResizeBrush(false),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "sides.brush.size", Group = Group, Row = Row, Order = 366, Name = "Brush size", LucideIcon = "circle-dot", Shown = Active,
                Value = () => DisplayUnits.Length(tool.Radius),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "sides.brush.larger", Group = Group, Row = Row, Order = 367, Name = "Larger brush (])", LucideIcon = "plus", Shown = Active,
                Select = () => tool.ResizeBrush(true),
            });
        }

        static void Offer(DrivingSideTool tool)
        {
            if (tool == null) return;
            if (!tool.Available)
            {
                HudRegistry.Unregister(ToolId);
                return;
            }

            // TRANSLATORS: Mouse-over of a brush in the roads menu that sets whether traffic drives on the left or the right of roads and tracks
            HudRegistry.Register(new HudTool
            {
                Id = ToolId, Group = Group, Order = 0, Name = "The side of the road traffic keeps to: paint it over roads and tracks",
                Icon = IconKind.Road, LucideIcon = GameIcons.DrivingSides,
                PutsUpBuildings = () => false,
                IsActive = () => tool != null && tool.Active,
                Toggle = () => tool.SetActive(!tool.Active),
                Hint = () => tool.Hint(),
            });
        }

        /// <summary>The console's brush: <c>drivingside</c> (docs/COMMANDS.md).</summary>
        public static void RegisterConsole()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "drivingside", Usage = "<left|right|reverse|default> <x> <z> [radius]",
                Help = "Has traffic keep to a side on the roads and tracks within a radius of a map point: in the scenario editor and in god mode only.",
                Run = args =>
                {
                    float radius = SpeedZones.DefaultRadius;
                    if (args.Length < 3 || args.Length > 4 || !DrivingSideEdits.TryParse(args[0], out DrivingSide side) ||
                        !TryNumber(args[1], out float x) || !TryNumber(args[2], out float z) || (args.Length == 4 && !TryNumber(args[3], out radius)))
                    {
                        return Translations.T("Usage: drivingside <left|right|reverse|default> <x> <z> [radius]");
                    }

                    if (!DrivingSideEdits.Allowed(GameSession.IsScenarioEditor)) return Translations.T(DrivingSideUndo.NotAllowed);
                    CommandQueue.Enqueue(new PaintDrivingSideCommand(new float2(x, z), radius, side));
                    // TRANSLATORS: Console output of the drivingside command: the roads and tracks near a point will keep to the side asked for at the next step of the game
                    return Translations.T("The roads and tracks there keep to the side asked for.");
                },
            });
        }

        static bool TryNumber(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && math.abs(value) < 1e6f;

        /// <summary>
        /// An area's sides, for the Territory tab: a button for each kind of network with the picture of its choice; a click
        /// goes to the next one and <paramref name="clicked"/> is told. What is built in the area from then on keeps to them.
        /// </summary>
        public static VisualElement AreaButtons(Municipality area, Action clicked)
        {
            var row = Ui.Box("os-row", "os-wrap-items");
            foreach (SideNetwork network in DrivingSideEdits.Networks)
            {
                SideNetwork kind = network;
                DrivingSide side = DrivingSideEdits.Of(area.Sides, kind);
                Button button = Ui.Plain(new Button(() =>
                {
                    // From what the area has now: another click may have come first.
                    CommandQueue.Enqueue(new SetAreaSidesCommand(area.Number,
                        DrivingSideEdits.With(area.Sides, kind, DrivingSideEdits.Next(DrivingSideEdits.Of(area.Sides, kind)))));
                    clicked?.Invoke();
                })).Classes("os-quiet");
                button.name = "territory.sides." + area.Number + "." + DrivingSideEdits.Word(kind);
                button.Add(new Icon(Glyph(kind)).Classes("os-icon-sm"));
                button.Add(new Icon(Glyph(side)).Classes("os-icon-sm"));
                // TRANSLATORS: Mouse-over of an area's button in the territory tab. {0} is a kind of network ("Roads", "Heavy rail"); {1} is the side its traffic keeps to on what is built in the area ("Keep left")
                button.tooltip = Translations.T("New building here, {0}: {1}. Click for the next.", Translations.T(Name(kind)), Translations.T(Name(side)));
                button.EnableInClassList("os-selected", side != DrivingSide.Default);
                row.Add(button);
            }

            return row;
        }
    }
}
