using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Setup
{
    /// <summary>How the game fills the screen (#1268). Saved by number: keep the numbers.</summary>
    public enum WindowMode
    {
        /// <summary>A window without a border that covers the whole monitor (Unity's FullScreenWindow). The default.</summary>
        Borderless = 0,

        /// <summary>A window with a border; it keeps its size.</summary>
        Windowed = 1,

        /// <summary>The monitor switches to the game's resolution and refresh rate (Unity's ExclusiveFullScreen). Windows only.</summary>
        Exclusive = 2,

        /// <summary>A window with a border, maximized (Unity's MaximizedWindow). Windows and macOS only.</summary>
        Maximized = 3,
    }

    /// <summary>The desktop the game runs on, as far as window modes care.</summary>
    public enum ScreenPlatform
    {
        Windows,
        MacOS,
        Linux,
    }

    /// <summary>
    /// What the game does with the screen mode, size, refresh rate and monitor, at start and from the settings page
    /// (#1220, #1268). The window opens in whatever Unity remembers from the last run, which is windowed after any run
    /// given <c>-screen-fullscreen 0</c> or a size. So the game's own window mode is put in force at start, unless the
    /// launch itself says what the screen is (Unity's <c>-screen-fullscreen</c>, <c>-screen-width</c>,
    /// <c>-screen-height</c>, <c>-popupwindow</c>), or it is a batch-mode or scripted run, where setting the screen size
    /// can hang Direct3D 11 (#908). Unity-free, tested in .NET; monitors are plain names in the order Unity lists them.
    /// </summary>
    public static class ScreenStart
    {
        public enum Kind
        {
            /// <summary>Leave the screen as it is.</summary>
            Leave,

            /// <summary>A window: only the mode changes, the window keeps its size.</summary>
            Windowed,

            /// <summary>Full screen (<see cref="Plan.Mode"/> says borderless or exclusive) at the saved resolution.</summary>
            FullScreenAtSize,

            /// <summary>Full screen at the monitor's native resolution.</summary>
            FullScreenNative,

            /// <summary>A maximized window.</summary>
            Maximized,
        }

        /// <summary>The screen settings as saved.</summary>
        public readonly struct Choice
        {
            public Choice(WindowMode mode, int width, int height, int refreshNumerator = 0, int refreshDenominator = 0,
                string monitorName = null, int monitorIndex = -1)
            {
                Mode = mode;
                Width = width;
                Height = height;
                RefreshNumerator = refreshNumerator;
                RefreshDenominator = refreshDenominator;
                MonitorName = monitorName ?? string.Empty;
                MonitorIndex = monitorIndex;
            }

            public WindowMode Mode { get; }
            public int Width { get; }
            public int Height { get; }
            public int RefreshNumerator { get; }
            public int RefreshDenominator { get; }
            public string MonitorName { get; }
            public int MonitorIndex { get; }
        }

        public readonly struct Plan
        {
            public Plan(Kind kind, WindowMode mode, int width, int height, int refreshNumerator, int refreshDenominator, int monitorIndex)
            {
                Kind = kind;
                Mode = mode;
                Width = width;
                Height = height;
                RefreshNumerator = refreshNumerator;
                RefreshDenominator = refreshDenominator;
                MonitorIndex = monitorIndex;
            }

            public Kind Kind { get; }

            /// <summary>The window mode in force: for the full-screen kinds, borderless or exclusive.</summary>
            public WindowMode Mode { get; }

            /// <summary>The resolution for <see cref="Kind.FullScreenAtSize"/>, else 0.</summary>
            public int Width { get; }

            public int Height { get; }

            /// <summary>The refresh rate as a fraction (Hz = numerator / denominator), only in exclusive full screen; else 0: the monitor's own.</summary>
            public int RefreshNumerator { get; }

            public int RefreshDenominator { get; }

            public bool HasRefreshRate => RefreshNumerator > 0 && RefreshDenominator > 0;

            /// <summary>The monitor to move the window to first, by its place in the list; -1 to stay where the window is.</summary>
            public int MonitorIndex { get; }

            public bool Applies => Kind != Kind.Leave;
        }

        static readonly Plan s_Leave = new Plan(Kind.Leave, WindowMode.Borderless, 0, 0, 0, 0, -1);

        static readonly string[] s_ScreenSwitches = { "-screen-fullscreen", "-screen-width", "-screen-height", "-popupwindow" };

        /// <summary>True when <paramref name="platform"/> has <paramref name="mode"/>: exclusive only on Windows, maximized on Windows and macOS.</summary>
        public static bool Offers(WindowMode mode, ScreenPlatform platform)
        {
            switch (mode)
            {
                case WindowMode.Borderless:
                case WindowMode.Windowed:
                    return true;
                case WindowMode.Exclusive:
                    return platform == ScreenPlatform.Windows;
                case WindowMode.Maximized:
                    return platform == ScreenPlatform.Windows || platform == ScreenPlatform.MacOS;
                default:
                    return false;
            }
        }

        /// <summary>
        /// The mode put in force: a mode this platform lacks becomes the nearest it has (exclusive → borderless,
        /// maximized → windowed), and an unknown number the default.
        /// </summary>
        public static WindowMode Effective(WindowMode mode, ScreenPlatform platform)
        {
            if (Offers(mode, platform)) return mode;
            return mode == WindowMode.Maximized ? WindowMode.Windowed : WindowMode.Borderless;
        }

        /// <summary>A saved mode with a number no version wrote becomes the default.</summary>
        public static WindowMode Clean(WindowMode mode) => Enum.IsDefined(typeof(WindowMode), mode) ? mode : WindowMode.Borderless;

        /// <summary>
        /// The window mode of a settings file. Files from before #1268 have only the full-screen checkbox: on is
        /// borderless (what the checkbox did), off windowed. A file with the window mode keeps it.
        /// </summary>
        public static WindowMode Migrate(bool fileHasWindowMode, WindowMode saved, bool legacyFullscreen)
        {
            if (fileHasWindowMode) return Clean(saved);
            return legacyFullscreen ? WindowMode.Borderless : WindowMode.Windowed;
        }

        /// <summary>The settings file's key for the window mode (the field's name in UserSettings).</summary>
        public const string WindowModeKey = "WindowMode";

        /// <summary>True when a settings file's JSON has the window mode: files from before #1268 have only "Fullscreen".</summary>
        public static bool HasWindowMode(string json) => json != null && json.Contains("\"" + WindowModeKey + "\"");

        /// <summary>
        /// The saved monitor among those connected (<paramref name="monitors"/>, names in Unity's order): the one with the
        /// saved name (the one at the saved place when several share it); with no name saved, the saved place. -1 (stay
        /// where the window opens: the main monitor) with none saved, with one monitor, or when the saved one is gone.
        /// </summary>
        public static int PickMonitor(IReadOnlyList<string> monitors, string savedName, int savedIndex)
        {
            if (monitors == null || monitors.Count <= 1) return -1;
            if (!string.IsNullOrEmpty(savedName))
            {
                if (savedIndex >= 0 && savedIndex < monitors.Count && monitors[savedIndex] == savedName) return savedIndex;
                for (int i = 0; i < monitors.Count; i++)
                {
                    if (monitors[i] == savedName) return i;
                }

                return -1; // gone
            }

            return savedIndex >= 0 && savedIndex < monitors.Count ? savedIndex : -1;
        }

        /// <summary>The screen choice of the settings page: what the settings say, always applied.</summary>
        public static Plan FromSettings(in Choice choice, ScreenPlatform platform, IReadOnlyList<string> monitors)
        {
            int monitor = PickMonitor(monitors, choice.MonitorName, choice.MonitorIndex);
            WindowMode mode = Effective(Clean(choice.Mode), platform);
            switch (mode)
            {
                case WindowMode.Windowed:
                    return new Plan(Kind.Windowed, mode, 0, 0, 0, 0, monitor);
                case WindowMode.Maximized:
                    return new Plan(Kind.Maximized, mode, 0, 0, 0, 0, monitor);
            }

            // The refresh rate only matters when the monitor itself switches mode: exclusive full screen.
            bool refresh = mode == WindowMode.Exclusive && choice.RefreshNumerator > 0 && choice.RefreshDenominator > 0;
            int numerator = refresh ? choice.RefreshNumerator : 0;
            int denominator = refresh ? choice.RefreshDenominator : 0;
            return choice.Width > 0 && choice.Height > 0
                ? new Plan(Kind.FullScreenAtSize, mode, choice.Width, choice.Height, numerator, denominator, monitor)
                : new Plan(Kind.FullScreenNative, mode, 0, 0, numerator, denominator, monitor);
        }

        /// <summary>True when the command line sets the screen itself.</summary>
        public static bool CommandLineSetsScreen(string[] arguments)
        {
            foreach (string a in arguments ?? Array.Empty<string>())
            {
                if (a == null) continue;
                foreach (string s in s_ScreenSwitches)
                {
                    if (string.Equals(a, s, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The plan at start-up: <see cref="Kind.Leave"/> in batch mode, with a screen switch on the command line,
        /// or with any of the game's developer or automation switches (<c>-os…</c>: scripted runs and offscreen
        /// shots); else what the settings say.
        /// </summary>
        public static Plan AtStart(string[] arguments, bool batchMode, in Choice choice, ScreenPlatform platform, IReadOnlyList<string> monitors)
        {
            if (batchMode || CommandLineSetsScreen(arguments)) return s_Leave;
            foreach (string a in arguments ?? Array.Empty<string>())
            {
                if (a != null && a.StartsWith("-os", StringComparison.OrdinalIgnoreCase)) return s_Leave;
            }

            return FromSettings(choice, platform, monitors);
        }
    }
}
