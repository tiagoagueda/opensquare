using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.UI
{
    /// <summary>
    /// The row of the roads and the tracks menus for what a new tunnel carries besides its traffic (#1745): one button
    /// for each utility line, switched on and off on its own, shown while drawing in tunnel mode. The name and the
    /// price of a kilometre are on the button's tooltip; a line the player may not lay is greyed with the reason.
    /// Whether the tunnel drawn has room for the lines chosen, and may carry them beside its traffic, is the plan's
    /// to say: the tool's hint tells why not before the click.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>The tooltip of a line's button, in English for the HUD to translate.</summary>
        internal static string TunnelLineName(BoreLine line) => line switch
        {
            // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a tunnel: a line the tunnel carries through its bore
            BoreLine.Water => Translations.Mark("Tunnels carry a water main"),
            // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a tunnel: a line the tunnel carries through its bore
            BoreLine.Sewer => Translations.Mark("Tunnels carry a sewer"),
            // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a tunnel: a line the tunnel carries through its bore
            BoreLine.StormDrain => Translations.Mark("Tunnels carry a storm drain"),
            // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a tunnel: a line the tunnel carries through its bore
            BoreLine.LowVoltage => Translations.Mark("Tunnels carry a low-voltage cable (400 V)"),
            // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a tunnel: a line the tunnel carries through its bore
            BoreLine.MediumVoltage => Translations.Mark("Tunnels carry a medium-voltage cable (15 kV)"),
            // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a tunnel: a line the tunnel carries through its bore. A railway tunnel needs a service bore for it
            BoreLine.HighVoltage => Translations.Mark("Tunnels carry a high-voltage cable (60 kV): beside a road, but apart from a railway's track"),
            // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a tunnel: a line the tunnel carries, a cable of the national grid. It needs a service bore, or a road tunnel with sidewalks, where it lies in a trench under one
            BoreLine.Transmission => Translations.Mark("Tunnels carry a transmission cable (220 kV), a power link of the national grid: apart from the traffic, in a service bore or under a road tunnel's sidewalk"),
            // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a tunnel: a line the tunnel carries. It needs a service bore, a gallery, or a road tunnel with sidewalks, where it lies in a trench under one and costs more
            BoreLine.Gas => Translations.Mark("Tunnels carry a gas main: apart from the traffic, in a service bore, a box's gallery or, at a higher price, under a road tunnel's sidewalk"),
            // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a tunnel: a line the tunnel carries through its bore
            BoreLine.Heating => Translations.Mark("Tunnels carry district heating pipes"),
            // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a tunnel: a line the tunnel carries through its bore
            BoreLine.Fibre => Translations.Mark("Tunnels carry fibre"),
            // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a tunnel: a line the tunnel carries through its bore
            BoreLine.Telephone => Translations.Mark("Tunnels carry telephone cables"),
            // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a tunnel: a line the tunnel carries through its bore
            _ => Translations.Mark("Tunnels carry cable television"),
        };

        /// <summary>One button for each line, in the roads menu and again in the tracks menu for the track in hand.</summary>
        static void RegisterTunnelLines(RoadTool road)
        {
            bool Drawing() => RoadRowShown("tunnel-services", road.CurrentMode, RoadTool.Vertical, deckInHand: false);
            bool OnTrack() => RoadTool.Section != null && RoadTool.Section.Network != TrackNetwork.Road;
            for (int i = 0; i < BoreLines.All.Length; i++)
            {
                BoreLine line = BoreLines.All[i];
                void Option(string id, string group, System.Func<bool> shown) => HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = group, Row = "tunnel-lines", Order = 320 + i, Name = TunnelLineName(line), LucideIcon = BoreLines.Icon(line),
                    // Lit for a line the tunnel will carry: one chosen here, or one the road or track in hand has under it anyway.
                    IsSelected = () => RoadTool.Lines.Has(line) || BoreLines.Of(RoadTool.Section).Has(line),
                    Select = () => RoadTool.Lines = RoadTool.Lines.With(line, !RoadTool.Lines.Has(line)),
                    Price = () => RoadTool.Section == null ? HudPrice.None : HudPrice.PerKm(BoreLines.LayCents(RoadTool.Section, line, 1000.0)),
                    Refusal = () => RoadTool.LineRefusal(line),
                    Shown = shown,
                });

                string key = BoreLines.Key(line).Replace('_', '-');
                Option("road.tunnel.line." + key, "Roads", () => Drawing() && BoreLines.Offered(line));
                Option("track.tunnel.line." + key, "Tracks", () => Drawing() && OnTrack() && BoreLines.Offered(line));
            }
        }
    }
}
