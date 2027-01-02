using System;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// While the pause menu is open, Enter and Space press nothing behind it (#1995): the HUD and the documents under the
    /// modal layer. The menu, a drop-down's popup (on the panel's own root) and what stands over the menu (the modal
    /// layer's dialogs, the pre-flight dialog, the console) still answer.
    /// </summary>
    public sealed class MenuSubmitHold
    {
        /// <summary>The class of a document drawn at the modal layer's order or above (<see cref="Ui.CreateDocument"/>).</summary>
        public const string AboveClass = "os-above-modal";

        /// <summary>The event a HUD script is pressing with (<see cref="HudScript"/>): it goes through.</summary>
        internal static EventBase Scripted;

        readonly Func<VisualElement> m_Menu;
        VisualElement m_Tree; // registered on this one: the HUD's root may have left the panel when it is released

        public MenuSubmitHold(Func<VisualElement> menu) => m_Menu = menu;

        /// <summary>Listens on the panel's root, which every document hangs on.</summary>
        public void Hold(VisualElement tree)
        {
            Release();
            m_Tree = tree;
            m_Tree?.RegisterCallback<NavigationSubmitEvent>(OnSubmit, TrickleDown.TrickleDown);
        }

        public void Release()
        {
            m_Tree?.UnregisterCallback<NavigationSubmitEvent>(OnSubmit, TrickleDown.TrickleDown);
            m_Tree = null;
        }

        /// <summary>Whether <paramref name="target"/> is in a game document the menu is drawn over, and not in the menu.</summary>
        public static bool IsBehind(VisualElement target, VisualElement menu)
        {
            for (VisualElement e = target; e != null; e = e.parent)
            {
                if (e == menu) return false;
                if (e.ClassListContains(AboveClass)) return false;
                if (e.ClassListContains("os-root")) return !menu.Contains(target);
            }

            return false;
        }

        void OnSubmit(NavigationSubmitEvent e)
        {
            VisualElement menu = m_Menu();
            if (menu != null && e != Scripted && e.target is VisualElement target && IsBehind(target, menu)) e.StopImmediatePropagation();
        }
    }
}
