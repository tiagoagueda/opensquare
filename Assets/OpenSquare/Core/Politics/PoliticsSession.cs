using System;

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
            return proposal.Stage == ProposalStage.Enacted;
        }

        /// <summary>Politics would turn <paramref name="request"/> away unheard, because the same was turned down not long ago (issue #1789).</summary>
        public static bool Waits(ProposalRequest request) => Current != null && Current.RetryDay(request) > 0;

        /// <summary>Who a player action is proposed by: the player's party, or the mayor's office when nothing runs.</summary>
        public static int PlayerSponsor => Current?.PlayerPartyId ?? -1;

        /// <summary>Makes a world the running one (tests).</summary>
        internal static void Use(PoliticsWorld world) => Current = world;

        /// <summary>
        /// Politics read from a saved game (the bytes of <see cref="PoliticsWorld.Write"/>),
        /// waiting for the game's first tick to be rebuilt under its ruleset; null for a new game.
        /// </summary>
        public static byte[] PendingLoad { get; set; }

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
        }
#endif
    }
}
