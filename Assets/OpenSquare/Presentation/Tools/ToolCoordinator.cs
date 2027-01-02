using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>The two states of the hand (issue #465).</summary>
    public enum HandState
    {
        /// <summary>No tool: a click inspects.</summary>
        Look,

        /// <summary>A tool in hand: drags build, a click on something built edits it.</summary>
        Build,
    }

    /// <summary>
    /// Keeps tools from fighting: only one is active at a time, and none acts on
    /// clicks that land on a tool panel.
    /// </summary>
    public static class ToolCoordinator
    {
        public static event Action<object> Activated;

        /// <summary>
        /// Set by the game UI: whether a screen position (origin bottom left) is
        /// over one of its panels. Tools ignore clicks there.
        /// </summary>
        public static Func<Vector2, bool> PointerOverUi;

        /// <summary>
        /// True while the game UI (the HUD) is up. It shows the tool buttons and
        /// each tool's hint; tools draw no IMGUI of their own.
        /// </summary>
        public static bool GameUiShowsToolbar;

        /// <summary>
        /// True while the player types in a text field (the console, a search
        /// box): keyboard shortcuts and camera keys are ignored meanwhile.
        /// </summary>
        public static bool TextInputActive;

        /// <summary>
        /// True while the pause menu or one of its pages is open, set by the game UI: the game's keys wait meanwhile
        /// (<see cref="Core.Keys.KeyMap.ActsUnderPauseMenu"/>, issue #1995).
        /// </summary>
        public static bool MenuOpen;

        /// <summary>
        /// True while a tool that works on the map is in hand, set by the game
        /// UI each frame. At night the view is lit for building meanwhile
        /// (<see cref="Sky.NightWork"/>, issue #596).
        /// </summary>
        public static bool ToolInHand;

        /// <summary>
        /// True while a tool that puts up buildings or lays roads or tracks is in hand, set by the game UI each frame: the
        /// lines round dangerous goods are drawn meanwhile (<see cref="Transport.FreightZoneOverlay"/>, #1363).
        /// </summary>
        public static bool BuildsInHand;

        /// <summary>
        /// The hand (issue #465), set by the game UI each frame: Look while no
        /// tool that takes clicks on the city is in hand, so a click inspects;
        /// Build while one is, so drags build and a click on something built
        /// edits it. Esc steps back towards Look (<see cref="EscLadder"/>).
        /// </summary>
        public static HandState Hand { get; set; }

        /// <summary>
        /// True when no Ctrl or Alt is held, so a plain shortcut (a digit for a tool) may act;
        /// Ctrl and Alt with a digit save and recall camera bookmarks.
        /// </summary>
        public static bool PlainKeys(Keyboard keyboard) =>
            keyboard != null && !keyboard.ctrlKey.isPressed && !keyboard.altKey.isPressed;

        /// <summary>The tool taken up last; whether it is still in hand is <see cref="ToolInHand"/>.</summary>
        public static object Latest { get; private set; }

        public static void Activate(object tool)
        {
            Latest = tool;
            Activated?.Invoke(tool);
        }

        /// <summary>Whether a screen position (origin bottom left, as the Input System reports it) is over a panel.</summary>
        public static bool IsOverPanel(Vector2 screen)
        {
            return PointerOverUi != null && PointerOverUi(screen);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Activated = null;
            Latest = null;
            PointerOverUi = null;
            GameUiShowsToolbar = false;
            TextInputActive = false;
            MenuOpen = false;
            ToolInHand = false;
            BuildsInHand = false;
            Hand = HandState.Look;
            EscLadder.Clear();
        }
    }
}
