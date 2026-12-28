using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.UI
{
    /// <summary>
    /// The speed restriction brush in the tracks menu (#1002): the speed zone
    /// brush on railway track (<see cref="RoadTool.SpeedZoneTrack"/>), the
    /// restriction it paints in steps of 10 km/h or 5 mph, and "lift the
    /// restrictions". One stretch at a time is the track inspector's.
    /// </summary>
    static class TrackRestrictionHud
    {
        const string Group = "Tracks", Row = "track-restriction";

        public static void Register(RoadTool road)
        {
            bool Active() => road != null && road.CurrentMode == RoadTool.Mode.SpeedZone && RoadTool.SpeedZoneTrack;

            void Show()
            {
                RoadTool.SpeedZoneTrack = true;
                if (road.CurrentMode != RoadTool.Mode.SpeedZone) road.SetMode(RoadTool.Mode.SpeedZone);
            }

            // TRANSLATORS: Tooltip of the tracks menu's speed restriction brush.
            HudRegistry.Register(new HudTool
            {
                Id = "track.restriction", Group = Group, Order = 2, Name = "Speed restriction: paint a speed limit over railway track",
                Icon = IconKind.Train, LucideIcon = "gauge",
                PutsUpBuildings = () => false,
                IsActive = Active,
                Toggle = () =>
                {
                    if (Active()) road.SetMode(RoadTool.Mode.None);
                    else Show();
                },
                Hint = () => road.Hint(),
            });

            void Step(bool up)
            {
                RoadTool.StepTrackRestriction(up);
                RoadTool.SpeedZoneUsual = false;
                Show();
            }

            // TRANSLATORS: Tooltip of a button beside the speed restriction brush: one step slower.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "track.restriction.lower", Group = Group, Row = Row, Order = 350, Name = "Lower the restriction the brush paints",
                LucideIcon = "chevron-down", Select = () => Step(false), Shown = Active,
            });
            // TRANSLATORS: Tooltip of the speed shown beside the speed restriction brush.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "track.restriction.value", Group = Group, Row = Row, Order = 351, Name = "The speed restriction the brush paints on track",
                LucideIcon = "gauge", Value = () => DisplayUnits.Speed(RoadTool.TrackRestrictionKmh), Shown = Active,
            });
            // TRANSLATORS: Tooltip of a button beside the speed restriction brush: one step faster.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "track.restriction.raise", Group = Group, Row = Row, Order = 352, Name = "Raise the restriction the brush paints",
                LucideIcon = "chevron-up", Select = () => Step(true), Shown = Active,
            });
            // TRANSLATORS: Tooltip of a button beside the speed restriction brush: it then lifts restrictions instead.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "track.restriction.lift", Group = Group, Row = Row, Order = 353,
                Name = "Lift the speed restrictions on the track under the brush", LucideIcon = "undo-2",
                IsSelected = () => RoadTool.SpeedZoneUsual, Shown = Active,
                Select = () =>
                {
                    RoadTool.SpeedZoneUsual = !RoadTool.SpeedZoneUsual;
                    Show();
                },
            });
        }
    }
}
