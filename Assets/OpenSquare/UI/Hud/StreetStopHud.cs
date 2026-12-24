using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Transport;

namespace OpenSquare.UI
{
    /// <summary>
    /// The street stop tool on the HUD (#1401, C5): a tile in the Buses tab (bus stops drawn along a lane) and one in the
    /// Trams tab (tram stops drawn along street track). Its options row, in pictures with their names on mouse-over: a
    /// shelter or a pole; step-free boarding or a plain kerb (#1403); in the Trams tab, buses calling too or trams only (#1558); with ticket validators or without (#1557). The price on mouse-over is an ordinary stop with a shelter; the card by the cursor prices what is drawn (E3).
    /// </summary>
    static class StreetStopHud
    {
        public const string BusToolId = "transport.street-stops.bus", TramToolId = "transport.street-stops.tram";
        const string Group = "Street stops", Row = "street-stop-tool";

        public static void Register(StreetStopTool tool)
        {
            if (tool == null) return;
            bool On() => tool.CurrentMode != StreetStopTool.Mode.None;
            HudPrice Price() => HudPrice.Each(StreetStopCosts.Current.Has(StreetStopKeys.Shelter) ? StreetStopCosts.Current.Part(StreetStopKeys.Shelter).PriceCents(PartMeasure.One, PriceFactors.Current) : 0);

            // TRANSLATORS: Tooltip of the street stop tool in the Buses tab (#1401): draw a bus stop along the kerb lane, its berths and markings.
            TransportHud.List(TransportGroup.Buses, new HudTool
            {
                Id = BusToolId, Group = Group, Order = 1, Name = "Bus stops: draw along a lane",
                LucideIcon = "bus",
                IsActive = () => tool.Is(StreetStopTool.Mode.Bus),
                Toggle = () => tool.SetMode(tool.Is(StreetStopTool.Mode.Bus) ? StreetStopTool.Mode.None : StreetStopTool.Mode.Bus),
                Hint = tool.Hint,
                Price = Price,
            });

            // TRANSLATORS: Tooltip of the street stop tool in the Trams tab (#1401): draw a tram stop along street track: at the kerb, a cape or an island.
            TransportHud.List(TransportGroup.Trams, new HudTool
            {
                Id = TramToolId, Group = Group, Order = 1, Name = "Tram stops: draw along street track",
                LucideIcon = "tram-front",
                IsActive = () => tool.Is(StreetStopTool.Mode.Tram),
                Toggle = () => tool.SetMode(tool.Is(StreetStopTool.Mode.Tram) ? StreetStopTool.Mode.None : StreetStopTool.Mode.Tram),
                Hint = tool.Hint,
                Price = Price,
            });

            // TRANSLATORS: Tooltip of a button of the street stop tool: new stops get a shelter (#1401).
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.street-stops.shelter", Group = Group, Row = Row, Order = 400, Name = "With a shelter",
                LucideIcon = "house", Shown = On,
                IsSelected = () => tool.Shelter,
                Select = () => { if (!tool.Shelter) tool.ToggleShelter(); },
            });
            // TRANSLATORS: Tooltip of a button of the street stop tool: new stops get only a pole with the sign (#1401).
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.street-stops.pole", Group = Group, Row = Row, Order = 401, Name = "A pole only",
                LucideIcon = "signpost", Shown = On,
                IsSelected = () => !tool.Shelter,
                Select = () => { if (tool.Shelter) tool.ToggleShelter(); },
            });
            // TRANSLATORS: Tooltip of a button of the street stop tool (#1403): new stops at the kerb and capes get a raised kerb with ramps (and a raised road at a tram stop at the kerb), so people in wheelchairs can board.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.street-stops.step-free", Group = Group, Row = Row, Order = 402, Name = "Step-free: a raised kerb with ramps",
                LucideIcon = "accessibility", Shown = On,
                IsSelected = () => tool.StepFree,
                Select = () => { if (!tool.StepFree) tool.ToggleStepFree(); },
            });
            // TRANSLATORS: Tooltip of a button of the street stop tool (#1403): new stops keep the ordinary kerb, cheaper but not step-free.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.street-stops.plain-kerb", Group = Group, Row = Row, Order = 403, Name = "A plain kerb, not step-free",
                LucideIcon = "minus", Shown = On,
                IsSelected = () => !tool.StepFree,
                Select = () => { if (tool.StepFree) tool.ToggleStepFree(); },
            });
            // TRANSLATORS: Tooltip of a button of the street stop tool's tram mode (#1558): buses call at new tram islands and capes too, stopping in the tram track lane.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.street-stops.buses-too", Group = Group, Row = Row, Order = 404, Name = "Buses call too, in the track lane",
                LucideIcon = "bus", Shown = () => tool.Is(StreetStopTool.Mode.Tram),
                IsSelected = () => tool.BusesToo,
                Select = () => { if (!tool.BusesToo) tool.ToggleBusesToo(); },
            });
            // TRANSLATORS: Tooltip of a button of the street stop tool's tram mode (#1558): only trams call at new stops.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.street-stops.trams-only", Group = Group, Row = Row, Order = 405, Name = "Trams only",
                LucideIcon = "tram-front", Shown = () => tool.Is(StreetStopTool.Mode.Tram),
                IsSelected = () => !tool.BusesToo,
                Select = () => { if (tool.BusesToo) tool.ToggleBusesToo(); },
            });
            // TRANSLATORS: Tooltip of a button of the street stop tool (#1557): new stops get ticket validators, for lines whose riders pay at the stop.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.street-stops.validators", Group = Group, Row = Row, Order = 406, Name = "With ticket validators",
                LucideIcon = "nfc", Shown = On,
                IsSelected = () => tool.Validators,
                Select = () => { if (!tool.Validators) tool.ToggleValidators(); },
            });
            // TRANSLATORS: Tooltip of a button of the street stop tool (#1557): new stops get no ticket validators, for lines whose riders pay on board.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.street-stops.no-validators", Group = Group, Row = Row, Order = 407, Name = "No ticket validators: fares on board",
                LucideIcon = "ban", Shown = On,
                IsSelected = () => !tool.Validators,
                Select = () => { if (tool.Validators) tool.ToggleValidators(); },
            });
        }
    }
}
