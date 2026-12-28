using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    // The state tab of the politics panel (issue #325): the state's budget for
    // the municipality this year, asking the state for its roads, railways and
    // co-funding, and the requests on their way.
    public sealed partial class PoliticsHud
    {
        /// <summary>Co-funding the panel offers to ask for, as shares of the state's year (5 % and 20 %).</summary>
        static readonly int[] s_FundingSizesBp = { 500, 2_000 };

        /// <summary>The city's share of a co-funded project the panel offers (30 %).</summary>
        const int FundingCityShareBp = 3_000;

        static long LobbyState(PoliticsWorld w)
        {
            long s = w.Lobbies.Count * 31L;
            foreach (LobbyRequest r in w.Lobbies)
            {
                s += (long)r.Stage * 3 + r.Meetings + (r.Objected ? 7 : 0);
            }

            return s;
        }

        static string Euros(long cents) => DisplayUnits.Money(cents / 100.0);

        void StateTab(VisualElement into, PoliticsWorld w)
        {
            ToAnswerForTheState(into, w); // god mode: the town's requests this player answers for the state (issue #1413)
            StateBudget b = w.National.Budget;
            var top = Ui.Box("os-row", "os-politics-stats"); // wraps in the panel's width (#829)
            top.Add(Stat(IconKind.Money, Euros(b.YearCents), "The state's money for the town this year"));
            top.Add(Stat(IconKind.Grant, Euros(b.GrantedCents), "Granted to our requests this year"));
            top.Add(Stat(IconKind.Savings, Euros(b.LeftCents), "Left this year"));
            top.Add(Stat(IconKind.Calendar, Date(w.National.NextElectionDay), "Next national election"));
            into.Add(top);
            // Big transport has money of its own (issue #887): the national transport programme.
            var programme = Ui.Box("os-row", "os-politics-stats");
            programme.Add(Stat(IconKind.Train, Euros(b.ProgrammeYearCents), "The national transport programme this year: railways, trams, metros, monorails, airports"));
            programme.Add(Stat(IconKind.Grant, Euros(b.ProgrammeGrantedCents), "Granted from the programme this year"));
            programme.Add(Stat(IconKind.Savings, Euros(b.ProgrammeLeftCents), "Left in the programme this year"));
            into.Add(programme);
            StateLedgerRows(into, w); // the lines the state runs: its books for them (issue #893)
            into.Add(Ui.Raw(Translations.T("The state looks at our requests on the first day of each quarter, best first, while its money lasts."),
                "os-small", "os-dim"));

            bool canLobby = GovernanceSession.LocalMay(Permissions.PoliticsLobby) && (w.PlayerIsMayor || w.ActsAsState(GovernanceSession.LocalPlayer));
            if (!canLobby)
            {
                into.Add(Ui.Text("Only the mayor's office lobbies the state.", "os-dim"));
            }
            else
            {
                into.Add(Ui.Text("Ask the state to build", "os-h3"));
                var works = Ui.Box("os-row");
                foreach (string id in RoadPresets.Ids)
                {
                    CrossSection preset = RoadPresets.Get(id);
                    if (preset == null || !RoadCosts.IsState(preset)) continue;
                    string presetId = id;
                    string name = Translations.T(preset.Name ?? id);
                    works.Add(Ui.IconButton(RoadCosts.IsRail(preset) ? IconKind.Train : IconKind.Road,
                        // TRANSLATORS: A button label in the politics hud, beside the train icon. {0} is a name
                        Translations.T("Draw a {0} to ask the state for it", name), () => DrawForTheState(presetId)));
                }

                into.Add(works);
                into.Add(Ui.Text("Ask the state to co-fund (we pay 30 % of the whole)", "os-h3"));
                foreach (string tag in PoliticsWorld.FundingTags)
                {
                    var row = Ui.Box("os-row", "os-politics-promise");
                    row.Add(Ui.Raw(Translations.T(PoliticsWorld.FundingName(tag)), "os-grow", "os-small"));
                    foreach (int sizeBp in s_FundingSizesBp)
                    {
                        long amount = System.Math.Max(1_000_000, b.YearCents / 10_000 * sizeBp / 1_000_000 * 1_000_000); // whole 10 000s
                        string chosen = tag;
                        // TRANSLATORS: A button label in the politics hud, beside the grant icon. {0} is the euros
                        row.Add(Ui.IconButton(sizeBp > 1_000 ? IconKind.Grant : IconKind.Money, Translations.T("Ask for {0}", Euros(amount)),
                            () => Act(new LobbyForFundingCommand(chosen, amount, FundingCityShareBp))));
                    }

                    into.Add(row);
                }
            }

            var planned = w.ListedLobbies(fromState: true).ToList();
            if (planned.Count > 0)
            {
                // TRANSLATORS: A label in the politics hud (element os-h3), above the projects the state plans in the town on its own account. Short text: keep the translation short too
                into.Add(Ui.Text("The state's own projects", "os-h3"));
                foreach (LobbyRequest r in planned) into.Add(LobbyCard(w, r, canLobby));
            }

            // TRANSLATORS: A label in the politics hud (element os-h3). Short text: keep the translation short too
            into.Add(Ui.Text("Our requests", "os-h3"));
            if (w.Lobbies.All(r => r.FromState))
            {
                into.Add(Ui.Text("We have asked the state for nothing yet.", "os-dim"));
            }

            foreach (LobbyRequest r in w.ListedLobbies(fromState: false))
            {
                into.Add(LobbyCard(w, r, canLobby));
            }
        }

        /// <summary>
        /// God mode (issue #1413): the town's requests that wait for this
        /// player to answer for the state, as the minister of their sector or
        /// the head of government. A picture of the sector, the title, and
        /// grant or turn down; what it costs on mouse-over.
        /// </summary>
        void ToAnswerForTheState(VisualElement into, PoliticsWorld w)
        {
            var asked = w.RequestsFor(GovernanceSession.LocalPlayer).ToList();
            if (asked.Count == 0)
            {
                return;
            }

            // TRANSLATORS: A label in the politics hud (element os-h3): the town's requests a minister answers for the state. Short text: keep the translation short too
            into.Add(Ui.Text("For the state to answer", "os-h3"));
            foreach (LobbyRequest r in asked)
            {
                var row = Ui.Box("os-row", "os-politics-card");
                row.Add(new Icon(SectorIcon(r)).Classes("os-icon-sm", "os-lead"));
                VisualElement title = Ui.Raw(r.Title.ToString(), "os-grow", "os-small");
                // TRANSLATORS: A tooltip in the politics hud, on a request the state answers. {0} is the euros; {1} is the euros; {2} is the euros; {3} is a date
                title.tooltip = Translations.T("About {0}: the state {1}, the town {2}; asked on {3}", Euros(r.CostCents), Euros(r.StateShareCents), Euros(r.CityShareCents), Date(r.SubmittedDay));
                row.Add(title);
                int id = r.Id;
                // TRANSLATORS: A button label in the politics hud, beside the check icon. Short text: keep the translation short too
                Button grant = Ui.IconButton(IconKind.Check, "Grant it for the state", () => Act(new AnswerLobbyCommand(id, true)));
                grant.name = "state.answer.grant." + r.Id; // for scripted runs (-osuiscript)
                row.Add(grant);
                // TRANSLATORS: A button label in the politics hud, beside the close icon. Short text: keep the translation short too
                Button refuse = Ui.IconButton(IconKind.Close, "Turn it down", () => Act(new AnswerLobbyCommand(id, false)), "os-quiet");
                refuse.name = "state.answer.refuse." + r.Id;
                row.Add(refuse);
                into.Add(row);
            }
        }

        /// <summary>The picture of a request's sector: roads, railways and big transport, the grid, the telecom backbone, a service, co-funding.</summary>
        static IconKind SectorIcon(LobbyRequest r)
        {
            switch (PoliticsWorld.StatePermissionOf(r.Kind, r.Target))
            {
                case Permissions.StateRoads: return IconKind.Road;
                case Permissions.StateRail: return IconKind.Train;
                case Permissions.StateTelecom: return IconKind.RadioTower;
                case Permissions.StateGrid: return IconKind.PowerLine;
                case Permissions.StateServices: return IconKind.Hospital;
                default: return IconKind.Grant;
            }
        }

        VisualElement LobbyCard(PoliticsWorld w, LobbyRequest r, bool canLobby)
        {
            var card = Ui.Box("os-politics-card", "os-col");
            var row = Ui.Box("os-row");
            IconKind stage = r.Stage == LobbyStage.Granted ? IconKind.Check : r.Stage == LobbyStage.Waiting || r.Stage == LobbyStage.Announced ? IconKind.Clock : IconKind.Close;
            row.Add(new Icon(stage).Classes("os-icon-sm", "os-lead"));
            row.Add(Ui.Raw(r.Title.ToString(), "os-grow", "os-small"));
            row.Add(Ui.Raw(LobbyStageName(r.Stage), "os-tiny", "os-dim"));
            card.Add(row);

            string money = r.Kind == LobbyKind.Funding
                // TRANSLATORS: A text in the politics hud. {0} is the euros; {1} is the city share bp
                ? Translations.T("{0} from the state; we pay {1} % of the whole", Euros(r.CostCents), r.CityShareBp / 100)
                // TRANSLATORS: A text in the politics hud. {0} is the euros; {1} is the euros; {2} is the euros
                : Translations.T("About {0}: the state {1}, we {2}", Euros(r.CostCents), Euros(r.StateShareCents), Euros(r.CityShareCents));
            card.Add(Ui.Raw(money, "os-tiny", "os-dim"));
            if (r.IsWaiting)
            {
                // TRANSLATORS: A text in the politics hud (element os-tiny). {0} is a date; {1} is the meetings; {2} is the lobby score
                // The rating as it stands today, not as the last review found it: meetings and a share move it at once (#887).
                card.Add(Ui.Raw(Translations.T("Asked on {0}; meetings: {1}; rating: {2}", Date(r.SubmittedDay), r.Meetings, w.LobbyScore(r)), "os-tiny", "os-dim"));
                // Who it waits for: a person answering for the state (issue #1413), else the state's review.
                card.Add(Ui.Raw(Translations.T(w.LobbyWaitsFor(r), w.LobbyWaitArgs(r)), "os-tiny", "os-dim"));
                if (canLobby && w.PlayerIsMayor)
                {
                    var actions = Ui.Box("os-row");
                    int id = r.Id;
                    // TRANSLATORS: A button label in the politics hud, beside the handshake icon. {0} is the euros
                    Button meet = Ui.IconButton(IconKind.Handshake, Translations.T("Meet the government about it ({0} from party funds)", Euros(w.LobbyMeetingCostCents)),
                        () => Act(new LobbyMeetingCommand(id)));
                    // For scripted runs (-osuiscript): state.meet.tram.depot, and state.meet.rail.station.2 for a second one waiting.
                    int earlier = w.Lobbies.Count(o => o.IsWaiting && o.Id < r.Id && o.Target == r.Target);
                    meet.name = "state.meet." + r.Target + (earlier > 0 ? "." + (earlier + 1) : string.Empty);
                    actions.Add(meet);
                    actions.Add(Ui.Box("os-grow"));
                    // TRANSLATORS: A button label in the politics hud, beside the restore icon. Short text: keep the translation short too
                    actions.Add(Ui.IconButton(IconKind.Restore, "Withdraw it", () => Act(new WithdrawLobbyCommand(id)), "os-quiet"));
                    card.Add(actions);
                }
            }
            else if (r.Stage == LobbyStage.Announced)
            {
                // A project of the state's own: it goes ahead when its notice runs out, unless the city objects and wins (issue #1796).
                card.Add(Ui.Raw(Date(r.SubmittedDay + PoliticsWorld.StateProjectNoticeDays), "os-tiny", "os-dim"));
                card.Add(Ui.Raw(Translations.T(PoliticsWorld.LobbyStatus(r)), "os-tiny", "os-dim"));
                if (canLobby && w.PlayerIsMayor && !r.Objected)
                {
                    int id = r.Id;
                    Button objection = Ui.Button("Object to it", () => Act(new ObjectToStateProjectCommand(id)));
                    objection.name = "state.object." + r.Id; // for scripted runs (-osuiscript)
                    card.Add(objection);
                }
            }
            else
            {
                card.Add(Ui.Raw(Date(r.DecidedDay), "os-tiny", "os-dim"));
            }

            return card;
        }

        static string LobbyStageName(LobbyStage s)
        {
            switch (s)
            {
                case LobbyStage.Waiting: return Translations.T("Waiting for the state");
                // TRANSLATORS: A text in the politics hud. Short text: keep the translation short too
                case LobbyStage.Granted: return Translations.T("Granted");
                // TRANSLATORS: A text in the politics hud. Short text: keep the translation short too
                case LobbyStage.Refused: return Translations.T("Turned down");
                // TRANSLATORS: A text in the politics hud: a project the state announced and has not started. Short text: keep the translation short too
                case LobbyStage.Announced: return Translations.T("Planned");
                // TRANSLATORS: A text in the politics hud. Short text: keep the translation short too
                default: return Translations.T("Withdrawn");
            }
        }

        /// <summary>Picks the state's road or railway in the road tool: drawing it asks the state for it (<see cref="RoadTool.AsksTheState"/>).</summary>
        void DrawForTheState(string presetId)
        {
            RoadTool road = FindAnyObjectByType<RoadTool>();
            CrossSection chosen = RoadPresets.Get(presetId, GameSetup.Current.TrafficSides);
            if (road == null || chosen == null)
            {
                return;
            }

            RoadTool.Section = chosen;
            road.SetMode(RoadTool.Mode.StraightRoad);
            SetOpen(false);
        }
    }
}
