using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The dialog the corridor naming tool opens when a flight corridor is
    /// clicked (issue #592), as the city's rename dialog: a text field and
    /// Rename, which sends <see cref="RenameHeliCorridorCommand"/>. An empty
    /// name takes the player's name off, and the corridor is shown by the way
    /// it runs again.
    /// </summary>
    public static class HeliCorridorRenameDialog
    {
        static VisualElement s_Open;

        public static void Open(int number, string current)
        {
            if (s_Open != null && s_Open.panel != null) return;
            VisualElement backdrop = Ui.Box("os-modal-backdrop");
            var panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.AddToClassList("os-modal-narrow");
            panel.Add(Ui.Text("Name the flight corridor", "os-h2"));
            var field = new TextField { value = current ?? string.Empty, maxLength = StreetNames.MaxChars };
            panel.Add(field);

            void Close()
            {
                backdrop.RemoveFromHierarchy();
                s_Open = null;
            }

            void Rename()
            {
                string name = StreetNames.Clean(field.value);
                if (name != StreetNames.Clean(current ?? string.Empty)) CommandQueue.Enqueue(new RenameHeliCorridorCommand(number, name));
                Close();
            }

            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Rename();
                else if (e.keyCode == KeyCode.Escape) Close();
            }, TrickleDown.TrickleDown);
            // TRANSLATORS: A button label in the heli corridor rename dialog (element os-quiet). Short text: keep the translation short too
            Button cancel = Ui.Button("Cancel", Close, "os-quiet");
            cancel.name = "corridor.rename.cancel"; // for scripted runs (-osuiscript)
            // TRANSLATORS: A button label in the heli corridor rename dialog (element os-footer). Short text: keep the translation short too
            panel.Add(Ui.Box("os-footer").With(cancel, Ui.Button("Rename", Rename, "os-primary")));
            backdrop.Add(panel);
            HudLayout.ModalRoot().Add(backdrop);
            s_Open = backdrop;
            field.schedule.Execute(() => field.Focus());
        }
    }
}
