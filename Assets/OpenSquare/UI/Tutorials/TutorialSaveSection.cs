using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Tutorials;

namespace OpenSquare.UI
{
    /// <summary>
    /// The tutorial a city was playing (issue #642): its full id, step,
    /// counts, whether it was ended, and the player who saved
    /// (<see cref="TutorialSaveState"/>). One machine's own, like the camera
    /// bookmarks: left out of the multiplayer hash (<c>DesyncHashPlan.LocalOnly</c>),
    /// and a joiner of a shared game starts without the saver's tutorial. A
    /// save without it, or one whose tutorial is no longer installed, opens
    /// with no tutorial. The city's card takes it up as it starts
    /// (<see cref="TutorialSession.Saved"/>).
    /// </summary>
    [SaveSection]
    public sealed class TutorialSaveSection : SaveSection
    {
        public override string Id => TutorialSaveState.SectionId;
        public override int Version => TutorialSaveState.Layout;
        public override int Order => 960;

        public override void Write(SaveWriter w)
        {
            // The run on screen; a city loaded but not yet shown keeps what its save had.
            TutorialSaveState state = TutorialSession.Active != null
                ? TutorialSaveState.Of(TutorialSession.Active, GovernanceSession.LocalPlayer)
                : TutorialSession.Saved;
            TutorialSaveState.Write(w.Out, state);
        }

        public override void Read(SaveReader r) => TutorialSession.Saved = TutorialSaveState.Read(r.In, r.Version);

        public override void ReadMissing(SaveReader r) => TutorialSession.Saved = null;
    }
}
