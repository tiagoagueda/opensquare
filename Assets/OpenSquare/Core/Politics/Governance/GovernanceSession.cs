using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// The government of the running game: who holds which office and so
    /// who may do what. The rules layer starts it with the ruleset's
    /// hierarchy; the command layer asks <see cref="Allows"/> before it
    /// applies each command, and the HUD asks <see cref="LocalMay"/> to
    /// grey out tools that are not the local player's to use.
    /// </summary>
    public static partial class GovernanceSession
    {
        /// <summary>The running government, or null (no ruleset yet: everything is allowed).</summary>
        public static GovernanceState Current { get; private set; }

        /// <summary>The player on this machine.</summary>
        public static int LocalPlayer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>
        /// What happens to offices nobody holds in the next game: the
        /// appointer runs them (single player, the default) or the AI does
        /// (co-op; the lobby sets it).
        /// </summary>
        public static VacancyPolicy NextVacancies { get; set; } = VacancyPolicy.AppointerActs;

        /// <summary>
        /// God mode for the next new government (issue #1413): null outside
        /// god mode, else the person who takes the state's head office (or
        /// <see cref="GovernanceActors.Ai"/>). Applied by <see cref="Start"/>
        /// before <see cref="Started"/>, so the lobby can seat people in the
        /// god-mode offices (the ministers) and the head of government's
        /// election does not end their terms. A loaded government keeps its own.
        /// </summary>
        public static int? NextGodMode { get; set; }

        /// <summary>Saved state waiting for the game's first tick, or null.</summary>
        public static byte[] PendingLoad { get; set; }

        /// <summary>
        /// A new game from a scenario's town (issue #2105): the government waiting in <see cref="PendingLoad"/> is
        /// the author's, so god mode in it follows the new game (<paramref name="godMode"/>, as
        /// <see cref="NextGodMode"/>), and <paramref name="mayor"/>, when given, takes the town's head office. The
        /// waiting bytes are rewritten: a save made before the first tick, and so a player who joins, gets the same.
        /// </summary>
        public static void PrepareStartingCity(GovernanceDefinition definition, int? godMode, int? mayor)
        {
            if (PendingLoad == null || definition == null)
            {
                return;
            }

            using var source = new MemoryStream(PendingLoad);
            using var reader = new Saving.BoundedBinaryReader(source);
            GovernanceState state = GovernanceState.Read(reader, definition);
            long rest = source.Position;   // the neighbours' and the region's governments stay as they are

            state.ClearGodMode();
            if (godMode is int god)
            {
                state.SetGodMode(god);
            }

            if (mayor is int player && definition.HeadOffice != null)
            {
                state.SyncElection(player, true);
            }

            using var target = new MemoryStream();
            using (var writer = new BinaryWriter(target, System.Text.Encoding.UTF8, true))
            {
                state.Write(writer);
            }

            target.Write(PendingLoad, (int)rest, PendingLoad.Length - (int)rest);
            PendingLoad = target.ToArray();
        }

        public static event Action<GovernanceState> Started;

        /// <summary>
        /// Set by the government system: starts the government now (a loaded
        /// one from <see cref="PendingLoad"/>) if the ruleset is in force, the
        /// argument the calendar's time. The command layer calls it through
        /// <see cref="StartBeforeCommands"/> so no command is checked against
        /// a government that is not running yet (#1069 F58).
        /// </summary>
        public static Action<long> StartPending { get; set; }

        /// <summary>
        /// Before commands are checked (#1069 F58): a loaded government waiting
        /// for the first tick, or none at all in a multiplayer game
        /// (<paramref name="inSession"/>), is started now, the same on every
        /// machine, rather than after the commands of a tick (or never, while a
        /// shared pause runs only the commands).
        /// </summary>
        public static void StartBeforeCommands(long calendarMs, bool inSession)
        {
            if (PendingLoad != null || (Current == null && inSession))
            {
                StartPending?.Invoke(calendarMs);
            }
        }

        /// <summary>Starts the government (a saved one when <see cref="PendingLoad"/> holds one); a new one's clock starts at <paramref name="nowMs"/>.</summary>
        public static GovernanceState Start(GovernanceDefinition definition, VacancyPolicy vacancies, long nowMs = 0)
        {
            ClearNeighbours();
            if (PendingLoad != null)
            {
                using (var reader = new Saving.BoundedBinaryReader(new MemoryStream(PendingLoad)))
                {
                    Current = GovernanceState.Read(reader, definition);
                    // Layout 5 (issue #442): the neighbours' own governments follow the governed municipality's.
                    ReadMunicipalities(reader, definition);
                    // Layout 7 (issue #1409): the region's own government, after the neighbours'.
                    ReadRegion(reader, definition);
                }

                if (NextRulesetsOverLoad)
                {
                    ApplyNextRulesets();   // a scenario's starting city (issue #1414): made without them
                }

                PendingLoad = null;
            }
            else
            {
                Current = new GovernanceState(definition, vacancies) { NowMs = nowMs };
                if (NextGodMode is int god)
                {
                    Current.SetGodMode(god);
                }

                ApplyNextRulesets();   // whose institutions the neighbours have (issue #1414), before the lobby seats anyone in them
                StartRegion(definition);   // one region over the game's towns (issue #1409), before the lobby seats anyone in it
            }

            NextGodMode = null;
            NextNeighbourRulesets = null;
            NextRulesetsOverLoad = false;

            Started?.Invoke(Current);
            return Current;
        }

        /// <summary>True when <paramref name="actor"/> may act on <paramref name="permission"/> in their own municipality's government (<see cref="GovernmentOf"/>; always, with no government running).</summary>
        public static bool Allows(int actor, string permission)
        {
            if (IsAboveTown(actor))
            {
                return Region.Allows(actor, permission);   // a player seated above the town: the region's own permissions (issue #1409)
            }

            GovernanceState g = GovernmentOf(actor);
            return g == null || g.Allows(actor, permission);
        }

        /// <summary>True when <paramref name="actor"/> may act on <paramref name="permission"/> at <paramref name="place"/>: a district's number or a <see cref="GovernedPlace"/> value, in their own municipality's government (always, with no government running).</summary>
        public static bool AllowsAt(int actor, string permission, int place)
        {
            if (IsAboveTown(actor))
            {
                return Region.Allows(actor, permission);
            }

            GovernanceState g = GovernmentOf(actor);
            return g == null || g.AllowsAt(actor, permission, place);
        }

        /// <summary>
        /// As <see cref="AllowsAt"/>, on things of <paramref name="owners"/> (owner keys, issue #1410,
        /// <see cref="GovernanceState.AllowsOn(int, string, int, IReadOnlyList{string}, out OrganisationDefinition)"/>):
        /// a company's offices act on what it owns, and while a person plays them nobody else does.
        /// </summary>
        public static bool AllowsOn(int actor, string permission, int place, IReadOnlyList<string> owners, out OrganisationDefinition theirs)
        {
            theirs = null;
            if (IsAboveTown(actor))
            {
                return Region.Allows(actor, permission);
            }

            GovernanceState g = GovernmentOf(actor);
            return g == null || g.AllowsOn(actor, permission, place, owners, out theirs);
        }

        /// <summary>True when the local player may act on <paramref name="permission"/> somewhere (a territorial office: in its territory).</summary>
        public static bool LocalMay(string permission) => Allows(LocalPlayer, permission);

        public static void EndGame()
        {
            ClearNeighbours();
            Current = null;
            PendingLoad = null;
            NextGodMode = null;
            NextNeighbourRulesets = null;
            NextRulesetsOverLoad = false;
            HomeInstitutions = null;
            LocalPlayer = GovernanceActors.LocalPlayer;
        }
    }
}
