using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;

namespace OpenSquare.UI
{
    /// <summary>The <c>politics</c> console command: proposals under way, interest groups (issue #756) and a consultation on the map (issue #757); see docs/COMMANDS.md.</summary>
    static class PoliticsConsole
    {
        const string UsageText = "Usage: politics [groups | legacy | winback | consult <proposal>]";

        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "politics",
                Usage = "[groups | legacy | winback | consult <proposal>]",
                Help = "Lists the proposals under way with their numbers; lists the interest groups with their mood, demands and endorsement, the mayor's terms or the opposition's goals; or shows on the map who supports and who objects to a proposal, with the count by area.",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            using IDisposable local = GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality); // a neighbour's player: its own politics (issue #442)
            PoliticsWorld w = PoliticsSession.Current;
            if (w == null || !w.Started) return Translations.T("Politics starts with the game's first day.");
            switch (args.Length > 0 ? args[0].ToLowerInvariant() : string.Empty)
            {
                case "": return Proposals(w);
                case "groups": return Groups(w);
                case "legacy": return Legacy(w);
                case "winback": return WinBack(w);
                case "consult":
                    return args.Length == 2 && int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) ? Consult(w, id) : UsageText;
                default: return UsageText;
            }
        }

        static string Percent(long bp) => DisplayUnits.Number(bp / 100.0, "0") + " %";

        static string Legacy(PoliticsWorld w)
        {
            var b = new StringBuilder();
            foreach (TermRecord t in w.LegacyTerms())
            {
                if (b.Length > 0) b.Append('\n');
                string from = t.StartDay == TermRecord.UnknownDay ? "-" : GameDates.Day(t.StartDay * GameCalendar.MsPerDay);
                // TRANSLATORS: Console output in the politics console. {0} is a party; {1} and {2} are dates; {3} is a percentage; {4} and {5} are numbers of promises
                b.Append(Translations.T("{0}: {1} to {2}, approval {3}, kept {4}, broken {5}", w.Parties[t.PartyId].Name, from,
                    GameDates.Day(t.EndDay * GameCalendar.MsPerDay), t.ApprovalBp < 0 ? "-" : Percent(t.ApprovalBp), t.Kept, t.Broken));
            }

            return b.ToString();
        }

        static string WinBack(PoliticsWorld w)
        {
            List<GoalCard> cards = OppositionGoals.Cards(w);
            // TRANSLATORS: Console output in the politics console
            return cards.Count == 0 ? Translations.T("You hold the mayor's office.")
                : string.Join("\n", cards.Select(c => GoalCardViews.Words(c) + ": " + (c.State == GoalCardState.Met ? "100" : (c.ProgressBp / 100).ToString(CultureInfo.InvariantCulture)) + " %"));
        }

        static string Proposals(PoliticsWorld w)
        {
            var b = new StringBuilder();
            foreach (Proposal p in w.Proposals.Where(p => p.IsOpen))
            {
                if (b.Length > 0) b.Append('\n');
                long counted = Math.Max(1, p.CityFor + p.CityAgainst);
                // TRANSLATORS: Console output in the politics console. {0} is a proposal's number; {1} is its title; {2} and {3} are percentages
                b.Append(Translations.T("{0}: {1}; for {2}, against {3}", p.Id, p.Title.ToString(), Percent(p.CityFor * 10_000 / counted), Percent(p.CityAgainst * 10_000 / counted)));
                AppendSides(b, w, p);
            }

            return b.Length == 0 ? Translations.T("Nothing on the agenda.") : b.ToString();
        }

        static void AppendSides(StringBuilder b, PoliticsWorld w, Proposal p)
        {
            string back = Names(1), oppose = Names(-1);
            if (back.Length > 0) b.Append("\n  ").Append(Translations.T("Back it: {0}", back));
            if (oppose.Length > 0) b.Append("\n  ").Append(Translations.T("Object to it: {0}", oppose));

            string Names(int side) => string.Join(", ", w.Groups.Where(g => p.SideOf(g) == side).Select(g => g.Name.ToString()));
        }

        static string Groups(PoliticsWorld w)
        {
            if (w.Groups.Count == 0) return Translations.T("Residents organise once the town has enough of them.");
            var b = new StringBuilder();
            foreach (InterestGroup g in w.Groups)
            {
                if (b.Length > 0) b.Append('\n');
                // TRANSLATORS: Console output in the politics console. {0} is an interest group; {1} is a number of people; {2} is a percentage
                b.Append(Translations.T("{0}: {1} members, {2} happy with the mayor", g.Name.ToString(), DisplayUnits.Number(g.Members), Percent(g.MoodBp)));
                if (g.EndorsedParty >= 0 && g.EndorsedParty < w.Parties.Count) b.Append("; ").Append(Translations.T("Endorses {0}", w.Parties[g.EndorsedParty].Name));
                foreach (GroupDemand d in g.Demands)
                {
                    b.Append("\n  ").Append(Translations.T("Asks for: {0}. {1}", d.Spec.Describe(), w.ProgressOf(g, d).Detail));
                }
            }

            return b.ToString();
        }

        static string Consult(PoliticsWorld w, int id)
        {
            Proposal p = w.Proposal(id);
            // TRANSLATORS: Console output in the politics console. {0} is a number the player typed
            if (p == null || !p.IsOpen) return Translations.T("No proposal {0} is under way. See 'politics'.", id);
            OpinionOverlay.ShowProposal(id);
            ConsultationAreas areas = ConsultationAreas.Of(w, p);
            var b = new StringBuilder(p.Title.ToString());
            // TRANSLATORS: A text in the opinion overlay. {0} is how a whole town sees a proposal ("For 40 %, against 35 %, undecided 25 %")
            b.Append('\n').Append(Translations.T("Whole town: {0}", OpinionOverlay.Split(areas.Town)));
            foreach (ConsultationArea area in areas.Areas)
            {
                b.Append("\n  ").Append(OpinionOverlay.AreaName(area)).Append(": ").Append(OpinionOverlay.Split(area));
            }

            AppendSides(b, w, p);
            return b.ToString();
        }
    }
}
