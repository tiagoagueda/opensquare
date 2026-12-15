namespace OpenSquare.Core.Rendering
{
    /// <summary>
    /// When a view drawn from the roads and their lanes together (overhead wires through
    /// junctions, third-rail gaps at switches) is built again (issue #1124). The lanes are
    /// rebuilt a tick after a road edit, so a view that builds on either change built the
    /// whole map twice per edit, the first time with the old lanes. This waits while the
    /// lanes are behind the roads (built from an older road version), at most
    /// <see cref="MaxFrames"/> frames (no tick runs while the game is paused), then builds once.
    /// </summary>
    public sealed class LaneLag
    {
        /// <summary>The most frames a road edit waits for its lanes before the view is built anyway.</summary>
        public const int MaxFrames = 8;

        int m_WaitingSince = -1;

        /// <summary>Whether a change is waiting for the lanes.</summary>
        public bool Waiting => m_WaitingSince >= 0;

        /// <summary>
        /// Whether to build now, in frame <paramref name="frame"/>: the roads differ from what the view was
        /// built from (<paramref name="roadsChanged"/>) or the lanes do (<paramref name="lanesChanged"/>), and
        /// the lanes are or are not yet built from the roads as they are now (<paramref name="lanesBehind"/>).
        /// </summary>
        public bool ShouldBuild(bool roadsChanged, bool lanesChanged, bool lanesBehind, int frame)
        {
            if (!roadsChanged && !lanesChanged)
            {
                m_WaitingSince = -1;
                return false;
            }

            if (lanesBehind)
            {
                if (m_WaitingSince < 0 || frame < m_WaitingSince) m_WaitingSince = frame;
                if (frame - m_WaitingSince < MaxFrames) return false;
            }

            m_WaitingSince = -1;
            return true;
        }
    }
}
