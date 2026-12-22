using System;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// How many frames the game draws when nobody is looking (issue #1268). Two player settings:
    /// <list type="bullet">
    /// <item><b>In the background</b>: while another window is in front, at most
    /// <see cref="Inputs.BackgroundRate"/> frames a second (off, 5, 15 or 30; 15 by default, as #1013 had it).</item>
    /// <item><b>When paused and idle</b>: in a paused city where neither the mouse, the keyboard nor the camera has
    /// moved for <see cref="IdleAfterSeconds"/>, the game runs at most <see cref="IdleLoopMaxRate"/> frames a second
    /// and draws about <see cref="IdleRenderRate"/> of them (Unity's <c>OnDemandRendering.renderFrameInterval</c>);
    /// any input or camera move draws every frame again at once.</item>
    /// </list>
    /// Neither applies in a multiplayer session (every machine must keep up with the ticks), a scripted run, or
    /// while something the player watches is busy. Unity-free: the frame pacer gathers the inputs and puts the
    /// <see cref="Pace"/> in force. Tested in .NET.
    /// </summary>
    public static class FramePacing
    {
        /// <summary>The choices of "In the background", frames a second; 0 for no cap.</summary>
        public static readonly int[] BackgroundRates = { 0, 5, 15, 30 };

        public const int DefaultBackgroundRate = 15;

        /// <summary>No input or camera move for this long, paused, and the game is idle.</summary>
        public const float IdleAfterSeconds = 1f;

        /// <summary>About how many frames a second are drawn while idle.</summary>
        public const int IdleRenderRate = 20;

        /// <summary>
        /// While idle the game loop runs at most this many times a second, so input is still read
        /// promptly but an uncapped game, or a 144 Hz screen, stops spinning.
        /// </summary>
        public const int IdleLoopMaxRate = 60;

        /// <summary>The screen's refresh rate when the system does not say.</summary>
        public const int UnknownRefreshRate = 60;

        public enum Mode
        {
            /// <summary>The player's own frame cap and vertical sync, every frame drawn.</summary>
            Normal,

            /// <summary>Another window is in front: a low frame cap.</summary>
            Background,

            /// <summary>Paused and nobody touching anything: fewer frames drawn.</summary>
            Idle,
        }

        public struct Inputs
        {
            /// <summary>The game's window is in front.</summary>
            public bool Focused;

            /// <summary>The simulation is paused.</summary>
            public bool Paused;

            /// <summary>A city is open (not the main menu or a loading screen).</summary>
            public bool InCity;

            /// <summary>Real seconds since the last input, camera move, window resize or focus change.</summary>
            public float IdleSeconds;

            /// <summary>A multiplayer session: never slow down, every machine must keep up with the ticks.</summary>
            public bool Multiplayer;

            /// <summary>A scripted run (any <c>-os…</c> switch) or a batch run.</summary>
            public bool Scripted;

            /// <summary>Something that must keep its own pace: the scenario town builder (#652).</summary>
            public bool BuilderBusy;

            /// <summary>Something the player watches is moving or being captured: a screenshot, a tutorial, an import, fireworks.</summary>
            public bool Animating;

            /// <summary>The "In the background" setting, frames a second; 0 for off.</summary>
            public int BackgroundRate;

            /// <summary>The "When paused and idle" setting: reduce.</summary>
            public bool ReduceIdle;

            /// <summary>The player's frame cap, frames a second; 0 for none.</summary>
            public int FrameRateCap;

            /// <summary>The player's vertical sync.</summary>
            public bool VSync;

            /// <summary>The screen's refresh rate, Hz; 0 or less when unknown.</summary>
            public double RefreshRate;
        }

        /// <summary>What to put in force: <c>Application.targetFrameRate</c>, <c>QualitySettings.vSyncCount</c> and <c>OnDemandRendering.renderFrameInterval</c>.</summary>
        public readonly struct Pace : IEquatable<Pace>
        {
            public Pace(Mode mode, int targetFrameRate, int vSyncCount, int renderInterval)
            {
                Mode = mode;
                TargetFrameRate = targetFrameRate;
                VSyncCount = vSyncCount;
                RenderInterval = renderInterval;
            }

            public Mode Mode { get; }

            /// <summary>Frames a second, or -1 for the platform's own (uncapped on desktop).</summary>
            public int TargetFrameRate { get; }

            public int VSyncCount { get; }

            /// <summary>1 draws every frame; n draws one in n.</summary>
            public int RenderInterval { get; }

            public bool Equals(Pace other) => Mode == other.Mode && TargetFrameRate == other.TargetFrameRate && VSyncCount == other.VSyncCount && RenderInterval == other.RenderInterval;

            public override bool Equals(object obj) => obj is Pace p && Equals(p);

            public override int GetHashCode() => ((((int)Mode * 397) ^ TargetFrameRate) * 397 ^ VSyncCount) * 397 ^ RenderInterval;

            public override string ToString() => $"{Mode}: {TargetFrameRate} fps, vsync {VSyncCount}, draw 1 in {RenderInterval}";
        }

        /// <summary>A saved "In the background" value that is one of <see cref="BackgroundRates"/>; anything else (an edited file) the default.</summary>
        public static int CleanBackgroundRate(int rate) => Array.IndexOf(BackgroundRates, rate) >= 0 ? rate : DefaultBackgroundRate;

        /// <summary>True for a run with any of the game's developer or automation switches (<c>-os…</c>), as <see cref="ScreenStart.AtStart"/> reads them.</summary>
        public static bool IsScriptedRun(string[] arguments)
        {
            foreach (string a in arguments ?? Array.Empty<string>())
            {
                if (a != null && a.StartsWith("-os", StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }

        /// <summary>The player's own pace: their cap and vertical sync, every frame drawn.</summary>
        public static Pace Normal(int frameRateCap, bool vSync) => new Pace(Mode.Normal, frameRateCap > 0 ? frameRateCap : -1, vSync ? 1 : 0, 1);

        /// <summary>The pace for these inputs.</summary>
        public static Pace Decide(in Inputs i)
        {
            Pace normal = Normal(i.FrameRateCap, i.VSync);
            if (i.Multiplayer || i.Scripted || i.BuilderBusy) return normal;

            int background = CleanBackgroundRate(i.BackgroundRate);
            if (!i.Focused && background > 0) return new Pace(Mode.Background, background, 0, 1);

            if (!i.ReduceIdle || !i.Paused || !i.InCity || i.Animating || i.IdleSeconds < IdleAfterSeconds) return normal;

            int loop = Math.Min(PlayerRate(i), IdleLoopMaxRate);
            int interval = Math.Max(1, (loop + IdleRenderRate - 1) / IdleRenderRate);
            return new Pace(Mode.Idle, loop, 0, interval);
        }

        /// <summary>
        /// How many frames a second the player's settings give: the screen's rate with vertical sync, else the
        /// cap, else (uncapped) as many as the machine can, which counts as <see cref="IdleLoopMaxRate"/> here.
        /// </summary>
        public static int PlayerRate(in Inputs i)
        {
            // With vertical sync Unity ignores the frame cap: the screen sets the pace.
            if (i.VSync) return i.RefreshRate >= 1 ? (int)Math.Round(i.RefreshRate) : UnknownRefreshRate;

            return i.FrameRateCap > 0 ? i.FrameRateCap : IdleLoopMaxRate;
        }
    }
}
