using System.Text;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Disasters;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>volcano</c> console command (issue #354): the map's volcanoes
    /// (the <c>volcano</c> feature's vents) and each eruption coming or going
    /// on: its size, stage and alert level, when it erupts and ends, its lava
    /// and ash, what it destroyed, and the airports ash has shut. Read only;
    /// setting one off is the <c>disaster volcano</c> command's (god mode).
    /// </summary>
    public static class VolcanoConsole
    {
        public static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "volcano",
                Usage = "",
                Help = "Shows the map's volcanoes and the eruptions coming or going on: size, alert level, lava, ash, damage and the airports shut.",
                Run = Run,
            });
        }

        // After the console's own commands (SubsystemRegistration).
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterAtStart() => Register();

        static string Run(string[] args)
        {
            if (!MapSession.HasMap) return Translations.T("No map is open.");
            var sb = new StringBuilder();
            DisasterSite site = DisasterSession.Site;
            int vents = site == null ? 0 : site.SpotsOf(DisasterFeatures.Volcano).Count;
            // TRANSLATORS: Console output in the volcano console. {0} is a number
            sb.AppendLine(Translations.T("Volcanoes on the map: {0}.", DisplayUnits.Count(vents)));
            if (site != null)
            {
                foreach (DisasterSpot s in site.SpotsOf(DisasterFeatures.Volcano))
                {
                    // TRANSLATORS: Console output in the volcano console. {0} is a number; {1} is a number; {2} is a height
                    sb.AppendLine(Translations.T("  vent at ({0}, {1}), {2} above the volcanic ground round it",
                        DisplayUnits.Number(s.X, "0"), DisplayUnits.Number(s.Z, "0"), DisplayUnits.Height(s.Weight)));
                }
            }

            int eruptions = 0;
            foreach (Disaster d in VolcanoSession.Active())
            {
                eruptions++;
                var e = (VolcanoEruption)d.Data;
                // TRANSLATORS: Console output in the volcano console. {0} is a value; {1} is the vei; {2} is a number; {3} is a number; {4} is the stage name; {5} is the alert name; {6} is the day number; {7} is the day number; {8} is a length
                sb.AppendLine(Translations.T("#{0} VEI {1} at ({2}, {3}): {4}, alert {5}; erupts on day {6}, ends on day {7}; evacuation zone {8}.",
                    d.Id, e.Vei, DisplayUnits.Number(e.VentX, "0"), DisplayUnits.Number(e.VentZ, "0"), StageName(e.Stage), AlertName(e.Alert),
                    Core.Calendar.GameCalendar.DayNumber(e.EruptsMs), Core.Calendar.GameCalendar.DayNumber(e.EndsMs), DisplayUnits.Length(e.EvacuationRadiusM)));
                // TRANSLATORS: Console output in the volcano console. {0} is a number; {1} is an area; {2} is a number; {3} is a number; {4} is a number; {5} is a number
                sb.AppendLine(Translations.T("  lava {0} m³ over {1}; ash fallen {2} m³; buildings buried {3}, roofs down {4}, roofs damaged {5}.",
                    DisplayUnits.Number(e.Lava?.PouredM3 ?? 0, "#,0"), DisplayUnits.Area(e.Lava?.CoveredM2 ?? 0), DisplayUnits.Number(e.AshM3, "#,0"),
                    DisplayUnits.Count(e.BuildingsBuried), DisplayUnits.Count(e.RoofsCollapsed), DisplayUnits.Count(e.RoofsDamaged)));
            }

            if (eruptions == 0) sb.AppendLine(Translations.T("No eruption is coming or going on."));
            // TRANSLATORS: Console output in the volcano console. {0} is a number
            sb.Append(Translations.T("Airports shut by ash: {0}.", DisplayUnits.Count(VolcanoSession.ShutAirports)));
            return sb.ToString();
        }

        static string StageName(VolcanoStage s) => s switch
        {
            // TRANSLATORS: Console output in the volcano console. Short text: keep the translation short too
            VolcanoStage.Unrest => Translations.T("unrest"),
            // TRANSLATORS: Console output in the volcano console. Short text: keep the translation short too
            VolcanoStage.Erupting => Translations.T("erupting"),
            // TRANSLATORS: Console output in the volcano console. Short text: keep the translation short too
            VolcanoStage.Waning => Translations.T("waning"),
            // TRANSLATORS: Console output in the volcano console. Short text: keep the translation short too
            _ => Translations.T("ended"),
        };

        static string AlertName(VolcanoAlert a) => a switch
        {
            // TRANSLATORS: Console output in the volcano console. Short text: keep the translation short too
            VolcanoAlert.Advisory => Translations.T("yellow"),
            // TRANSLATORS: Console output in the volcano console. Short text: keep the translation short too
            VolcanoAlert.Watch => Translations.T("orange"),
            // TRANSLATORS: Console output in the volcano console. Short text: keep the translation short too
            VolcanoAlert.Warning => Translations.T("red"),
            // TRANSLATORS: Console output in the volcano console. Short text: keep the translation short too
            _ => Translations.T("green"),
        };
    }
}
