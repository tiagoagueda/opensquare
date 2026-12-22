using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>The <c>platform</c> console command (#1396): the stations and drawn platforms, old stations' legacy platforms among them (see docs/COMMANDS.md).</summary>
    static class StationConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "platform",
                Usage = "list | convert <station #>",
                Help = "Platforms: platform list shows every station with its platforms (length, side, kind, height, and whether it is an old station's legacy platform or exempt); platform convert <station #> rebuilds an old station as its preset's parts (free), where a preset stands for its type.",
                Run = Command,
            });
        }

        static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        static string Command(string[] args)
        {
            string verb = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
            switch (verb)
            {
                case "list":
                    return List();
                case "convert":
                    return Convert(args);
                default:
                    return Translations.T("Use: platform list or platform convert <station #>.");
            }
        }

        static string List()
        {
            EntityManager em = Em;
            var text = new StringBuilder();
            foreach (Entity station in StationQueries.Stations(em))
            {
                Station s = em.GetComponentData<Station>(station);
                string name = s.Name.Length > 0 ? s.Name.ToString() : StationName(em, s);
                // TRANSLATORS: Console output of platform list. {0} is the station's number; {1} its name.
                text.AppendLine(Translations.T("Station {0}: {1}", s.Number.ToString(CultureInfo.InvariantCulture), name));
                var platforms = StationQueries.PlatformsOf(em, station);
                for (int i = 0; i < platforms.Count; i++)
                {
                    Platform p = em.GetComponentData<Platform>(platforms[i]);
                    // TRANSLATORS: "old station" marks a platform kept from a station placed before drawn platforms; "exempt" marks a landmark's or imported platform the platform rules do not apply to. Both are short tags in a console list.
                    string flags = p.Legacy ? Translations.T("old station") : p.Exempt ? Translations.T("exempt") : string.Empty;
                    // TRANSLATORS: Console output of platform list. {0} is the platform's number at its station; {1} its length; {2} its side of the track; {3} its kind; {4} its height in millimetres; {5} what it is, if old or exempt.
                    text.AppendLine(Translations.T("  Platform {0}: {1} long, {2}, {3}, {4} mm {5}", (i + 1).ToString(CultureInfo.InvariantCulture), DisplayUnits.Length(p.Length),
                        p.Side < 0 ? Translations.T("left") : Translations.T("right"), PlatformKinds.Key(p.Kind), p.HeightMm.ToString(CultureInfo.InvariantCulture), flags).TrimEnd());
                }
            }

            return text.Length == 0 ? Translations.T("There are no stations with platforms.") : text.ToString().TrimEnd();
        }

        /// <summary>The name of an old station: its type's, or "Station n" for a drawn one.</summary>
        static string StationName(EntityManager em, Station s)
        {
            if (s.Facility != Entity.Null && em.Exists(s.Facility) && em.HasComponent<TransportFacility>(s.Facility))
            {
                TransportFacilityType type = TransportCatalog.Type(em.GetComponentData<TransportFacility>(s.Facility).Type.ToString());
                if (type != null) return type.Id;
            }

            return Translations.T("Station {0}", s.Number.ToString(CultureInfo.InvariantCulture));
        }

        static string Convert(string[] args)
        {
            if (args.Length < 2 || !int.TryParse(args[1], out int number))
            {
                return Translations.T("Use: platform convert <station #>, numbers from platform list.");
            }

            foreach (Entity station in StationQueries.Stations(Em))
            {
                Station s = Em.GetComponentData<Station>(station);
                if (s.Number != number) continue;
                if (s.Facility == Entity.Null || !Em.Exists(s.Facility) || !Em.HasComponent<TransportFacility>(s.Facility))
                {
                    return Translations.T("This station is already drawn from parts.");
                }

                if (!LegacyStations.CanConvert(Em, s.Facility))
                {
                    return Translations.T("No preset rebuilds this old station, or it is converted already.");
                }

                var position = Em.GetComponentData<TransportFacility>(s.Facility).Position;
                CommandQueue.Enqueue(new ConvertStationCommand(position, 1f));
                // TRANSLATORS: Console reply when an old station is rebuilt from station parts; {0} is the station's number in "platform list".
                return Translations.T("Converting station {0} to its preset.", number.ToString(CultureInfo.InvariantCulture));
            }

            return Translations.T("There is no such station.");
        }
    }
}
