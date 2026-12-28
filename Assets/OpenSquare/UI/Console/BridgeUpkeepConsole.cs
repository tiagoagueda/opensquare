using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>bridges</c> console command: the bridges' upkeep, condition, inspections and repairs (<see cref="BridgeUpkeepSession"/>, #153),
    /// a list of them by condition, and the works and limits of the one where the camera looks (<see cref="OrderBridgeWorksCommand"/>, #1765).
    /// </summary>
    public static class BridgeUpkeepConsole
    {
        /// <summary>The most bridges listed: those in the worst condition.</summary>
        const int Listed = 20;

        /// <summary>How far from where the camera looks the bridge may be, metres.</summary>
        const float Reach = 60f;

        public static void Register() => ConsoleCommands.Register(new ConsoleCommand
        {
            Name = "bridges",
            Usage = "[list | here | inspect|repair [half|nights] | renew <deck|joints|machinery|all> [now|<days>|cancel] [half|nights] | close <days> [half|nights] | open | limit <none|lorries|half|closed> | guards | replace <design> [<piers>] | cancel | lines [<line> [on|off]]]",
            Help = "Shows the bridges and viaducts: their deck, upkeep, condition, and the inspections and repairs under way or waiting for money. "
                + "list names them from the worst condition. The rest act on the bridge where the camera looks: here shows it; inspect, repair, renew, close and replace order works, half of it or the nights only where asked for; "
                + "open ends a closure; limit keeps lorries, half of the lanes or all traffic off it; guards keep ships off its piers in water; replace takes the designs of road bridge and the piers of road piers. Works begin the next day; until then cancel takes them back with their price. "
                + "lines names the pipes and cables under its deck, with a line what it costs to lay or take out, and with on or off does it.",
            Run = Run,
        });

        // After the console's own commands (SubsystemRegistration).
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterAtStart() => Register();

        static string Run(string[] args)
        {
            if (args.Length == 0) return Describe();
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Describe();
            EntityManager em = world.EntityManager;
            string word = args[0].ToLowerInvariant();
            if (word == "list") return List(em);
            if (word == "lines") return Lines(em, args);
            if (!TryOrder(args, out BridgeOrder order) && word != "here")
            {
                return Translations.T("Use: bridges, bridges list, bridges here, bridges inspect|repair [half|nights], bridges renew <deck|joints|machinery|all> [now|<days>|cancel] [half|nights], bridges close <days> [half|nights], bridges open, bridges limit <none|lorries|half|closed>, bridges guards, bridges replace <design> [<piers>], bridges cancel or bridges lines [<line> [on|off]].");
            }

            BridgeOperations.Bridge bridge = BridgeOperations.Find(em, TunnelConsoleCommands.ViewCentre(), Reach);
            if (bridge == null) return Translations.T("Look at a bridge first.");
            if (word == "here") return Describe(em, bridge);
            BridgeQuote quote = BridgeOperations.Quote(em, bridge, order);
            if (quote.Refusal != null) return Translations.T(quote.Refusal);
            BridgeOperations.Piece first = bridge.Pieces[0];
            RoadBridgeSpan span = first.Spans[0];
            SentCommands.Send(new OrderBridgeWorksCommand(em.GetComponentData<RoadSegment>(first.Segment).Curve.Position((span.T0 + span.T1) * 0.5f), order));
            if (order.Kind == BridgeOrderKind.Cancel) return Translations.T("Asked for: the works are cancelled and their price comes back.");
            // TRANSLATORS: Console output about works asked for on a bridge. {0} is an amount of money; {1} is a number of days
            return Translations.T("Asked for: {0}, {1} days.", DisplayUnits.Money(quote.Cost.Total / 100.0), quote.Days);
        }

        /// <summary>What the bridge where the camera looks carries under its deck; lays a utility line over it or takes one out.</summary>
        static string Lines(EntityManager em, string[] args)
        {
            Unity.Mathematics.float3 look = TunnelConsoleCommands.ViewCentre();
            BridgeOperations.Bridge bridge = BridgeOperations.Find(em, look, Reach, out Entity on);
            if (bridge == null) return Translations.T("Look at a bridge first.");
            List<BridgeOperations.Piece> deck = BridgeOperations.DeckOf(em, bridge, on);
            if (args.Length == 1)
            {
                string carried = Names(BridgeOperations.LinesOf(deck)), laying = Names(BridgeOperations.LinesBeingLaid(deck));
                string text = carried.Length == 0
                    // TRANSLATORS: Console output about the bridge where the camera looks: no water main, cable or other utility line hangs under it
                    ? Translations.T("The bridge carries no utility lines.")
                    // TRANSLATORS: Console output about the bridge where the camera looks. {0} is a list of utility lines, such as "Water main, Fibre"
                    : Translations.T("The bridge carries: {0}.", carried);
                using EntityQuery time = em.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
                long nowMs = time.TryGetSingleton(out Core.SimClock clock) ? clock.CalendarMs : 0L;
                // TRANSLATORS: Console output about the bridge where the camera looks, after what it carries. {0} is a list of utility lines that works are laying now, such as "Water main, Fibre"; {1} is a number of days
                if (laying.Length > 0) text += " " + Translations.T("Being laid: {0}, {1} days left.", laying, BridgeOperations.LineDaysLeft(em, deck, nowMs));
                if (bridge.MovableSpans > 0) text += " " + Translations.T(BridgeLines.UnderChannel);
                return text;
            }

            string state = args.Length > 2 ? args[2].ToLowerInvariant() : null;
            if (!BoreLines.TryParse(args[1], out BoreLine line) || (state != null && state != "on" && state != "off"))
            {
                // TRANSLATORS: Console output: how to use "bridges lines". The words in the list are typed as they are: do not translate them
                return Translations.T("Use: bridges lines [<line> [on|off]]. Lines: water, sewer, storm, lv, mv, hv, transmission, gas, heating, fibre, telephone, cable-tv.");
            }

            // Without on or off: what changing it would cost, changing nothing.
            bool has = BridgeOperations.LinesOf(deck).Has(line), lay = state == null ? !has : state == "on", asState = Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateGrid);
            string name = Translations.T(BoreLines.Name(line));
            string problem = SetBridgeLineCommand.Check(em, bridge, deck, line, lay, Core.GameSession.IsScenarioEditor, asState, out long cents, out int days);
            if (problem != null) return Translations.T("{0}. {1}", name, Translations.T(problem));
            if (state != null)
            {
                BridgeOperations.Piece at = deck.Find(p => p.Segment == on) ?? deck[0];
                RoadBridgeSpan span = at.Spans[0];
                SentCommands.Send(new SetBridgeLineCommand(em.GetComponentData<RoadSegment>(at.Segment).Curve.Position((span.T0 + span.T1) * 0.5f), line, lay) { AsState = asState });
                return Translations.T("Asked for: {0}, {1} days.", DisplayUnits.Money(cents / 100.0), days);
            }

            return RoadInspector.BridgeLineOffer(has, name, DisplayUnits.Money(cents / 100.0), days, BridgeOperations.ClosesOneLane(deck));

            static string Names(BoreLineSet lines)
            {
                var names = new List<string>();
                foreach (BoreLine each in BoreLines.In(lines)) names.Add(Translations.T(BoreLines.Name(each)));
                return string.Join(", ", names);
            }
        }

        /// <summary>The order the words ask for.</summary>
        internal static bool TryOrder(string[] args, out BridgeOrder order)
        {
            order = default;
            order.Way = BridgeWorksWay.Full;
            var words = new List<string>();
            foreach (string arg in args)
            {
                string w = arg.ToLowerInvariant();
                if (w == "nights" || w == "night") order.Way = BridgeWorksWay.Nights;
                else if (w == "half" && words.Count > 0 && words[0] != "limit") order.Way = BridgeWorksWay.Half;
                else words.Add(w);
            }

            string second = words.Count > 1 ? words[1] : null;
            switch (words.Count > 0 ? words[0] : null)
            {
                case "inspect":
                    order.Kind = BridgeOrderKind.Inspect;
                    return true;
                case "repair":
                    order.Kind = BridgeOrderKind.Repair;
                    return true;
                case "open":
                    order.Kind = BridgeOrderKind.Open;
                    return true;
                case "cancel":
                    order.Kind = BridgeOrderKind.Cancel;
                    return true;
                case "guards":
                    order.Kind = BridgeOrderKind.Guards;
                    return true;
                case "close":
                    order.Kind = BridgeOrderKind.Close;
                    return int.TryParse(second, NumberStyles.None, CultureInfo.InvariantCulture, out order.Days) && order.Days > 0 && order.Days <= OrderBridgeWorksCommand.MaxDays;
                case "limit":
                    order.Kind = BridgeOrderKind.Limit;
                    order.Limit = second switch { "lorries" => BridgeLimit.NoLorries, "half" => BridgeLimit.Half, "closed" => BridgeLimit.Closed, _ => BridgeLimit.None };
                    return second == "none" || order.Limit != BridgeLimit.None;
                case "renew":
                    order.Kind = BridgeOrderKind.Renew;
                    order.Parts = second switch
                    {
                        "deck" => BridgeParts.Deck, "joints" => BridgeParts.Joints, "machinery" => BridgeParts.Machinery, "all" => BridgeParts.All, _ => BridgeParts.None,
                    };
                    if (order.Parts == BridgeParts.None) return false;
                    string when = words.Count > 2 ? words[2] : "now";
                    if (when == "cancel") order.Days = -1;
                    else if (when != "now") return int.TryParse(when, NumberStyles.None, CultureInfo.InvariantCulture, out order.Days) && order.Days <= OrderBridgeWorksCommand.MaxDays;
                    return true;
                case "replace":
                    order.Kind = BridgeOrderKind.Replace;
                    int piers = words.Count > 2 ? RoadConsoleCommands.PierForm(words[2]) : (int)BridgePierForm.Auto;
                    if (piers < 0 || !RoadConsoleCommands.TryDesign(second, out order.Style, out order.Form)) return false;
                    order.Piers = (BridgePierForm)piers;
                    return order.Style != BridgeStyle.Auto;
                default:
                    return false;
            }
        }

        /// <summary>The bridges in the worst condition first; as bad as each other, in their own order.</summary>
        internal static List<(BridgeOperations.Bridge bridge, BridgeCell state)> ByCondition(EntityManager em)
        {
            long day = BridgeOperations.Today(em);
            var all = new List<(BridgeOperations.Bridge bridge, BridgeCell state)>();
            foreach (BridgeOperations.Bridge b in BridgeOperations.Bridges(em)) all.Add((b, BridgeOperations.StateOf(b, day)));
            all.Sort((a, b) => a.state.Limit != b.state.Limit ? b.state.Limit.CompareTo(a.state.Limit)
                : a.state.Decay != b.state.Decay ? b.state.Decay.CompareTo(a.state.Decay) : a.bridge.Key.CompareTo(b.bridge.Key));
            return all;
        }

        static string List(EntityManager em)
        {
            List<(BridgeOperations.Bridge bridge, BridgeCell state)> all = ByCondition(em);
            if (all.Count == 0) return Translations.T("There are no bridges.");
            var text = new StringBuilder();
            for (int i = 0; i < all.Count && i < Listed; i++) text.Append(i > 0 ? "\n" : string.Empty).Append(Describe(em, all[i].bridge));
            // TRANSLATORS: Console output after a list of bridges. {0} is the number of bridges not listed
            if (all.Count > Listed) text.Append('\n').Append(Translations.T("and {0} more", all.Count - Listed));
            return text.ToString();
        }

        /// <summary>A bridge's name: its street's, or what it is.</summary>
        internal static string NameOf(EntityManager em, BridgeOperations.Bridge bridge)
        {
            foreach (BridgeOperations.Piece p in bridge.Pieces)
            {
                string street = StreetNameEditor.Get(em, p.Segment);
                if (street.Length > 0) return street;
            }

            // TRANSLATORS: What a bridge without a street name is called. {0} is a type of bridge, such as "Girder"
            return Translations.T("{0} bridge", BuildProblemText.BridgeFormName(bridge.Type, bridge.Form));
        }

        /// <summary>One bridge in one line.</summary>
        static string Describe(EntityManager em, BridgeOperations.Bridge b)
        {
            long day = BridgeOperations.Today(em);
            BridgeCell c = BridgeOperations.StateOf(b, day);
            // TRANSLATORS: Console output: one bridge. {0} is its name; {1} its type; {2} its length and {3} its main span in metres; {4} its age in years; {5} its condition in per cent; {6} the days since it was inspected; {7}, {8} and {9} the ages in years of its deck, joints and machinery
            string line = Translations.T("{0}: {1}, {2} m, main span {3} m · {4} years old, {5} % condition, inspected {6} days ago · deck {7}, joints {8}, machinery {9} years old",
                NameOf(em, b), BuildProblemText.BridgeFormName(b.Type, b.Form), Math.Round(b.Length), Math.Round(b.MainSpan), (day - c.BuiltDay) / 365, Math.Round(BridgeUpkeep.Condition(c) * 100f), day - c.InspectedDay,
                Years(BridgeParts.Deck), Years(BridgeParts.Joints), b.MovableSpans > 0 ? Years(BridgeParts.Machinery) : "–");
            if (c.Limit != BridgeLimit.None) line += " · " + RoadInspector.LimitName(c.Limit, BridgeUpkeep.Current);
            if (c.RepairFound) line += " · " + Translations.T("due for repair");
            return line;
            string Years(BridgeParts part) => BridgeUpkeep.PartYears(c, part, day).ToString("0", CultureInfo.InvariantCulture);
        }

        /// <summary>The bridges' upkeep and condition in one line.</summary>
        public static string Describe()
        {
            int count = 0, due = 0, inspecting = 0, repairing = 0;
            float worst = 1f;
            foreach (BridgeCell c in BridgeUpkeepSession.Cells.Values)
            {
                count++;
                if (c.RepairFound && c.Works == BridgeWorksKind.None) due++;
                if (c.Works == BridgeWorksKind.Inspection) inspecting++;
                if (c.Works == BridgeWorksKind.Repair) repairing++;
                if (BridgeUpkeep.Condition(c) < worst) worst = BridgeUpkeep.Condition(c);
            }

            // TRANSLATORS: Console output in the bridge upkeep console. {0} is the count; {1} is a number; {2} is an amount of money; {3} is a number; {4} is the inspecting; {5} is the due; {6} is the repairing; {7} is the waiting for money; {8} is an amount of money
            return Translations.T("Bridges: {0} segments, {1} m² of deck · the city's upkeep {2} a year · worst at {3} condition · {4} being inspected, {5} due for repair, {6} being repaired, {7} waiting for money · inspections and repairs paid so far {8}",
                count, DisplayUnits.Number(BridgeUpkeepSession.DeckArea, "0"), DisplayUnits.Money(Difficulty.Upkeep(BridgeUpkeepSession.MunicipalUpkeepPerYearCents) / 100.0),
                DisplayUnits.Number(worst * 100f, "0") + " %", inspecting, due, repairing, BridgeUpkeepSession.WaitingForMoney,
                DisplayUnits.Money(BridgeUpkeepSession.PaidCents / 100.0));
        }
    }
}
