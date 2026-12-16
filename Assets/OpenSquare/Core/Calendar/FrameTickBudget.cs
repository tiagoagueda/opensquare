namespace OpenSquare.Core.Calendar
{
    /// <summary>
    /// How long one frame may go on running simulation ticks (issue #635). At
    /// the fast speeds (8×, 16×) a city whose ticks are slow cannot have every
    /// tick the speed asks for without stalling the picture, and a slower frame
    /// asks for more ticks still. So after <see cref="GuaranteedTicks"/> a
    /// frame stops once its ticks have taken <see cref="Seconds"/>, and the
    /// game runs slower than asked instead. It changes only how many ticks a
    /// frame runs, never what a tick does, so it cannot desync a replay or a
    /// multiplayer game.
    /// </summary>
    public static class FrameTickBudget
    {
        /// <summary>Real time a frame's ticks may take: with rendering, about 30 frames a second (docs/PERFORMANCE.md).</summary>
        public const double Seconds = 0.020;

        /// <summary>Ticks a frame always may run, whatever they take: all that 1× ever asks for.</summary>
        public const int GuaranteedTicks = 4;

        /// <summary>
        /// Real time a frame spends on ticks when a tool runs the simulation
        /// flat out (the scenario town builder, #652): above 0, every frame
        /// runs ticks for this long whatever the speed asks for, so the
        /// calendar goes as fast as the machine can take it and the picture
        /// is drawn a few times a second. 0, the game's own pace, by default.
        /// Like the rest it changes only how many ticks a frame runs.
        /// </summary>
        public static double FlatOutSeconds { get; set; }

        /// <summary>Whether a tool runs the simulation flat out (<see cref="FlatOutSeconds"/>).</summary>
        public static bool FlatOut => FlatOutSeconds > 0;

        /// <summary>Whether a frame that has run <paramref name="ticksRun"/> ticks in <paramref name="elapsedSeconds"/> may run another.</summary>
        public static bool MayRunAnother(int ticksRun, double elapsedSeconds) =>
            FlatOut ? ticksRun < 1 || elapsedSeconds < FlatOutSeconds : ticksRun < GuaranteedTicks || elapsedSeconds < Seconds;
    }
}
