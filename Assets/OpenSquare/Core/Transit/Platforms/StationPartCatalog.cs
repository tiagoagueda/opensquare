using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// What the parts mode shows of each part (#1390): its model's catalog id, its Lucide pictogram, and its name for the
    /// mouse-over. The model id is <c>core.europe-transit/station-part-</c> and the kind's key
    /// (<see cref="StationPartKinds.Key"/>) with dashes, as <c>station-part-street-entrance-stairs</c>: the models lane
    /// fills these ids; until a model is in the catalog the view draws a plain box of the part's size.
    /// </summary>
    public static class StationPartCatalog
    {
        public const string Package = "core.europe-transit";
        public const string Prefix = "station-part-";

        /// <summary>The model's full catalog id, or empty for a kind without a key.</summary>
        public static string ModelId(StationPartKind kind)
        {
            string key = StationPartKinds.Key(kind);
            return string.IsNullOrEmpty(key) ? string.Empty : Package + "/" + Prefix + key.Replace('_', '-');
        }

        /// <summary>The pictogram of the catalog button.</summary>
        public static string Icon(StationPartKind kind) => kind switch
        {
            StationPartKind.Stairs or StationPartKind.StreetEntranceStairs => "footprints",
            StationPartKind.Escalator => "chevrons-up",
            StationPartKind.Lift => "arrow-up-from-line",
            StationPartKind.Ramp or StationPartKind.EndRamp => "accessibility",
            StationPartKind.Footbridge => "os-bridge-girder",
            StationPartKind.Underpass => "arrow-down-to-line",
            StationPartKind.FootCrossing => "footprints",
            StationPartKind.Concourse or StationPartKind.ConcourseOverTracks => "layers",
            StationPartKind.Building => "building-2",
            StationPartKind.StreetEntrance => "door-open",
            StationPartKind.Canopy => "cloud-rain",
            StationPartKind.Bench => "armchair",
            StationPartKind.EndBarrier => "fence",
            StationPartKind.MiniHigh => "arrow-big-up",
            StationPartKind.Airlock => "circle-dot",
            StationPartKind.ScreenDoorsHalf or StationPartKind.ScreenDoorsFull => "shield",
            StationPartKind.TicketGate => "ticket",
            StationPartKind.Validator => "nfc",
            StationPartKind.TicketMachine => "receipt",
            StationPartKind.StaffPoint => "user",
            StationPartKind.ControlRoom => "monitor",
            StationPartKind.VacuumPlant => "wind",
            StationPartKind.StationBox => "box",
            _ => "train-front",
        };

        /// <summary>The part's name, translated (the mouse-over).</summary>
        public static string Name(StationPartKind kind)
        {
            switch (kind)
            {
                // TRANSLATORS: Station parts the player places (#1390): names in the parts catalog's mouse-over.
                case StationPartKind.Stairs: return Translations.T("Stairs");
                case StationPartKind.Escalator: return Translations.T("Escalator");
                case StationPartKind.Lift: return Translations.T("Lift");
                case StationPartKind.Ramp: return Translations.T("Ramp");
                case StationPartKind.Footbridge: return Translations.T("Footbridge");
                case StationPartKind.Underpass: return Translations.T("Underpass");
                case StationPartKind.FootCrossing: return Translations.T("Foot crossing");
                case StationPartKind.Concourse: return Translations.T("Concourse");
                case StationPartKind.ConcourseOverTracks: return Translations.T("Concourse over the tracks");
                case StationPartKind.Building: return Translations.T("Station building");
                case StationPartKind.StreetEntrance: return Translations.T("Street entrance");
                case StationPartKind.StreetEntranceStairs: return Translations.T("Stairs from the street");
                case StationPartKind.Canopy: return Translations.T("Canopy");
                case StationPartKind.Bench: return Translations.T("Bench");
                case StationPartKind.EndBarrier: return Translations.T("End barrier");
                case StationPartKind.EndRamp: return Translations.T("End ramp");
                case StationPartKind.MiniHigh: return Translations.T("Mini-high platform");
                case StationPartKind.Airlock: return Translations.T("Airlock");
                case StationPartKind.ScreenDoorsHalf: return Translations.T("Half-height screen doors");
                case StationPartKind.ScreenDoorsFull: return Translations.T("Full-height screen doors");
                case StationPartKind.TicketGate: return Translations.T("Ticket gates");
                case StationPartKind.Validator: return Translations.T("Validator");
                case StationPartKind.TicketMachine: return Translations.T("Ticket machine");
                case StationPartKind.StaffPoint: return Translations.T("Staff point");
                case StationPartKind.ControlRoom: return Translations.T("Control room");
                case StationPartKind.VacuumPlant: return Translations.T("Vacuum plant");
                case StationPartKind.StationBox: return Translations.T("Station box");
                case StationPartKind.Cavern: return Translations.T("Station cavern");
                default: return Translations.T("Station part");
            }
        }

        /// <summary>Whether the mode places it with two clicks: from one platform (or end) to the other.</summary>
        public static bool TwoClicks(StationPartKind kind) => StationPartChecks.IsCrossing(kind) || kind == StationPartKind.ConcourseOverTracks;
    }
}
