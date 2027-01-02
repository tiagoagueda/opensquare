using System;
using System.Collections.Generic;
using OpenSquare.Core.Keys;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Reads the keyboard through the key map (issues #485, #486): code asks whether an action was pressed by its
    /// id (<see cref="KeyIds"/>), and the key is whatever <see cref="KeyBindings.Current"/> says it is. The
    /// modifiers must match the key's own: a plain key does not answer to Ctrl or Alt held, and Shift only
    /// changes it for a key that names Shift or an action that lets it pass (<see cref="KeyAction.AnyShift"/>).
    /// </summary>
    public static class KeyInput
    {
        static readonly Dictionary<string, Key> s_Keys = new Dictionary<string, Key>(StringComparer.Ordinal);

        /// <summary>Whether the action's key went down this frame. <paramref name="keyboard"/> defaults to the current one.</summary>
        public static bool Pressed(string id, Keyboard keyboard = null)
        {
            keyboard ??= Keyboard.current;
            if (keyboard == null || HeldBack(id)) return false;
            KeyAction action = KeyMap.Find(id);
            if (action == null) return false;
            KeyChord chord = KeyBindings.Current.ChordOf(action);
            if (chord.IsEmpty || !Modifiers(keyboard, chord, action.AnyShift)) return false;
            if (!TryKey(chord.Key, out Key key)) return false;
            if (keyboard[key].wasPressedThisFrame) return true;
            return key == Key.Enter && keyboard.numpadEnterKey.wasPressedThisFrame;
        }

        /// <summary>Whether the action's key is held now (Shift and the modifiers as for <see cref="Pressed"/>).</summary>
        public static bool Held(string id, Keyboard keyboard = null)
        {
            keyboard ??= Keyboard.current;
            if (keyboard == null || HeldBack(id)) return false;
            KeyAction action = KeyMap.Find(id);
            if (action == null) return false;
            KeyChord chord = KeyBindings.Current.ChordOf(action);
            return !chord.IsEmpty && Modifiers(keyboard, chord, action.AnyShift) && TryKey(chord.Key, out Key key) && keyboard[key].isPressed;
        }

        // The pause menu holds the game (#1995).
        static bool HeldBack(string id) => ToolCoordinator.MenuOpen && !KeyMap.ActsUnderPauseMenu(id);

        static bool Modifiers(Keyboard keyboard, KeyChord chord, bool anyShift) =>
            keyboard.ctrlKey.isPressed == chord.Ctrl &&
            keyboard.altKey.isPressed == chord.Alt &&
            (chord.Shift ? keyboard.shiftKey.isPressed : anyShift || !keyboard.shiftKey.isPressed);

        static bool TryKey(string name, out Key key)
        {
            if (s_Keys.TryGetValue(name, out key)) return true;
            if (!Enum.TryParse(name, false, out key)) return false;
            s_Keys[name] = key;
            return true;
        }

        /// <summary>The key as the player reads it, "Shift+1", for a tooltip or a hint; empty for an unknown action.</summary>
        public static string Display(string id) => KeyBindings.Current.ChordOf(id).Display();

        /// <summary>The key to press, as a console script names it ("Digit1"), or null.</summary>
        public static Key? KeyOf(string id) => TryKey(KeyBindings.Current.ChordOf(id).Key, out Key key) ? key : (Key?)null;

        /// <summary>Whether Shift is held now: for a tool that reads it itself after <see cref="Pressed"/> (the other way, a bigger step).</summary>
        public static bool Shift(Keyboard keyboard = null) => (keyboard ?? Keyboard.current)?.shiftKey.isPressed ?? false;
    }
}
