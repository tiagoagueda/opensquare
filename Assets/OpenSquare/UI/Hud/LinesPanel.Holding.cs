using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Headway holding in the lines panel's timetable section (#718, <see cref="SetLineHeadwayHoldingCommand"/>):
    /// one toggle with a picture of three of the line's vehicles evenly spaced. On, a vehicle close behind another
    /// stands a little longer at its stop so they spread out; off, each runs on its own. Only for the modes it
    /// applies to (<see cref="HeadwayBalancing.Applies"/>).
    /// </summary>
    public sealed partial class LinesPanel
    {
        void BuildHolding(int number, LineInfo info)
        {
            if (!HeadwayBalancing.Applies(info.Type.Mode) || TransitSystems.Of(info.Type.Mode).Freight) return;
            bool on = info.Line.HoldsHeadways;
            var row = Ui.Box("os-row", "os-lines-section");
            var button = new Button(() => CommandQueue.Enqueue(new SetLineHeadwayHoldingCommand(number, !on)));
            button.name = "lines.holding"; // for scripted runs
            button.AddToClassList("os-row");
            button.EnableInClassList("os-on", on);
            IconKind mode = ModeIcon(info.Type);
            for (int i = 0; i < 3; i++) button.Add(new Icon(mode).Classes("os-icon-sm"));
            if (on) Ui.LocaliseTooltip(button, "Vehicles spread out: one close behind another waits a little at its stop. Click to let each run on its own");
            else Ui.LocaliseTooltip(button, "Vehicles run on their own and may bunch. Click to hold one close behind another a little at its stop, so they spread out");
            row.Add(button);
            m_Detail.Add(row);
        }
    }
}
