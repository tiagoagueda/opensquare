using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Tools;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The politics panel: the assembly and the mayor, the parties, public
    /// opinion, proposals on their way to a decision, and the campaign.
    /// Pictograms first, names in tooltips. It reads
    /// <see cref="PoliticsSession.Current"/> and acts only through commands.
    /// Opens from the toolbar or with P.
    /// </summary>
    public sealed partial class PoliticsHud : MonoBehaviour
    {
        enum Tab
        {
            Assembly,
            Parties,
            Opinion,
            Proposals,
            Campaign,
            State,
            Policies,
            Agreements,
            Permits,
            Companies,
            Groups,
            Legacy,
        }

        const string PanelId = "politics.panel";

        static readonly (Tab, string)[] s_Tabs =
        {
            // TRANSLATORS: A name or label in the politics hud. Short text: keep the translation short too
            (Tab.Assembly, Translations.Mark("Assembly")),
            // TRANSLATORS: A name or label in the politics hud. Short text: keep the translation short too
            (Tab.Parties, Translations.Mark("Parties")),
            // TRANSLATORS: A name or label in the politics hud. Short text: keep the translation short too
            (Tab.Opinion, Translations.Mark("Public opinion")),
            // TRANSLATORS: A tab of the politics panel: neighbourhood associations, the business association and the environmental group (issue #756). Short text: keep the translation short too
            (Tab.Groups, Translations.Mark("Interest groups")),
            // TRANSLATORS: A name or label in the politics hud. Short text: keep the translation short too
            (Tab.Proposals, Translations.Mark("Proposals")),
            (Tab.Campaign, Translations.Mark("Campaign and promises")),
            // TRANSLATORS: A name or label in the politics hud. Short text: keep the translation short too
            (Tab.State, Translations.Mark("The state")),
            // TRANSLATORS: A name or label in the politics hud. Short text: keep the translation short too
            (Tab.Policies, Translations.Mark("Policies")),
            // TRANSLATORS: A name or label in the politics hud. Short text: keep the translation short too
            (Tab.Agreements, Translations.Mark("Agreements")),
            (Tab.Permits, Translations.Mark("Permits and heritage")),
            // TRANSLATORS: A name or label in the politics hud: companies' books (issue #1411). Short text: keep the translation short too
            (Tab.Companies, Translations.Mark("Companies")),
            // TRANSLATORS: A tab of the politics panel: the record of the mayor's terms (issue #656). Short text: keep the translation short too
            (Tab.Legacy, Translations.Mark("Legacy")),
        };

        PanelFrame m_Frame;
        VisualElement m_Root;
        VisualElement m_Page;
        Tab m_Tab = Tab.Assembly;
        bool m_Open;
        float m_RefreshAt = -1f;
        long m_ShownState = long.MinValue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            InstallInActiveScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => InstallInActiveScene();

        static void InstallInActiveScene()
        {
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<PoliticsHud>() != null)
            {
                return;
            }

            new GameObject("Politics UI").AddComponent<PoliticsHud>();
        }

        void Start()
        {
            // TRANSLATORS: A text in the politics hud, beside the politics icon. Short text: keep the translation short too
            // A frame in the Manage slot (#456, #457): the frame has the header, the pin, close and the tabs.
            m_Frame = new PanelFrame(PanelId, HudSlot.Manage, IconKind.Politics, "Politics");
            m_Frame.SetHelp();
            m_Frame.Root.AddToClassList("os-politics");
            m_Frame.SetRoleNote(PanelId);
            m_Frame.Closed += () => m_Open = false;
            m_Root = m_Frame.Root;
            m_Frame.SetTabs(s_Tabs, m_Tab, (tab, page) =>
            {
                m_Tab = tab;
                m_Page = page;
                Refresh();
            });

            // The tabs' names, for scripted runs (-osuiscript): politics.tab.state...
            foreach (UnityEngine.UIElements.Tab t in m_Frame.Tabs.Query<UnityEngine.UIElements.Tab>().ToList())
            {
                t.tabHeader.name = "politics.tab." + ((Tab)t.userData).ToString().ToLowerInvariant();
            }

            Register();
        }

        void Register()
        {
            HudRegistry.Register(new HudPanel { Id = "politics", Root = m_Root });
            HudRegistry.Register(new HudTool
            {
                // TRANSLATORS: A text in the politics hud, beside the politics icon. Short text: keep the translation short too
                Id = PanelId, Group = "Politics", Order = 60, Name = "Politics", Icon = IconKind.Politics, Key = "P",
                IsActive = () => m_Open,
                Toggle = () => SetOpen(!m_Open),
                Hint = () => null,
            });
        }

        void SetOpen(bool open)
        {
            if (!open)
            {
                m_Frame.Close(); // its Closed clears m_Open
                m_Open = false;
                return;
            }

            m_Open = true;
            m_Frame.Open();
            Refresh();
        }

        void Update()
        {
            // The HUD clears the registry when a city closes and a new one opens with this object gone;
            // register again if something cleared it while this city runs.
            if (!HudRegistry.Panels.Any(p => p.Id == "politics"))
            {
                Register();
            }

            Keyboard k = Keyboard.current;
            if (k != null && !ToolCoordinator.TextInputActive && KeyInput.Pressed(KeyIds.Politics, k))
            {
                SetOpen(!m_Open);
            }

            WatchElections(); // the card after an election (issue #656)

            // Rebuild only when politics changed (a new day, news, proposals) or after the player acted,
            // so hovering and clicking are not interrupted.
            if (m_Open && (State() != m_ShownState || (m_RefreshAt >= 0f && Time.unscaledTime >= m_RefreshAt)))
            {
                Refresh();
            }

            // Permits and heritage acts on the selected building: another selected shows it (#488).
            if (m_Open && m_Tab == Tab.Permits && Time.unscaledTime >= m_SelectionCheckAt)
            {
                m_SelectionCheckAt = Time.unscaledTime + 0.5f;
                if (SelectedBuilding.Get(out _) != m_ShownBuilding) Refresh();
            }
        }

        float m_SelectionCheckAt;

        // ---------- Content ----------

        static long State()
        {
            using System.IDisposable local = GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality);   // a neighbour's player: its own politics (issue #442)
            PoliticsWorld w = PoliticsSession.Current;
            long asked = 0; // a proposal changed in place keeps its number (issue #1791)
            if (w != null) foreach (Proposal p in w.OpenProposals) asked += p.Effect.Value * 31L + p.StageEndsDay;
            return w == null ? -1 : asked + (w.Day * 1_000 + w.News.Items.Count) * 1_000 + w.Proposals.Count + w.Promises.Count * 7 + LobbyState(w)
                + (CompanyTerms.Current.Revision + OpenSquare.Simulation.Utilities.UtilityConcessionSystem.Revision) * 13L;   // the companies tab (issue #1412)
        }

        /// <summary>Sends a player action and shows its effect once applied (commands apply on the next tick).</summary>
        void Act(OpenSquare.Commands.ISimCommand command)
        {
            CommandQueue.Enqueue(command);
            m_RefreshAt = Time.unscaledTime + 0.25f;
        }

        void Refresh()
        {
            if (m_Page == null) return;
            using System.IDisposable local = GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality);   // a neighbour's player: its own politics (issue #442)
            m_RefreshAt = -1f;
            m_ShownState = State();

            // Keep the scroll position across refreshes.
            ScrollView scroll = m_Frame.Scroll;
            Vector2 offset = scroll.scrollOffset;
            VisualElement page = m_Page;
            page.Clear();
            PoliticsWorld w = PoliticsSession.Current;
            if (w == null || !w.Started)
            {
                page.Add(Ui.Text("Politics starts with the game's first day.", "os-dim"));
                return;
            }

            switch (m_Tab)
            {
                case Tab.Assembly: Assembly(page, w); break;
                case Tab.Parties: Parties(page, w); break;
                case Tab.Opinion: Opinion(page, w); break;
                case Tab.Groups: GroupsTab(page, w); break;
                case Tab.Proposals: Proposals(page, w); break;
                case Tab.State: StateTab(page, w); break;
                case Tab.Policies: PoliciesTab(page, w); break;
                case Tab.Agreements: AgreementsTab(page, w); break;
                case Tab.Permits: PermitsTab(page, w); break;
                case Tab.Companies: CompaniesTab(page, w); break; // issue #1411: PoliticsHud.Companies.cs
                case Tab.Legacy: LegacyTab(page, w); break;
                default: Campaign(page, w); break;
            }

            scroll.schedule.Execute(() => scroll.scrollOffset = offset);
        }

        static string Percent(long bp) => DisplayUnits.Number(bp / 100.0, "0") + " %";

        static VisualElement Chip(Party p)
        {
            var chip = Ui.Box("os-party-chip", "os-party-" + p.Colour.ToString().ToLowerInvariant());
            chip.tooltip = p.Name;
            return chip;
        }

        static VisualElement Stat(IconKind icon, string value, [Localised] string tooltip)
        {
            var box = Ui.Box("os-stat");
            box.Add(new Icon(icon));
            box.Add(Ui.Raw(value, "os-stat-value"));
            Ui.LocaliseTooltip(box, tooltip);
            return box;
        }

        static VisualElement Bar(long valueBp, string colourClass, string tooltip)
        {
            var track = Ui.Box("os-politics-bar");
            var fill = Ui.Box("os-politics-bar-fill", colourClass);
            fill.style.width = Length.Percent(Mathf.Clamp(valueBp / 100f, 0f, 100f));
            track.Add(fill);
            track.tooltip = tooltip;
            return track;
        }

        static string Date(long day) => GameDates.Day(day * GameCalendar.MsPerDay);

        void Assembly(VisualElement into, PoliticsWorld w)
        {
            Party mayor = w.MayorParty;
            var top = Ui.Box("os-row");
            var mayorBox = Ui.Box("os-row", "os-grow");
            mayorBox.Add(new Icon(IconKind.Mayor).Classes("os-lead"));
            mayorBox.Add(Chip(mayor));
            mayorBox.Add(Ui.Raw(mayor.ShortName, "os-politics-name"));
            Ui.LocaliseTooltip(mayorBox, w.PlayerIsMayor ? "You are the mayor" : "The mayor (you lead the opposition)");
            top.Add(mayorBox);
            top.Add(Stat(IconKind.Opinion, Percent(w.ApprovalBp), "Residents who approve of the mayor"));
            into.Add(top);

            foreach (BodyView body in w.Rules.Bodies)
            {
                IReadOnlyList<int> seats = w.SeatsIn(body.Id);
                int total = seats.Sum();
                int coalition = 0;
                foreach (int id in w.Coalition) coalition += id < seats.Count ? seats[id] : 0;
                var title = Ui.Box("os-row");
                title.Add(Ui.Raw(body.Name, "os-h3", "os-grow"));
                bool majority = coalition * 2 > total;
                var count = Stat(IconKind.Handshake, coalition + " / " + total, "Seats of the governing parties");
                count.AddToClassList(majority ? "os-politics-good" : "os-politics-bad");
                title.Add(count);
                into.Add(title);
                into.Add(Hemicycle(w, seats));
            }

            var next = Ui.Box("os-row");
            next.Add(new Icon(IconKind.Vote).Classes("os-lead"));
            next.Add(Ui.Raw(Date(w.NextElectionDay)));
            Ui.LocaliseTooltip(next, "Next local election");
            into.Add(next);

            if (!w.PlayerIsMayor)
            {
                var motion = Ui.Box("os-row");
                motion.Add(Ui.IconButton(IconKind.Gavel, "Table a motion of no confidence in the mayor", () => Act(new NoConfidenceCommand())));
                into.Add(motion);
            }

            NewsList(into, w, 6);
        }

        /// <summary>The seats as dots in a half circle, party by party; governing parties full, the opposition faded.</summary>
        static VisualElement Hemicycle(PoliticsWorld w, IReadOnlyList<int> seats)
        {
            const float width = 320f, height = 150f;
            var box = Ui.Box("os-hemicycle");
            box.style.width = width;
            box.style.height = height;
            int total = Mathf.Max(1, seats.Sum());
            int rows = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(total / 3f)), 1, 8);
            float dot = Mathf.Clamp(120f / (rows * 1.6f), 6f, 16f);

            // Places on the arcs, outer rows holding more, filled left to right by angle.
            var places = new List<(float angle, float radius)>();
            float sumRadius = 0f;
            for (int r = 0; r < rows; r++) sumRadius += 60f + r * (80f / rows);
            int given = 0;
            for (int r = 0; r < rows; r++)
            {
                float radius = 60f + r * (80f / rows);
                int n = r == rows - 1 ? total - given : Mathf.RoundToInt(total * radius / sumRadius);
                given += n;
                for (int i = 0; i < n; i++)
                {
                    float a = n == 1 ? Mathf.PI / 2 : Mathf.PI * i / (n - 1);
                    places.Add((a, radius));
                }
            }

            places.Sort((a, b) => b.angle.CompareTo(a.angle));
            int seat = 0;
            foreach (Party p in w.Parties)
            {
                int s = p.Id < seats.Count ? seats[p.Id] : 0;
                for (int i = 0; i < s && seat < places.Count; i++, seat++)
                {
                    (float angle, float radius) = places[seat];
                    var d = Ui.Box("os-seat", "os-party-" + p.Colour.ToString().ToLowerInvariant());
                    if (!w.InCoalition(p.Id)) d.AddToClassList("os-seat-opposition");
                    d.style.width = dot;
                    d.style.height = dot;
                    d.style.left = width / 2 + Mathf.Cos(angle) * radius - dot / 2;
                    d.style.top = height - 6 - Mathf.Sin(angle) * radius - dot / 2;
                    d.tooltip = p.Name;
                    box.Add(d);
                }
            }

            return box;
        }

        static readonly (Axis axis, IconKind icon, string english)[] s_Axes =
        {
            (Axis.Economy, IconKind.Finance, Translations.Mark("Economy: public services (left) or low taxes (right)")),
            (Axis.Environment, IconKind.Environment, Translations.Mark("Environment: development (left) or nature (right)")),
            (Axis.Growth, IconKind.Building, Translations.Mark("Growth: keep the town as it is (left) or build (right)")),
            (Axis.Social, IconKind.Residents, Translations.Mark("Society: traditional (left) or progressive (right)")),
        };

        void Parties(VisualElement into, PoliticsWorld w)
        {
            IReadOnlyList<int> seats = w.SeatsIn(w.Rules.MayorFrom);
            foreach (Party p in w.Parties.OrderByDescending(x => w.PollBp(x.Id)).ThenBy(x => x.Id))
            {
                var card = Ui.Box("os-politics-card", "os-col");
                var row = Ui.Box("os-row");
                row.Add(Chip(p));
                Label name = Ui.Raw(p.ShortName, "os-politics-name");
                name.tooltip = p.Name;
                row.Add(name);
                // TRANSLATORS: A tooltip in the politics hud, beside the check icon. Short text: keep the translation short too
                if (p.IsPlayer) row.Add(new Icon(IconKind.Check) { tooltip = Translations.T("Your party") });
                if (p.Id == w.MayorPartyId) row.Add(new Icon(IconKind.Mayor) { tooltip = Translations.T("The mayor's party") });
                // TRANSLATORS: A tooltip in the politics hud, beside the handshake icon. Short text: keep the translation short too
                else if (w.InCoalition(p.Id)) row.Add(new Icon(IconKind.Handshake) { tooltip = Translations.T("In government") });
                row.Add(Ui.Box("os-grow"));
                // TRANSLATORS: "Seats": A row in a panel in the politics hud, beside the seat icon. Short text: keep the translation short too
                row.Add(Stat(IconKind.Seat, (p.Id < seats.Count ? seats[p.Id] : 0).ToString(), "Seats"));
                // TRANSLATORS: "Polls": A row in a panel in the politics hud, beside the vote icon. Short text: keep the translation short too
                row.Add(Stat(IconKind.Vote, Percent(w.PollBp(p.Id)), "Polls"));
                // TRANSLATORS: "Trust": A row in a panel in the politics hud, beside the trust icon. Short text: keep the translation short too
                row.Add(Stat(IconKind.Trust, Percent(p.TrustBp), "Trust"));
                if (p.IsPlayer)
                {
                    // TRANSLATORS: "Party funds": A row in a panel in the politics hud, beside the money icon. Short text: keep the translation short too
                    row.Add(Stat(IconKind.Money, DisplayUnits.Money(p.FundsCents / 100.0), "Party funds"));
                }
                else if (w.PlayerIsMayor && !w.InCoalition(p.Id))
                {
                    int id = p.Id;
                    Button ask = Ui.IconButton(IconKind.Handshake, "Ask them to govern with you", () => Act(new ProposeCoalitionCommand(id)));
                    ask.tooltip = PriceText(w, p);
                    row.Add(ask);
                }
                else if (w.PlayerIsMayor && w.InCoalition(p.Id))
                {
                    int id = p.Id;
                    row.Add(Ui.IconButton(IconKind.Close, "End the coalition", () => Act(new EndCoalitionCommand(id))));
                }

                card.Add(row);
                var axes = Ui.Box("os-row");
                foreach ((Axis axis, IconKind icon, string english) in s_Axes)
                {
                    var a = Ui.Box("os-row", "os-grow");
                    a.Add(new Icon(icon).Classes("os-icon-sm", "os-lead-sm"));
                    a.Add(AxisScale(p.Ideology[axis], Translations.T(english)));
                    axes.Add(a);
                }

                card.Add(axes);
                if (p.Goals.Count > 0)
                {
                    card.Add(Ui.Raw(string.Join(" · ", p.Goals.Select(g => g.Describe())), "os-tiny", "os-dim"));
                }

                CoalitionPartner partner = w.PartnerOf(p.Id);
                if (partner != null) Partnership(card, w, partner);

                into.Add(card);
            }
        }

        /// <summary>What a party would ask for to govern with the player (issue #1790), for its button's mouse-over.</summary>
        static string PriceText(PoliticsWorld w, Party p)
        {
            List<PromiseSpec> price = w.CoalitionPrice(p, out PartnerDepartment department, out string office);
            string asks = string.Join(" · ", price.Select(g => g.Describe()));
            if (department != PartnerDepartment.None) asks = asks.Length == 0 ? OfficeName(office) : asks + " · " + OfficeName(office);
            string ask = Translations.T("Ask them to govern with you");
            // TRANSLATORS: A tooltip: what a party wants in return for joining the government. {0} is a list of promises and an office, separated by dots
            return asks.Length == 0 ? ask : ask + "\n" + Translations.T("They ask for: {0}", asks);
        }

        static string OfficeName(string office) => GovernanceSession.Current?.Definition.Office(office)?.Name is string name ? Translations.T(name) : office;

        /// <summary>A partner's mood, the department it asked to run and the terms it was promised (issue #1790).</summary>
        void Partnership(VisualElement card, PoliticsWorld w, CoalitionPartner partner)
        {
            var row = Ui.Box("os-row");
            PartnerMood mood = w.MoodOf(partner);
            bool unhappy = mood.Sum < PoliticsWorld.PartnerPatience;
            // TRANSLATORS: A tooltip: how content a coalition partner is, in points. {0} is what it was promised; {1} is the votes; {2} is the mayor's approval; {3} is the department it asked for; {4} is the sum; {5} is the points below which it warns
            string why = Translations.T("Promises {0}, votes {1}, approval {2}, department {3}: {4} in all. Below {5} they warn, and leave if it lasts another quarter.",
                mood.Terms, mood.Votes, mood.Approval, mood.Department, mood.Sum, PoliticsWorld.PartnerPatience);
            if (partner.Warned) why = Translations.T("They have warned that they will leave the government") + "\n" + why;
            var face = new Icon(partner.Warned ? IconKind.Warning : unhappy ? IconKind.ThumbsDown : IconKind.ThumbsUp) { tooltip = why }.Classes("os-icon-sm", "os-lead-sm");
            face.pickingMode = PickingMode.Position;
            row.Add(face);

            if (partner.Department != PartnerDepartment.None)
            {
                bool runs = w.RunsItsDepartment(partner);
                string office = OfficeName(partner.Office);
                var icon = new Icon(partner.Department == PartnerDepartment.Treasury ? IconKind.Finance : IconKind.Hospital)
                {
                    // TRANSLATORS: "{0}: run by their line": A tooltip: a coalition partner runs a department of the town. {0} is the office's name | "They ask to run: {0}": A tooltip: a coalition partner wants a department of the town. {0} is the office's name
                    tooltip = runs ? Translations.T("{0}: run by their line", office) : Translations.T("They ask to run: {0}", office),
                }.Classes("os-icon-sm", "os-lead-sm");
                icon.pickingMode = PickingMode.Position;
                row.Add(icon);
                GovernanceState government = GovernanceSession.Current;
                if (w.PlayerIsMayor && !runs && government?.Definition.Office(partner.Office) is OfficeDefinition o)
                {
                    row.Add(Ui.IconButton(IconKind.Check, "Hand them the department: they will run it, and its tools are theirs until you dismiss them or they leave", () => GiveDepartment(government, o, partner)));
                }
            }

            card.Add(row);
            foreach (Promise term in w.Promises.Where(x => x.CoalitionTerm && x.WithParty == partner.PartyId && x.MadeDay >= partner.SinceDay))
            {
                card.Add(PromiseGoalView.Build(w, term));
            }
        }

        void GiveDepartment(GovernanceState government, OfficeDefinition office, CoalitionPartner partner)
        {
            string[] powers = GovernanceOffices.DelegationFor(government.Definition, office, partner.Department);
            // A colleague already there with another department gets this one as well.
            OfficeHolder colleague = government.HoldersOf(office.Id).FirstOrDefault(h => h.Player == GovernanceActors.Ai);
            if (colleague == null) Act(new AppointCommand(office.Id, GovernanceActors.Ai, powers));
            else Act(new DelegateCommand(office.Id, GovernanceActors.Ai, colleague.Delegated.Concat(powers).Distinct().ToArray()));
        }

        /// <summary>A small scale from -100 to 100 with a marker where the party stands.</summary>
        static VisualElement AxisScale(int value, string tooltip)
        {
            var track = Ui.Box("os-axis");
            var mark = Ui.Box("os-axis-mark");
            mark.style.left = Length.Percent((value + 100) / 2f);
            track.Add(mark);
            track.tooltip = tooltip;
            return track;
        }

        static readonly (Topic topic, IconKind icon)[] s_Topics =
        {
            (Topic.Commute, IconKind.Traffic), (Topic.Housing, IconKind.Home), (Topic.Services, IconKind.Health), (Topic.Pollution, IconKind.Pollution),
            (Topic.Noise, IconKind.Sound), (Topic.Safety, IconKind.Trust), (Topic.Jobs, IconKind.Jobs), (Topic.Taxes, IconKind.Money),
        };

        void Opinion(VisualElement into, PoliticsWorld w)
        {
            var top = Ui.Box("os-row");
            top.Add(Stat(IconKind.Opinion, Percent(w.ApprovalBp), "Residents who approve of the mayor"));
            // TRANSLATORS: "Electors": A row in a panel in the politics hud, beside the residents icon. Short text: keep the translation short too
            top.Add(Stat(IconKind.Residents, DisplayUnits.Number(w.Electorate.Electors), "Electors"));
            into.Add(top);
            foreach ((Topic topic, IconKind icon) in s_Topics)
            {
                int s = w.Electorate.TopicSatisfaction[(int)topic];
                var row = Ui.Box("os-row", "os-politics-topic");
                row.Add(new Icon(icon).Classes("os-lead-lg"));
                row.Add(Bar(s, s >= 5_500 ? "os-politics-good" : s <= 4_000 ? "os-politics-bad" : "os-politics-mid",
                    // TRANSLATORS: A text in the politics hud (element os-politics-good). {0} is the t; {1} is a percentage
                    Translations.T("{0}: {1} satisfied", Translations.T(Topics.Name(topic)), Percent(s))));
                into.Add(row);
            }

            PollChart(into, w);
            NewsList(into, w, 10);
        }

        /// <summary>The most months the poll chart shows (five years).</summary>
        const int PollChartMonths = 60;

        /// <summary>Opinion on housing, traffic, safety and the environment, month by month (issue #755), with the chronicle's events marked.</summary>
        static void PollChart(VisualElement into, PoliticsWorld w)
        {
            into.Add(Ui.Text("Opinion over time", "os-h3"));
            if (w.TopicPolls.Count == 0)
            {
                into.Add(Ui.Text("The first poll is taken when the town has electors.", "os-small", "os-dim"));
                return;
            }

            List<TopicPoll> polls = w.TopicPolls.Skip(System.Math.Max(0, w.TopicPolls.Count - PollChartMonths)).ToList();
            var months = new int[polls.Count];
            var labels = new string[polls.Count];
            var titles = new string[polls.Count];
            for (int i = 0; i < polls.Count; i++)
            {
                GameCalendar.CivilFromDays(polls[i].Day, out int year, out int month, out _);
                months[i] = (year - 1970) * 12 + month - 1;
                labels[i] = StatisticsWindow.MonthLabel(months[i]);
                titles[i] = StatisticsWindow.MonthTitle(months[i]);
            }

            var series = new ChartSeries[PollThemes.Count];
            for (int t = 0; t < PollThemes.Count; t++)
            {
                var theme = (PollTheme)t;
                series[t] = new ChartSeries(PollThemes.Name(theme), polls.Select(p => PollThemes.Value(p, theme) / 100.0).ToArray());
            }

            var chart = new Chart { Format = v => Percent((long)System.Math.Round(v * 100)) };
            chart.SetData(ChartKind.Line, labels, titles, series);
            StatisticsWindow.MarkEvents(chart, months);
            into.Add(chart);
            into.Add(Ui.Text("Residents satisfied, polled on the first of each month. Environment is the air and the noise.", "os-tiny", "os-dim"));
        }

        static void NewsList(VisualElement into, PoliticsWorld w, int count)
        {
            // TRANSLATORS: A label in the politics hud (element os-h3). Short text: keep the translation short too
            into.Add(Ui.Text("News", "os-h3"));
            foreach (NewsItem n in w.News.Items.Reverse().Where(n => n.Importance >= 0).Take(count))
            {
                var row = Ui.Box("os-row", "os-politics-news");
                row.Add(new Icon(n.Sentiment > 0 ? IconKind.ThumbsUp : n.Sentiment < 0 ? IconKind.ThumbsDown : IconKind.Info).Classes("os-icon-sm", "os-lead"));
                var text = Ui.Box("os-col", "os-grow");
                text.Add(Ui.Raw(n.Text(), "os-small"));
                text.Add(Ui.Raw(Date(n.Day), "os-tiny", "os-dim"));
                row.Add(text);
                into.Add(row);
            }
        }

        static IconKind StageIcon(ProposalStage s)
        {
            switch (s)
            {
                case ProposalStage.Consultation: return IconKind.Opinion;
                case ProposalStage.StateOpinion: return IconKind.Politics;
                case ProposalStage.AwaitingVote: return IconKind.Seat;
                case ProposalStage.Referendum: return IconKind.Vote;
                case ProposalStage.AwaitingDecision: return IconKind.Mayor;
                case ProposalStage.ChallengeWindow:
                case ProposalStage.InCourt:
                case ProposalStage.StruckDown: return IconKind.Gavel;
                case ProposalStage.Enacted: return IconKind.Check;
                default: return IconKind.Close;
            }
        }

        /// <summary>A proposal's stage in words; its opinion stage names the region when it waits for the region's (issue #1408).</summary>
        internal static string StageName(Proposal p) =>
            // TRANSLATORS: A proposal's stage in the politics panel: the region's opinion is asked before the decision (issue #1408)
            p.AwaitsRegion ? Translations.T("Waiting for the region's opinion") : StageName(p.Stage);

        internal static string StageName(ProposalStage s)
        {
            switch (s)
            {
                // TRANSLATORS: A text in the politics hud. Short text: keep the translation short too
                case ProposalStage.Consultation: return Translations.T("Public consultation");
                case ProposalStage.StateOpinion: return Translations.T("Waiting for the state's opinion");
                case ProposalStage.AwaitingVote: return Translations.T("On the assembly's agenda");
                // TRANSLATORS: A text in the politics hud. Short text: keep the translation short too
                case ProposalStage.Referendum: return Translations.T("Referendum");
                case ProposalStage.AwaitingDecision: return Translations.T("Waiting for a decision");
                case ProposalStage.ChallengeWindow: return Translations.T("Approved; may still be challenged in court");
                case ProposalStage.InCourt: return Translations.T("Before a court");
                case ProposalStage.Enacted: return Translations.T("Approved and in force");
                // TRANSLATORS: A text in the politics hud. Short text: keep the translation short too
                case ProposalStage.Rejected: return Translations.T("Rejected");
                case ProposalStage.StruckDown: return Translations.T("Annulled by a court");
                // TRANSLATORS: A text in the politics hud. Short text: keep the translation short too
                default: return Translations.T("Withdrawn");
            }
        }

        void Proposals(VisualElement into, PoliticsWorld w)
        {
            List<Proposal> open = w.Proposals.Where(p => p.IsOpen).OrderBy(p => p.StageEndsDay).ToList();
            List<Proposal> recent = w.Proposals.Where(p => p.Settled && w.Day - p.SettledDay <= 120).OrderByDescending(p => p.SettledDay).Take(6).ToList();
            if (open.Count == 0 && recent.Count == 0)
            {
                into.Add(Ui.Text("Nothing on the agenda.", "os-dim"));
                return;
            }

            foreach (Proposal p in open.Concat(recent))
            {
                into.Add(ProposalCard(w, p));
            }
        }

        VisualElement ProposalCard(PoliticsWorld w, Proposal p)
        {
            var card = Ui.Box("os-politics-card", "os-col");
            var row = Ui.Box("os-row");
            var stage = new Icon(StageIcon(p.Stage)) { tooltip = StageName(p) }.Classes("os-lead");
            stage.pickingMode = PickingMode.Position;
            row.Add(stage);
            Party sponsor = p.SponsorParty >= 0 && p.SponsorParty < w.Parties.Count ? w.Parties[p.SponsorParty] : w.MayorParty;
            row.Add(Chip(sponsor));
            row.Add(Ui.Raw(p.Title.ToString(), "os-grow", "os-small"));
            if (p.IsOpen && p.StageEndsDay > w.Day)
            {
                // TRANSLATORS: A text in the politics hud (element os-tiny). {0} is the count
                var days = Ui.Raw(Translations.N(p.StageEndsDay - w.Day, "{0} day", "{0} days"), "os-tiny", "os-dim");
                days.tooltip = Date(p.StageEndsDay);
                row.Add(days);
            }

            if (p.IsOpen)
            {
                // Who supports and who objects, on the map (issue #757).
                int shown = p.Id;
                Button map = Ui.IconButton(IconKind.Opinion, "See who supports it and who objects, on the map", () => OpinionOverlay.ShowProposal(shown), "os-quiet");
                map.name = "politics.proposal.map." + shown;
                row.Add(map);
            }

            card.Add(row);

            long counted = p.CityFor + p.CityAgainst;
            if (counted > 0)
            {
                var support = Ui.Box("os-row");
                support.Add(new Icon(IconKind.Residents).Classes("os-icon-sm", "os-lead"));
                // TRANSLATORS: A text in the politics hud (element os-politics-good). {0} is a percentage; {1} is a percentage
                support.Add(Bar(p.CityFor * 10_000 / counted, "os-politics-good", Translations.T("For {0}, against {1}", Percent(p.CityFor * 10_000 / counted), Percent(p.CityAgainst * 10_000 / counted))));
                card.Add(support);
            }

            // How it would go today: who decides, the seats and the cost (issue #1791).
            if (p.Stage <= ProposalStage.AwaitingDecision) card.Add(VoteForecasts.Row(VoteForecasts.Of(w, p), p.CostCents));
            if (p.IsOpen && VoteForecasts.Felt(p.CityImpactBp, p.LocalImpactBp) is VisualElement felt) card.Add(felt);

            if (GroupSides(w, p) is VisualElement sides) card.Add(sides); // the interest groups' (issue #756)

            if (p.LocalElectors > 0 || p.Petition != null)
            {
                var local = Ui.Box("os-row");
                if (p.LocalElectors > 0)
                {
                    local.Add(Stat(IconKind.Home, Percent(p.LocalOppositionBp), "Neighbours against it"));
                }

                if (p.Petition != null)
                {
                    VisualElement pet = Stat(IconKind.Petition, DisplayUnits.Number(p.Petition.Signatures) + " / " + DisplayUnits.Number(p.Petition.Needed),
                        // TRANSLATORS: A row in a panel in the politics hud, beside the petition icon. Short text: keep the translation short too
                        p.Petition.Delivered ? "Petition delivered" : "Petition: signatures and the number needed");
                    local.Add(pet);
                    if (p.Petition.Protests > 0)
                    {
                        // TRANSLATORS: "Protests": A row in a panel in the politics hud, beside the megaphone icon. Short text: keep the translation short too
                        local.Add(Stat(IconKind.Megaphone, p.Petition.Protests.ToString(), "Protests"));
                    }
                }

                card.Add(local);
            }

            if (p.Vote != null)
            {
                var result = Ui.Box("os-row");
                result.Add(new Icon(p.Vote.Referendum ? IconKind.Vote : IconKind.Seat).Classes("os-icon-sm", "os-lead"));
                // TRANSLATORS: "For": A row in a panel in the politics hud, beside the thumbs up icon. Short text: keep the translation short too
                result.Add(Stat(IconKind.ThumbsUp, DisplayUnits.Number(p.Vote.For), "For"));
                // TRANSLATORS: "Against": A row in a panel in the politics hud, beside the thumbs down icon. Short text: keep the translation short too
                result.Add(Stat(IconKind.ThumbsDown, DisplayUnits.Number(p.Vote.Against), "Against"));
                // TRANSLATORS: A row in a panel in the politics hud, beside the minus icon. Short text: keep the translation short too
                result.Add(Stat(IconKind.Minus, DisplayUnits.Number(p.Vote.Abstain), p.Vote.Referendum ? "Did not vote" : "Abstained"));
                if (!p.Vote.Referendum && p.Vote.ByParty.Length > 0)
                {
                    int voted = p.Id;
                    result.Add(Ui.Box("os-grow"));
                    Button why = Ui.IconButton(IconKind.Info, "How each party voted, and why", () =>
                    {
                        if (!m_Explained.Remove(voted)) m_Explained.Add(voted);
                        Refresh();
                    }, "os-quiet");
                    why.SetSelected(m_Explained.Contains(voted));
                    result.Add(why);
                }

                card.Add(result);

                // A referendum: what moved the voters, and how those near it voted (#829).
                if (p.Vote.Referendum && ReferendumExplanation.Why(p.Vote) is string referendumWhy)
                {
                    card.Add(Ui.Raw(referendumWhy, "os-tiny", "os-dim", "os-politics-why"));
                    if (ReferendumExplanation.Near(p.Vote) is string near) card.Add(Ui.Raw(near, "os-tiny", "os-dim", "os-politics-why"));
                }

                if (!p.Vote.Referendum && m_Explained.Contains(p.Id))
                {
                    VoteReasons(card, w, p.Vote);
                }
            }

            if (!p.IsOpen)
            {
                return card;
            }

            var actions = Ui.Box("os-row");
            int id = p.Id;
            if (p.Stage <= ProposalStage.AwaitingVote && p.Rule.By == Approver.Body && !p.GoesToReferendum)
            {
                Vote? mine = p.PlayerVote;
                Button Choice(IconKind icon, string tip, Vote? vote)
                {
                    Button b = Ui.IconButton(icon, tip, () => Act(new SetPartyVoteCommand(id, vote)));
                    b.SetSelected(mine == vote && mine.HasValue);
                    return b;
                }

                actions.Add(Choice(IconKind.ThumbsUp, Translations.Mark("Your party votes for"), Vote.For));
                actions.Add(Choice(IconKind.Minus, Translations.Mark("Your party abstains"), Vote.Abstain));
                actions.Add(Choice(IconKind.ThumbsDown, Translations.Mark("Your party votes against"), Vote.Against));
            }

            if (w.PlayerIsMayor && p.Rule.ReferendumAllowed && !p.GoesToReferendum && p.Stage <= ProposalStage.AwaitingVote)
            {
                actions.Add(Ui.IconButton(IconKind.Vote, "Call a referendum instead", () => Act(new CallReferendumCommand(id))));
            }

            if (p.Petition == null && p.SponsorParty != w.PlayerPartyId && p.Stage <= ProposalStage.AwaitingDecision)
            {
                actions.Add(Ui.IconButton(IconKind.Petition, "Start a petition against it", () => Act(new StartPetitionCommand(id))));
            }

            if (w.PlayerIsMayor && p.Stage == ProposalStage.AwaitingDecision && p.Rule.By == Approver.Mayor)
            {
                // TRANSLATORS: A button label in the politics hud, beside the check icon. Short text: keep the translation short too
                actions.Add(Ui.IconButton(IconKind.Check, "Approve", () => Act(new DecideProposalCommand(id, true))));
                // TRANSLATORS: A button label in the politics hud, beside the close icon. Short text: keep the translation short too
                actions.Add(Ui.IconButton(IconKind.Close, "Reject", () => Act(new DecideProposalCommand(id, false))));
            }

            // God mode: the state's say is the player's (state.oversight, issue #329).
            bool asState = w.ActsAsState(Core.Politics.GovernanceSession.LocalPlayer) && Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateOversight);
            if (asState && p.Stage == ProposalStage.StateOpinion && !p.AwaitsRegion)
            {
                actions.Add(Ui.IconButton(IconKind.ThumbsUp, "The state supports it", () => Act(new GiveStateOpinionCommand(id, true))));
                actions.Add(Ui.IconButton(IconKind.ThumbsDown, "The state objects to it", () => Act(new GiveStateOpinionCommand(id, false))));
            }

            if (asState && p.Stage == ProposalStage.AwaitingDecision && p.Rule.By == Approver.State)
            {
                actions.Add(Ui.IconButton(IconKind.Check, "Approve as the state", () => Act(new DecideAsStateCommand(id, true))));
                actions.Add(Ui.IconButton(IconKind.Close, "Reject as the state", () => Act(new DecideAsStateCommand(id, false))));
            }

            // The region's say is its president's (region.opinion, issue #1408).
            bool asRegion = Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.RegionOpinion) && Core.Politics.RegionalOffice.Played(Core.Politics.Permissions.RegionOpinion);
            if (asRegion && p.AwaitsRegion)
            {
                // TRANSLATORS: A button tooltip in the politics panel: the regional president gives the region's opinion (issue #1408)
                actions.Add(Ui.IconButton(IconKind.ThumbsUp, "The region supports it", () => Act(new GiveRegionOpinionCommand(id, true))));
                // TRANSLATORS: A button tooltip in the politics panel: the regional president gives the region's opinion (issue #1408)
                actions.Add(Ui.IconButton(IconKind.ThumbsDown, "The region objects to it", () => Act(new GiveRegionOpinionCommand(id, false))));
            }

            if (asRegion && p.Stage == ProposalStage.AwaitingDecision && p.Rule.By == Approver.Region)
            {
                // TRANSLATORS: A button tooltip in the politics panel: the regional president decides a proposal left to the region (issue #1408)
                actions.Add(Ui.IconButton(IconKind.Check, "Approve as the region", () => Act(new DecideAsRegionCommand(id, true))));
                // TRANSLATORS: A button tooltip in the politics panel: the regional president decides a proposal left to the region (issue #1408)
                actions.Add(Ui.IconButton(IconKind.Close, "Reject as the region", () => Act(new DecideAsRegionCommand(id, false))));
            }

            if (p.SponsorParty == w.PlayerPartyId && p.Stage < ProposalStage.ChallengeWindow)
            {
                actions.Add(Ui.Box("os-grow"));
                // TRANSLATORS: A button label in the politics hud, beside the restore icon. Short text: keep the translation short too
                actions.Add(Ui.IconButton(IconKind.Restore, "Withdraw it", () => Act(new WithdrawProposalCommand(id)), "os-quiet"));
            }

            if (actions.childCount > 0)
            {
                card.Add(actions);
            }

            return card;
        }

        /// <summary>The votes whose reasons are open, by proposal id.</summary>
        readonly HashSet<int> m_Explained = new HashSet<int>();

        static IconKind VoteIcon(Vote v) => v == Vote.For ? IconKind.ThumbsUp : v == Vote.Against ? IconKind.ThumbsDown : IconKind.Minus;

        // TRANSLATORS: "For": A text in the politics hud. Short text: keep the translation short too | "Against": A text in the politics hud. Short text: keep the translation short too | "Abstained": A text in the politics hud. Short text: keep the translation short too
        static string VoteName(Vote v) => v == Vote.For ? Translations.T("For") : v == Vote.Against ? Translations.T("Against") : Translations.T("Abstained");

        /// <summary>Who voted how and why (issue #763): the parties with seats, the biggest first.</summary>
        static void VoteReasons(VisualElement card, PoliticsWorld w, VoteRecord vote)
        {
            bool explained = vote.Ballots.Length == vote.ByParty.Length;
            if (!explained)
            {
                card.Add(Ui.Text("This vote was saved before its reasons were recorded.", "os-tiny", "os-dim"));
            }

            IEnumerable<Party> voters = w.Parties.Where(x => x.Id < vote.ByParty.Length && (!explained || vote.Ballots[x.Id].Seats > 0))
                .OrderByDescending(x => explained ? vote.Ballots[x.Id].Seats : 0).ThenBy(x => x.Id);
            foreach (Party party in voters)
            {
                Vote v = vote.ByParty[party.Id];
                var row = Ui.Box("os-row", "os-politics-promise");
                row.Add(Chip(party));
                Label name = Ui.Raw(party.ShortName, "os-politics-name");
                name.tooltip = party.Name;
                row.Add(name);
                var icon = new Icon(VoteIcon(v)) { tooltip = VoteName(v) }.Classes("os-icon-sm", "os-lead");
                icon.pickingMode = PickingMode.Position;
                row.Add(icon);
                row.Add(Ui.Raw(VoteName(v), "os-small", "os-grow"));
                if (explained)
                {
                    PartyBallot ballot = vote.Ballots[party.Id];
                    // TRANSLATORS: "Seats": A row in a panel in the politics hud, beside the seat icon. Short text: keep the translation short too
                    row.Add(Stat(IconKind.Seat, DisplayUnits.Number(ballot.Seats), "Seats"));
                    card.Add(row);
                    Label reason = Ui.Raw(VoteExplanation.Why(ballot, v), "os-tiny", "os-dim", "os-politics-why");
                    if (ballot.Basis == VoteBasis.Weighed)
                    {
                        // TRANSLATORS: A tooltip in the politics hud. {0} is the programme; {1} is the voters; {2} is the neighbours; {3} is the government; {4} is the score
                        reason.tooltip = Translations.T("Programme {0}, their voters {1}, neighbours {2}, government or opposition {3}: {4} in all. Above 30 is a vote for, below -30 against.",
                            ballot.Programme, ballot.Voters, ballot.Neighbours, ballot.Government, ballot.Score);
                    }

                    card.Add(reason);
                }
                else
                {
                    card.Add(row);
                }
            }
        }

        void Campaign(VisualElement into, PoliticsWorld w)
        {
            var top = Ui.Box("os-row");
            top.Add(Stat(IconKind.Vote, Date(w.NextElectionDay), "Next local election"));
            // TRANSLATORS: "Party funds": A row in a panel in the politics hud, beside the money icon. Short text: keep the translation short too
            top.Add(Stat(IconKind.Money, DisplayUnits.Money(w.PlayerParty.FundsCents / 100.0), "Party funds"));
            top.Add(Stat(IconKind.Trust, Percent(w.PlayerParty.TrustBp), "Trust in your party"));
            into.Add(top);
            OppositionTab(into, w); // the way back to the office (issue #764)

            if (w.InCampaign)
            {
                int made = w.CampaignPromisesMade(w.PlayerPartyId);
                // TRANSLATORS: A text in the politics hud (element os-h3). {0} is the made; {1} is the max campaign promises
                into.Add(Ui.Raw(Translations.T("Promises: {0} of {1}", made, PoliticsWorld.MaxCampaignPromises), "os-h3"));
                foreach (PromiseSpec option in w.PromiseOptions())
                {
                    var row = Ui.Box("os-row", "os-politics-promise");
                    row.Add(new Icon(TopicIcon(option.Topic)).Classes("os-icon-sm", "os-lead"));
                    row.Add(Ui.Raw(option.Describe(), "os-grow", "os-small"));
                    PromiseSpec chosen = option;
                    // TRANSLATORS: A button label in the politics hud, beside the plus icon. Short text: keep the translation short too
                    Button add = Ui.IconButton(IconKind.Plus, "Promise it", () => Act(new MakePromiseCommand(chosen.Kind, chosen.Target, chosen.Topic)));
                    add.SetEnabled(made < PoliticsWorld.MaxCampaignPromises);
                    row.Add(add);
                    into.Add(row);
                }

                long funds = w.PlayerParty.FundsCents;
                var spend = new SliderInt(0, (int)System.Math.Min(int.MaxValue, funds / 100)) { value = (int)(w.PlayerParty.CampaignCents / 100), fill = true };
                spend.RegisterCallback<PointerCaptureOutEvent>(_ => Act(new SetCampaignSpendingCommand(spend.value * 100L)));
                var spendRow = Ui.Box("os-row");
                spendRow.Add(new Icon(IconKind.Megaphone).Classes("os-lead"));
                spend.AddToClassList("os-grow");
                spendRow.Add(spend);
                spendRow.Add(Ui.Raw(DisplayUnits.Money(w.PlayerParty.CampaignCents / 100.0), "os-small"));
                Ui.LocaliseTooltip(spendRow, "Campaign spending, from party funds: the more you spend, the more voters hear your promises");
                into.Add(spendRow);
            }
            else
            {
                // TRANSLATORS: A text in the politics hud (element os-dim). {0} is a date
                into.Add(Ui.Raw(Translations.T("The campaign opens on {0}.", Date(w.CampaignStartDay)), "os-dim", "os-small"));
            }

            // TRANSLATORS: A label in the politics hud (element os-h3). Short text: keep the translation short too
            into.Add(Ui.Text("Your promises", "os-h3"));
            foreach (Promise pr in w.Promises.Where(x => x.PartyId == w.PlayerPartyId).OrderByDescending(x => x.MadeDay))
            {
                into.Add(PromiseGoalView.Build(w, pr));
            }
        }

        internal static IconKind TopicIcon(Topic t) => s_Topics.First(x => x.topic == t).icon;
    }
}
