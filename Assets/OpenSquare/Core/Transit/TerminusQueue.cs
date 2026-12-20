namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Vehicles of a line standing at the same terminus for their departure (#1332): they leave a headway
    /// after the one before, the first to come first, so none stands there for good while another that
    /// came later takes every departure. Ticks only; nothing of Unity.
    /// </summary>
    public static class TerminusQueue
    {
        /// <summary>Whether a vehicle that came at <paramref name="arrivedA"/>, number <paramref name="a"/> of its line, leaves before another.</summary>
        public static bool Before(ulong arrivedA, int a, ulong arrivedB, int b) => arrivedA != arrivedB ? arrivedA < arrivedB : a < b;

        /// <summary>The tick the next departure is due: a headway after the last one, or now when none has left yet or it is past.</summary>
        public static ulong Due(ulong? last, int headwaySeconds, int ticksPerSecond, ulong now)
        {
            if (last == null || headwaySeconds <= 0) return now;
            ulong due = last.Value + (ulong)headwaySeconds * (ulong)ticksPerSecond;
            return due > now ? due : now;
        }
    }
}
