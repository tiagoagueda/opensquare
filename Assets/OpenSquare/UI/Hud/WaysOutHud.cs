using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Utilities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The ways out of "the city cannot afford it", one click each, where the
    /// refusal is (issue #882; docs/UI.md, "Refusals at the pointer"): borrow the
    /// shortfall, ask the state (to build what the state builds, #608, or to
    /// co-fund the kind of works), have a concessionaire build and run just this
    /// facility (a project concession, M13 decision 6: two or three concessionaires
    /// bid, each with its own term and fee, and the mayor picks one), or hand the network to a
    /// concessionaire where the rules have one. Only the ways that apply to the thing refused are
    /// offered (<see cref="WaysOut.For"/>). Before the click the card by the
    /// cursor shows the same pictures under "Can't afford it"
    /// (<see cref="CursorPriceTag"/>); after a refused click the buttons stay
    /// where it was for a few seconds, while the pointer is on them, or until
    /// Esc or another tool. Hosted in the HUD's layer, so a click on them never
    /// reaches the tool. Presentation only: each button sends a command.
    /// </summary>
    public sealed class WaysOutHud : MonoBehaviour
    {
        public const string PanelId = "ways-out";

        /// <summary>How long the buttons stay without the pointer on them, seconds.</summary>
        const double ShowSeconds = 6.0;

        /// <summary>A price seen by the cursor this recently is the price of what was refused, seconds.</summary>
        const double QuoteSeconds = 1.5;

        const float OffsetX = 12f, OffsetY = 22f;

        VisualElement m_Root;
        CostQuote m_LastQuote;
        double m_LastQuoteAt = double.NegativeInfinity;
        double m_ShownAt;
        bool m_Shown, m_Hovered;

        // A project concession taken in a multiplayer session waits for the session to apply it (M13 wave 3): the offers
        // stay, greyed, and take no second click, until the answer comes or PendingSeconds pass.
        ISimCommand m_PendingBid;
        double m_PendingAt;
        const double PendingSeconds = 10.0;
        Vector2 m_At;

        // ------------------------------------------------------------------ what applies

        static object s_Tool;

        /// <summary>The facility this player last tried to place and could not pay for: what a project concession builds.</summary>
        static (string type, Unity.Mathematics.float3 position, float yaw)? s_RefusedFacility;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Tool = null;
            s_RefusedFacility = null;
        }

        // After ToolCoordinator's own reset (SubsystemRegistration), which drops every listener.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void FollowTools()
        {
            ToolCoordinator.Activated -= OnToolActivated;
            ToolCoordinator.Activated += OnToolActivated;
            ApplyCommandsSystem.Applied -= OnApplied;
            ApplyCommandsSystem.Applied += OnApplied;
        }

        static void OnToolActivated(object tool) => s_Tool = tool;

        // The place and kind of a facility refused for money, kept for the "this project" button (M13 decision 6).
        static void OnApplied(ISimCommand command, int issuer, bool applied)
        {
            if (applied && issuer == GovernanceSession.LocalPlayer && command is PlaceUtilityFacilityCommand place &&
                place.Placed == Unity.Entities.Entity.Null && WaysOut.IsMoneyRefusal(place.Reason))
            {
                s_RefusedFacility = (place.Type, place.Position, place.Yaw);
            }
        }

        /// <summary>The tool in hand, when it is one whose refusals the ways out know about (roads, utilities).</summary>
        static object ToolInHand()
        {
            object tool = s_Tool;
            if (tool is UnityEngine.Object o && o == null) return null;
            switch (tool)
            {
                case UtilityTool u: return u.IsActive ? u : null;
                case RoadTool r: return r.CurrentMode != RoadTool.Mode.None ? r : null;
                case ParallelTool p: return p.CurrentMode != ParallelTool.Mode.None ? p : null;
                default: return null;
            }
        }

        /// <summary>The utility layer of what the utility tool has in hand, or null.</summary>
        static UtilityLayer? LayerOf(UtilityTool u)
        {
            switch (u.CurrentMode)
            {
                case UtilityTool.Mode.Line: return UtilityCatalog.Line(u.TypeId)?.Layer;
                case UtilityTool.Mode.Facility:
                case UtilityTool.Mode.SolarSite: return UtilityCatalog.Facility(u.TypeId)?.Layer;
                case UtilityTool.Mode.RoadModule: return UtilityCatalog.ForModule(u.ModuleKind, u.ModuleRating)?.Layer;
                default: return null;
            }
        }

        /// <summary>The facts about the thing in hand that cost <paramref name="costCents"/> (0: not known), for <see cref="WaysOut.For"/>.</summary>
        internal static WayOutFacts Facts(long costCents, out UtilityLayer? layer)
        {
            layer = null;
            var f = new WayOutFacts { CostCents = costCents };
            if (GameSession.IsScenarioEditor) return f;
            MunicipalBudget b = EconomySession.Current?.Budget;
            if (b != null && !b.UnlimitedMoney)
            {
                f.BalanceCents = b.BalanceCents;
                f.DebtCents = b.DebtCents;
                f.DebtLimitCents = b.DebtLimitCents;
                f.UnderOversight = b.UnderOversight;
                f.MayBorrow = GovernanceSession.LocalMay(Permissions.FinanceLoans) && !MunicipalBudget.NoLoans;
            }

            StateAsks.Draft draft = StateAsks.Current;
            f.StateDraft = draft != null && !StateAsks.Pending(StateAsks.RequestFor(draft));
            f.MayLobby = StateAsks.MayAsk;

            object tool = ToolInHand();
            if (tool is UtilityTool u)
            {
                layer = LayerOf(u);
                if (layer is UtilityLayer l)
                {
                    f.FundingTag = ProjectTags.ForUtility(l).Contains(ProjectTags.Water) ? ProjectTags.Water : ProjectTags.Utilities;
                    UtilityLayerRule rule = UtilityRules.Current.Layer(l);
                    f.ConcessionAllowed = rule != null && rule.Owner == UtilityOwner.Municipal && rule.ConcessionAllowed;
                    f.MayHandOver = GovernanceSession.LocalMay(Permissions.UtilitiesOperator);
                }

                // One facility: a concessionaire may build and run just this (M13 decision 6).
                Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                FacilityType facility = u.CurrentMode == UtilityTool.Mode.Facility ? UtilityCatalog.Facility(u.TypeId) : null;
                if (facility != null && world != null && world.IsCreated)
                {
                    f.ProjectConcessionAllowed = ConcedeFacilityCommand.Refusal(world.EntityManager, facility, false) == null;
                    if (f.CostCents <= 0) f.CostCents = facility.CostCents;
                }
            }
            else if (tool != null)
            {
                f.FundingTag = ProjectTags.Roads;
            }

            if (f.FundingTag != null && !PoliticsWorld.FundingTags.Contains(f.FundingTag)) f.FundingTag = null;
            string tag = f.FundingTag;
            PoliticsWorld w = PoliticsSession.Current;
            f.FundingAsked = tag != null && w != null && w.Lobbies.Any(r => r.IsWaiting && r.Kind == LobbyKind.Funding && r.Target == tag);
            return f;
        }

        /// <summary>The ways out for the thing in hand that costs <paramref name="costCents"/> (0: not known).</summary>
        internal static WayOut For(long costCents) => WaysOut.For(Facts(costCents, out _));

        /// <summary>The picture of each way out, the same by the cursor and on its button.</summary>
        internal static IconKind IconOf(WayOut way) => way switch
        {
            WayOut.Borrow => IconKind.Loan,
            WayOut.AskState => IconKind.Politics,
            WayOut.StateFunding => IconKind.Grant,
            WayOut.ProjectConcession => IconKind.Briefcase,
            _ => IconKind.Handshake,
        };

        internal static readonly WayOut[] Order = { WayOut.Borrow, WayOut.AskState, WayOut.StateFunding, WayOut.ProjectConcession, WayOut.Concession };

        // ------------------------------------------------------------------ the buttons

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
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<WaysOutHud>() != null) return;
            new GameObject("Ways out of a refusal for money").AddComponent<WaysOutHud>();
        }

        void Start()
        {
            m_Root = Ui.Box("os-panel", "os-ways-out", "os-hidden");
            m_Root.name = "ways-out"; // for scripted runs (-osuiscript)
            m_Root.RegisterCallback<PointerEnterEvent>(_ => m_Hovered = true);
            m_Root.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                m_Hovered = false;
                m_ShownAt = Time.unscaledTimeAsDouble; // a few seconds more once the pointer leaves
            });
            m_Root.RegisterCallback<GeometryChangedEvent>(_ => Place());
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = m_Root });
        }

        void OnEnable()
        {
            CursorRefusalHud.Shown += OnRefusal;
            ToolCoordinator.Activated += OnAnotherTool;
        }

        void OnDisable()
        {
            CursorRefusalHud.Shown -= OnRefusal;
            ToolCoordinator.Activated -= OnAnotherTool;
            Hide();
        }

        void OnAnotherTool(object tool) => Hide();

        void Update()
        {
            if (m_Root == null) return;
            // The HUD clears the registry when a city closes; put the buttons back if it was cleared while this scene runs.
            if (!HudRegistry.Panels.Any(p => p.Id == PanelId)) HudRegistry.Register(new HudPanel { Id = PanelId, Root = m_Root });
            if (CostPreview.TryGet(Time.frameCount, out CostQuote quote))
            {
                m_LastQuote = quote;
                m_LastQuoteAt = Time.unscaledTimeAsDouble;
            }

            if (m_PendingBid != null)
            {
                if (SentCommands.Done(m_PendingBid) || Time.unscaledTimeAsDouble - m_PendingAt > PendingSeconds)
                {
                    m_PendingBid = null;
                    s_RefusedFacility = null;
                    Hide();
                    return;
                }

                m_ShownAt = Time.unscaledTimeAsDouble; // the offers stay while the session answers
            }

            if (m_Shown && !m_Hovered && Time.unscaledTimeAsDouble - m_ShownAt > ShowSeconds) Hide();
        }

        void OnRefusal(string text)
        {
            if (m_Root == null || !WaysOut.IsMoneyRefusal(text))
            {
                return;
            }

            double now = Time.unscaledTimeAsDouble;
            long cost = now - m_LastQuoteAt <= QuoteSeconds ? m_LastQuote.CostCents : 0;
            WayOutFacts facts = Facts(cost, out UtilityLayer? layer);
            WayOut ways = WaysOut.For(facts);
            if (ways == WayOut.None)
            {
                Hide();
                return;
            }

            m_Root.Clear();
            foreach (WayOut way in Order)
            {
                if ((ways & way) != 0) m_Root.Add(Chip(way, facts, layer));
            }

            Mouse mouse = Mouse.current;
            m_At = mouse != null ? mouse.position.ReadValue() : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            m_ShownAt = now;
            m_Hovered = false;
            m_Shown = true;
            m_Root.SetShown(true);
            Place();
            EscLadder.Join(this, EscRung.Tool, () =>
            {
                if (!m_Shown) return false;
                Hide();
                return true;
            });
        }

        void Hide()
        {
            EscLadder.Leave(this);
            m_Shown = false;
            m_Hovered = false;
            m_Root?.SetShown(false);
        }

        /// <summary>Below and to the left of where the refusal was, so neither the refusal nor the price card covers it; kept on the screen.</summary>
        void Place()
        {
            if (!m_Shown || m_Root?.panel == null || m_Root.parent == null) return;
            Vector2 panelAt = RuntimePanelUtils.ScreenToPanel(m_Root.panel, new Vector2(m_At.x, Screen.height - m_At.y));
            Vector2 at = m_Root.parent.WorldToLocal(panelAt);
            float width = Measured(m_Root.resolvedStyle.width, 160f), height = Measured(m_Root.resolvedStyle.height, 34f);
            float parentWidth = Measured(m_Root.parent.resolvedStyle.width, Ui.ReferenceResolution.x);
            float parentHeight = Measured(m_Root.parent.resolvedStyle.height, Ui.ReferenceResolution.y);
            float x = at.x - OffsetX - width < 0f ? at.x + OffsetX : at.x - OffsetX - width;
            float y = at.y + OffsetY + height > parentHeight ? at.y - OffsetY - height : at.y + OffsetY;
            m_Root.style.left = Mathf.Clamp(x, 0f, Mathf.Max(0f, parentWidth - width));
            m_Root.style.top = Mathf.Max(0f, y);
        }

        static float Measured(float size, float otherwise) => float.IsNaN(size) || size <= 0f ? otherwise : size;

        VisualElement Chip(WayOut way, WayOutFacts facts, UtilityLayer? layer)
        {
            var chip = new Button(() =>
            {
                // A project concession: the concessionaires' offers take the buttons' place, to pick one (M13 wave 2).
                if (way == WayOut.ProjectConcession && RefusedOffers() is { Count: > 0 } offers)
                {
                    ShowBids(offers);
                    return;
                }

                Hide();
                Take(way, facts, layer);
            });
            chip.AddToClassList("os-ways-out-chip");
            chip.name = "ways-out." + way.ToString().ToLowerInvariant(); // for scripted runs: ways-out.borrow, .askstate, .statefunding, .projectconcession, .concession
            chip.Add(new Icon(IconOf(way)));
            chip.Add(Ui.Raw(ChipText(way, facts)));
            chip.tooltip = Tooltip(way, facts);
            // Handing the network over is a vote of its own (#1792): how it would go.
            if (way == WayOut.Concession && layer is UtilityLayer network) Tooltips.SetExtra(chip, () => VoteForecasts.Words(w => ConcessionRequests.Network(w.PlayerPartyId, network, null)));
            return chip;
        }

        static int LoanYears(MunicipalBudget b) => Math.Max(1, Math.Min(20, b?.Rules.Debt.MaxYears ?? 20));

        /// <summary>Whether a loan of this size goes to a vote before it is taken.</summary>
        static bool LoanIsVoted(long cents)
        {
            PoliticsWorld w = PoliticsSession.Current;
            if (w == null) return false;
            ApprovalRule rule = w.Rules.ApprovalFor(Decisions.Loan, cents + (EconomySession.Current?.Budget.BorrowedLastYearCents ?? 0));
            return rule.By != Approver.Mayor || rule.ConsultationDays > 0 || rule.StateOpinion || rule.RegionOpinion;
        }

        static string Money(long cents) => DisplayUnits.Money(cents / 100.0);

        static string ChipText(WayOut way, in WayOutFacts f) => way switch
        {
            WayOut.Borrow => Money(WaysOut.LoanCents(f)),
            WayOut.AskState => Translations.T("Ask the state"),
            WayOut.StateFunding => Translations.T("Ask the state"),
            // TRANSLATORS: A text in the ways out hud. {0} is an amount of money
            WayOut.ProjectConcession => Translations.T("from {0} a month", Money(LowestFeeCents(f.CostCents))),
            // TRANSLATORS: A text in the ways out hud. Short text: keep the translation short too
            _ => Translations.T("Concession"),
        };

        /// <summary>What the city would pay a concessionaire each month for a project of this price, under the rules' terms.</summary>
        static long ProjectFeeCents(long costCents)
        {
            ConcessionTerms terms = UtilityRules.Current.Concessions;
            return UtilityConcessions.ProjectFee(costCents, terms.ProjectMarginBp, terms.ProjectTermYears);
        }

        /// <summary>The lowest monthly fee among the offers for the facility refused; the rules' own terms when it is not known.</summary>
        static long LowestFeeCents(long costCents)
        {
            List<ConcessionBid> offers = RefusedOffers();
            return offers is { Count: > 0 } ? ConcessionBids.Cheapest(offers, costCents).FeeCents(costCents) : ProjectFeeCents(costCents);
        }

        /// <summary>The concessionaires' offers for the facility this player last could not pay for, or null (M13 wave 2).</summary>
        static List<ConcessionBid> RefusedOffers()
        {
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (!s_RefusedFacility.HasValue || world == null || !world.IsCreated) return null;
            var refused = s_RefusedFacility.Value;
            return ConcessionContracts.Offers(world.EntityManager, refused.type, refused.position);
        }

        /// <summary>
        /// The concessionaires' offers in the buttons' place (M13 wave 2): pictures first, the monthly fee and the
        /// years on each; who bids, and what it comes to in all, on mouse-over. A click takes that offer.
        /// </summary>
        void ShowBids(List<ConcessionBid> offers)
        {
            if (!s_RefusedFacility.HasValue) return;
            var refused = s_RefusedFacility.Value;
            long built = UtilityCatalog.Facility(refused.type)?.CostCents ?? 0;
            m_Root.Clear();
            for (int i = 0; i < offers.Count; i++)
            {
                ConcessionBid bid = offers[i];
                Button chip = null;
                chip = new Button(() =>
                {
                    if (m_PendingBid != null) return; // sent already: the session has not answered yet
                    var command = new ConcedeFacilityCommand(refused.type, refused.position, refused.yaw, bid);
                    SentCommands.Send(command);
                    if (OpenSquare.Commands.Multiplayer.MultiplayerRuntime.InSession)
                    {
                        // The round trip takes a moment: show it is pending, and take no second click.
                        m_PendingBid = command;
                        m_PendingAt = Time.unscaledTimeAsDouble;
                        foreach (VisualElement other in m_Root.Children())
                        {
                            other.SetEnabled(false);
                            other.tooltip = Translations.T("Sent. Waiting for the session to confirm.");
                        }

                        chip.AddToClassList("os-on");
                        return;
                    }

                    Hide();
                    s_RefusedFacility = null;
                });
                chip.AddToClassList("os-ways-out-chip");
                chip.name = "ways-out.bid." + i; // for scripted runs
                chip.Add(new Icon(IconKind.Briefcase));
                // TRANSLATORS: A text in the ways out hud. {0} is an amount of money
                chip.Add(Ui.Raw(Translations.T("{0} a month", Money(bid.FeeCents(built)))));
                chip.Add(new Icon(IconKind.Calendar));
                // TRANSLATORS: A text in the ways out hud. {0} is the count
                chip.Add(Ui.Raw(Translations.N(bid.TermYears, "{0} year", "{0} years")));
                Tooltips.SetExtra(chip, () => VoteForecasts.Words(w => ConcessionRequests.Facility(w.PlayerPartyId, UtilityCatalog.Facility(refused.type)?.EnglishName, bid.TotalCents(built), bid.TermYears,
                    new MapPoint((int)refused.position.x, (int)refused.position.z), null)));
                chip.tooltip = BidTooltip(bid, built, UtilityCatalog.Facility(refused.type)?.Layer ?? default);
                m_Root.Add(chip);
            }

            m_ShownAt = Time.unscaledTimeAsDouble;
            Place();
        }

        static string BidTooltip(in ConcessionBid bid, long built, UtilityLayer layer) =>
            // TRANSLATORS: A text in the ways out hud. {0} is the count; {1} is the t; {2} is an amount of money; {3} is an amount of money
            Translations.N(bid.TermYears,
                "{1} builds and runs just this. The city pays it {2} a month for {0} year, {3} in all; then it is the city's. It can be bought back sooner.",
                "{1} builds and runs just this. The city pays it {2} a month for {0} years, {3} in all; then it is the city's. It can be bought back sooner.",
                OpenSquare.UI.Economy.ConcessionsView.BidderShown(bid.Bidder, layer), Money(bid.FeeCents(built)), Money(bid.TotalCents(built)));

        static string Tooltip(WayOut way, in WayOutFacts f)
        {
            switch (way)
            {
                case WayOut.Borrow:
                {
                    MunicipalBudget b = EconomySession.Current?.Budget;
                    long loan = WaysOut.LoanCents(f);
                    int years = LoanYears(b);
                    // TRANSLATORS: A text in the ways out hud. {0} is a number
                    string rate = b == null ? "-" : Translations.T("{0} %", DisplayUnits.Number(b.OfferedRateBp(b.DebtCents + loan) / 100.0, "0.##"));
                    // TRANSLATORS: A text in the ways out hud. {0} is the count; {1} is an amount of money; {2} is the rate
                    string tip = Translations.N(years, "Borrow {1} over {0} year at {2} a year", "Borrow {1} over {0} years at {2} a year", Money(loan), rate);
                    return LoanIsVoted(loan) ? tip + "\n" + Translations.T("It goes to the vote first.") : tip;
                }

                case WayOut.AskState:
                    return Translations.T("Ask the state to build this");
                case WayOut.StateFunding:
                    // TRANSLATORS: A text in the ways out hud. {0} is an amount of money; {1} is the t
                    return Translations.T("Ask the state to co-fund it: {0}, the city paying {1} of the whole. The state answers at its next review.",
                        // TRANSLATORS: A text in the ways out hud. {0} is a number
                        Money(WaysOut.FundingAskCents(f.CostCents)), Translations.T("{0} %", DisplayUnits.Number(WaysOut.FundingCityShareBp / 100.0, "0")));
                case WayOut.ProjectConcession:
                    return Translations.T("A concessionaire builds and runs just this, and the city pays it a monthly fee; then it is the city's. Concessionaires bid: pick an offer.");

                default:
                    return Translations.T("Hand this network to a concessionaire: it pays to build and run it, bills the customers and pays the town a rent.");
            }
        }

        static void Take(WayOut way, in WayOutFacts f, UtilityLayer? layer)
        {
            switch (way)
            {
                case WayOut.Borrow:
                {
                    long loan = WaysOut.LoanCents(f);
                    if (loan <= 0) return;
                    SentCommands.Send(new TakeLoanCommand(loan, LoanYears(EconomySession.Current?.Budget)));
                    if (LoanIsVoted(loan)) Toasts.Show(Translations.T("The loan goes to the vote first."));
                    break;
                }

                case WayOut.AskState:
                {
                    StateAsks.Draft draft = StateAsks.Current;
                    if (draft == null || StateAsks.Pending(StateAsks.RequestFor(draft))) return;
                    SentCommands.Send(draft.Ask(StateAsks.ShareBp));
                    break;
                }

                case WayOut.StateFunding:
                    if (string.IsNullOrEmpty(f.FundingTag) || f.CostCents <= 0) return;
                    SentCommands.Send(new LobbyForFundingCommand(f.FundingTag, WaysOut.FundingAskCents(f.CostCents), WaysOut.FundingCityShareBp));
                    Toasts.Show(Translations.T("Asked the state; it answers at its next review."));
                    break;
                case WayOut.Concession:
                    if (layer is UtilityLayer l) SentCommands.Send(new SetUtilityOperatorCommand(l, UtilityOperator.Concession));
                    break;
                case WayOut.ProjectConcession:
                    // Taken by picking one of the concessionaires' offers (ShowBids); none to pick without the facility refused.
                    break;
            }
        }
    }
}
