using System;
using System.Collections.Generic;
using OpenSquare.Core.Dock;
using OpenSquare.Core.Localization;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The options card at the right end of the dock's tray (issue #462): the
    /// options of the tab and of the tool in hand, a row each, drawn as
    /// labelled controls with their keys (<see cref="DockTray.KindOf"/>):
    /// a choice (the one in use named beside the row), a stepper (less, the
    /// value, more, named), a switch, buttons or a read-out. The first
    /// <see cref="DockTray.CardRows"/> rows show; rarer ones fold under More.
    /// The buttons themselves are the HUD's option elements, greyed with their
    /// reason (a lock, the state's, another office's) and lit as before.
    /// </summary>
    public static class OptionsCard
    {
        /// <param name="rows">The rows, each in its order.</param>
        /// <param name="element">Makes an option's button or read-out (the HUD's, followed each frame).</param>
        /// <param name="more">Whether the rarer rows are unfolded.</param>
        /// <param name="toggleMore">Folds or unfolds them.</param>
        /// <param name="scroll">The rows' scroll view, kept below the screen's middle by the HUD.</param>
        public static VisualElement Build(IReadOnlyList<List<HudMenuOption>> rows, Func<HudMenuOption, VisualElement> element,
            bool more, Action toggleMore, out ScrollView scroll)
        {
            var card = Ui.Box("os-dock-card");
            scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("os-dock-card-rows");
            card.Add(scroll);
            for (int i = 0; i < rows.Count; i++)
            {
                if (i == DockTray.CardRows && !more) break;
                VisualElement row = Row(rows[i], element);
                row.EnableInClassList("os-dock-option-row-next", i > 0);
                scroll.Add(row);
            }

            if (rows.Count > DockTray.CardRows)
            {
                var fold = new Button(toggleMore) { name = "dock.card.more" };
                fold.AddToClassList("os-dock-card-more");
                fold.Add(new Icon(more ? "chevron-up" : "chevron-down"));
                // TRANSLATORS: "Less": A label in the options card (element os-dock-card-more-text). Short text: keep the translation short too | "More": A label in the options card (element os-dock-card-more-text). Short text: keep the translation short too
                fold.Add(Ui.Text(more ? "Less" : "More", "os-dock-card-more-text"));
                card.Add(fold);
            }

            return card;
        }

        static VisualElement Row(List<HudMenuOption> row, Func<HudMenuOption, VisualElement> element)
        {
            var shapes = new DockOptionShape[row.Count];
            bool named = false;
            for (int i = 0; i < row.Count; i++)
            {
                HudMenuOption o = row[i];
                shapes[i] = new DockOptionShape(o.Select != null, o.IsSelected != null, o.Value != null);
                named |= o.Label != null;
            }

            DockOptionKind kind = DockTray.KindOf(shapes);
            var box = Ui.Box("os-dock-option-row", "os-dock-" + kind.ToString().ToLowerInvariant());
            switch (kind)
            {
                case DockOptionKind.Stepper:
                    // "Brush size  [ - ] 40 m [ + ]": named by the value, the keys on the buttons.
                    box.Add(Caption(DockTray.SplitKey(row[1].Title()).label));
                    box.Add(Keyed(row[0], element));
                    box.Add(element(row[1]));
                    box.Add(Keyed(row[2], element));
                    break;
                case DockOptionKind.Choice:
                    // The one in use, named beside the row (the named variant buttons name themselves, #601).
                    var controls = Ui.Box("os-dock-option-controls");
                    foreach (HudMenuOption o in row) controls.Add(Keyed(o, element));
                    if (!named)
                    {
                        Label caption = Caption(SelectedName(row));
                        caption.schedule.Execute(() => caption.text = SelectedName(row)).Every(250);
                        box.Add(caption);
                    }

                    box.AddToClassList("os-dock-option-row-named");
                    box.Add(controls);
                    break;
                case DockOptionKind.Readout when DockTray.SharedLabel(row.ConvertAll(o => o.Title())) is string shared:
                    // Several figures of one thing (an airport's jobs by employer, #1452): its name once, each one's own on mouse-over.
                    var figures = Ui.Box("os-dock-option-controls");
                    foreach (HudMenuOption o in row) figures.Add(element(o));
                    box.Add(Caption(shared));
                    box.AddToClassList("os-dock-option-row-named");
                    box.Add(figures);
                    break;
                default:
                    // A switch, buttons or a read-out: each with its own name beside it.
                    foreach (HudMenuOption o in row)
                    {
                        box.Add(Keyed(o, element));
                        if (o.Label == null) box.Add(Caption(DockTray.SplitKey(o.Title()).label));
                    }

                    break;
            }

            return box;
        }

        /// <summary>The option's element with its key in a corner, always shown on the card.</summary>
        static VisualElement Keyed(HudMenuOption o, Func<HudMenuOption, VisualElement> element)
        {
            VisualElement e = element(o);
            string key = DockTray.SplitKey(o.Title()).key;
            if (!string.IsNullOrEmpty(key))
            {
                Label chip = Ui.Raw(key, "os-dock-key");
                chip.pickingMode = PickingMode.Ignore;
                e.Add(chip);
            }

            return e;
        }

        static Label Caption(string text)
        {
            Label caption = Ui.Raw(text ?? string.Empty, "os-dock-option-name");
            caption.pickingMode = PickingMode.Ignore;
            return caption;
        }

        static string SelectedName(List<HudMenuOption> row)
        {
            foreach (HudMenuOption o in row)
            {
                if (o.IsSelected != null && o.IsSelected()) return DockTray.SplitKey(o.Title()).label;
            }

            return string.Empty;
        }
    }
}
