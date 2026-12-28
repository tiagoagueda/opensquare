using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// The politics of the running game, and the services it is built on.
    /// The simulation starts the <see cref="PoliticsWorld"/> on the first
    /// calendar day once a ruleset is in force.
    ///
    /// Other systems connect by replacing a service, for example
    /// <c>PoliticsSession.Services.Voters = new PeopleVoters(...)</c>, and ask
    /// for decisions with <see cref="Gate"/>.
    /// </summary>
    public static class PoliticsSession
    {
        public static PoliticsServices Services { get; private set; } = new PoliticsServices();

        /// <summary>Choices for the next game (the new-game screen may set them).</summary>
        public static PoliticsSetup Setup { get; set; } = new PoliticsSetup();

        static PoliticsWorld s_Home;

        /// <summary>The running politics, or null before the game's first day (and in games without a ruleset). While a neighbour's command applies: the neighbour's own (<see cref="Scoped"/>, issue #442).</summary>
        public static PoliticsWorld Current { get => Scoped ?? s_Home; private set => s_Home = value; }

        /// <summary>The governed municipality's politics, whatever <see cref="Scoped"/> says.</summary>
        public static PoliticsWorld Home => s_Home;

        /// <summary>A neighbour's own politics while one of its commands applies (<see cref="GovernanceSession.EnterMunicipality"/>), else null.</summary>
        public static PoliticsWorld Scoped { get; internal set; }

        public static event Action<PoliticsWorld> Started;

        /// <summary>Why the saved politics could not be read at <see cref="Start"/> (it started afresh), or null.</summary>
        public static string LoadError { get; private set; }

        /// <summary>What the reader said when the saved politics could not be read (<see cref="LoadError"/>), or null.</summary>
        public static string LoadErrorDetail { get; private set; }

        static bool s_LoadErrorTold;

        /// <summary>
        /// The notice that a save's politics could not be read and started
        /// afresh (issue #1095): a short title for the toast, and the reason
        /// for mouse-over. True once after a <see cref="Start"/> that met
        /// <see cref="LoadError"/>; false when the politics were read, or the
        /// player has been told already.
        /// </summary>
        public static bool TakeLoadNotice(out LocalText title, out LocalText reason)
        {
            title = reason = default;
            if (LoadError == null || s_LoadErrorTold) return false;
            s_LoadErrorTold = true;
            title = new LocalText("Politics started afresh");
            // TRANSLATORS: shown on mouse-over of the "Politics started afresh" notice after loading a save; {0} is the technical reason, which may be in English.
            reason = new LocalText("The saved politics could not be read ({0}). Parties, elections and proposals start again.", LoadErrorDetail ?? string.Empty);
            return true;
        }

        public static PoliticsWorld Start(IPoliticalRules rules, uint seed, long calendarMs)
        {
            LoadError = null;
            LoadErrorDetail = null;
            s_LoadErrorTold = false;
            PoliticsWorld loaded = null;
            if (PendingLoad != null)
            {
                // The bytes are a save's, perhaps another player's: read as hostile, and a failure is dropped
                // for good (never retried each tick) with politics starting afresh (#1071, F55).
                byte[] bytes = PendingLoad;
                PendingLoad = null;
                try
                {
                    using (var reader = new Saving.BoundedBinaryReader(new System.IO.MemoryStream(bytes)))
                    {
                        loaded = PoliticsWorld.Read(reader, rules, Services);
                    }
                }
                catch (Exception e) when (!(e is OutOfMemoryException))
                {
                    LoadError = $"The saved politics could not be read ({e.Message}); politics starts afresh.";
                    LoadErrorDetail = e.Message;
                }
            }

            Current = loaded ?? new PoliticsWorld(rules, Services, seed, calendarMs, Setup);

            Started?.Invoke(Current);
            return Current;
        }

        /// <summary>
        /// Asks politics to decide something. Returns true when the caller may
        /// carry it out now (no politics running, or the mayor's own decision);
        /// otherwise <paramref name="proposal"/> is on its way and the
        /// requester learns the outcome through <see cref="PoliticsWorld.Enacted"/>
        /// and <see cref="PoliticsWorld.Settled"/> (or by reading the proposal).
        /// </summary>
        public static bool Gate(ProposalRequest request, out Proposal proposal)
        {
            proposal = null;
            if (Current == null)
            {
                return true;
            }

            proposal = Current.Submit(request);
            // Turned away unheard (no number): the proposal carries the day the same may be put again, for StandsProposed.
            if (proposal.Id < 0) proposal.StageEndsDay = Current.RetryDay(request);
            return proposal.Stage == ProposalStage.Enacted;
        }

        /// <summary>
        /// What a command that <see cref="Gate"/> did not let act tells whoever gave it: true while the proposal is
        /// open (it is carried out once enacted); false when it was turned down, with <paramref name="why"/>,
        /// translated, and how long it waits. Every command asks here before saying "proposed" (issue #1789).
        /// </summary>
        public static bool StandsProposed(Proposal answer, out string why)
        {
            why = null;
            if (answer == null || answer.IsOpen) return true;
            long days = answer.Id < 0 ? answer.StageEndsDay - answer.SettledDay : 0;
            // TRANSLATORS: Why an order was not carried out: the assembly, a referendum or a court turned it down
            why = days > 0 ? WaitWords(days) : Translations.T("It was turned down.");
            return false;
        }

        /// <summary>That something turned down not long ago may be put again in <paramref name="days"/> days, translated.</summary>
        public static string WaitWords(long days) =>
            // TRANSLATORS: The same was turned down by the assembly, a referendum or a court not long ago. {0} is a number of days
            Translations.N(days, "Turned down not long ago: it can be put forward again in {0} day.", "Turned down not long ago: it can be put forward again in {0} days.");

        /// <summary>
        /// Whether a proposal of the same side with just this payload is open: asking again only returns it, so
        /// whatever asking costs besides (a neighbour's goodwill) is not paid again.
        /// </summary>
        public static bool AlreadyAsked(ProposalRequest request)
        {
            if (Current == null || !(request.Payload is IProposalPayload asked)) return false;
            int Side(int party) => party < 0 ? Current.MayorPartyId : party;
            byte[] bytes = null;
            foreach (Proposal p in Current.Proposals)
            {
                if (!p.IsOpen || p.Kind != request.Kind || Side(p.SponsorParty) != Side(request.SponsorParty)) continue;
                if (p.Payload is IProposalPayload open && open.PayloadId == asked.PayloadId
                    && (bytes ??= Bytes(asked)).AsSpan().SequenceEqual(Bytes(open))) return true;
            }

            return false;
        }

        static byte[] Bytes(IProposalPayload payload)
        {
            using var bytes = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) payload.WritePayload(w);
            return bytes.ToArray();
        }

        /// <summary>Politics would turn <paramref name="request"/> away unheard, because the same was turned down not long ago (issue #1789).</summary>
        public static bool Waits(ProposalRequest request) => Current != null && Current.RetryDay(request) > 0;

        /// <summary>Who a player action is proposed by: the player's party, or the mayor's office when nothing runs.</summary>
        public static int PlayerSponsor => Current?.PlayerPartyId ?? -1;

        /// <summary>Makes a world the running one (tests).</summary>
        internal static void Use(PoliticsWorld world) => Current = world;

        /// <summary>
        /// Politics read from a saved game (the bytes of <see cref="PoliticsWorld.Write"/>),
        /// waiting for the start of the game's first tick to be rebuilt under its ruleset; null for a new game.
        /// </summary>
        public static byte[] PendingLoad { get; set; }

        /// <summary>
        /// Set by the politics system: starts the politics waiting in <see cref="PendingLoad"/> now, if the ruleset is
        /// in force; the argument is the calendar's time. Called through <see cref="StartBeforeCommands"/>.
        /// </summary>
        public static Action<long> StartPending { get; set; }

        /// <summary>
        /// At the start of a tick: politics loaded with the game are running before its commands and before any system
        /// that reads them. A month closed on that tick then pays the state's transfers as the game it was saved from
        /// does (issue #1794), and no order passes without the vote it needs.
        /// </summary>
        public static void StartBeforeCommands(long calendarMs)
        {
            if (PendingLoad != null) StartPending?.Invoke(calendarMs);
        }

        /// <summary>Forgets the running game's politics but keeps the plugged-in services (the world is being thrown away).</summary>
        public static void EndGame()
        {
            Current = null;
            PendingLoad = null;
        }

        public static void Reset()
        {
            Current = null;
            LoadError = null;
            LoadErrorDetail = null;
            s_LoadErrorTold = false;
            PendingLoad = null;
            Services = new PoliticsServices();
            Setup = new PoliticsSetup();
        }

#if UNITY_5_3_OR_NEWER
        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Reset();
            Started = null;
            StartPending = null;
        }
#endif
    }
}
