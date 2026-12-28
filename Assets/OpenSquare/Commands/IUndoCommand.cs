using OpenSquare.Core.Undo;

namespace OpenSquare.Commands
{
    /// <summary>
    /// A command that takes something back (<see cref="BuildUndo"/>). Whether it does is known only as it applies, so it says
    /// there what becomes of the player's step (#2006). Alone, the same command is applied again after a refusal: it starts
    /// by clearing what the last try left on it.
    /// </summary>
    public interface IUndoCommand : ISimCommand
    {
        /// <summary>
        /// What came of it as it applied last. <see cref="UndoAnswer.Applied"/> as soon as any part of it was taken back, so that
        /// nothing is paid twice: its proof (<see cref="UndoLedger"/>) is used up. <see cref="UndoAnswer.Refused"/> when nothing
        /// was, for something that can change (a line that uses it, a building in the way): the proof stays for another try.
        /// <see cref="UndoAnswer.Gone"/> when no try can do it any more: nothing of it is left, it is too old or not the sender's.
        /// </summary>
        UndoAnswer Answer { get; }
    }
}
