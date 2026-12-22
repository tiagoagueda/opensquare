using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The report form anywhere (issue #1009): <see cref="Panel"/> for the
    /// pause menu's "Report a problem", <see cref="Open"/> over whatever is on
    /// screen, and <see cref="Notice"/>, the one card the game shows when
    /// something went wrong (<see cref="ErrorWatch"/>), which offers the form.
    /// All in the modal layer (<see cref="HudLayout.ModalRoot"/>), which exists
    /// in the menu and in a city.
    /// </summary>
    public static class ReportDialog
    {
        public const string NoticeName = "error-notice";
        public const string DialogName = "report-dialog";

        /// <summary>The report form in a modal panel; <paramref name="back"/> runs when the player leaves it.</summary>
        public static VisualElement Panel(System.Action back)
        {
            var panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.AddToClassList("os-modal-medium");
            panel.Add(ReportForm.Build(back));
            return panel;
        }

        /// <summary>Opens the report form over everything; its back button closes it.</summary>
        public static void Open()
        {
            VisualElement root = HudLayout.ModalRoot();
            root.Q<VisualElement>(NoticeName)?.RemoveFromHierarchy();
            if (root.Q<VisualElement>(DialogName) != null) return;
            var backdrop = Ui.Box("os-modal-backdrop");
            backdrop.name = DialogName;
            backdrop.Add(Panel(() => backdrop.RemoveFromHierarchy()));
            root.Add(backdrop);
        }

        /// <summary>
        /// A small card at the bottom of the screen: a warning sign, "Something
        /// went wrong. Report it?", a button that opens the form and one that
        /// closes the card. It does not stop the game.
        /// </summary>
        public static void Notice()
        {
            VisualElement root = HudLayout.ModalRoot();
            if (root.Q<VisualElement>(NoticeName) != null || root.Q<VisualElement>(DialogName) != null) return;

            // A full-screen holder that lets clicks through; only the card takes them.
            var holder = new VisualElement { name = NoticeName, pickingMode = PickingMode.Ignore };
            holder.style.position = Position.Absolute;
            holder.style.left = 0;
            holder.style.right = 0;
            holder.style.bottom = 96;
            holder.style.alignItems = Align.Center;

            var card = Ui.Box("os-panel", "os-row");
            card.Add(new Icon(IconKind.Warning).Classes("os-lead-lg"));
            card.Add(Ui.Text("Something went wrong. Report it?"));
            // TRANSLATORS: A button label in the report dialog (element os-primary). Short text: keep the translation short too
            Button report = Ui.Button("Report", Open, "os-primary");
            report.name = "error-notice-report";
            Ui.LocaliseTooltip(report, "Tell the project what happened. The game's log goes with it, with your home folder hidden.");
            card.Add(report);
            // TRANSLATORS: A button label in the report dialog, beside the close icon. Short text: keep the translation short too
            Button close = Ui.IconButton(IconKind.Close, "Not now", () => holder.RemoveFromHierarchy(), "os-quiet");
            close.name = "error-notice-close";
            card.Add(close);
            holder.Add(card);
            root.Add(holder);
        }
    }
}
