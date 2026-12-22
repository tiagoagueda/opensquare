using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;

namespace OpenSquare.UI
{
    /// <summary>
    /// The ground handling words of the <c>airport</c> console command (issue
    /// #1417 follow-up; docs/COMMANDS.md, docs/AVIATION.md "Ground handling"):
    /// <c>handling</c> lists the handlers and vehicle yards of the airport where
    /// the camera looks, <c>handler</c> licenses, withdraws or paints a handler,
    /// <c>yard</c> sets a yard's handler, electric share and fleet.
    /// </summary>
    static partial class AirportConsoleCommands
    {
        static bool IsHandling(string word) => word == "handling" || word == "handler" || word == "yard";

        static string Handling(string word, Airport a, string[] args)
        {
            if (a.IsLegacy)
            {
                return Translations.T("This airport has the old fixed layout: airport convert turns it into parts.");
            }

            switch (word)
            {
                case "handler":
                    return Handler(a, args);
                case "yard":
                    return Yard(a, args);
            }

            AirportPlan plan = a.Plan;
            var sb = new StringBuilder();
            foreach (AirportHandler h in plan.Handlers)
            {
                // TRANSLATORS: Console output in the airport console commands: one ground handler. {0} its number; {1} its kind; {2} its name; {3} its colour as #rrggbb
                sb.Append(Translations.T("Handler {0}: {1} {2} {3}", h.Id, KindName(h.Kind), h.Name, Hex(h.Colour))).Append('\n');
            }

            GroundService ground = a.Layout?.Ground;
            if (ground == null || !ground.UsesYards)
            {
                // TRANSLATORS: Console output in the airport console commands: an older airport of parts counts its ground vehicles instead of keeping them in yards.
                sb.Append(Translations.T("Its ground vehicles are counted, not kept in yards: a vehicle yard changes that."));
                return sb.ToString().TrimEnd();
            }

            foreach (GroundYard y in ground.Yards)
            {
                // TRANSLATORS: Console output in the airport console commands: one ground vehicle yard. {0} its part number; {1} its handler's number; {2} and {3} the stands it serves and could; {4} its vehicles; {5} the electric ones; {6} those its charging bays keep going
                sb.Append(Translations.T("Yard {0}: handler {1}, {2} of {3} stands, {4} vehicles, {5} electric ({6} charged)",
                    y.Part.Id, y.Setting.HandlerId, y.Stands.Count, y.Capacity, y.Vehicles, y.ElectricVehicles, y.Charged));
                // TRANSLATORS: Console output in the airport console commands: no apron road passes the yard's gate.
                if (!y.Reached) sb.Append(Translations.T(", no road"));
                sb.Append('\n');
            }

            int closed = 0, unserved = 0;
            foreach (AirportPart s in plan.Parts)
            {
                if (s.Kind != AirportPartKind.Stand) continue;
                if (!ground.Opens(s)) closed++;
                else if (ground.NeedsRoad(s.Id) && ground.YardOf(s.Id) == null) unserved++;
            }

            // TRANSLATORS: Console output in the airport console commands. {0} stands without an apron road (they do not open); {1} stands no vehicle yard serves
            sb.Append(Translations.T("{0} stands without an apron road, {1} without a yard.", closed, unserved));
            return sb.ToString().TrimEnd();
        }

        static string Handler(Airport a, string[] args)
        {
            string verb = args.Length > 1 ? args[1].ToLowerInvariant() : "";
            switch (verb)
            {
                case "add":
                {
                    string kind = args.Length > 2 ? args[2].ToLowerInvariant() : "";
                    if (kind != "licensed" && kind != "self")
                    {
                        return Translations.T("Use: airport handler add licensed|self [name] [#rrggbb].");
                    }

                    uint colour = 0x3070C0;
                    var name = new StringBuilder();
                    for (int i = 3; i < args.Length; i++)
                    {
                        if (TryColour(args[i], out uint c))
                        {
                            colour = c;
                            continue;
                        }

                        if (name.Length > 0) name.Append(' ');
                        name.Append(args[i]);
                    }

                    CommandQueue.Enqueue(new AddAirportHandlerCommand(a.Number, kind == "self" ? HandlerKind.SelfHandling : HandlerKind.Licensed, name.ToString(), colour));
                    // TRANSLATORS: Console output in the airport console commands. {0} the airport's number
                    return Translations.T("Licensing a handler at airport {0}.", a.Number);
                }

                case "remove":
                    if (args.Length < 3 || !int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int gone))
                    {
                        return Translations.T("Use: airport handler remove <id>.");
                    }

                    CommandQueue.Enqueue(new RemoveAirportHandlerCommand(a.Number, gone));
                    // TRANSLATORS: Console output in the airport console commands. {0} a handler's number; {1} the airport's
                    return Translations.T("Withdrawing handler {0}'s licence at airport {1}.", gone, a.Number);
                case "colour":
                case "color":
                    if (args.Length < 4 || !int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || !TryColour(args[3], out uint paint))
                    {
                        return Translations.T("Use: airport handler colour <id> #rrggbb.");
                    }

                    CommandQueue.Enqueue(new SetAirportHandlerColourCommand(a.Number, id, paint));
                    // TRANSLATORS: Console output in the airport console commands. {0} a handler's number; {1} a colour as #rrggbb
                    return Translations.T("Painting handler {0}'s vehicles {1}.", id, Hex(paint));
            }

            return Translations.T("Use: airport handler add licensed|self [name] [#rrggbb] | remove <id> | colour <id> #rrggbb.");
        }

        static string Yard(Airport a, string[] args)
        {
            if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || a.Plan.Find(id)?.Kind != AirportPartKind.GseYard)
            {
                return Translations.T("Use: airport yard <id> [handler <id>] [electric <%>] [fleet <%>].");
            }

            YardSetting setting = a.Plan.YardOf(id);
            for (int i = 2; i + 1 < args.Length; i += 2)
            {
                if (!int.TryParse(args[i + 1].TrimEnd('%'), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                {
                    return Translations.T("Use: airport yard <id> [handler <id>] [electric <%>] [fleet <%>].");
                }

                switch (args[i].ToLowerInvariant())
                {
                    case "handler": setting.HandlerId = n; break;
                    case "electric": setting.ElectricPct = n; break;
                    case "fleet": setting.FleetPct = n; break;
                    default: return Translations.T("Use: airport yard <id> [handler <id>] [electric <%>] [fleet <%>].");
                }
            }

            CommandQueue.Enqueue(new SetAirportYardCommand(a.Number, id, setting));
            // TRANSLATORS: Console output in the airport console commands. {0} a yard's part number; {1} its handler's number; {2} its electric share, percent; {3} its fleet against the standard, percent
            return Translations.T("Yard {0}: handler {1}, {2} % electric, fleet {3} %.", id, setting.HandlerId, setting.ElectricPct, setting.FleetPct);
        }

        static string KindName(HandlerKind kind) => kind switch
        {
            // TRANSLATORS: Console output in the airport console commands: the airport's own ground handling company.
            HandlerKind.AirportCompany => Translations.T("airport company"),
            // TRANSLATORS: Console output in the airport console commands: a private ground handler with a licence.
            HandlerKind.Licensed => Translations.T("licensed handler"),
            // TRANSLATORS: Console output in the airport console commands: an airline handling its own flights.
            _ => Translations.T("self-handling airline"),
        };

        static string Hex(uint colour) => "#" + (colour & 0xFFFFFF).ToString("x6", CultureInfo.InvariantCulture);

        static bool TryColour(string text, out uint colour)
        {
            colour = 0;
            string t = text.TrimStart('#');
            return text.StartsWith("#", System.StringComparison.Ordinal) && t.Length == 6
                && uint.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out colour);
        }
    }
}
