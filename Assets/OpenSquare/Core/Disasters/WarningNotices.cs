namespace OpenSquare.Core.Disasters
{
    /// <summary>
    /// Who posts a disaster's notice (issue #829): a kind that posts its own notices
    /// (<see cref="DisasterKind.PostsOwnNotices"/>) has exactly one warning notice, placed by the kind, so neither the
    /// scheduler's generic notices nor the warning system's own add a second. A kind without that gets the generic ones. Pure.
    /// </summary>
    public static class WarningNotices
    {
        /// <summary>Whether the scheduler posts the generic warning, strike and over notices of a disaster of this kind.</summary>
        public static bool SchedulerPosts(DisasterKind kind) => kind != null && !kind.PostsOwnNotices;

        /// <summary>Whether the warning system posts "No warning" for a hazard that struck unwarned, of a disaster of this kind (null when it has none).</summary>
        public static bool UnwarnedPosts(string hazard, DisasterKind kind) =>
            WarningRules.SensedLeadSeconds(hazard) > 0 && (kind == null || !kind.PostsOwnNotices);

        /// <summary>Whether the warning system posts the "warning out" notice of a warning: only one with no disaster behind it (a sensor's, say).</summary>
        public static bool IssuedPosts(bool hasDisaster, long disasterId) => !hasDisaster && disasterId == 0;
    }
}
