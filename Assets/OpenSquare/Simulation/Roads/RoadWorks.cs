using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Works on a road segment (#152): a new road being built, a rebuild, repairs
    /// (#154). From <see cref="StartMs"/> on the calendar for <see cref="Days"/>;
    /// the segment is closed meanwhile, all of it, or (phased works) half its
    /// cross-section at a time (<see cref="RoadWorksRules.ClosedStrips"/>). Night
    /// works (#1745) close it only in their hours of the night and leave it open
    /// by day (<see cref="Night"/>, <see cref="Open"/>). Removed
    /// when the works are done (<see cref="RoadWorksSystem"/>). Saved in the
    /// <c>core.roadworks</c> section.
    /// </summary>
    public struct RoadWorks : IComponentData
    {
        public RoadWorksKind Kind;

        /// <summary>The calendar time the works started, ms.</summary>
        public long StartMs;

        /// <summary>How long they take, days.</summary>
        public int Days;

        /// <summary>Half the cross-section at a time, the rest open; otherwise the whole segment is closed.</summary>
        public bool Phased;

        /// <summary>The half being worked on (0 or 1) as the lane network has it; moved on by <see cref="RoadWorksSystem.Run"/>.</summary>
        public byte Phase;

        // ---- core.roadworks v2 (#1745) -------------------------------------

        /// <summary>
        /// Night works: the segment is closed only from this minute of the day up to <see cref="NightTo"/>, over
        /// midnight when that is earlier, and open the rest of the day. The same minute twice (0 and 0 in every
        /// other works, and in saves from before): closed all day.
        /// </summary>
        public short NightFrom, NightTo;

        /// <summary>
        /// Night works that works closing the segment all day joined, or that joined such works: it is closed all
        /// day until this calendar time, and only at night after. 0 for none.
        /// </summary>
        public long DayUntilMs;

        /// <summary>
        /// Night works outside their hours: the segment is open to traffic now. Kept by
        /// <see cref="RoadWorksSystem"/> (when works start, and every game second), so that what the lane network
        /// closes (<see cref="RoadWorksSystem.Closures"/>) needs no clock.
        /// </summary>
        public bool Open;

        /// <summary>Night works: closed in their hours of the night only.</summary>
        public readonly bool Night => NightFrom != NightTo;

        /// <summary>Whether the works leave the segment open at <paramref name="nowMs"/> (<see cref="RoadWorksRules.NightWorksOpen"/>).</summary>
        public readonly bool OpenAt(long nowMs, bool nights) => RoadWorksRules.NightWorksOpen(NightFrom, NightTo, DayUntilMs, nowMs, nights);

        /// <summary>The calendar time the works end.</summary>
        public readonly long EndMs => StartMs + Days * GameCalendar.MsPerDay;

        /// <summary>Whole days left at <paramref name="nowMs"/>.</summary>
        public readonly int DaysLeft(long nowMs) =>
            nowMs >= EndMs ? 0 : (int)((EndMs - nowMs + GameCalendar.MsPerDay - 1) / GameCalendar.MsPerDay);

        /// <summary>The phase phased works are in at <paramref name="nowMs"/>; 0 for works that close it all.</summary>
        public readonly byte PhaseAt(long nowMs) =>
            Phased ? (byte)RoadWorksRules.PhaseAt(Days, (nowMs - StartMs) / (double)GameCalendar.MsPerDay) : (byte)0;
    }
}
