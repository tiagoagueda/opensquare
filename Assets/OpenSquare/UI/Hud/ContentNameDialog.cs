using System;
using OpenSquare.Presentation.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The dialog asked once, the first time a road is saved to the player's own content (M13 w3 B4): what to call it.
    /// The name makes the package's id, so it travels with whatever the player shares. OK hands the name to
    /// <c>onName</c> (empty: a random one is made); Cancel, Esc (<see cref="EscLadder"/>) or the backdrop cancels the save.
    /// </summary>
    public static class ContentNameDialog
    {
        static VisualElement s_Open;

        public static void Open(Action<string> onName)
        {
            if (s_Open != null && s_Open.panel != null) return;
            VisualElement backdrop = Ui.Box("os-modal-backdrop");
            var panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.AddToClassList("os-modal-narrow");
            panel.Add(Ui.Text("Name for your content", "os-h2"));
            panel.Add(Ui.Text("The name is part of your content's id, so it is shared with whatever you share. Leave it empty for a random one.", "os-note"));
            var field = new TextField { value = string.Empty, maxLength = 40 };
            field.name = "content.name.field"; // for scripted runs (-osuiscript)
            panel.Add(field);

            void Close()
            {
                EscLadder.Leave(backdrop);
                backdrop.RemoveFromHierarchy();
                s_Open = null;
            }

            void Ok()
            {
                string name = field.value;
                Close();
                onName?.Invoke(name);
            }

            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Ok();
                else if (e.keyCode == KeyCode.Escape) Close();
            }, TrickleDown.TrickleDown);
            // TRANSLATORS: A button label in the content name dialog (element os-quiet). Short text: keep the translation short too
            Button cancel = Ui.Button("Cancel", Close, "os-quiet");
            cancel.name = "content.name.cancel";
            // TRANSLATORS: A button label in the content name dialog (element os-primary). Short text: keep the translation short too
            Button ok = Ui.Button("OK", Ok, "os-primary");
            ok.name = "content.name.ok";
            panel.Add(Ui.Box("os-footer").With(cancel, ok));
            backdrop.Add(panel);
            HudLayout.ModalRoot().Add(backdrop);
            s_Open = backdrop;
            EscLadder.Join(backdrop, EscRung.Modal, () =>
            {
                Close();
                return true;
            });
            field.schedule.Execute(() => field.Focus());
        }
    }
}
