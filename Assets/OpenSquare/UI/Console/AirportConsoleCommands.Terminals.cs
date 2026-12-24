using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>The terminal words of the <c>airport</c> command (issues #1450, #1451, #1452; docs/COMMANDS.md): the capacity chain with its bottleneck, the processors of a hall, the staff by employer, and the inside view.</summary>
    static partial class AirportConsoleCommands
    {
        static bool IsTerminal(string word) => word == "terminal" || word == "processors" || word == "staff";

        static string Terminal(string word, Airport a, string[] args)
        {
            if (a.IsLegacy)
            {
                // TRANSLATORS: Console output of the airport command. "airport convert" is what the player types: do not translate it
                return Translations.T("This airport has the old fixed layout: airport convert turns it into parts.");
            }

            return word switch
            {
                "processors" => Processors(a, args),
                "staff" => Staff(a),
                _ => Chain(a),
            };
        }

        /// <summary>The capacity chain, link by link, the bottleneck marked; the farthest gate, the stations' share and the hotels' guests.</summary>
        static string Chain(Airport a)
        {
            TerminalChain chain = a.Capacity.Chain;
            if (chain == null)
            {
                // TRANSLATORS: Console output of the airport command: the airport where the camera looks has no terminal of parts
                return Translations.T("This airport has no terminal hall.");
            }

            var sb = new StringBuilder();
            for (int i = 0; i < TerminalChain.LinkCount; i++)
            {
                var link = (TerminalLink)i;
                sb.Append(link == chain.Bottleneck ? "> " : "  ");
                if (chain[link] == TerminalChain.Unlimited)
                {
                    // TRANSLATORS: Console output of airport terminal: a link of the terminal's capacity chain that this airport does not need. {0} is the link's name (as "passport control")
                    sb.Append(Translations.T("{0}: not needed", LinkName(link))).Append('\n');
                    continue;
                }

                // TRANSLATORS: Console output of airport terminal: a link of the terminal's capacity chain. {0} is its name (as "security"); {1} passengers an hour; {2} how that compares with the passengers the runway and stands bring (as "optimum"); {3} the number of its first part, 0 for none
                sb.Append(Translations.T("{0}: {1} passengers an hour, {2} (part {3})", LinkName(link), chain[link], BandName(chain.Band(link)), chain.PartOf[i])).Append('\n');
            }

            // TRANSLATORS: Console output of airport terminal. {0} is what the whole terminal handles, passengers an hour; {1} the slowest link's name (as "security"); {2} the passengers an hour the runway and stands bring
            sb.Append(Translations.T("The terminal handles {0} passengers an hour, limited by {1}; the runway and stands bring {2}.",
                chain.PassengersPerHour, LinkName(chain.Bottleneck), chain.AirsidePassengersPerHour)).Append('\n');
            if (chain.FarthestGateId != 0)
            {
                // TRANSLATORS: Console output of airport terminal. {0} is the farthest gate's part number; {1} a distance with its unit
                sb.Append(Translations.T("Farthest gate: {0}, {1} on foot.", chain.FarthestGateId, DisplayUnits.Length(chain.FarthestWalkM)));
                // TRANSLATORS: Console output of airport terminal, after the walk to the farthest gate: part of the way is on a people mover
                if (chain.PeopleMover) sb.Append(' ').Append(Translations.T("A people mover takes them part of the way."));
                sb.Append('\n');
            }

            // TRANSLATORS: Console output of airport terminal. {0} is a percentage: passengers who come by train, metro or bus
            sb.Append(Translations.T("By train, metro and bus: {0:0} %.", chain.TransitShare * 100));
            using EntityQuery query = Em.CreateEntityQuery(typeof(SimClock));
            if (a.Plan.Count(AirportPartKind.Hotel) > 0 && query.TryGetSingleton(out SimClock clock))
            {
                // TRANSLATORS: Console output of airport terminal. {0} is a number of people
                sb.Append('\n').Append(Translations.T("Guests at the airport's hotels tonight: {0}.", AirportHotels.GuestsTonight(a, (int)clock.DayNumber, clock.WorldSeed)));
            }

            return sb.ToString();
        }

        /// <summary><c>airport processors [&lt;kind&gt; &lt;count&gt; [&lt;building&gt;]]</c>: lists what each hall and satellite holds, or sets how many of one it does.</summary>
        static string Processors(Airport a, string[] args)
        {
            AirportPlan plan = a.Plan;
            if (args.Length < 2)
            {
                var sb = new StringBuilder();
                foreach (AirportPart b in plan.Parts)
                {
                    if (!AirportTerminals.IsTerminalBuilding(b.Kind)) continue;
                    var words = new StringBuilder();
                    for (int i = 0; i < AirportStaff.Processors.Length; i++)
                    {
                        int n = AirportStaff.CountOf(plan, b, i);
                        if (n > 0) words.Append(words.Length > 0 ? ", " : "").Append(AirportStaff.Processors[i].word).Append(' ').Append(n.ToString(CultureInfo.InvariantCulture));
                    }

                    if (b.Kind == AirportPartKind.Satellite && words.Length == 0) continue;
                    // TRANSLATORS: Console output of airport processors: a terminal building. {0} is its part number; {1} what it holds, in the command's own words (as "check-in 12, security 4")
                    sb.Append(Translations.T("Building {0}: {1}", b.Id, words.Length > 0 ? words.ToString() : "0")).Append('\n');
                }

                // TRANSLATORS: Console output of the airport command: the airport where the camera looks has no terminal of parts
                return sb.Length > 0 ? sb.ToString().TrimEnd() : Translations.T("This airport has no terminal hall.");
            }

            int which = AirportStaff.ProcessorOf(args[1]);
            if (which < 0 || args.Length < 3 || !int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) || count < 0)
            {
                return ProcessorsUse();
            }

            AirportPart hall = null;
            if (args.Length > 3)
            {
                if (!int.TryParse(args[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)) return ProcessorsUse();
                hall = plan.Find(id);
            }
            else
            {
                foreach (AirportPart b in plan.Of(AirportPartKind.ProcessorHall))
                {
                    hall = b;
                    break;
                }
            }

            if (args.Length > 3 && (hall == null || !AirportTerminals.IsTerminalBuilding(hall.Kind)))
            {
                // TRANSLATORS: Console output of airport processors: the part number given is not a terminal building's. {0} is the number
                return Translations.T("{0} is not a terminal building of this airport.", args[3]);
            }

            if (hall == null)
            {
                // TRANSLATORS: Console output of the airport command: the airport where the camera looks has no terminal of parts
                return Translations.T("This airport has no terminal hall.");
            }

            (string word, AirportPartKind kind, CodeLetter letter) = AirportStaff.Processors[which];
            int had = AirportStaff.CountOf(plan, hall, which);
            CommandQueue.Enqueue(new SetAirportProcessorsCommand(a.Number, hall.Id, kind, letter, count));
            // TRANSLATORS: Console output of airport processors: asks for a change, which the airport's checks may still refuse. {0} is a terminal building's part number; {1} the processor in the command's own word (as "check-in"); {2} how many it had; {3} how many it is to have
            return Translations.T("Building {0}: {1} from {2} to {3}.", hall.Id, word, had, count);
        }

        // TRANSLATORS: Console output: how a command is used. The words are what the player types: translate only "Use", "count" and "building"
        static string ProcessorsUse() => Translations.T("Use: airport processors [check-in|bag-drop|security|passport|reclaim|wide-reclaim|shops <count> [building]].");

        /// <summary>The posts by who employs them, the city's own marked.</summary>
        static string Staff(Airport a)
        {
            int[] posts = AirportStaff.Posts(a);
            var sb = new StringBuilder();
            for (int i = 0; i < posts.Length; i++)
            {
                if (posts[i] <= 0) continue;
                var employer = (AirportEmployer)i;
                sb.Append(AirportPartCatalog.CityPays(employer, a.Plan)
                    // TRANSLATORS: Console output of airport staff. {0} is who employs them (as "airport operator"); {1} a number of jobs
                    ? Translations.T("{0}: {1} jobs, paid by the city", AirportEmployers.Name(employer), posts[i])
                    // TRANSLATORS: Console output of airport staff. {0} is who employs them (as "border and customs"); {1} a number of jobs
                    : Translations.T("{0}: {1} jobs", AirportEmployers.Name(employer), posts[i])).Append('\n');
            }

            // TRANSLATORS: Console output of airport staff
            return sb.Length > 0 ? sb.ToString().TrimEnd() : Translations.T("Nobody works at this airport yet.");
        }

        /// <summary><c>airport inside off|1|2|3</c>: the inside view of every terminal, up to a floor.</summary>
        static string Inside(string[] args)
        {
            string to = args.Length > 1 ? args[1].ToLowerInvariant() : "";
            int floors = 0;
            if (to != "off" && (!int.TryParse(to, NumberStyles.Integer, CultureInfo.InvariantCulture, out floors) || floors < 1 || floors > TerminalBlocks.MaxFloors))
            {
                // TRANSLATORS: Console output: how a command is used. The words are what the player types: translate only "Use"
                return Translations.T("Use: airport inside off|1|2|3.");
            }

            TerminalView.Floors = floors;
            return floors == 0
                // TRANSLATORS: Console output of airport inside: the view of the terminals' inside is off
                ? Translations.T("The terminals are drawn from outside.")
                // TRANSLATORS: Console output of airport inside. {0} is a number of floors, counted from the ground floor
                : Translations.T("The terminals are drawn open, up to floor {0}.", floors);
        }

        static string LinkName(TerminalLink link) => link switch
        {
            // TRANSLATORS: A link of an airport terminal's capacity chain: the check-in desks and bag drops. Short text: keep the translation short too
            TerminalLink.CheckIn => Translations.T("check-in"),
            // TRANSLATORS: A link of an airport terminal's capacity chain: the security screening lanes. Short text: keep the translation short too
            TerminalLink.Security => Translations.T("security"),
            // TRANSLATORS: A link of an airport terminal's capacity chain: passport and customs desks. Short text: keep the translation short too
            TerminalLink.Passport => Translations.T("passport control"),
            // TRANSLATORS: A link of an airport terminal's capacity chain: the gates where passengers board. Short text: keep the translation short too
            TerminalLink.Gates => Translations.T("gates"),
            // TRANSLATORS: A link of an airport terminal's capacity chain: the baggage reclaim belts. Short text: keep the translation short too
            TerminalLink.Reclaim => Translations.T("baggage reclaim"),
            // TRANSLATORS: A link of an airport terminal's capacity chain: the kerb, the car parks and the stations. Short text: keep the translation short too
            _ => Translations.T("kerb and car parks"),
        };

        static string BandName(ServiceBand band) => band switch
        {
            // TRANSLATORS: How a part of an airport terminal compares with the passengers it must handle: much more than needed. Short text: keep the translation short too
            ServiceBand.OverDesign => Translations.T("more than needed"),
            // TRANSLATORS: How a part of an airport terminal compares with the passengers it must handle: just right. Short text: keep the translation short too
            ServiceBand.Optimum => Translations.T("enough"),
            // TRANSLATORS: How a part of an airport terminal compares with the passengers it must handle: a little too small. Short text: keep the translation short too
            ServiceBand.SubOptimum => Translations.T("tight"),
            // TRANSLATORS: How a part of an airport terminal compares with the passengers it must handle: much too small. Short text: keep the translation short too
            _ => Translations.T("too little"),
        };
    }
}
