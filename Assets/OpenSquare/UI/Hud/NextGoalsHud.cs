using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Tutorials;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// A promise shown as a goal (issue #657), on the next-goal card and in the
    /// politics panel's campaign tab: what was promised, a progress bar and the
    /// figures behind it (<see cref="PoliticsWorld.ProgressOf"/>).
    /// </summary>
    public static class PromiseGoalView
    {
        public static VisualElement Build(PoliticsWorld politics, Promise promise)
        {
            PromiseProgress progress = politics.ProgressOf(promise);
            bool open = promise.Status == PromiseStatus.Open;
            var box = Ui.Box("os-col", "os-promise-goal");

            var row = Ui.Box("os-row", "os-goals-row");
            IconKind icon = promise.Status == PromiseStatus.Kept ? IconKind.Check : promise.Status == PromiseStatus.Broken ? IconKind.Close
                : promise.Status == PromiseStatus.Lapsed ? IconKind.Minus : PoliticsHud.TopicIcon(promise.Spec.Topic);
            row.Add(new Icon(icon).Classes("os-icon-sm", "os-lead-sm"));
            // TRANSLATORS: A tooltip in the promise goal view, beside the handshake icon. Short text: keep the translation short too
            if (promise.CoalitionTerm) row.Add(new Icon(IconKind.Handshake) { tooltip = Translations.T("Coalition agreement") }.Classes("os-icon-sm", "os-lead-sm"));
            row.Add(Ui.Raw(promise.Spec.Describe(), "os-goals-text", "os-grow"));
            Label due = Ui.Raw(GameDates.Day(promise.DueDay * GameCalendar.MsPerDay), "os-tiny", "os-dim");
            due.tooltip = Translations.T("Judged by this day at the latest");
            row.Add(due);
            box.Add(row);

            var track = Ui.Box("os-politics-bar", "os-promise-bar");
            var fill = Ui.Box("os-politics-bar-fill", progress.Met ? "os-politics-good" : promise.Status == PromiseStatus.Broken ? "os-politics-bad" : "os-politics-mid");
            fill.style.width = Length.Percent(progress.Bp / 100f);
            track.Add(fill);
            if (open && progress.Holding) track.tooltip = Translations.T("The bar is the time it has held; it is kept if it holds to the end");
            box.Add(track);

            string detail = open && promise.PartyId != politics.MayorPartyId
                // TRANSLATORS: A text in the promise goal view. {0} is the detail
                ? Translations.T("{0} (it counts once your party governs)", progress.Detail)
                : progress.Detail;
            box.Add(Ui.Raw(detail, "os-tiny", "os-dim", "os-politics-why"));
            return box;
        }
    }

    /// <summary>
    /// The sandbox's next-goal card, bottom left (docs/UI.md "Next-goal
    /// card" and "Tutorial card"): in a scenario, its objectives with a tick
    /// for each one met (<see cref="ObjectiveCard"/>, issue #477); in a
    /// sandbox up to three soft suggestions from the city's state
    /// (<see cref="NextGoals"/>), each dismissable, the card too. It steps
    /// aside for a tutorial being played and for the selected card. Each has a
    /// button that takes the tool that does it in hand (<see cref="ToolPick"/>). In any game, above the
    /// suggestions, the player's party's open promises as goals with progress
    /// bars (issue #657). In a career game, at the top, the next step with a
    /// bar of residents (issue #647); in a game with state challenges, the
    /// offers with a tick and a cross and those under way with a bar (issue
    /// #651); the city's score when the game has modifiers or an end (issue
    /// #658). A step reached or a challenge met gets the celebration banner.
    /// Reads only; never changes the simulation and is not saved.
    /// </summary>
    public sealed class NextGoalsHud : MonoBehaviour
    {
        public const string PanelId = "next-goals";
        const float LookEverySeconds = 5f;

        /// <summary>The most promises the card lists; the politics panel has them all.</summary>
        const int PromisesShown = 4;

        readonly HashSet<string> m_Dismissed = new HashSet<string>();
        VisualElement m_Root;
        float m_NextLook;
        string m_Shown;
        bool m_Closed;
        bool m_PromisesClosed;
        bool m_ObjectivesClosed;
        bool m_ChallengesClosed;
        bool m_CardsClosed;
        bool m_ScoreClosed;
        bool? m_SeenFinished;
        readonly Dictionary<string, GoalCardState> m_SeenCards = new Dictionary<string, GoalCardState>();
        readonly HashSet<string> m_CelebratedCards = new HashSet<string>();
        int m_SeenMet = -1;
        int m_SeenSteps = -1;
        bool m_IdeasWanted;
        int m_OpenPromises;
        int m_Objectives;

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
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<NextGoalsHud>() != null)
            {
                return;
            }

            new GameObject("Next goals UI").AddComponent<NextGoalsHud>();
        }

        void Start()
        {
            m_Root = Ui.Box("os-panel", "os-goals", "os-col", "os-hidden");
            HudLayout.Place(m_Root, HudSlot.Tutorial);
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = m_Root });
            m_NextLook = Time.unscaledTime + 2f;
            Translations.Changed += Redraw;
        }

        void OnDestroy() => Translations.Changed -= Redraw;

        void Redraw()
        {
            m_Shown = null;
            m_NextLook = 0f;
        }

        /// <summary>Not while a lesson is played or its last card is up (#1998), nor under the selected card.</summary>
        static bool RoomForCard() =>
            !GameSession.IsScenarioEditor && !(TutorialSession.Active?.HoldsCorner ?? false) && HudLayout.Occupant(HudSlot.Selected) == null;

        /// <summary>A scenario game (not its editor) with objectives, and the player has not hidden them.</summary>
        bool ObjectivesWanted() =>
            !m_ObjectivesClosed && !GameSession.IsScenarioEditor && GameSetup.Current?.Mode == GameMode.Scenario
            && Scenarios.Current != null && Scenarios.Current.Objectives.Count > 0;

        bool IdeasWanted() => !m_Closed && UserSettings.Current.SandboxGoalCard && GameSetup.Current?.Mode == GameMode.Sandbox;

        void Update()
        {
            if (m_Root == null) return;
            if (!RoomForCard())
            {
                m_Root.SetShown(false);
                return;
            }

            // Turning the ideas off (or hiding them) takes them away at once; a promise made or judged shows at once too.
            bool ideas = IdeasWanted();
            int promises = m_PromisesClosed ? 0 : OpenPromiseCount();
            int objectives = ObjectivesWanted() ? Scenarios.Current.Objectives.Count : 0;
            if (ideas != m_IdeasWanted || promises != m_OpenPromises || objectives != m_Objectives)
            {
                m_IdeasWanted = ideas;
                m_OpenPromises = promises;
                m_Objectives = objectives;
                Redraw();
            }

            if (Time.unscaledTime >= m_NextLook)
            {
                m_NextLook = Time.unscaledTime + LookEverySeconds;
                Look();
            }

            m_Root.SetShown(!string.IsNullOrEmpty(m_Shown));
        }

        void Look()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            long now = 0;
            List<ObjectiveLine> objectives = m_Objectives > 0 ? ReadObjectives(world.EntityManager, out now) : new List<ObjectiveLine>();
            List<NextGoal> goals = m_IdeasWanted ? NextGoals.Suggest(Read(world.EntityManager), m_Dismissed) : new List<NextGoal>();
            CareerLine? career = ReadCareer(world.EntityManager);
            ChallengeBook book = ChallengeSystem.On() ? ChallengeBookState.Find(world.EntityManager) : null;
            Celebrate(book, career);
            List<ChallengeEntry> challenges = m_ChallengesClosed || book == null ? new List<ChallengeEntry>() : Shown(book);

            List<GoalCard> cards = GoalCards.All();
            Celebrate(cards);
            if (m_CardsClosed) cards.Clear();
            GoalRun run = GoalRunSession.Current;
            Celebrate(run);
            bool score = !m_ScoreClosed && (run.HasEnd || run.Modifiers.Count > 0);

            using System.IDisposable local = GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality);
            PoliticsWorld politics = PoliticsSession.Current;
            List<Promise> promises = m_OpenPromises > 0 && politics != null ? politics.OpenPlayerPromises() : new List<Promise>();

            // Built again only when what it says changes, so a button is not replaced under the pointer.
            var says = new List<string>(goals.ConvertAll(g => g.Id + " " + g.Text + " " + ToolPick.Of(g.Tools)?.Id + " " + ToolPick.Of(g.Tools)?.Locked));
            if (career.HasValue) says.Add(career.Value.Says);
            foreach (ChallengeEntry c in challenges) says.Add(ChallengeViews.Says(book, c));
            foreach (GoalCard c in cards) says.Add(GoalCardViews.Says(c));
            if (score) says.Add("score " + run.Score + " " + run.Finished + " " + run.BonusPercent);
            foreach (ObjectiveLine o in objectives) says.Add(o.Id + " " + o.State + " " + ObjectiveCard.DaysLeft(o, now, GameCalendar.MsPerDay));
            foreach (Promise p in promises)
            {
                PromiseProgress progress = politics.ProgressOf(p);
                says.Add(p.Id + " " + p.Spec.Describe() + " " + progress.Bp / 100 + " " + progress.Detail + " " + politics.PlayerIsMayor);
            }

            string shown = string.Join("\n", says);
            if (shown == m_Shown) return;
            m_Shown = shown;
            m_Root.Clear();
            if (career.HasValue) BuildCareer(career.Value);
            if (objectives.Count > 0) BuildObjectives(objectives, now);
            if (challenges.Count > 0) BuildChallenges(book, challenges);
            if (cards.Count > 0) BuildCards(cards);
            if (score) BuildScore(run);
            if (promises.Count > 0) BuildPromises(politics, promises);
            if (goals.Count > 0) Build(goals);
        }

        /// <summary>The scenario's objectives with what the rules recorded for each, in the order the card lists them.</summary>
        static List<ObjectiveLine> ReadObjectives(EntityManager em, out long now)
        {
            now = 0;
            using (EntityQuery clock = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>()))
            {
                if (clock.TryGetSingleton(out SimClock c)) now = c.CalendarMs;
            }

            var results = new Dictionary<string, bool>(System.StringComparer.Ordinal);
            if (RulesStateAccess.TryGet(em, out Entity rules))
            {
                foreach (ObjectiveResult r in em.GetBuffer<ObjectiveResult>(rules, true)) results[r.Id.ToString()] = r.Failed;
            }

            var lines = new List<ObjectiveLine>();
            foreach (Objective o in Scenarios.Current.Objectives)
            {
                lines.Add(new ObjectiveLine
                {
                    Id = o.Id, Text = o.Text, Optional = o.Optional, DeadlineMs = o.DeadlineMs,
                    State = ObjectiveCard.StateOf(results.TryGetValue(o.Id, out bool failed) ? failed : (bool?)null),
                });
            }

            return ObjectiveCard.Order(lines);
        }

        /// <summary>
        /// The objectives: a tick, a ring or a cross for each, then its words
        /// (the days left and "optional" are on mouse-over).
        /// </summary>
        void BuildObjectives(List<ObjectiveLine> lines, long now)
        {
            var (met, required) = ObjectiveCard.Progress(lines);
            var header = Ui.Box("os-row");
            header.Add(new Icon(IconKind.Trophy).Classes("os-lead-sm"));
            header.Add(Ui.Raw(required > 0 ? met + " / " + required : string.Empty, "os-goals-title", "os-grow"));
            header.Add(Ui.IconButton(IconKind.Close, "Hide the objectives here (the notifications keep them)", () => m_ObjectivesClosed = true, "os-quiet"));
            // TRANSLATORS: A tooltip in the next goals hud. Short text: keep the translation short too
            header.tooltip = Translations.T("Objectives");
            m_Root.Add(header);

            for (int i = 0; i < lines.Count && i < ObjectiveCard.Shown; i++)
            {
                ObjectiveLine o = lines[i];
                var row = Ui.Box("os-row", "os-goals-row", "os-objective", "os-objective-" + o.State.ToString().ToLowerInvariant());
                Icon mark = o.State == ObjectiveState.Met ? new Icon(IconKind.CheckCircle)
                    : o.State == ObjectiveState.Failed ? new Icon(IconKind.Close) : new Icon("circle");
                row.Add(mark.Classes("os-icon-sm", "os-lead-sm"));
                row.Add(Ui.Raw(o.Text, "os-goals-text", "os-grow"));
                int? days = ObjectiveCard.DaysLeft(o, now, GameCalendar.MsPerDay);
                if (o.HasDeadline) row.Add(new Icon(IconKind.Clock).Classes("os-icon-sm", "os-dim"));
                // TRANSLATORS: A text in the next goals hud. Short text: keep the translation short too
                string hint = o.Optional ? Translations.T("Optional") : null;
                if (o.HasDeadline && o.State == ObjectiveState.Open)
                {
                    // TRANSLATORS: "By {0}": A text in the next goals hud. {0} is the day | "{0} day left": A text in the next goals hud. {0} is the count
                    string by = Translations.T("By {0}", GameDates.Day(o.DeadlineMs)) + (days.HasValue ? " (" + Translations.N(days.Value, "{0} day left", "{0} days left") + ")" : string.Empty);
                    hint = hint == null ? by : hint + "\n" + by;
                }

                if (hint != null) row.tooltip = hint;
                m_Root.Add(row);
            }

            if (lines.Count > ObjectiveCard.Shown)
            {
                // TRANSLATORS: A text in the next goals hud (element os-tiny). {0} is the count
                m_Root.Add(Ui.Raw(Translations.N(lines.Count - ObjectiveCard.Shown, "and {0} more", "and {0} more"), "os-tiny", "os-dim"));
            }
        }

        /// <summary>The player's party's open promises in the running politics, 0 without politics.</summary>
        static int OpenPromiseCount()
        {
            // The local player's own politics (a neighbour's player has its own, issue #442).
            using System.IDisposable local = GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality);
            PoliticsWorld politics = PoliticsSession.Current;
            if (politics == null) return 0;
            int open = 0;
            foreach (Promise p in politics.Promises)
            {
                if (p.PartyId == politics.PlayerPartyId && p.Status == PromiseStatus.Open) open++;
            }

            return open;
        }

        void BuildPromises(PoliticsWorld politics, List<Promise> promises)
        {
            var header = Ui.Box("os-row");
            // TRANSLATORS: A label in the next goals hud (element os-goals-title). Short text: keep the translation short too
            header.Add(Ui.Text("Your promises", "os-goals-title", "os-grow"));
            header.Add(Ui.IconButton(IconKind.Close, "Hide your promises here (the politics panel keeps them)", () => m_PromisesClosed = true, "os-quiet"));
            m_Root.Add(header);
            for (int i = 0; i < promises.Count && i < PromisesShown; i++)
            {
                m_Root.Add(PromiseGoalView.Build(politics, promises[i]));
            }

            if (promises.Count > PromisesShown)
            {
                // TRANSLATORS: A text in the next goals hud (element os-tiny). {0} is the count
                m_Root.Add(Ui.Raw(Translations.N(promises.Count - PromisesShown, "and {0} more in the politics panel", "and {0} more in the politics panel"),
                    "os-tiny", "os-dim"));
            }
        }

        void Build(List<NextGoal> goals)
        {
            var header = Ui.Box("os-row");
            header.Add(Ui.Text("Ideas for what next", "os-goals-title", "os-grow"));
            header.Add(Ui.IconButton(IconKind.Close, "Hide these ideas (Settings turns them off for good)", () => m_Closed = true, "os-quiet"));
            m_Root.Add(header);

            foreach (NextGoal goal in goals)
            {
                NextGoal g = goal;
                var row = Ui.Box("os-row", "os-goals-row");
                row.Add(new Icon(g.Icon).Classes("os-lead-sm"));
                row.Add(Ui.Raw(g.Text, "os-goals-text", "os-grow"));
                if (g.Place.HasValue)
                {
                    CityBlock block = g.Place.Value;
                    var show = new Button(() =>
                    {
                        RtsCameraController camera = FindAnyObjectByType<RtsCameraController>();
                        if (camera != null) camera.JumpTo(new float3(block.X, 0f, block.Z));
                    });
                    show.AddToClassList("os-icon-button");
                    show.AddToClassList("os-quiet");
                    show.Add(new Icon("eye"));
                    // TRANSLATORS: A tooltip in the next goals hud. Short text: keep the translation short too
                    Ui.LocaliseTooltip(show, "Show me");
                    row.Add(show);
                }

                if (ToolPick.Of(g.Tools) is ToolPick pick) row.Add(ToolButton(g, pick));
                row.Add(Ui.IconButton(IconKind.Close, "Not this one", () =>
                {
                    m_Dismissed.Add(g.Id);
                    Redraw();
                }, "os-quiet"));
                m_Root.Add(row);
            }
        }

        /// <summary>The picture of the tool that does it; a click takes it in hand. Greyed with the reason while it is locked.</summary>
        static Button ToolButton(NextGoal goal, ToolPick pick)
        {
            // Asked again on the click: what was free a moment ago may not be now.
            var button = Ui.Plain(new Button(() =>
            {
                if (ToolPick.Of(goal.Tools) is ToolPick now && now.Locked == null) now.Take();
            }));
            button.AddToClassList("os-icon-button");
            button.EnableInClassList("os-locked", pick.Locked != null);
            button.name = "goals.tool." + goal.Id; // for scripted runs (-osuiscript)
            button.Add(pick.Picture());
            button.tooltip = pick.Locked ?? pick.Name;
            return button;
        }

        // ---------- Career (issue #647) ----------

        /// <summary>The next career step, as the card's top row shows it.</summary>
        struct CareerLine
        {
            public CareerMilestone Step;
            public long Residents;

            /// <summary>Steps reached whose tools are open: a new one is celebrated.</summary>
            public int Opened;

            public string Says => "career " + Step.Name + " " + Residents + " " + Opened;
        }

        /// <summary>The next step in a career game, or null outside one (or past the last step, with nothing to celebrate).</summary>
        static CareerLine? ReadCareer(EntityManager em)
        {
            if (!RulesStateAccess.TryGet(em, out _) || RulesStateAccess.State(em).Mode != UnlockMode.CareerUnlocks) return null;
            long residents = (long)Stat("population", 0);
            int opened = 0;
            while (opened < CareerMilestones.All.Count && StepOpen(em, CareerMilestones.All[opened])) opened++;
            CareerMilestone? next = CareerMilestones.Next(residents);
            if (next == null) return opened > 0 ? new CareerLine { Step = CareerMilestones.All[CareerMilestones.All.Count - 1], Residents = residents, Opened = opened } : (CareerLine?)null;
            return new CareerLine { Step = next.Value, Residents = residents, Opened = opened };
        }

        static bool StepOpen(EntityManager em, CareerMilestone step)
        {
            foreach (string feature in step.Features)
            {
                if (RulesStateAccess.IsLockedByScenario(em, feature)) return false;
            }

            return true;
        }

        /// <summary>A picture for a feature a step opens (a Lucide name).</summary>
        static string FeaturePicture(string feature)
        {
            switch (feature)
            {
                case "service.fire": return "flame";
                case "service.police": return "shield";
                case "service.health": return "heart-pulse";
                case "service.education.primary": return "backpack";
                case "service.education.secondary": return "graduation-cap";
                case "service.parks": return "trees";
                case "transport.bus": return "bus";
                case "transport.tram": return "tram-front";
                case "transport.rail": return "train-front";
                case "transport.metro": return "train-front-tunnel";
                case "transport.ferry": return "ship";
                case "transport.port": return "container";
                case "transport.airport": return "plane-takeoff";
                case "transport.parking": return "square-parking";
                case "utility.gas": return "fuel";
                case "utility.telecom": return "radio-tower";
                case "utility.heating": return "heater";
                case "tool.terraform": return "mountain";
                default: return feature.StartsWith("policy.", System.StringComparison.Ordinal) ? "scroll-text" : "sparkles";
            }
        }

        static string[] Pictures(CareerMilestone step)
        {
            var pictures = new string[step.Features.Length];
            for (int i = 0; i < pictures.Length; i++) pictures[i] = FeaturePicture(step.Features[i]);
            return pictures;
        }

        /// <summary>The next step's picture and a bar of residents; its name, the count and what it opens on mouse-over.</summary>
        void BuildCareer(CareerLine line)
        {
            CareerMilestone step = line.Step;
            bool last = line.Residents >= step.Population;
            var box = Ui.Box("os-col", "os-promise-goal", "os-career-row");
            var row = Ui.Box("os-row", "os-goals-row");
            row.Add(new Icon(IconKind.Building).Classes("os-icon-sm", "os-lead-sm"));
            var pictures = Ui.Box("os-row", "os-grow");
            foreach (string p in Pictures(step)) pictures.Add(new Icon(p).Classes("os-icon-sm", "os-dim"));
            row.Add(pictures);
            box.Add(row);
            var track = Ui.Box("os-politics-bar", "os-promise-bar");
            var fill = Ui.Box("os-politics-bar-fill", last ? "os-politics-good" : "os-politics-mid");
            fill.style.width = Length.Percent(step.Population <= 0 ? 100f : Mathf.Clamp01(line.Residents / (float)step.Population) * 100f);
            track.Add(fill);
            box.Add(track);
            box.tooltip = last
                // TRANSLATORS: A tooltip in the next goals hud. {0} is the t
                ? Translations.T("{0}: the last step, reached", Translations.T(step.Name))
                // TRANSLATORS: A tooltip in the next goals hud. {0} is the t; {1} is a number; {2} is a number
                : Translations.T("Next step, {0}: {1} / {2} residents", Translations.T(step.Name), DisplayUnits.Count(line.Residents), DisplayUnits.Count(step.Population))
                  + "\n" + Translations.T("It opens new services, transport and policies.");
            m_Root.Add(box);
        }

        // ---------- State challenges (issue #651) ----------

        /// <summary>The offers (two at most) and those under way (three at most), in the book's order.</summary>
        static List<ChallengeEntry> Shown(ChallengeBook book)
        {
            var shown = new List<ChallengeEntry>();
            int offers = 0, running = 0;
            foreach (ChallengeEntry e in book.Open)
            {
                if (e.State == ChallengeState.Offered && offers++ < ChallengeBook.MaxOffers) shown.Add(e);
            }

            foreach (ChallengeEntry e in book.Open)
            {
                if (e.State == ChallengeState.Accepted && running++ < ChallengeBook.MaxAccepted) shown.Add(e);
            }

            return shown;
        }

        void BuildChallenges(ChallengeBook book, List<ChallengeEntry> challenges)
        {
            var header = Ui.Box("os-row");
            header.Add(new Icon(IconKind.Grant).Classes("os-lead-sm"));
            // TRANSLATORS: A label in the next goals hud (element os-goals-title). Short text: keep the translation short too
            header.Add(Ui.Text("State challenges", "os-goals-title", "os-grow"));
            header.Add(Ui.IconButton(IconKind.Close, "Hide the challenges here (the budget's grants keep them)", () => m_ChallengesClosed = true, "os-quiet"));
            m_Root.Add(header);
            foreach (ChallengeEntry e in challenges) m_Root.Add(ChallengeViews.Row(book, e));
        }

        // ---------- Goals from plugins and other features (issue #811) ----------

        /// <summary>The most of these goals the card lists.</summary>
        const int CardsShown = 5;

        void BuildCards(List<GoalCard> cards)
        {
            var header = Ui.Box("os-row");
            // TRANSLATORS: A label on the goal card, over goals set by plugins, the opposition or a recovery. Short text: keep the translation short too
            header.Add(Ui.Text("Goals", "os-goals-title", "os-grow"));
            header.Add(Ui.IconButton(IconKind.Close, "Hide these goals here", () => { m_CardsClosed = true; Redraw(); }, "os-quiet"));
            m_Root.Add(header);
            for (int i = 0; i < cards.Count && i < CardsShown; i++) m_Root.Add(GoalCardViews.Row(cards[i]));
            // TRANSLATORS: A text in the next goals hud (element os-tiny). {0} is the count
            if (cards.Count > CardsShown) m_Root.Add(Ui.Raw(Translations.N(cards.Count - CardsShown, "and {0} more", "and {0} more"), "os-tiny", "os-dim"));
        }

        // ---------- The score (issue #658) ----------

        /// <summary>The city's score and the pictures of its modifiers; a click opens the parts and the code to share.</summary>
        void BuildScore(GoalRun run)
        {
            var row = Ui.Box("os-row", "os-goals-row");
            row.name = "goals.score";
            row.Add(new Icon(IconKind.Trophy).Classes("os-icon-sm", "os-lead-sm"));
            row.Add(Ui.Raw(ScoreView.Points(run.Finished ? run.FinalScore : run.Score), "os-goals-text", "os-grow"));
            VisualElement modifiers = ScoreView.Modifiers(run);
            if (modifiers != null) row.Add(modifiers);
            Button open = Ui.IconButton(IconKind.Statistics, "The city's score and its parts", ScoreView.Open, "os-quiet");
            open.name = "goals.score.open"; // for scripted runs (-osuiscript)
            row.Add(open);
            row.Add(Ui.IconButton(IconKind.Close, "Hide the score here (the pause menu keeps it)", () => { m_ScoreClosed = true; Redraw(); }, "os-quiet"));
            row.tooltip = run.Finished
                ? Translations.T("The final score. The city goes on.")
                : Translations.T("The city's score, worked out on the first day of each month.");
            m_Root.Add(row);
        }

        /// <summary>The banner when the challenge's years are over since the card last looked.</summary>
        void Celebrate(GoalRun run)
        {
            if (run.Finished && m_SeenFinished == false)
            {
                CelebrationHud.Announce(new CelebrationHud.Banner
                {
                    Icon = "trophy",
                    // TRANSLATORS: A message to the player when a challenge's years are over. Short text: keep the translation short too
                    Kicker = Translations.T("Final score"),
                    Title = ScoreView.Points(run.FinalScore),
                    Text = Translations.T("The challenge's years are over. The city goes on."),
                });
            }

            m_SeenFinished = run.Finished;
        }

        /// <summary>The banner for a goal met since the card last looked.</summary>
        void Celebrate(List<GoalCard> cards)
        {
            foreach (GoalCard c in cards)
            {
                if (c.State == GoalCardState.Met && m_SeenCards.TryGetValue(c.Id, out GoalCardState before) && before == GoalCardState.Open
                    // Once for each goal and deadline: one that wavers (a close race in the polls, issue #764) is not celebrated each time.
                    && m_CelebratedCards.Add(c.Id + " " + c.DeadlineMs + " " + GoalCardViews.Words(c)))
                {
                    CelebrationHud.Announce(new CelebrationHud.Banner
                    {
                        Icon = c.Picture,
                        // TRANSLATORS: A message to the player in the next goals hud. Short text: keep the translation short too
                        Kicker = Translations.T("Goal met"),
                        Title = GoalCardViews.Words(c),
                        Text = c.RewardCents > 0 ? MunicipalBudget.Money(c.RewardCents) : string.Empty,
                    });
                }

                m_SeenCards[c.Id] = c.State;
            }
        }

        /// <summary>The banner for a career step reached or a challenge met since the card last looked (not for what a loaded game had already).</summary>
        void Celebrate(ChallengeBook book, CareerLine? career)
        {
            int met = book?.MetCount ?? -1;
            if (book != null && m_SeenMet >= 0 && met > m_SeenMet)
            {
                IReadOnlyList<ChallengeEntry> history = book.History;
                int fresh = met - m_SeenMet;
                for (int i = history.Count - 1; i >= 0 && fresh > 0; i--)
                {
                    if (history[i].State != ChallengeState.Met) continue;
                    fresh--;
                    ChallengeRule rule = ChallengeViews.RuleOf(history[i].Id);
                    CelebrationHud.Announce(new CelebrationHud.Banner
                    {
                        Icon = rule?.Picture ?? "trophy",
                        Kicker = Translations.T("State challenge met"),
                        Title = ChallengeViews.Words(history[i].Id),
                        // TRANSLATORS: A message to the player in the next goals hud. {0} is an amount of money
                        Text = Translations.T("{0} from the state, paid in full.", MunicipalBudget.Money(history[i].RewardCents)),
                    });
                }
            }

            m_SeenMet = met;

            int steps = career?.Opened ?? -1;
            if (career.HasValue && m_SeenSteps >= 0 && steps > m_SeenSteps)
            {
                CareerMilestone step = CareerMilestones.All[steps - 1];
                CelebrationHud.Announce(new CelebrationHud.Banner
                {
                    Icon = "building",
                    // TRANSLATORS: A message to the player in the next goals hud. Short text: keep the translation short too
                    Kicker = Translations.T("New step"),
                    Title = Translations.T(step.Name),
                    // TRANSLATORS: A message to the player in the next goals hud. {0} is a number
                    Text = Translations.T("{0} residents: new tools are open.", DisplayUnits.Count(step.Population)),
                    Pictures = Pictures(step),
                });
            }

            m_SeenSteps = steps;
        }

        static double Stat(string name, double otherwise) => RuleStats.Has(name) ? RuleStats.ReadForScript(name) : otherwise;

        static CityFacts Read(EntityManager em)
        {
            CityFacts city = CityFacts.Empty;
            city.RoadMetres = Stat("road_length_m", 0);
            city.Residents = (int)Stat("population", 0);
            city.Buildings = (int)Stat("buildings", 0);
            if (city.Buildings == 0) city.MapRoadMetres = ReadMapRoad(em); // only then asked for, and it looks at every road
            city.TransitLines = (int)Stat("transit_lines", 0);
            city.Districts = (int)Stat("districts", 0);
            city.Unemployment = Stat("unemployment_rate", 0);
            city.PowerSupplied = Stat("power_supplied", 1);
            city.WaterSupplied = Stat("water_supplied", 1);
            city.SewageCollected = Stat("sewage_collected", 1);
            city.UtilitiesEverywhere = GameSetup.Current?.Has(Cheats.UtilitiesEverywhere) ?? false;

            // Before the first solve of the networks nothing is known to be missing.
            bool solved = UtilityStatus.SolvedAtMs != 0;
            HookupNetworks applicable = UnconnectedBuildingSystem.Applicable;
            city.HasPower = !solved || (applicable & HookupNetworks.Power) != 0;
            city.HasWater = !solved || (applicable & HookupNetworks.Water) != 0;
            if (UnconnectedBuildingSystem.Count > 0) ReadUnconnected(em, ref city);
            ReadServices(em, ref city);
            return city;
        }

        /// <summary>Metres of road a generated map started with (#637): what nobody paid for along the line it was given.</summary>
        static double ReadMapRoad(EntityManager em)
        {
            if (!MapSession.HasMap || !(MapSession.Current.Source is ProceduralHeightSource)) return 0;
            double metres = 0;
            IReadOnlyList<TutorialPoint> line = MapOwnRoad.Line;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadBuilt>());
            using NativeArray<Entity> segments = query.ToEntityArray(Allocator.Temp);
            foreach (Entity segment in segments)
            {
                if (em.GetComponentData<RoadBuilt>(segment).PaidCents != 0) continue;
                // Where building is free the player's own roads cost nothing either (#1998); until the line is known, all free road is the map's.
                RoadSegment road = em.GetComponentData<RoadSegment>(segment);
                if (line == null || TutorialStreets.RunsAlong(line, MapOwnRoad.PointsOf(road.Curve))) metres += road.Length;
            }

            return metres;
        }

        /// <summary>Where the buildings never connected stand, from the middle of all of them.</summary>
        static void ReadUnconnected(EntityManager em, ref CityFacts city)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityHookup>(), ComponentType.ReadOnly<UtilityConsumer>());
            using NativeArray<UtilityHookup> hookups = query.ToComponentDataArray<UtilityHookup>(Allocator.Temp);
            using NativeArray<UtilityConsumer> consumers = query.ToComponentDataArray<UtilityConsumer>(Allocator.Temp);
            if (hookups.Length == 0) return;

            double2 all = default, power = default, water = default, sewage = default;
            int noPower = 0, noWater = 0, noSewer = 0;
            for (int i = 0; i < hookups.Length; i++)
            {
                double2 at = consumers[i].Position.xz;
                all += at;
                HookupNetworks missing = hookups[i].Missing;
                if ((missing & HookupNetworks.Power) != 0) { power += at; noPower++; }
                if ((missing & HookupNetworks.Water) != 0) { water += at; noWater++; }
                if ((missing & HookupNetworks.Sewage) != 0) { sewage += at; noSewer++; }
            }

            double2 middle = all / hookups.Length;
            CityBlock Block(double2 sum, int count)
            {
                if (count == 0) return default;
                double2 at = sum / count;
                return new CityBlock { Count = count, X = (float)at.x, Z = (float)at.y, East = (float)(at.x - middle.x), North = (float)(at.y - middle.y) };
            }

            city.NoPower = Block(power, noPower);
            city.NoWater = Block(water, noWater);
            city.NoSewer = Block(sewage, noSewer);
        }

        static void ReadServices(EntityManager em, ref CityFacts city)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<ServiceBuilding>());
            using NativeArray<ServiceBuilding> buildings = query.ToComponentDataArray<ServiceBuilding>(Allocator.Temp);
            ServiceRegistry registry = ServiceRegistry.Current;
            // A category the loaded packages do not have is not asked for.
            city.HasFire = registry.FindCategory("fire") == null;
            city.HasHealth = registry.FindCategory("health") == null;
            city.HasPolice = registry.FindCategory("police") == null;
            city.HasParks = registry.FindCategory("parks") == null;
            foreach (ServiceBuilding b in buildings)
            {
                switch (registry.Find(b.TypeKey)?.CategoryId)
                {
                    case "fire": city.HasFire = true; break;
                    case "health":
                    case "hospitals": city.HasHealth = true; break;
                    case "police": city.HasPolice = true; break;
                    case "parks": city.HasParks = true; break;
                }
            }
        }
    }
}
