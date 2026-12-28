using OpenSquare.Core;
using OpenSquare.Core.Setup;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The developer's switch between editor and game pricing in a running city (issue #1809): F9, and only in a
    /// game started with <c>-oseditor</c>. A cheat like the console's tools: the host's to give, and the game stays
    /// marked (<see cref="GameSetup.UsedConsoleTools"/>, saved), so neither its score nor its achievements count
    /// again, also after switching back.
    /// </summary>
    public sealed class SwitchEditorPricingCommand : ISimCommand
    {
        /// <summary>True for the editor's pricing (building is free), false for the game's.</summary>
        public readonly bool Editor;

        public SwitchEditorPricingCommand(bool editor)
        {
            Editor = editor;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            GameSession.IsScenarioEditor = Editor;
            // Also when leaving the editor, which the console tools' own rule does not count: what stands there was free.
            if (GameSetup.Current != null) GameSetup.Current.UsedConsoleTools = true;
        }
    }
}
