using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Tools;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>The lines panel's way in for the pick key (M13 wave 4): it selects a line drawn on the map and opens on it.</summary>
    public sealed partial class LinesPanel
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void RegisterPick() => PickTool.OpenLine = (kind, number) => FindAnyObjectByType<LinesPanel>()?.ShowLine(kind, number);

        /// <summary>
        /// Selects a bus, tram or rail line, a monorail, or a ferry, cable car, funicular or helicopter shuttle line
        /// (issue #829) and opens the panel on it, as a click on the lines map does.
        /// </summary>
        void ShowLine(NamedLineKind kind, int number)
        {
            m_Other = null;
            m_SelectedMonorail = 0;
            if (kind == NamedLineKind.Transit) m_Selected = number;
            else if (kind == NamedLineKind.Monorail) m_SelectedMonorail = number;
            else m_Other = (kind, number);
            if (!m_Open) SetOpen(true);
        }
    }
}
