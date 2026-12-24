using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Transport;

namespace OpenSquare.UI
{
    /// <summary>
    /// The one station tool on the HUD (#1362, #1389): a tile in the Rail tab, shown in the Metro and light rail and the
    /// Trams tabs too (<c>DockDefaults</c>), for every kind of track of its own and every level. Its options row, in
    /// pictures with their names on mouse-over: draw platforms, the heights the region allows for the kind of track
    /// last pointed at (A5), narrower, wider and the kind's preferred width again, remove a platform, and the place for
    /// the station parts (#1390, the parts lane's). The price on mouse-over is a kilometre of an ordinary side platform
    /// on the ground; the card by the cursor prices what is drawn (E3).
    /// </summary>
    static class StationHud
    {
        public const string ToolId = "transport.stations.draw";
        const string Group = "Tracks", Row = "station-tool", PartsRow = "station-parts";

        /// <summary>How many height buttons the row has room for (a region lists up to five).</summary>
        const int HeightSlots = 6;

        public static void Register(StationTool tool)
        {
            if (tool == null) return;
            bool On() => tool.CurrentMode != StationTool.Mode.None;

            // TRANSLATORS: Tooltip of the station tool (#1389): draw platforms beside track, for every kind of train and tram on its own track.
            TransportHud.List(TransportGroup.Rail, new HudTool
            {
                Id = ToolId, Group = Group, Order = 1, Name = "Stations: draw platforms beside track",
                LucideIcon = "rows-3",
                IsActive = On,
                Toggle = () => tool.SetMode(On() ? StationTool.Mode.None : StationTool.Mode.Platform),
                Hint = tool.Hint,
                Price = () => HudPrice.PerKm(PlatformDrawing.PriceCents(1000f, PlatformDrawing.StartWidth(PlatformKind.Heavy, 0f), 0f,
                    PlatformDrawing.StartHeight(PlatformKind.Heavy), StationLevel.Surface)),
            });

            int order = 400;
            // TRANSLATORS: Tooltip of a button of the station tool: draw platforms (#1389).
            HudRegistry.Register(new HudMenuOption
            {
                Id = ToolId + ".platform", Group = Group, Row = Row, Order = order++, Name = "Draw a platform",
                LucideIcon = "rows-3", Shown = On,
                IsSelected = () => tool.Is(StationTool.Mode.Platform),
                Select = () => tool.SetMode(StationTool.Mode.Platform),
            });

            // TRANSLATORS: Tooltip of a button of the station tool: draw an island platform between two tracks, moving them apart where they are too close (#1397).
            HudRegistry.Register(new HudMenuOption
            {
                Id = ToolId + ".island", Group = Group, Row = Row, Order = order++, Name = "Draw an island platform between two tracks",
                LucideIcon = "unfold-horizontal", Shown = On,
                IsSelected = () => tool.Is(StationTool.Mode.Island),
                Select = () => tool.SetMode(StationTool.Mode.Island),
            });

            for (int slot = 0; slot < HeightSlots; slot++)
            {
                int i = slot;
                bool Has() => On() && i < tool.Heights.Length;
                // TRANSLATORS: Tooltip of a button of the station tool: the height of the platforms it draws, above the rails (#1389).
                HudRegistry.Register(new HudMenuOption
                {
                    Id = ToolId + ".height." + i, Group = Group, Row = Row, Order = order++, Name = "Platform height above the rails",
                    LucideIcon = "arrow-up-from-line", Shown = Has,
                    Value = () => Has() ? DisplayUnits.Millimetres(tool.Heights[i]) : string.Empty,
                    IsSelected = () => Has() && tool.HeightFor(tool.Kind) == tool.Heights[i],
                    Select = () =>
                    {
                        if (Has()) tool.SetHeight(tool.Heights[i]);
                        if (!tool.Is(StationTool.Mode.Platform) && !tool.Is(StationTool.Mode.Island)) tool.SetMode(StationTool.Mode.Platform);
                    },
                });
            }

            // TRANSLATORS: Tooltip of a button of the station tool: new platforms half a metre narrower (#1389).
            HudRegistry.Register(new HudMenuOption
            {
                Id = ToolId + ".narrower", Group = Group, Row = Row, Order = order++,
                // TRANSLATORS: Tooltip of a button of the station tool: new platforms half a metre narrower (#1389).
                Name = "Narrower platforms",
                LucideIcon = "minus", Shown = On, Select = () => tool.NudgeWidth(-0.5f),
            });
            // TRANSLATORS: Tooltip of the width shown in the station tool's row (#1389).
            HudRegistry.Register(new HudMenuOption
            {
                Id = ToolId + ".width", Group = Group, Row = Row, Order = order++, Name = "The width new platforms are drawn at; the kind's preferred width when not set",
                LucideIcon = "ruler", Shown = On,
                // TRANSLATORS: The width shown in the station tool's row when none is set: each kind of platform's usual width (#1389).
                Value = () => tool.DraftWidth is float w ? DisplayUnits.StripWidth(w) : Translations.T("Usual"),
                IsSelected = () => tool.DraftWidth == null,
                Select = tool.ResetWidth,
            });
            // TRANSLATORS: Tooltip of a button of the station tool: new platforms half a metre wider (#1389).
            HudRegistry.Register(new HudMenuOption
            {
                Id = ToolId + ".wider", Group = Group, Row = Row, Order = order++,
                // TRANSLATORS: Tooltip of a button of the station tool: new platforms half a metre wider (#1389).
                Name = "Wider platforms",
                LucideIcon = "plus", Shown = On, Select = () => tool.NudgeWidth(0.5f),
            });
            // TRANSLATORS: Tooltip of a button of the station tool: remove a platform (#1389).
            HudRegistry.Register(new HudMenuOption
            {
                Id = ToolId + ".remove", Group = Group, Row = Row, Order = order++, Name = "Remove a platform",
                LucideIcon = "trash-2", Shown = On,
                IsSelected = () => tool.Is(StationTool.Mode.Remove),
                Select = () => tool.SetMode(StationTool.Mode.Remove),
            });
            // TRANSLATORS: Tooltip of a button of the station tool: station parts (stairs, footbridges, canopies), #1390.
            HudRegistry.Register(new HudMenuOption
            {
                Id = ToolId + ".parts", Group = Group, Row = Row, Order = order, Name = "Station parts: stairs, lifts, footbridges, canopies",
                LucideIcon = "signpost", Shown = On,
                IsSelected = () => tool.Is(StationTool.Mode.Parts),
                Select = () => tool.SetMode(StationTool.Mode.Parts),
            });

            // The parts catalogue (#1390), a row of its own while placing parts: pictures, the name on mouse-over, the
            // price on the card by the cursor.
            int partOrder = 500;
            foreach (StationPartKind kind in StationPartsMode.Catalog)
            {
                StationPartKind k = kind;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = ToolId + ".part." + StationPartKinds.Key(k), Group = Group, Row = PartsRow, Order = partOrder++,
                    Name = StationPartCatalog.EnglishName(k),
                    LucideIcon = StationPartCatalog.Icon(k), Shown = () => tool.Is(StationTool.Mode.Parts),
                    IsSelected = () => tool.Is(StationTool.Mode.Parts) && tool.Parts.Kind == k,
                    Select = () => tool.ArmPart(k),
                });
            }
        }
    }
}
