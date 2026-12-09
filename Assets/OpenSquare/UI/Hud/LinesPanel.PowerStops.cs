using OpenSquare.Simulation.Transport;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// A line stopped for want of a power system (an old save's line over a stretch its trains cannot use)
    /// shows it as a picture on its card, a warning and a plug, with the reason on mouse-over; and a notice
    /// can open the panel on a line (<see cref="WantedLine"/>).
    /// </summary>
    public sealed partial class LinesPanel
    {
        /// <summary>The line a notice asked the panel to show (0 for none); taken at the next update.</summary>
        public static int WantedLine;

        void ShowWantedLine()
        {
            if (WantedLine == 0) return;
            m_Selected = WantedLine;
            m_SelectedMonorail = 0;
            m_Other = null;
            WantedLine = 0;
            m_ShownVersion = uint.MaxValue;
        }

        /// <summary>
        /// The card's row for a suspended line: its reason in words, or for a power system a picture alone
        /// (warning, plug) with the words as its tooltip.
        /// </summary>
        static VisualElement CutCard(BusService.Line running)
        {
            var cut = Ui.Box("os-row", "os-lines-section");
            cut.Add(new Icon(IconKind.Warning).Classes("os-lead-sm"));
            if (running.CutPower.IsNone)
            {
                cut.Add(Ui.Raw(running.CutReason, "os-error"));
                return cut;
            }

            cut.Add(new Icon(IconKind.Connection).Classes("os-lead-sm"));
            cut.tooltip = running.CutReason;
            return cut;
        }
    }
}
