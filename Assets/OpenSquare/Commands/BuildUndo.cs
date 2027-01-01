using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Undo;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.Commands
{
    /// <summary>
    /// This machine's player's undo (issue #484): Ctrl+Z and the dock's undo
    /// button. It follows the commands that apply (<see cref="ApplyCommandsSystem.Applied"/>)
    /// and, for each build of this player's that can be reversed cleanly (a
    /// road, a street grid, zoning, props, a public service building), keeps
    /// the <see cref="UndoBuildCommand"/> that takes it back, newest on top,
    /// for a minute of real time (<see cref="UndoHistory{T}.WindowSeconds"/>);
    /// the minute runs on while the game is paused. After it the build is
    /// permanent and drops off (<see cref="Changed"/>). The minute is checked
    /// here, on the player's own machine, before the command is sent:
    /// <see cref="Undo"/> sends it as an ordinary command, so in a
    /// multiplayer game every machine undoes it; each player has their own
    /// stack and undoes only what they built. An undo that is refused stays the
    /// next one, for the time it has left, and is tried again by the next
    /// press (#2006): the entry goes only as the command comes back
    /// (<see cref="IUndoCommand.Answer"/>), and what was pressed for meanwhile
    /// is sent only once it was undone. Not saved: a load or a new game
    /// empties it. Main thread only; never changes the simulation itself.
    /// </summary>
    public static class BuildUndo
    {
        static UndoHistory<ISimCommand> s_History = new UndoHistory<ISimCommand>();
        static bool s_Hooked;

        /// <summary>How long a session may take to bring a sent undo back before it counts as lost, real seconds; it can then be sent again.</summary>
        const double LostAfter = 10.0;

        /// <summary>When the undo under way was sent (<see cref="Now"/>).</summary>
        static double s_SentAt;

        /// <summary>
        /// The undo entries kept in files of their own, after the builds of
        /// <see cref="EntryFor"/>: each gives the entry for a command of its
        /// own, or null. Register one here.
        /// </summary>
        static readonly System.Func<ISimCommand, long, ulong, double, UndoEntry<ISimCommand>>[] s_Makers =
        {
            NetworkEditUndo.EntryFor, // network piece edits from their cards (#435)
            CanalLockUndo.EntryFor, // canal locks placed by hand (#842)
            BlueprintUndo.EntryFor, // a copy or blueprint put down, as one (#688)
            StationPresetUndo.EntryFor, // a station preset put down, as one (#1381)
            ClearPlatformsUndo.EntryFor, // drawn platforms an area bulldoze took with their track (#1580)
            TunnelJunctionUndo.EntryFor, // roundabouts below ground and crossovers between bores (#1679)
            UndoTunnelPlatformsCommand.EntryFor, // stops and rescue platforms dug at tunnels (#1679)
            AreaReplaceUndo.EntryFor, // props, trees and woodland swapped over an area (#692)
            DrivingSideUndo.EntryFor, // a dab of the driving-side brush (#1729)
            MoveUndo.EntryFor, // a placed building or prop moved (#1688)
        };
        static readonly System.Diagnostics.Stopwatch s_Clock = System.Diagnostics.Stopwatch.StartNew();

        /// <summary>Raised when a build is added, undone or drops off past its minute, for the undo button.</summary>
        public static event System.Action Changed;

        /// <summary>Follows the commands that apply. The game does this as it starts; a test calls it.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Listen()
        {
            if (s_Hooked)
            {
                return;
            }

            ApplyCommandsSystem.Applied += OnApplied;
            CommandQueue.Cleared += Clear;
            s_Hooked = true;
        }

        /// <summary>Real seconds on this machine: a steady clock that runs on while the game is paused.</summary>
        public static double Now => s_Clock.Elapsed.TotalSeconds;

        /// <summary>The newest build that can be undone now, or null: not one whose undo was asked for and is not back yet.</summary>
        public static UndoEntry<ISimCommand> Next => s_History.Peek(Now);

        public static bool CanUndo => Next != null;

        /// <summary>
        /// Drops the builds past their minute and raises <see cref="Changed"/> when any went, and sends the undo asked for
        /// next once the one before it is done. The HUD calls it each frame, never within a simulation tick.
        /// </summary>
        public static void Tick()
        {
            // Sent and never back (a dropped player's, a lost turn's): it can be asked for again. Alone it waits in the queue while the game is paused.
            bool lost = s_History.UnderWay != null && Now - s_SentAt > LostAfter && CommandQueue.PendingCount == 0;
            if (lost) s_History.Answer(s_History.UnderWay, UndoAnswer.Refused);
            SendNext();
            if (s_History.Expire(Now) > 0 || lost)
            {
                Changed?.Invoke();
            }
        }

        static void SendNext()
        {
            UndoEntry<ISimCommand> entry = s_History.Start();
            if (entry == null) return;
            s_SentAt = Now;
            SentCommands.Send(entry.Inverse);
        }

        /// <summary>
        /// What the undo button says (translated): what it would undo, what
        /// comes back and the time left, "Undo the road: 12,000 back (Ctrl+Z, 0:42)";
        /// or that there is nothing.
        /// </summary>
        public static string Tooltip()
        {
            UndoEntry<ISimCommand> next = Next;
            if (next == null)
            {
                return Translations.T("Nothing to undo");
            }

            int left = next.SecondsLeft(Now);
            string time = $"{left / 60}:{left % 60:00}";
            return next.CostCents > 0
                // TRANSLATORS: A text in the build undo. {0} is the describe; {1} is an amount of money; {2} is the time
                ? Translations.T("Undo {0}: {1} back (Ctrl+Z, {2})", next.Describe(), DisplayUnits.Money(next.CostCents / 100.0), time)
                // TRANSLATORS: A text in the build undo. {0} is the describe; {1} is the time
                : Translations.T("Undo {0} (Ctrl+Z, {1})", next.Describe(), time);
        }

        /// <summary>The pictogram of what the undo button would undo (Lucide), or the plain undo arrow.</summary>
        public static string Icon()
        {
            UndoEntry<ISimCommand> next = Next;
            return next == null ? "undo-2" : UndoText.Icon(next.Kind);
        }

        /// <summary>
        /// Sends the undo of the newest build still inside its minute, or, while another undo is under way, asks for it to be
        /// sent once that one is done; false (and says so by the pointer) when there is none.
        /// </summary>
        public static bool Undo()
        {
            UndoEntry<ISimCommand> entry = s_History.Ask(Now);
            if (entry == null)
            {
                SentCommands.Tell(Translations.Mark("Nothing to undo."));
                Changed?.Invoke();
                return false;
            }

            SendNext();
            Changed?.Invoke();
            return true;
        }

        /// <summary>Keeps an undo a tool made itself, for the minute from now (the area bulldoze's, issue #828).</summary>
        public static void Keep(UndoEntry<ISimCommand> entry)
        {
            s_History.Push(entry);
            Changed?.Invoke();
        }

        /// <summary>Forgets everything (a load or a new game).</summary>
        public static void Clear()
        {
            s_History.Clear();
            Changed?.Invoke();
        }

        /// <summary>
        /// The undo of a build command that applied at calendar millisecond
        /// <paramref name="builtMs"/> and tick <paramref name="builtTick"/>,
        /// noted at <paramref name="now"/> real seconds; null when it built
        /// nothing that can be taken back cleanly.
        /// </summary>
        public static UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now)
        {
            switch (command)
            {
                case BuildRoadCommand road when road.SegmentsCreated > 0 && road.UndoPoints.Length > 0:
                    return new UndoEntry<UndoBuildCommand>(UndoKind.Road, road.SegmentsCreated, now, road.CostCents,
                        UndoBuildCommand.ForRoads(UndoKind.Road, builtMs, builtTick, road.UndoPoints, road.UndoSplits));
                case BuildRoadGridCommand grid when !grid.TestCity && grid.SegmentsCreated > 0 && grid.UndoPoints.Length > 0:
                    return new UndoEntry<UndoBuildCommand>(UndoKind.StreetGrid, grid.SegmentsCreated, now, grid.CostCents,
                        UndoBuildCommand.ForRoads(UndoKind.StreetGrid, builtMs, builtTick, grid.UndoPoints, grid.UndoSplits));
                case BuildFreePathCommand path when path.SegmentsCreated > 0 && path.UndoPoints.Length > 0:
                    return new UndoEntry<UndoBuildCommand>(UndoKind.Road, path.SegmentsCreated, now, path.CostCents,
                        UndoBuildCommand.ForRoads(UndoKind.Road, builtMs, builtTick, path.UndoPoints, path.UndoSplits)); // a path drawn freehand (#701)
                case PaintZoneCommand zone when zone.Undo != null:
                    return Zoning(zone.Undo, builtMs, builtTick, now);
                case ZoneAreaCommand area when area.Undo != null:
                    return Zoning(area.Undo, builtMs, builtTick, now);
                case PlaceAssetsCommand props when props.Placed > 0 && props.FirstId > 0 && !props.BuiltLandmark: // a real landmark is not undone (#1661)
                {
                    // Copies take ids one after another as they are placed. They are free but for the lines moved out of their way (#1688).
                    var ids = new int[props.Placed];
                    for (int i = 0; i < ids.Length; i++) ids[i] = props.FirstId + i;
                    return new UndoEntry<UndoBuildCommand>(UndoKind.Props, ids.Length, now, props.LineCents, UndoBuildCommand.ForProps(builtMs, builtTick, ids));
                }

                case PlaceServiceBuildingCommand service when service.Placed > 0:
                    return new UndoEntry<UndoBuildCommand>(UndoKind.ServiceBuilding, 1, now, service.CostCents,
                        UndoBuildCommand.ForServiceBuilding(builtMs, builtTick, service.Placed));
                default:
                    return UndoKinds.EntryFor(command, builtMs, builtTick, now); // the kinds registered there (#902)
            }
        }

        /// <summary>
        /// The undo of any command that applied: a build's (<see cref="EntryFor"/>)
        /// or a registered maker's (<see cref="s_Makers"/>); null when none takes it back.
        /// </summary>
        public static UndoEntry<ISimCommand> EntryOf(ISimCommand command, long builtMs, ulong builtTick, double now)
        {
            UndoEntry<UndoBuildCommand> build = EntryFor(command, builtMs, builtTick, now);
            if (build != null)
            {
                return new UndoEntry<ISimCommand>(build.Kind, build.Count, build.BuiltAt, build.CostCents, build.Inverse);
            }

            foreach (System.Func<ISimCommand, long, ulong, double, UndoEntry<ISimCommand>> maker in s_Makers)
            {
                UndoEntry<ISimCommand> entry = maker(command, builtMs, builtTick, now);
                if (entry != null) return entry;
            }

            return null;
        }

        static UndoEntry<UndoBuildCommand> Zoning(ZoneUndo undo, long builtMs, ulong builtTick, double now) =>
            new UndoEntry<UndoBuildCommand>(UndoKind.Zoning, undo.Cells.Length, now, 0,
                UndoBuildCommand.ForZoning(builtMs, builtTick, undo.Cells, undo.Before, undo.After));

        static void OnApplied(ISimCommand command, int issuer, bool applied)
        {
            // Only this player's own commands, never a replay's.
            if (CommandQueue.IsIsolated || issuer != GovernanceSession.LocalPlayer)
            {
                return;
            }

            try
            {
                if (command is IUndoCommand undo && s_History.Find(sent => SentCommands.IsCopy(sent, command)) is UndoEntry<ISimCommand> asked)
                {
                    // Refused for the player's office, or by what stands in its way: it stays the next one (#2006).
                    s_History.Answer(asked, applied ? undo.Answer : UndoAnswer.Refused);
                    Changed?.Invoke();
                    return;
                }

                if (!applied || !TryClock(out long ms, out ulong tick))
                {
                    return;
                }

                UndoEntry<ISimCommand> entry = EntryOf(command, ms, tick, Now);
                if (entry != null)
                {
                    long wood = Simulation.Zoning.WoodlandWorks.UndoCents(issuer, Simulation.Zoning.WoodlandWorks.LastFelling); // the felling fee and the timber come back too (#1823)
                    s_History.Push(wood == 0 ? entry : new UndoEntry<ISimCommand>(entry.Kind, entry.Count, entry.BuiltAt, System.Math.Max(0, entry.CostCents + wood), entry.Inverse));
                    Changed?.Invoke();
                }
            }
            catch (System.Exception e)
            {
                Debug.LogException(e); // the UI's bookkeeping never stops the tick
            }
        }

        // The game's clock as the command applied: its calendar time (the roads' RoadBuilt) and tick.
        static bool TryClock(out long calendarMs, out ulong tick)
        {
            calendarMs = 0;
            tick = 0;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return false;
            using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
            if (!q.TryGetSingleton(out Core.SimClock clock)) return false;
            calendarMs = clock.CalendarMs;
            tick = clock.Tick;
            return true;
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            if (s_Hooked)
            {
                ApplyCommandsSystem.Applied -= OnApplied;
                CommandQueue.Cleared -= Clear;
                s_Hooked = false;
            }

            Changed = null;
            s_History = new UndoHistory<ISimCommand>();
            s_SentAt = 0;
        }
    }
}
