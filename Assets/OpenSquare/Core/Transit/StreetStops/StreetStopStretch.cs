using System;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Where a street stop drawn with a click goes along its street (#1401): the usual length round the pointer, moved along
    /// the street rather than cut where the street's end, a junction or the ramps leave no room on one side. Unity-free.
    /// </summary>
    public static class StreetStopStretch
    {
        /// <summary>A stretch cut by less than this is as asked, m.</summary>
        public const float Slack = 0.01f;

        /// <summary>
        /// The stretch <paramref name="from"/> to <paramref name="to"/> moved, at its whole length, to start or end where the
        /// plan cut it (<paramref name="plannedFrom"/>, <paramref name="plannedTo"/>). False when it was not cut, or at both
        /// ends: the street has no room for it either way. The moved stretch is planned again, which cuts it where the street
        /// is too short.
        /// </summary>
        public static bool TryMove(float from, float to, float plannedFrom, float plannedTo, out float movedFrom, out float movedTo)
        {
            movedFrom = from;
            movedTo = to;
            float length = to - from;
            bool atStart = plannedFrom > from + Slack, atEnd = plannedTo < to - Slack;
            if (!(length > 0f) || atStart == atEnd) return false;
            if (atStart)
            {
                movedFrom = plannedFrom;
                movedTo = plannedFrom + length;
            }
            else
            {
                movedTo = plannedTo;
                movedFrom = Math.Max(0f, plannedTo - length);
            }

            return true;
        }
    }
}
