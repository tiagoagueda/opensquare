using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// What the parts mode shows of each part (#1390): its model's catalog id, its Lucide pictogram, and its name for the
    /// mouse-over. The model id is <c>core.europe-transit/station-part-</c> and the kind's key
    /// (<see cref="StationPartKinds.Key"/>) with dashes, as <c>station-part-street-entrance-stairs</c>; the models, their
    /// sizes and how they are fitted to a part are <see cref="StationPartModels"/>'s (the view draws a plain box of the
    /// part's size while one is missing).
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
        public static string Name(StationPartKind kind) => Translations.T(EnglishName(kind));

        /// <summary>The part's name in English (marked for translation): the HUD's buttons take it and translate it.</summary>
        public static string EnglishName(StationPartKind kind)
        {
            switch (kind)
            {
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Stairs: return Translations.Mark("Stairs");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Escalator: return Translations.Mark("Escalator");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Lift: return Translations.Mark("Lift");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Ramp: return Translations.Mark("Ramp");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Footbridge: return Translations.Mark("Footbridge");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Underpass: return Translations.Mark("Underpass");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.FootCrossing: return Translations.Mark("Foot crossing");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Concourse: return Translations.Mark("Concourse");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.ConcourseOverTracks: return Translations.Mark("Concourse over the tracks");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Building: return Translations.Mark("Station building");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.StreetEntrance: return Translations.Mark("Street entrance");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.StreetEntranceStairs: return Translations.Mark("Stairs from the street");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Canopy: return Translations.Mark("Canopy");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Bench: return Translations.Mark("Bench");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.EndBarrier: return Translations.Mark("End barrier");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.EndRamp: return Translations.Mark("End ramp");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.MiniHigh: return Translations.Mark("Mini-high platform");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Airlock: return Translations.Mark("Airlock");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.ScreenDoorsHalf: return Translations.Mark("Half-height screen doors");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.ScreenDoorsFull: return Translations.Mark("Full-height screen doors");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.TicketGate: return Translations.Mark("Ticket gates");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Validator: return Translations.Mark("Validator");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.TicketMachine: return Translations.Mark("Ticket machine");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.StaffPoint: return Translations.Mark("Staff point");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.ControlRoom: return Translations.Mark("Control room");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.VacuumPlant: return Translations.Mark("Vacuum plant");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.StationBox: return Translations.Mark("Station box");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                case StationPartKind.Cavern: return Translations.Mark("Station cavern");
                // TRANSLATORS: A station part's name, on mouse-over in the station tool's parts row (#1390). Short text: keep the translation short too
                default: return Translations.Mark("Station part");
            }
        }

        /// <summary>Whether the mode places it with two clicks: from one platform (or end) to the other.</summary>
        public static bool TwoClicks(StationPartKind kind) => StationPartChecks.IsCrossing(kind) || kind == StationPartKind.ConcourseOverTracks;
    }
}
