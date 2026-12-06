using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Undo;
using UnityEngine;

namespace OpenSquare.Commands
{
    /// <summary>
    /// This machine's player's undo (issue #484): Ctrl+Z and the dock's undo
    /// button. It follows the commands that apply (<see cref="ApplyCommandsSystem.Applied"/>)
    /// and, for each build of this player's that can be reversed cleanly (a
    /// road, a street grid, zoning, props, a public service building), keeps
    /// the <see cref="UndoBuildCommand"/> that takes it back, newest on top,
    /// while it is inside the full-refund window (<see cref="UndoBuildCommand.WindowMs"/>).
    /// <see cref="Undo"/> sends the newest as an ordinary command, so in a
    /// multiplayer game every machine undoes it; each player has their own
    /// stack and undoes only what they built. Not saved: a load or a new game
    /// empties it. Main thread only; never changes the simulation itself.
    /// </summary>
    public static class BuildUndo
    {
        static UndoHistory<UndoBuildCommand> s_History = new UndoHistory<UndoBuildCommand>();
        static bool s_Hooked;

        /// <summary>Raised when something is added or undone, for the undo button.</summary>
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

        /// <summary>The newest build that can be undone now, or null.</summary>
        public static UndoEntry<UndoBuildCommand> Next => s_History.Peek(NowMs(), UndoBuildCommand.WindowMs);

        public static bool CanUndo => Next != null;

        /// <summary>What the undo button says (translated): what it would undo and what comes back, or that there is nothing.</summary>
        public static string Tooltip()
        {
            UndoEntry<UndoBuildCommand> next = Next;
            if (next == null)
            {
                return Translations.T("Nothing to undo");
            }

            return next.CostCents > 0
                ? Translations.T("Undo {0}: {1} back (Ctrl+Z)", next.Describe(), DisplayUnits.Money(next.CostCents / 100.0))
                : Translations.T("Undo {0} (Ctrl+Z)", next.Describe());
        }

        /// <summary>The pictogram of what the undo button would undo (Lucide), or the plain undo arrow.</summary>
        public static string Icon()
        {
            UndoEntry<UndoBuildCommand> next = Next;
            return next == null ? "undo-2" : UndoText.Icon(next.Kind);
        }

        /// <summary>Sends the undo of the newest build; false (and says so by the pointer) when there is none.</summary>
        public static bool Undo()
        {
            UndoEntry<UndoBuildCommand> entry = s_History.Take(NowMs(), UndoBuildCommand.WindowMs);
            if (entry == null)
            {
                SentCommands.Tell(Translations.Mark("Nothing to undo."));
                return false;
            }

            SentCommands.Send(entry.Inverse);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Forgets everything (a load or a new game).</summary>
        public static void Clear()
        {
            s_History.Clear();
            Changed?.Invoke();
        }

        /// <summary>The undo of a build command that applied at <paramref name="builtMs"/>, or null when it built nothing that can be taken back cleanly.</summary>
        public static UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs)
        {
            switch (command)
            {
                case BuildRoadCommand road when road.SegmentsCreated > 0 && road.UndoPoints.Length > 0:
                    return new UndoEntry<UndoBuildCommand>(UndoKind.Road, road.SegmentsCreated, builtMs, road.CostCents,
                        UndoBuildCommand.ForRoads(UndoKind.Road, builtMs, road.UndoPoints));
                case BuildRoadGridCommand grid when !grid.TestCity && grid.SegmentsCreated > 0 && grid.UndoPoints.Length > 0:
                    return new UndoEntry<UndoBuildCommand>(UndoKind.StreetGrid, grid.SegmentsCreated, builtMs, grid.CostCents,
                        UndoBuildCommand.ForRoads(UndoKind.StreetGrid, builtMs, grid.UndoPoints));
                case PaintZoneCommand zone when zone.Undo != null:
                    return Zoning(zone.Undo, builtMs);
                case ZoneAreaCommand area when area.Undo != null:
                    return Zoning(area.Undo, builtMs);
                case PlaceAssetsCommand props when props.Placed > 0 && props.FirstId > 0:
                {
                    // Copies take ids one after another as they are placed.
                    var ids = new int[props.Placed];
                    for (int i = 0; i < ids.Length; i++) ids[i] = props.FirstId + i;
                    return new UndoEntry<UndoBuildCommand>(UndoKind.Props, ids.Length, builtMs, 0, UndoBuildCommand.ForProps(builtMs, ids));
                }

                case PlaceServiceBuildingCommand service when service.Placed > 0:
                    return new UndoEntry<UndoBuildCommand>(UndoKind.ServiceBuilding, 1, builtMs, service.CostCents,
                        UndoBuildCommand.ForServiceBuilding(builtMs, service.Placed));
                default:
                    return null;
            }
        }

        static UndoEntry<UndoBuildCommand> Zoning(ZoneUndo undo, long builtMs) =>
            new UndoEntry<UndoBuildCommand>(UndoKind.Zoning, undo.Cells.Length, builtMs, 0,
                UndoBuildCommand.ForZoning(builtMs, undo.Cells, undo.Before, undo.After));

        static void OnApplied(ISimCommand command, int issuer, bool applied)
        {
            // Only this player's own builds, never a replay's.
            if (!applied || CommandQueue.IsIsolated || issuer != GovernanceSession.LocalPlayer)
            {
                return;
            }

            try
            {
                UndoEntry<UndoBuildCommand> entry = EntryFor(command, NowMs());
                if (entry != null)
                {
                    s_History.Push(entry);
                    Changed?.Invoke();
                }
            }
            catch (System.Exception e)
            {
                Debug.LogException(e); // the UI's bookkeeping never stops the tick
            }
        }

        static long NowMs() => AssetCalendar.Now() ?? 0;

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
            s_History = new UndoHistory<UndoBuildCommand>();
        }
    }
}
