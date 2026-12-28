using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>What the challenge commands share (issue #651).</summary>
    public static class ChallengeCommandUtil
    {
        /// <summary>The budget line a met challenge pays on.</summary>
        public const string LinePrefix = "grant:challenge_";

        public static int Month(EntityManager em) => (int)GameCalendar.MonthNumber(RulesCommandUtil.CalendarMs(em));

        public static string ValidateId(string id) =>
            id == null ? "Id is missing"
            : id.Length == 0 || id.Length > ChallengeRule.MaxIdLength ? $"Id is not 1 to {ChallengeRule.MaxIdLength} characters"
            : null;

        /// <summary>The challenge's words for a notice: its English name translated, else its id.</summary>
        public static string Words(string name, string id) => string.IsNullOrEmpty(name) ? id : Translations.TP(PackageOf(id), name);

        /// <summary>The package of a plugin's "package/plugin:goal" (issue #811), whose own translations its words take; empty for the ruleset's.</summary>
        public static string PackageOf(string id)
        {
            int slash = id == null ? -1 : id.IndexOf('/');
            return slash > 0 ? id.Substring(0, slash) : string.Empty;
        }
    }

    /// <summary>
    /// The state offers the city a challenge (issue #651). Queued by the rules
    /// (<c>ChallengeSystem</c>) from the ruleset's <c>challenges</c> list, with
    /// what the offer says, so a replay makes the same offer. Does nothing
    /// when the challenge may not be offered or two offers are open.
    /// </summary>
    public sealed class OfferChallengeCommand : ISimCommand, IValidatedCommand
    {
        public readonly string Id;

        /// <summary>The English words, for the notice.</summary>
        public readonly string Name;

        public readonly long RewardCents;
        public readonly int DeadlineMonths;
        public readonly int CooldownYears;

        public OfferChallengeCommand(string id, string name, long rewardCents, int deadlineMonths, int cooldownYears)
        {
            Id = id;
            Name = name;
            RewardCents = rewardCents;
            DeadlineMonths = deadlineMonths;
            CooldownYears = cooldownYears;
        }

        public string Validate() => CommandLimits.First(
            ChallengeCommandUtil.ValidateId(Id),
            Name != null && Name.Length > 200 ? "Name is longer than 200 characters" : null,
            CommandLimits.Range("RewardCents", RewardCents, 0L, 1_000_000_000_000L),
            CommandLimits.Range("DeadlineMonths", (long)DeadlineMonths, 1L, 600L),
            CommandLimits.Range("CooldownYears", (long)CooldownYears, 0L, 100L));

        public void Apply(EntityManager em, ulong tick)
        {
            if (Validate() != null) return;
            if (!ChallengeBookState.Of(em).Offer(Id, ChallengeCommandUtil.Month(em), RewardCents, DeadlineMonths, CooldownYears)) return;
            NotificationFeed.Post(RulesCommandUtil.CalendarMs(em), NotificationArea.Finance, Importance.Notable,
                Translations.T("The state offers a challenge"),
                // TRANSLATORS: A text in the offer challenge command. {0} is the words; {1} is an amount of money
                Translations.T("{0}. Reward {1}. Accept it on the goal card or in the budget's grants.",
                    ChallengeCommandUtil.Words(Name, Id), MunicipalBudget.Money(RewardCents)), source: "challenges");
        }
    }

    /// <summary>
    /// Settles a challenge (issue #651): met (its reward is paid in full on
    /// <c>grant:challenge_&lt;id&gt;</c>), missed at its deadline (it costs
    /// nothing), or lapsed (an offer not answered in time, or one the ruleset
    /// no longer has). Queued by the rules, like <see cref="OfferChallengeCommand"/>.
    /// </summary>
    public sealed class ChallengeResultCommand : ISimCommand, IValidatedCommand
    {
        public readonly string Id;
        public readonly string Name;

        /// <summary><see cref="ChallengeState.Met"/>, <see cref="ChallengeState.Missed"/> or <see cref="ChallengeState.Lapsed"/>.</summary>
        public readonly ChallengeState Outcome;

        public ChallengeResultCommand(string id, string name, ChallengeState outcome)
        {
            Id = id;
            Name = name;
            Outcome = outcome;
        }

        public string Validate() => CommandLimits.First(
            ChallengeCommandUtil.ValidateId(Id),
            Name != null && Name.Length > 200 ? "Name is longer than 200 characters" : null,
            Outcome == ChallengeState.Met || Outcome == ChallengeState.Missed || Outcome == ChallengeState.Lapsed ? null : $"Outcome {Outcome} is not a settlement");

        public void Apply(EntityManager em, ulong tick)
        {
            if (Validate() != null) return;
            ChallengeEntry settled = ChallengeBookState.Of(em).Close(Id, Outcome, ChallengeCommandUtil.Month(em));
            if (settled == null) return;
            long now = RulesCommandUtil.CalendarMs(em);
            string words = ChallengeCommandUtil.Words(Name, Id);
            if (Outcome == ChallengeState.Met)
            {
                // Paid with unlimited money too, and ignored there, as everything else is.
                EconomySession.Current?.Budget.Receive(ChallengeCommandUtil.LinePrefix + Id, settled.RewardCents);
                NotificationFeed.Post(now, NotificationArea.Finance, Importance.Notable,
                    // TRANSLATORS: A text in the challenge result command. {0} is an amount of money
                    Translations.T("Challenge met: {0}", MunicipalBudget.Money(settled.RewardCents)), words, source: "challenges");
            }
            else if (Outcome == ChallengeState.Missed)
            {
                NotificationFeed.Post(now, NotificationArea.Finance, Importance.Info,
                    // TRANSLATORS: A text in the challenge result command. Short text: keep the translation short too
                    Translations.T("Challenge missed"),
                    // A recovery goal (issue #769) is about one calamity: it does not come again.
                    settled.CooldownYears >= RecoveryGoalRules.CooldownYears
                        // TRANSLATORS: A text in the challenge result command. {0} is what the goal asked
                        ? Translations.T("{0}. It costs nothing.", words)
                        // TRANSLATORS: A text in the challenge result command. {0} is the words
                        : Translations.T("{0}. It costs nothing; the state may offer it again in a few years.", words), source: "challenges");
            }
        }
    }

    /// <summary>
    /// The city takes up an offered challenge (issue #651): its deadline runs
    /// from now. Needs the finance office (<c>finance.grants</c>), like a grant
    /// application. Refused, with the reason on the timeline, when there is no
    /// such offer or three challenges are under way.
    /// </summary>
    public sealed class AcceptChallengeCommand : ISimCommand, IValidatedCommand, IIssuedCommand
    {
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly string Id;

        /// <summary>Why it was refused, translated, or null.</summary>
        [Net.NotSent] public string Error { get; private set; }

        public AcceptChallengeCommand(string id)
        {
            Id = id;
        }

        public string Validate() => ChallengeCommandUtil.ValidateId(Id);

        public void Apply(EntityManager em, ulong tick)
        {
            string why = Validate() != null ? "There is no such offer." : ChallengeBookState.Of(em).Accept(Id, ChallengeCommandUtil.Month(em));
            if (why == null) return;
            Error = Translations.T(why);
            if (Issuer != GovernanceSession.LocalPlayer) return; // whoever gave the order hears it, nobody else (issue #1796)
            // TRANSLATORS: A text in the accept challenge command. Short text: keep the translation short too
            NotificationFeed.Post(RulesCommandUtil.CalendarMs(em), NotificationArea.Finance, Importance.Warning, Translations.T("Not done"), Error, null, "finance");
        }
    }

    /// <summary>The city turns an offered challenge down (issue #651); the state may offer it again after its cooldown. Needs <c>finance.grants</c>.</summary>
    public sealed class DeclineChallengeCommand : ISimCommand, IValidatedCommand, IIssuedCommand
    {
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly string Id;

        [Net.NotSent] public string Error { get; private set; }

        public DeclineChallengeCommand(string id)
        {
            Id = id;
        }

        public string Validate() => ChallengeCommandUtil.ValidateId(Id);

        public void Apply(EntityManager em, ulong tick)
        {
            if (Validate() == null && ChallengeBookState.Of(em).Close(Id, ChallengeState.Declined, ChallengeCommandUtil.Month(em)) != null) return;
            Error = Translations.T("There is no such offer.");
            if (Issuer != GovernanceSession.LocalPlayer) return;
            // TRANSLATORS: A text in the decline challenge command. Short text: keep the translation short too
            NotificationFeed.Post(RulesCommandUtil.CalendarMs(em), NotificationArea.Finance, Importance.Warning, Translations.T("Not done"), Error, null, "finance");
        }
    }
}
