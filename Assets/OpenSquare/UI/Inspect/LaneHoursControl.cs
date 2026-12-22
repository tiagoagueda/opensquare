using System;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The player's hours of a reversible lane and greens of a road taken in turns (issue #926), as
    /// small controls with the times on them: a bar of the day coloured by the way the lane runs, and
    /// for each way its start and end with a step back and forward (<see cref="LaneControlRules.HoursStep"/>
    /// minutes); for a road taken in turns, each way's green with a step down and up
    /// (<see cref="LaneControlRules.GreenStep"/> seconds). Used by the road's card and the lane editor;
    /// a change that would leave a way with no hours, or both ways at the same hour, is not offered.
    /// </summary>
    static class LaneHoursControl
    {
        /// <summary>The hours each way: <paramref name="changed"/> gets the drawn way's and the other way's.</summary>
        public static VisualElement Hours(LaneWindow drawnWay, LaneWindow otherWay, Action<LaneWindow, LaneWindow> changed)
        {
            var block = Ui.Box("os-col", "os-lane-hours");
            block.Add(DayBar(drawnWay, otherWay));
            block.Add(WayRow("move-up", "The hours it runs the way it is drawn", drawnWay, otherWay, w => changed(w, otherWay)));
            block.Add(WayRow("move-down", "The hours it runs the other way", otherWay, drawnWay, w => changed(drawnWay, w)));
            return block;
        }

        /// <summary>The green each way of a road taken in turns: <paramref name="changed"/> gets the green along the road as drawn and against it.</summary>
        public static VisualElement Greens(int forward, int backward, Action<int, int> changed)
        {
            var block = Ui.Box("os-col", "os-lane-hours");
            block.Add(GreenRow("move-up", "Green for traffic the way the road is drawn", forward, s => changed(s, backward)));
            block.Add(GreenRow("move-down", "Green for traffic the other way", backward, s => changed(forward, s)));
            return block;
        }

        /// <summary>The day from midnight to midnight: the drawn way's hours in one colour, the other way's in another, closed hours left empty.</summary>
        static VisualElement DayBar(LaneWindow drawnWay, LaneWindow otherWay)
        {
            var bar = Ui.Box("os-lane-day");
            Spans(bar, drawnWay, "os-lane-day-drawn");
            Spans(bar, otherWay, "os-lane-day-other");
            // TRANSLATORS: A tooltip in the lane hours control. {0} is the text; {1} is the text
            bar.tooltip = Translations.T("The day, midnight to midnight: the way it is drawn {0}, the other way {1}", Text(drawnWay), Text(otherWay));
            return bar;
        }

        static void Spans(VisualElement bar, LaneWindow window, string cls)
        {
            if (window.IsEmpty) return;
            if (window.From < window.To)
            {
                bar.Add(Span(window.From, window.To, cls));
            }
            else
            {
                bar.Add(Span(window.From, LaneControlRules.MinutesPerDay, cls));
                if (window.To > 0) bar.Add(Span(0, window.To, cls));
            }
        }

        static VisualElement Span(int from, int to, string cls)
        {
            var span = Ui.Box("os-lane-day-span", cls);
            span.style.left = Length.Percent(100f * from / LaneControlRules.MinutesPerDay);
            span.style.width = Length.Percent(100f * (to - from) / LaneControlRules.MinutesPerDay);
            return span;
        }

        /// <summary>One way's hours: its arrow, then its start and its end, each with a step back and forward.</summary>
        static VisualElement WayRow(string glyph, [Localised] string what, LaneWindow window, LaneWindow other, Action<LaneWindow> changed)
        {
            var row = Ui.Box("os-row", "os-lane-row");
            var lead = new Icon(glyph).Classes("os-lead");
            Ui.LocaliseTooltip(lead, what);
            row.Add(lead);
            row.Add(Stepper(Clock(window.From),
                () => Offer(new LaneWindow(Wrap(window.From - LaneControlRules.HoursStep), window.To), other, changed),
                () => Offer(new LaneWindow(Wrap(window.From + LaneControlRules.HoursStep), window.To), other, changed)));
            row.Add(Ui.Raw("–", "os-dim"));
            row.Add(Stepper(Clock(window.To),
                () => Offer(new LaneWindow(window.From, Wrap(window.To - LaneControlRules.HoursStep)), other, changed),
                () => Offer(new LaneWindow(window.From, Wrap(window.To + LaneControlRules.HoursStep)), other, changed)));
            return row;
        }

        static VisualElement GreenRow(string glyph, [Localised] string what, int seconds, Action<int> changed)
        {
            var row = Ui.Box("os-row", "os-lane-row");
            var lead = new Icon(glyph).Classes("os-lead");
            Ui.LocaliseTooltip(lead, what);
            row.Add(lead);
            row.Add(new Icon("timer").Classes("os-lead"));
            int down = seconds - LaneControlRules.GreenStep, up = seconds + LaneControlRules.GreenStep;
            // TRANSLATORS: A text in the lane hours control. {0} is the to string
            row.Add(Stepper(Translations.T("{0} s", seconds.ToString("0")),
                down >= LaneControlRules.MinGreenSeconds ? () => changed(down) : (Action)null,
                up <= LaneControlRules.MaxGreenSeconds ? () => changed(up) : (Action)null));
            return row;
        }

        /// <summary>A value with a step down before it and a step up after it; a null step is not offered.</summary>
        static VisualElement Stepper(string value, Action down, Action up)
        {
            var box = Ui.Box("os-row", "os-lane-stepper");
            Button less = Step("minus", "Earlier, or shorter", down);
            Button more = Step("plus", "Later, or longer", up);
            box.Add(less);
            box.Add(Ui.Raw(value, "os-lane-time"));
            box.Add(more);
            return box;
        }

        static Button Step(string glyph, [Localised] string what, Action clicked)
        {
            var button = new Button(() => clicked?.Invoke());
            button.AddToClassList("os-icon-button");
            button.Add(new Icon(glyph));
            Ui.LocaliseTooltip(button, what);
            button.SetEnabled(clicked != null);
            return button;
        }

        /// <summary>Passes a way's new hours on only when it keeps some and they stay apart from the other way's.</summary>
        static void Offer(LaneWindow window, LaneWindow other, Action<LaneWindow> changed)
        {
            if (window.IsEmpty || LaneControlRules.Overlap(window, other)) return;
            changed(window);
        }

        static int Wrap(int minute) =>
            ((minute % LaneControlRules.MinutesPerDay) + LaneControlRules.MinutesPerDay) % LaneControlRules.MinutesPerDay;

        static string Clock(int minute) => FirmFacts.Clock(minute);

        /// <summary>"06:00–10:00" (not translated), or a dash for none.</summary>
        public static string Text(LaneWindow window) => window.IsEmpty ? "–" : Clock(window.From) + "–" + Clock(window.To);
    }
}
