using System;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// What the game does with the screen mode and size when it starts (#1220). The window opens in whatever
    /// Unity remembers from the last run, which is windowed after any run given <c>-screen-fullscreen 0</c> or a
    /// size. So the game's own full-screen setting is put in force at start, unless the launch itself says what
    /// the screen is (Unity's <c>-screen-fullscreen</c>, <c>-screen-width</c>, <c>-screen-height</c>,
    /// <c>-popupwindow</c>), or it is a batch-mode or scripted run, where setting the screen size can hang
    /// Direct3D 11 (#908). Unity-free, tested in .NET.
    /// </summary>
    public static class ScreenStart
    {
        public enum Kind
        {
            /// <summary>Leave the screen as it is.</summary>
            Leave,

            /// <summary>A window: only the mode changes, the window keeps its size.</summary>
            Windowed,

            /// <summary>Full screen at the saved resolution.</summary>
            FullScreenAtSize,

            /// <summary>Full screen at the monitor's native resolution.</summary>
            FullScreenNative,
        }

        public readonly struct Plan
        {
            public Plan(Kind kind, int width, int height)
            {
                Kind = kind;
                Width = width;
                Height = height;
            }

            public Kind Kind { get; }

            /// <summary>The resolution for <see cref="Kind.FullScreenAtSize"/>, else 0.</summary>
            public int Width { get; }

            public int Height { get; }

            public bool Applies => Kind != Kind.Leave;
        }

        static readonly string[] s_ScreenSwitches = { "-screen-fullscreen", "-screen-width", "-screen-height", "-popupwindow" };

        /// <summary>The screen choice of the settings page's checkbox: what the settings say, always applied.</summary>
        public static Plan FromSettings(bool fullscreen, int width, int height)
        {
            if (!fullscreen) return new Plan(Kind.Windowed, 0, 0);
            return width > 0 && height > 0 ? new Plan(Kind.FullScreenAtSize, width, height) : new Plan(Kind.FullScreenNative, 0, 0);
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
        public static Plan AtStart(string[] arguments, bool batchMode, bool fullscreen, int width, int height)
        {
            if (batchMode || CommandLineSetsScreen(arguments)) return new Plan(Kind.Leave, 0, 0);
            foreach (string a in arguments ?? Array.Empty<string>())
            {
                if (a != null && a.StartsWith("-os", StringComparison.OrdinalIgnoreCase)) return new Plan(Kind.Leave, 0, 0);
            }

            return FromSettings(fullscreen, width, height);
        }
    }
}
