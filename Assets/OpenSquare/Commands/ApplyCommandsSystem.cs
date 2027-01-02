using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Drains <see cref="CommandQueue"/> at the start of each tick and applies the
    /// commands in the order they were enqueued. A command whose issuer's office
    /// does not allow it (<see cref="CommandPermissions"/>,
    /// <see cref="GovernanceSession"/>) is refused and posted to the timeline.
    /// </summary>
    [UpdateInGroup(typeof(SimTickBeginGroup))]
    public partial class ApplyCommandsSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            // A loaded game's politics, then its government, run from the start of its first tick, commands or none:
            // else that tick's month or quarter closes without the state's budget (issue #1794) or the coalition's
            // departments (issue #1790), unlike in the game it was saved from.
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            PoliticsSession.StartBeforeCommands(clock.CalendarMs);
            GovernanceSession.StartBeforeCommands(clock.CalendarMs, inSession: false);
            if (CommandQueue.PendingCount == 0)
            {
                return;
            }

            // Commands change structure (create roads, destroy buildings), so make
            // sure no job is still reading or writing component data.
            CompleteDependency();
            EntityManager.CompleteAllTrackedJobs();

            ulong tick = clock.Tick;

            // In a multiplayer game a government runs before the first command is checked (#1069 F58):
            // not after this tick's commands, nor never while a shared pause runs only this system.
            GovernanceSession.StartBeforeCommands(clock.CalendarMs, Multiplayer.MultiplayerRuntime.InSession);
            while (CommandQueue.TryDequeue(out ISimCommand command, out int issuer))
            {
                // A player who dropped out of a live game acts no more until they return (issue #376):
                // what they still had in flight when the drop was applied is refused, not applied.
                GovernanceState own = GovernanceSession.GovernmentOf(issuer);   // their municipality's (issue #442); Current in single player
                if (own != null && own.IsDropped(issuer))
                {
                    continue;
                }

                if (command is IIssuedCommand issued && issuer != GovernanceActors.Rules)
                {
                    // Rules-issued copies (approved by politics) keep the player who asked.
                    issued.Issuer = issuer;
                }

                // Out of its own bounds (issue #500: a peer's bytes run no constructor), or a cheat,
                // demo or scenario command from a player who may not give it (issue #501): refused.
                string outOfBounds = CommandLimits.Problem(command);
                if (outOfBounds != null || !CommandPermissions.MayChangeRules(command, issuer))
                {
                    if (outOfBounds != null)
                    {
                        UnityEngine.Debug.LogWarning($"OpenSquare: {command.GetType().Name} of player {issuer} refused at tick {tick}: {outOfBounds}.");
                    }
                    else if (issuer == GovernanceSession.LocalPlayer)
                    {
                        NotificationFeed.Post(clock.CalendarMs, NotificationArea.Politics, Importance.Info, Translations.T("Not your office's to do"),
                            Translations.T("Cheats, demos and the scenario's own events need the cheat turned on, or the host."), null, "politics");
                        SentCommands.Tell(Translations.T("Cheats, demos and the scenario's own events need the cheat turned on, or the host."));
                    }

                    Applied?.Invoke(command, issuer, false);
                    continue;
                }

                // A console tool that changes the game marks it, for good (issue #894): achievements stop counting.
                if (CommandPermissions.UsesConsoleTool(command, issuer) && OpenSquare.Core.Setup.GameSetup.Current != null)
                {
                    OpenSquare.Core.Setup.GameSetup.Current.UsedConsoleTools = true;
                }

                // Checked where the command acts: a territorial office (a parish president) only in its district (issue #327).
                string permission = null;
                string refusal = null;
                System.Collections.Generic.IReadOnlyList<int> places = null;
                // What a company owns is its offices' to run (issue #1410): the owners of what the command touches.
                System.Collections.Generic.IReadOnlyList<string> owners = null;
                if (GovernanceSession.ChecksPerMunicipality && issuer != GovernanceActors.Rules)
                {
                    // Neighbours with governments of their own (issue #442), or players seated above the town in the region's (issue #1409):
                    // checked against the government of the municipality acted on;
                    // a command done for a neighbour (the game's, never a player's) is checked as the command it carries, there.
                    var wrapped = command as InMunicipalityCommand;
                    if (wrapped != null && GovernanceActors.IsHuman(issuer))
                    {
                        Applied?.Invoke(command, issuer, false);
                        continue;
                    }

                    ISimCommand inner = wrapped?.Inner ?? command;
                    var needs = new System.Collections.Generic.List<string>(CommandPermissions.AllFor(inner, EntityManager));
                    OrganisationDefinition theirs = null;
                    owners = CommandPermissions.OwnersOf(inner, EntityManager);
                    MunicipalRefusal why = needs.Count == 0
                        ? MunicipalRefusal.None
                        : MunicipalChecks.Check(issuer, needs, CommandPermissions.MunicipalPlacesOf(inner, EntityManager), owners,
                            out permission, out theirs, wrapped != null ? wrapped.Municipality : (byte)0, NeighbourCommands.WorksInNeighbour(inner));
                    if (why != MunicipalRefusal.None)
                    {
                        refusal = MunicipalChecks.Explain(why, permission, theirs);
                    }
                }
                else
                foreach (string needed in CommandPermissions.AllFor(command, EntityManager))
                {
                    // No government running in a multiplayer game: a player's governed command is refused, the same
                    // on every machine, rather than allowed to everyone (#1069 F58).
                    if (!CommandPermissions.MayActUngoverned(issuer))
                    {
                        permission = needed;
                        refusal = GovernanceText.Missing(needed);
                        break;
                    }

                    places ??= GovernanceSession.Current == null || issuer == GovernanceActors.Rules
                        ? new[] { GovernedPlace.CityWide }
                        : CommandPermissions.PlacesOf(command, EntityManager);
                    owners ??= issuer == GovernanceActors.Rules ? System.Array.Empty<string>() : CommandPermissions.OwnersOf(command, EntityManager) ?? System.Array.Empty<string>();
                    foreach (int place in places)
                    {
                        if (!GovernanceSession.AllowsOn(issuer, needed, place, owners, out OrganisationDefinition theirs))
                        {
                            permission = needed;
                            if (theirs != null) refusal = GovernanceText.OwnedBy(theirs, needed);
                            break;
                        }
                    }

                    if (permission != null)
                    {
                        break;
                    }
                }

                if (permission != null)
                {
                    // Works in a company's tunnel (issue #1414): whose it is, not which office may.
                    if (permission == Permissions.CompanyTunnels) refusal = TunnelOwner.Whose(owners) ?? refusal;
                    if (issuer == GovernanceSession.LocalPlayer)
                    {
                        // Allowed somewhere, not here: a territorial office acting outside its district.
                        string why = refusal ?? (GovernanceSession.GovernmentOf(issuer)?.HasThroughOrganisation(issuer, permission) == true
                            && !GovernanceSession.AllowsAt(issuer, permission, GovernedPlace.CityWide)
                            ? GovernanceText.OutsideOrganisation(permission)   // a company's office, off what the company owns (#1410)
                            : GovernanceSession.Allows(issuer, permission)
                            ? GovernanceText.OutsideTerritory(permission)
                            : GovernanceText.Missing(permission));
                        NotificationFeed.Post(clock.CalendarMs, NotificationArea.Politics, Importance.Info,
                            Translations.T("Not your office's to do"), why, null, "politics");
                        SentCommands.Tell(why);   // by the pointer too (issue #632)
                    }

                    Applied?.Invoke(command, issuer, false);
                    continue;
                }

                // A command that throws is logged and passed over, so the rest of the tick's commands still apply (issue #500).
                // Every machine applies the same command to the same state, so all of them stop at the same point.
                Core.Forestry.ForestStands felled = Simulation.Zoning.WoodlandWorks.BeginCommand(issuer, clock); // the wood it fells, for its undo (#1823)
                try
                {
                    // A neighbour's player's command is paid from its budget and put to its assembly (issue #442); nothing changes in single player.
                    using (GovernanceSession.EnterMunicipality(GovernanceSession.MunicipalityOf(issuer)))
                    {
                        command.Apply(EntityManager, tick);
                    }
                }
                catch (System.Exception e)
                {
                    UnityEngine.Debug.LogError($"OpenSquare: {command.GetType().Name} of player {issuer} failed at tick {tick}; the tick goes on without it.");
                    UnityEngine.Debug.LogException(e);
                    Applied?.Invoke(command, issuer, false);
                    continue;
                }
                finally
                {
                    Simulation.Zoning.WoodlandWorks.EndCommand(felled);
                }

                try
                {
                    UndoLedger.Note(EntityManager, command, issuer);   // what its issuer may undo, on every machine (issue #1070)
                }
                catch (System.Exception e)
                {
                    UnityEngine.Debug.LogException(e);
                }

                CommandQueue.Record(tick, command, issuer);
                Applied?.Invoke(command, issuer, true);
            }
        }

        /// <summary>
        /// After each command: the command applied (in a multiplayer game, the
        /// copy decoded from the turn), its issuer, and true when it applied,
        /// false when its issuer's office refused it. For the UI to read results
        /// (<see cref="SentCommands"/>, issue #544); main thread, never changes
        /// the simulation.
        /// </summary>
        public static event System.Action<ISimCommand, int, bool> Applied;
    }
}
