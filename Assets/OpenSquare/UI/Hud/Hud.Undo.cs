using OpenSquare.Commands;
using OpenSquare.Presentation.Tools;
using UnityEngine.InputSystem;

namespace OpenSquare.UI
{
    /// <summary>Ctrl+Z: undo the player's last build (issue #484, <see cref="BuildUndo"/>). Part of <see cref="Hud"/>.</summary>
    public sealed partial class Hud
    {
        /// <summary>
        /// Called each frame with the keyboard (null while the console or a
        /// text field has it). The land-use plan and the geology brush keep
        /// their own Ctrl+Z while they are shown; the pause menu takes none.
        /// </summary>
        void UndoKeys(Keyboard keyboard)
        {
            if (keyboard == null || m_PauseMenu != null || !keyboard.zKey.wasPressedThisFrame || !keyboard.ctrlKey.isPressed ||
                keyboard.shiftKey.isPressed || keyboard.altKey.isPressed)
            {
                return;
            }

            if ((m_LandUseTool != null && m_LandUseTool.Shown) || (m_GeologyTool != null && m_GeologyTool.Shown && GeologyTool.CanPaint))
            {
                return;
            }

            BuildUndo.Undo();
        }
    }
}
