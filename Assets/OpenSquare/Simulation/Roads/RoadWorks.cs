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

        // ---- core.roadworks v3 (#1765) -------------------------------------

        /// <summary>
        /// The last widening of its bridge started or joined these works at <see cref="WidenedMs"/>, and
        /// <see cref="Before"/> is what would be under way without it, so that undoing it takes only its own works back.
        /// </summary>
        public bool Widened;
        public long WidenedMs;
        public PlainWorks Before;

        /// <summary>Works as they are without a widening (<see cref="Before"/>); none when <see cref="Days"/> is 0.</summary>
        public struct PlainWorks
        {
            public RoadWorksKind Kind;
            public long StartMs;
            public int Days;
            public bool Phased;
            public short NightFrom, NightTo;
            public long DayUntilMs;
        }

        /// <summary>The works themselves, without what they remember of a widening.</summary>
        public readonly PlainWorks Plain => new PlainWorks { Kind = Kind, StartMs = StartMs, Days = Days, Phased = Phased, NightFrom = NightFrom, NightTo = NightTo, DayUntilMs = DayUntilMs };

        /// <summary>Works as they were, in the half and the hours they are in at <paramref name="nowMs"/>.</summary>
        public static RoadWorks Of(in PlainWorks w, long nowMs, bool nights)
        {
            var works = new RoadWorks { Kind = w.Kind, StartMs = w.StartMs, Days = w.Days, Phased = w.Phased, NightFrom = w.NightFrom, NightTo = w.NightTo, DayUntilMs = w.DayUntilMs };
            works.Phase = works.PhaseAt(nowMs);
            works.Open = works.OpenAt(nowMs, nights);
            return works;
        }

        /// <summary>
        /// What is left when the widening of <paramref name="widenedMs"/> is undone: false when it is not the last that
        /// these works remember, nor started them. <paramref name="left"/> has no days when nothing else was under way.
        /// </summary>
        public readonly bool WithoutWidening(long widenedMs, out PlainWorks left)
        {
            left = Widened && WidenedMs == widenedMs ? Before : default;
            return (Widened && WidenedMs == widenedMs) || (Kind == RoadWorksKind.BridgeWidening && StartMs == widenedMs);
        }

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
