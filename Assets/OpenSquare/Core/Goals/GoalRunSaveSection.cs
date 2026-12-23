using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Goals
{
    /// <summary>
    /// Saves the goals of the game (issues #654, #658 and #811, <see cref="GoalRun.Write"/>):
    /// modifiers, challenge code, scores and the plugins' settled goals. A
    /// save from before it has none of them. Usually under 1 kB.
    /// </summary>
    [SaveSection]
    public sealed class GoalRunSaveSection : SaveSection
    {
        public override string Id => "goals.run";
        public override int Version => 1;
        public override int Order => 558; // after goals.challenges

        public override void Write(SaveWriter w) => GoalRunSession.Current.Write(w.Out);

        public override void Read(SaveReader r) => GoalRunSession.Current = GoalRun.Read(r.In);

        public override void ReadMissing(SaveReader r) => GoalRunSession.Reset();
    }
}
