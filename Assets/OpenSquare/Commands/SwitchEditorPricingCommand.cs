using OpenSquare.Core;
using OpenSquare.Core.Setup;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The developer's switch between editor and game pricing in a running city (issue #1809): F9, and only in a
    /// game started with <c>-oseditor</c>. The host's to give, like the console's tools, but not one of them: the
    /// city gets a mark of its own (<see cref="GameSetup.UsedScenarioEditor"/>, saved), its score still counts and
    /// its achievements do not (<see cref="GameSetup.TurnsOffAchievements"/>).
    /// </summary>
    public sealed class SwitchEditorPricingCommand : ISimCommand
    {
        /// <summary>True for the editor's pricing (building is free), false for the game's. What is asked for, not a privilege of who asks: only the host may send it.</summary>
        public readonly bool EditorPricing;

        public SwitchEditorPricingCommand(bool editorPricing)
        {
            EditorPricing = editorPricing;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            GameSession.IsScenarioEditor = EditorPricing;
            if (GameSetup.Current != null) GameSetup.Current.UsedScenarioEditor = true; // both ways: leaving it, what stands there was free
        }
    }
}
