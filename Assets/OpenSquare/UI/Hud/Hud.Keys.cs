using OpenSquare.Core.Keys;
using OpenSquare.Presentation.Tools;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The dock's category keys (issue #485, docs/UI.md "Keys"). The plain digits belong to the tool in hand
    /// (the road tool's modes, the terrain tool's operations), so a category opens on Shift and its number, in the
    /// order of the dock's categories. Part of <see cref="Hud"/>.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Opens (or closes) the category on the key that was pressed, when the hand and the keyboard are free for it.</summary>
        void DockCategoryKeys(Keyboard keyboard)
        {
            if (keyboard == null || m_PauseMenu != null) return;
            for (int i = 0; i < KeyIds.Categories.Length && i < m_DockCategoryButtons.Count; i++)
            {
                if (!KeyInput.Pressed(KeyIds.Categories[i], keyboard)) continue;
                Button button = m_DockCategoryButtons[i].button;
                if (button.ClassListContains("os-locked")) return;
                ToggleDockCategory(m_DockCategoryButtons[i].category.Id);
                return;
            }
        }

        /// <summary>Adds a category key to the category button's tooltip, "Roads (Shift+1)".</summary>
        void AddCategoryKey(Button button, int index)
        {
            if (index < 0 || index >= KeyIds.Categories.Length) return;
            button.tooltip = Ui.WithKey(button.tooltip, KeyInput.Display(KeyIds.Categories[index]));
        }
    }
}
