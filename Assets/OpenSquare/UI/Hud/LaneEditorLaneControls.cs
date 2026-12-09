using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Presentation.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// A block of the lane editor (issue #926) for the road about to be built: with a lane for
    /// general traffic selected, a toggle making it reversible and, when it is, its hours each way
    /// (<see cref="LaneHoursControl.Hours"/>) and a toggle for a moveable barrier rather than lane
    /// signals; and a toggle making the whole road one lane taken in turns, with its green each way
    /// (<see cref="LaneHoursControl.Greens"/>). They are kept in <see cref="LaneControlDraft"/> and
    /// set on each road the road tool builds; a built road's are changed on its card
    /// (<see cref="LaneControlPage"/>).
    /// </summary>
    public static class LaneEditorLaneControls
    {
        const string Id = "lanes.controls";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            LaneEditorHud.RegisterSection(new LaneEditorSection { Id = Id, Order = 60, Build = Block });
        }

        static VisualElement Block(LaneEditorContext context)
        {
            CrossSection section = context.Section;
            int at = context.Selected;
            if (section?.Lanes == null || at < 0 || at >= section.Lanes.Count) return null;
            LaneControlDraft.Fit(section);
            LaneSpec lane = section.Lanes[at];
            bool reversible = LaneControlRules.CanReverse(lane.Type, lane.Direction);
            var strips = new System.Collections.Generic.List<(LaneType, LaneDirection)>();
            foreach (LaneSpec l in section.Lanes) strips.Add((l.Type, l.Direction));
            bool turns = LaneControlRules.CanAlternate(strips);
            if (!reversible && !turns) return null;

            void Redraw() => context.Select(context.Selected);
            var block = Ui.Box("os-col");

            if (reversible)
            {
                bool on = LaneControlDraft.Lanes.TryGetValue(at, out (LaneWindow DrawnWay, LaneWindow OtherWay) hours);
                var row = Ui.Box("os-row", "os-lane-row");
                var lead = new Icon("clock").Classes("os-lead");
                Ui.LocaliseTooltip(lead, "A reversible lane: it runs each way at the hours you set, and is closed the rest of the day");
                row.Add(lead);
                row.Add(LaneEditorHud.LaneButton("arrow-up-from-line", Translations.Mark("Make this lane reversible on the roads you build"), on, true, () =>
                {
                    if (on) LaneControlDraft.RemoveLane(at);
                    else LaneControlDraft.SetLane(at, LaneControlSpec.FirstOtherWay.Complement, LaneControlSpec.FirstOtherWay);
                    Redraw();
                }));
                if (on)
                {
                    bool barrier = LaneControlDraft.Gear == ReversibleGear.Barrier;
                    row.Add(LaneEditorHud.LaneButton("construction", Translations.Mark("A moveable barrier between the two ways, not lane signals"), barrier, true, () =>
                    {
                        LaneControlDraft.SetGear(barrier ? ReversibleGear.Signals : ReversibleGear.Barrier);
                        Redraw();
                    }));
                }

                block.Add(row);
                if (on)
                {
                    block.Add(LaneHoursControl.Hours(hours.DrawnWay, hours.OtherWay, (drawnWay, otherWay) =>
                    {
                        LaneControlDraft.SetLane(at, drawnWay, otherWay);
                        Redraw();
                    }));
                }
            }

            if (turns)
            {
                bool on = LaneControlDraft.Alternating;
                var row = Ui.Box("os-row", "os-lane-row");
                var lead = new Icon("arrow-left-right").Classes("os-lead");
                Ui.LocaliseTooltip(lead, "One lane taken in turns: signals at each end let each way through in turn");
                row.Add(lead);
                row.Add(LaneEditorHud.LaneButton("traffic-cone", Translations.Mark("Make the roads you build one lane taken in turns"), on, true, () =>
                {
                    LaneControlDraft.SetAlternating(!on, LaneControlDraft.GreenForward, LaneControlDraft.GreenBackward);
                    Redraw();
                }));
                block.Add(row);
                if (on)
                {
                    block.Add(LaneHoursControl.Greens(LaneControlDraft.GreenForward, LaneControlDraft.GreenBackward, (forward, backward) =>
                    {
                        LaneControlDraft.SetAlternating(true, forward, backward);
                        Redraw();
                    }));
                }
            }

            return block;
        }
    }
}
