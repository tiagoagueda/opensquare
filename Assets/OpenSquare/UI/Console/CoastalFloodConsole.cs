using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Disasters;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>surge</c> console command (issue #345): the sea's storm surge
    /// climate and the coastal floods coming or striking (forecast, warning,
    /// gates closed, evacuation), ordering the low coast evacuated
    /// (<see cref="EvacuateCoastCommand"/>) and setting the climate
    /// (<see cref="SetSurgeClimateCommand"/>). Setting one off is the
    /// <c>disaster flood.coastal</c> command's (god mode).
    /// </summary>
    public static class CoastalFloodConsole
    {
        const string Usage = "Usage: surge [status] | evacuate [id] | climate <atlantic|northsea|enclosed|none|map>";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "surge",
                Usage = "[status] | evacuate [id] | climate <atlantic|northsea|enclosed|none|map>",
                Help = "Shows the sea's storm surge climate and the coastal floods coming or striking, orders the low coast evacuated, or sets how big surges get.",
                Run = Run,
            });
        }

        // After the console's own commands (SubsystemRegistration).
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterAtStart() => Register();

        static string Run(string[] args)
        {
            if (!MapSession.HasMap) return Translations.T("No map is open.");
            string verb = args.Length == 0 ? "status" : args[0].ToLowerInvariant();
            switch (verb)
            {
                case "status":
                    return Status();
                case "evacuate":
                    int id = 0;
                    if (args.Length > 1 && !int.TryParse(args[1], NumberStyles.Integer, Inv, out id)) return Usage;
                    CommandQueue.Enqueue(new EvacuateCoastCommand(id));
                    return Translations.T("Ordering the low coast evacuated.");
                case "climate":
                    if (args.Length < 2) return Usage;
                    SurgeClimate? climate;
                    switch (args[1].ToLowerInvariant())
                    {
                        case "atlantic": climate = SurgeClimate.Atlantic; break;
                        case "northsea": climate = SurgeClimate.NorthSea; break;
                        case "enclosed": climate = SurgeClimate.Enclosed; break;
                        case "none": climate = SurgeClimate.None; break;
                        case "map": climate = null; break;
                        default: return Usage;
                    }

                    CommandQueue.Enqueue(new SetSurgeClimateCommand(climate));
                    return Translations.T("Storm surge climate set.");
                default:
                    return Usage;
            }
        }

        static string Status()
        {
            SurgeClimate c = CoastalFloodSession.Instance.Climate;
            var sb = new StringBuilder();
            if (!c.Active)
            {
                sb.Append(Translations.T("No storm surges on this map."));
            }
            else
            {
                // TRANSLATORS: Console output in the coastal flood console. {0} is a number; {1} is a height; {2} is a height; {3} is a height
                sb.Append(Translations.T("Storm surges: {0} storms worth watching a year; {1} once in 10 years, {2} once in 100, {3} once in 1000.",
                    DisplayUnits.Number(c.StormsPerYear, "0.0"), DisplayUnits.Height(c.ReturnLevelM(10)), DisplayUnits.Height(c.ReturnLevelM(100)),
                    DisplayUnits.Height(c.ReturnLevelM(1000))));
            }

            DisasterScheduler scheduler = DisasterSession.Scheduler;
            if (scheduler == null) return sb.ToString();
            foreach (Disaster d in scheduler.Active)
            {
                CoastalSurge s = CoastalFloodKind.SurgeOf(d);
                if (s == null) continue;
                // TRANSLATORS: Console output in the coastal flood console. {0} is a value; {1} is the phase; {2} is the is na n; {3} is the is na n; {4} is the warning name
                sb.Append('\n').Append(Translations.T("Coastal flood {0} ({1}): forecast surge {2}, sea up to {3} above mean sea level; warning: {4}.",
                    d.Id, Phase(d.Phase), float.IsNaN(s.ForecastM) ? "-" : DisplayUnits.Height(s.ForecastM),
                    float.IsNaN(s.ForecastPeakM) ? "-" : DisplayUnits.Height(s.ForecastPeakM), WarningName(s.Level)));
                // TRANSLATORS: Console output in the coastal flood console. {0} is the count
                if (s.ClosedGates.Count > 0) sb.Append(' ').Append(Translations.T("Gates closed: {0}.", s.ClosedGates.Count));
                // TRANSLATORS: Console output in the coastal flood console. {0} is the evacuated people
                if (s.Evacuated) sb.Append(' ').Append(Translations.T("Evacuated: {0} people.", s.EvacuatedPeople));
            }

            return sb.ToString();
        }

        static string Phase(DisasterPhase p) => p switch
        {
            // TRANSLATORS: Console output in the coastal flood console. Short text: keep the translation short too
            DisasterPhase.Warning => Translations.T("coming"),
            // TRANSLATORS: Console output in the coastal flood console. Short text: keep the translation short too
            DisasterPhase.Impact => Translations.T("striking"),
            // TRANSLATORS: Console output in the coastal flood console. Short text: keep the translation short too
            DisasterPhase.Aftermath => Translations.T("aftermath"),
            // TRANSLATORS: Console output in the coastal flood console. Short text: keep the translation short too
            _ => Translations.T("over"),
        };

        static string WarningName(SurgeWarning w) => w switch
        {
            // TRANSLATORS: Console output in the coastal flood console. Short text: keep the translation short too
            SurgeWarning.Watch => Translations.T("watch"),
            // TRANSLATORS: Console output in the coastal flood console. Short text: keep the translation short too
            SurgeWarning.Warning => Translations.T("warning"),
            // TRANSLATORS: Console output in the coastal flood console. Short text: keep the translation short too
            SurgeWarning.Severe => Translations.T("severe"),
            // TRANSLATORS: Console output in the coastal flood console. Short text: keep the translation short too
            _ => Translations.T("none"),
        };
    }
}
