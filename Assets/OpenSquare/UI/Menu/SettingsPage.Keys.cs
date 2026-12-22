using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    public static partial class SettingsPage
    {
        // ---------- Keys ----------

        /// <summary>The action waiting for the player's next key, or null (issue #486).</summary>
        static string s_KeyCapturing;

        /// <summary>
        /// Every action of the key map with its key, to change it (issues #485, #486). A click on a key waits for
        /// the next one (Esc leaves it as it was); two actions on one key are marked, and can still be kept. A
        /// key changed is saved at once, in <see cref="UserSettings.KeyOverrides"/>; Reset puts the defaults back.
        /// </summary>
        static void BuildKeys(VisualElement scroll)
        {
            scroll.Clear();
            s_KeyCapturing = null;
            Fill(scroll);
        }

        static void Fill(VisualElement scroll)
        {
            UserSettings settings = UserSettings.Current;
            KeyBindings bindings = KeyBindings.Current;
            var scrollView = scroll as ScrollView;
            float scrolled = scrollView != null ? scrollView.verticalScroller.value : 0f;
            scroll.Clear();
            void Rebuild()
            {
                Fill(scroll);
            }

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("KEYS", "os-h3"));
            scroll.Add(Ui.Text("Click a key, then press the one you want; Esc leaves it as it was. Plain digits belong to the tool in hand; Shift and a digit open a dock category.", "os-note"));

            int clashes = bindings.ClashCount();
            var top = Ui.Box("os-row");
            top.Add(Ui.Button("Reset all keys", () =>
            {
                settings.KeyOverrides = Array.Empty<string>();
                Changed();
                Rebuild();
            }));
            top.SetEnabled(bindings.AnyChanged);
            scroll.Add(top);
            if (clashes > 0)
            {
                // TRANSLATORS: A text in the settings page (element os-note). {0} is the clashes
                scroll.Add(Ui.Raw(Translations.T("Some actions share a key: {0}.", clashes), "os-note", "os-keys-clash"));
            }

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("DRAWING", "os-h3"));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Angle step", Ui.Segmented(new List<(int, string)> { (5, "5°"), (15, "15°"), (45, "45°") },
                () => settings.DrawSnapStep, v => { settings.DrawSnapStep = v; Changed(); })));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Length step", Ui.Segmented(new List<(int, string)> { (0, "Off"), (1, DisplayUnits.Length(1)), (5, DisplayUnits.Length(5)), (10, DisplayUnits.Length(10)) },
                () => settings.DrawLengthStep, v => { settings.DrawLengthStep = v; Changed(); })));
            scroll.Add(Ui.Field("Length and angle by the cursor", Check(() => settings.DrawReadout, v => settings.DrawReadout = v)));
            scroll.Add(Ui.Text("While drawing a road, rail, path, pipe or cable, hold Shift to snap its angle and length to the steps, and Alt to keep it straight on from the line before.", "os-note"));

            foreach (string context in KeyContexts.Order)
            {
                List<KeyAction> actions = KeyMap.All.Where(a => a.Context == context).ToList();
                if (actions.Count == 0) continue;
                scroll.Add(Ui.Text(KeyContexts.Heading(context), "os-h3"));
                foreach (KeyAction action in actions)
                {
                    scroll.Add(KeyRow(action, settings, bindings, Rebuild));
                    List<KeyAction> others = bindings.ClashesOf(action.Id);
                    if (others.Count > 0)
                    {
                        string names = string.Join(", ", others.Select(o => Translations.T(o.Name)));
                        // TRANSLATORS: A text in the settings page (element os-note). {0} is the names
                        scroll.Add(Ui.Raw(Translations.T("Also used by: {0}", names), "os-note", "os-keys-clash"));
                    }
                }
            }

            scroll.schedule.Execute(() =>
            {
                if (scrollView != null) scrollView.verticalScroller.value = scrolled;
            });
        }

        static VisualElement KeyRow(KeyAction action, UserSettings settings, KeyBindings bindings, Action rebuild)
        {
            KeyChord chord = bindings.ChordOf(action);
            var row = Ui.Box("os-row", "os-keys-row");
            var key = new Button { text = chord.Display() };
            key.AddToClassList("os-keys-key");
            if (!action.Wired)
            {
                // Read by its own code for now: shown so the keys that are free are clear, not yet changed here.
                key.SetEnabled(false);
                key.tooltip = Translations.T("This key cannot be changed yet.");
            }
            else
            {
                key.clicked += () => WaitForKey(action, key, settings, rebuild);
                key.tooltip = Translations.T("Click, then press the new key.");
            }

            if (bindings.IsChanged(action.Id))
            {
                key.AddToClassList("os-on");
            }

            var field = Ui.Field(action.Name, key);
            field.AddToClassList("os-grow");
            row.Add(field);
            if (action.Wired && bindings.IsChanged(action.Id))
            {
                // TRANSLATORS: A button label in the settings page. Short text: keep the translation short too
                var reset = Ui.Button("Reset", () =>
                {
                    KeyBindings fresh = KeyBindings.FromSettings(settings.KeyOverrides);
                    fresh.Reset(action.Id);
                    settings.KeyOverrides = fresh.ToSettings();
                    Changed();
                    rebuild();
                });
                // TRANSLATORS: A tooltip in the settings page. {0} is the display
                reset.tooltip = Translations.T("Back to the usual key: {0}", action.Default.Display());
                row.Add(reset);
            }

            return row;
        }

        static void WaitForKey(KeyAction action, Button key, UserSettings settings, Action rebuild)
        {
            if (s_KeyCapturing != null) return;
            s_KeyCapturing = action.Id;
            key.text = Translations.T("Press a key");
            key.AddToClassList("os-keys-waiting");
            ToolCoordinator.TextInputActive = true;   // the game's own keys stand still meanwhile
            IVisualElementScheduledItem poll = null;
            void Done()
            {
                poll?.Pause();
                s_KeyCapturing = null;
                ToolCoordinator.TextInputActive = false;
            }

            key.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (s_KeyCapturing == action.Id) Done();
            });
            poll = key.schedule.Execute(() =>
            {
                if (!TryReadKey(out KeyChord chord, out bool cancelled)) return;
                Done();
                if (!cancelled)
                {
                    KeyBindings fresh = KeyBindings.FromSettings(settings.KeyOverrides);
                    fresh.Rebind(action.Id, chord);
                    settings.KeyOverrides = fresh.ToSettings();
                    Changed();
                }

                rebuild();
            }).Every(20);
        }

        /// <summary>The key pressed this frame with the modifiers held, or Esc as a cancel; false while nothing was pressed.</summary>
        static bool TryReadKey(out KeyChord chord, out bool cancelled)
        {
            chord = default;
            cancelled = false;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return false;
            foreach (KeyControl control in keyboard.allKeys)
            {
                if (!control.wasPressedThisFrame) continue;
                Key code = control.keyCode;
                if (code == Key.Escape)
                {
                    cancelled = true;
                    return true;
                }

                string name = code.ToString();
                if (!KeyChord.IsKnownKey(name)) continue;   // a modifier alone, or a key that cannot be bound
                chord = new KeyChord(name, keyboard.ctrlKey.isPressed, keyboard.shiftKey.isPressed, keyboard.altKey.isPressed);
                return true;
            }

            return false;
        }
    }
}
