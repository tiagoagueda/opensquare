using OpenSquare.Core.Dock;

namespace OpenSquare.Core.Transport
{
    /// <summary>
    /// The named rows of the Transport tabs (issues #601, #829): each tab's sections (bus, tram, metro, rail,
    /// ferry, cable car...), with a facility's tile in the row of its kind. The rows are the dock's sections
    /// (<see cref="DockCatalog"/>, a package's own too); a facility finds its row by its id, or else by the kind
    /// of line it serves, so a package's depot or stop with an id of its own still lands in the right row.
    /// </summary>
    public static class TransportRows
    {
        /// <summary>
        /// The kind of line a facility serves, as the dock's sections name it ("light-rail"), or null when it
        /// serves none (a car park). A rail depot says it by the yards it holds.
        /// </summary>
        public static string ModeOf(TransportFacilityType type)
        {
            if (type == null) return null;
            switch (type.Kind)
            {
                case TransportFacilityKind.BusDepot:
                case TransportFacilityKind.BusStop:
                    return "bus";
                case TransportFacilityKind.CoachTerminal:
                    return "coach";
                case TransportFacilityKind.TramDepot:
                    return "tram";
                case TransportFacilityKind.RailStation:
                    return "heavy-rail";
                case TransportFacilityKind.FreightYard:
                    return "freight";
                case TransportFacilityKind.RailDepot:
                    // The first yard the dock has a row for ("metro", "light_rail"), else the passenger row.
                    foreach (string yard in type.Yards ?? System.Array.Empty<string>())
                    {
                        string mode = yard.Replace('_', '-');
                        if (DockCatalog.Current.PlaceOfMode(mode) != null) return mode;
                    }

                    return "heavy-rail";
                default:
                    return null;
            }
        }

        /// <summary>
        /// The row of <paramref name="tab"/> that holds the tool <paramref name="toolId"/>: the section that
        /// names its id, else the one for its <paramref name="mode"/> when that is in this tab, else null.
        /// </summary>
        public static string SectionOf(DockCatalog dock, string tab, string toolId, string mode)
        {
            string section = dock.SectionOf(toolId, DockDefaults.Transport, tab);
            if (section != null || string.IsNullOrEmpty(mode)) return section;
            DockPlace? place = dock.PlaceOfMode(mode);
            return place != null && place.Value.Category == DockDefaults.Transport && place.Value.Tab == tab ? place.Value.Section : null;
        }
    }
}
