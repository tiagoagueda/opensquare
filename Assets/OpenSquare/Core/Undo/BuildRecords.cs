namespace OpenSquare.Core.Undo
{
    /// <summary>
    /// The rules of a build's record (issue #902): the calendar millisecond a
    /// utility line or facility, a stop, a depot or a car park was built and
    /// what the city paid for it, as the roads keep theirs. Undo (issue #484)
    /// takes back only what was built at the millisecond it names, and gives
    /// back what was paid. Something saved before the record was kept loads
    /// as <see cref="Unknown"/>: it cannot be undone. Plain data, so it is
    /// tested without the game.
    /// </summary>
    public static class BuildRecords
    {
        /// <summary>The build day or the price is not known (saved before #902, or not built by a player's tool).</summary>
        public const long Unknown = -1L;

        /// <summary>How near, metres, a piece must stand to where it was built to be the one an undo names.</summary>
        public const float Reach = 0.5f;

        /// <summary>Whether something built at <paramref name="recordedMs"/> is the build an undo of <paramref name="builtMs"/> names.</summary>
        public static bool Undoable(long recordedMs, long builtMs) => recordedMs != Unknown && recordedMs >= 0 && recordedMs == builtMs;

        /// <summary>What undoing gives back: all that was paid; nothing in the scenario editor or when the price is not known.</summary>
        public static long Refund(long paidCents, bool editor) => editor || paidCents <= 0 ? 0 : paidCents;

        /// <summary>Whether two points on the ground lie within <see cref="Reach"/> of each other.</summary>
        public static bool Near(float ax, float az, float bx, float bz)
        {
            float dx = ax - bx, dz = az - bz;
            return dx * dx + dz * dz <= Reach * Reach;
        }

        /// <summary>Whether a line from (ax, az) to (bx, bz) has the ends (px, pz) and (qx, qz), either way round.</summary>
        public static bool SameEnds(float ax, float az, float bx, float bz, float px, float pz, float qx, float qz) =>
            (Near(ax, az, px, pz) && Near(bx, bz, qx, qz)) || (Near(ax, az, qx, qz) && Near(bx, bz, px, pz));
    }
}
