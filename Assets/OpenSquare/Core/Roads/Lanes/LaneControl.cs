using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// What controls a lane or a road beyond the way its lanes are drawn (issue #926).
    /// Part of the save format: append only.
    /// </summary>
    public enum LaneControlKind : byte
    {
        None,

        /// <summary>
        /// A reversible lane: it runs the other way from its drawn direction during a window of
        /// the day (<see cref="LaneWindow"/>), as on Auckland Harbour Bridge.
        /// </summary>
        Reversible,

        /// <summary>
        /// One lane taken in turns by both directions, with signals at both ends that let a
        /// platoon through one way, then the other (Victoria Falls Bridge). The road keeps a lane
        /// each way, which are never open at once.
        /// </summary>
        Alternating,
    }

    /// <summary>What shows drivers which way a reversible lane runs. Part of the save format: append only.</summary>
    public enum ReversibleGear : byte
    {
        /// <summary>Lane signals over the lane at both ends: a green arrow or a red cross.</summary>
        Signals,

        /// <summary>A moveable concrete barrier between the two directions, moved across when the lane changes.</summary>
        Barrier,
    }

    /// <summary>Why a lane control cannot be set (<see cref="LaneControlRules.Problem"/>).</summary>
    public enum LaneControlProblem : byte
    {
        None,

        /// <summary>No road there.</summary>
        NoRoad,

        /// <summary>A road taken in turns needs road lanes both ways.</summary>
        NotBothWays,

        /// <summary>Only a lane for general traffic, one way, can be reversible.</summary>
        NotAGeneralLane,

        /// <summary>A reversible lane needs a window of the day to run the other way.</summary>
        NoHours,

        /// <summary>Not a kind of lane control.</summary>
        NotAControl,

        /// <summary>A reversible lane's hours one way overlap its hours the other way.</summary>
        HoursOverlap,

        /// <summary>A road taken in turns' green is outside <see cref="LaneControlRules.MinGreenSeconds"/> to <see cref="LaneControlRules.MaxGreenSeconds"/>.</summary>
        BadGreen,
    }

    /// <summary>The phase of a road taken in turns: which way its signals let traffic through.</summary>
    public enum AlternatingPhase : byte
    {
        /// <summary>Green for traffic along the road (from its first segment's start).</summary>
        Along,

        /// <summary>Red both ways: the last of those going along clear the road.</summary>
        ClearingAlong,

        /// <summary>Green for traffic the other way.</summary>
        Against,

        /// <summary>Red both ways: the last of those going the other way clear the road.</summary>
        ClearingAgainst,
    }

    /// <summary>
    /// A window of the day, from <see cref="From"/> up to (not including) <see cref="To"/>,
    /// in minutes after midnight. A window whose end is before its start runs past midnight.
    /// Equal ends make an empty window.
    /// </summary>
    public readonly struct LaneWindow : IEquatable<LaneWindow>
    {
        public readonly ushort From;
        public readonly ushort To;

        public LaneWindow(int from, int to)
        {
            From = (ushort)Math.Max(0, Math.Min(LaneControlRules.MinutesPerDay - 1, from));
            To = (ushort)Math.Max(0, Math.Min(LaneControlRules.MinutesPerDay - 1, to));
        }

        public bool IsEmpty => From == To;

        /// <summary>Whether <paramref name="minute"/> (of the day) lies in the window.</summary>
        public bool Contains(int minute)
        {
            if (IsEmpty) return false;
            minute = ((minute % LaneControlRules.MinutesPerDay) + LaneControlRules.MinutesPerDay) % LaneControlRules.MinutesPerDay;
            return From < To ? minute >= From && minute < To : minute >= From || minute < To;
        }

        /// <summary>The rest of the day.</summary>
        public LaneWindow Complement => new LaneWindow(To, From);

        /// <summary>"06:00-10:00".</summary>
        public override string ToString() => Clock(From) + "-" + Clock(To);

        public static string Clock(int minute) =>
            (minute / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (minute % 60).ToString("00", CultureInfo.InvariantCulture);

        /// <summary>Reads "HH:MM-HH:MM" (24-hour clock; 24:00 is midnight); false when it is not one.</summary>
        public static bool TryParse(string text, out LaneWindow window)
        {
            window = default;
            if (string.IsNullOrEmpty(text)) return false;
            int dash = text.IndexOf('-');
            if (dash <= 0 || !TryClock(text.Substring(0, dash).Trim(), out int from) || !TryClock(text.Substring(dash + 1).Trim(), out int to))
            {
                return false;
            }

            window = new LaneWindow(from % LaneControlRules.MinutesPerDay, to % LaneControlRules.MinutesPerDay);
            return true;
        }

        static bool TryClock(string text, out int minute)
        {
            minute = 0;
            int colon = text.IndexOf(':');
            if (colon <= 0 || colon > 2 || text.Length - colon != 3) return false;
            if (!int.TryParse(text.Substring(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out int h) ||
                !int.TryParse(text.Substring(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int m))
            {
                return false;
            }

            if (h > 24 || m > 59 || (h == 24 && m != 0)) return false;
            minute = h * 60 + m;
            return true;
        }

        public bool Equals(LaneWindow other) => From == other.From && To == other.To;

        public override bool Equals(object obj) => obj is LaneWindow other && Equals(other);

        public override int GetHashCode() => From * 1441 + To;
    }

    /// <summary>
    /// The rules of reversible lanes and roads taken in turns (issue #926), free of Unity and
    /// of the ECS, so they are tested on their own. A lane is named by its road segment and its
    /// strip index in the segment's cross-section (lane L's lane identity, <c>NetLane.Index</c>);
    /// the game keeps the controls on the segment (<c>LaneControlEntry</c>) and runs them in
    /// <c>LaneControlSystem</c>. A road with no control behaves exactly as before.
    /// </summary>
    public static class LaneControlRules
    {
        public const int MinutesPerDay = 24 * 60;

        /// <summary>
        /// Seconds a reversible lane stays closed both ways before it changes its way, however soon
        /// it is empty: those already turning into it are through.
        /// </summary>
        public const int MinClearSeconds = 15;

        /// <summary>Seconds of green each way on a road taken in turns, until the player sets them.</summary>
        public const int GreenSeconds = 40;

        /// <summary>Bounds of the green the player may set each way on a road taken in turns, seconds.</summary>
        public const int MinGreenSeconds = 10, MaxGreenSeconds = 240;

        /// <summary>The step of the player's hours (minutes) and greens (seconds).</summary>
        public const int HoursStep = 15, GreenStep = 5;

        /// <summary>Bounds of the all-red time on a road taken in turns, seconds.</summary>
        public const int MinClearanceSeconds = 5, MaxClearanceSeconds = 300;

        /// <summary>The share of its limit the last vehicle is taken to clear a road taken in turns at.</summary>
        public const float ClearingSpeedShare = 0.7f;

        /// <summary>Most strips a lane control may name (a cross-section has far fewer).</summary>
        public const int MaxStrip = 63;

        /// <summary>The other way.</summary>
        public static LaneDirection Opposite(LaneDirection direction) => direction switch
        {
            LaneDirection.Forward => LaneDirection.Backward,
            LaneDirection.Backward => LaneDirection.Forward,
            _ => direction,
        };

        /// <summary>Whether a strip of this kind can be made reversible: a lane for general traffic.</summary>
        public static bool CanReverse(LaneType type, LaneDirection direction) =>
            type == LaneType.Driving && direction != LaneDirection.Both;

        /// <summary>Whether a strip carries road vehicles one way (the lanes a road taken in turns lets through in turn).</summary>
        public static bool IsRoadLane(LaneType type, LaneDirection direction) =>
            (type == LaneType.Driving || type == LaneType.Bus || type == LaneType.Biking) && direction != LaneDirection.Both;

        // ---------------------------------------------------------------- reversible lanes

        /// <summary>The way a reversible lane drawn <paramref name="drawn"/> serves at <paramref name="minute"/> of the day.</summary>
        public static LaneDirection Serving(LaneDirection drawn, LaneWindow otherWay, int minute) =>
            otherWay.Contains(minute) ? Opposite(drawn) : drawn;

        /// <summary>
        /// The way a reversible lane drawn <paramref name="drawn"/> serves at <paramref name="minute"/>
        /// with hours each way: <paramref name="drawnWay"/> its drawn way, <paramref name="otherWay"/>
        /// the other; <see cref="LaneDirection.Both"/> outside both, when it is closed.
        /// </summary>
        public static LaneDirection Serving(LaneDirection drawn, LaneWindow drawnWay, LaneWindow otherWay, int minute) =>
            otherWay.Contains(minute) ? Opposite(drawn) : drawnWay.Contains(minute) ? drawn : LaneDirection.Both;

        /// <summary>Whether two windows of the day share a minute.</summary>
        public static bool Overlap(LaneWindow a, LaneWindow b) =>
            !a.IsEmpty && !b.IsEmpty && (a.Contains(b.From) || b.Contains(a.From));

        /// <summary>A reversible lane after one step: the way it runs, whether nobody may enter it, and since when it has been clearing.</summary>
        public readonly struct ReversibleState
        {
            /// <summary>The way the lane runs, as its lanes are built.</summary>
            public readonly LaneDirection Applied;

            /// <summary>Closed to newcomers both ways: clearing before it changes its way, or changed and not yet rebuilt.</summary>
            public readonly bool Barred;

            /// <summary>The simulated second its clearing began; -1 when it is not clearing.</summary>
            public readonly long ClearingSince;

            /// <summary>Whether this step changed its way (its lanes must be built again).</summary>
            public readonly bool Switched;

            public ReversibleState(LaneDirection applied, bool barred, long clearingSince, bool switched)
            {
                Applied = applied;
                Barred = barred;
                ClearingSince = clearingSince;
                Switched = switched;
            }
        }

        /// <summary>
        /// One step of a reversible lane at <paramref name="second"/> (the simulation clock) and
        /// <paramref name="minute"/> of the day. While the lane runs the way its schedule says, it
        /// is open. When the schedule turns, it closes to newcomers both ways and clears; once it has
        /// been closed <see cref="MinClearSeconds"/> and nobody is on it
        /// (<paramref name="laneEmpty"/>), it changes its way. It stays closed for that step: the
        /// lanes are built the new way before anyone enters it.
        /// </summary>
        public static ReversibleState Step(LaneDirection drawn, LaneWindow otherWay, int minute, LaneDirection applied, long clearingSince,
            long second, bool laneEmpty) =>
            Step(drawn, otherWay.Complement, otherWay, minute, applied, clearingSince, second, laneEmpty);

        /// <summary>
        /// As above, with the lane's own hours each way (<see cref="Serving(LaneDirection, LaneWindow, LaneWindow, int)"/>).
        /// Outside both it is closed both ways, keeping its way; the time it has been closed counts
        /// towards its clearing, so it opens the other way at once when its hours come.
        /// </summary>
        public static ReversibleState Step(LaneDirection drawn, LaneWindow drawnWay, LaneWindow otherWay, int minute, LaneDirection applied,
            long clearingSince, long second, bool laneEmpty)
        {
            LaneDirection want = Serving(drawn, drawnWay, otherWay, minute);
            if (want == LaneDirection.Both)
            {
                long closedSince = clearingSince >= 0 && clearingSince <= second ? clearingSince : second;
                return new ReversibleState(applied, true, closedSince, false);
            }

            if (applied == want)
            {
                return new ReversibleState(applied, false, -1, false);
            }

            long since = clearingSince >= 0 && clearingSince <= second ? clearingSince : second;
            if (laneEmpty && second - since >= MinClearSeconds)
            {
                return new ReversibleState(want, true, -1, true);
            }

            return new ReversibleState(applied, true, since, false);
        }

        // ---------------------------------------------------------------- roads taken in turns

        /// <summary>
        /// The all-red time on a road taken in turns of <paramref name="lengthMetres"/> with a limit
        /// of <paramref name="speedLimit"/> m/s: the time the last vehicle in takes to clear it at
        /// <see cref="ClearingSpeedShare"/> of the limit, and 3 seconds more.
        /// </summary>
        public static int ClearanceSeconds(float lengthMetres, float speedLimit)
        {
            double speed = Math.Max(1.0, ClearingSpeedShare * (double)speedLimit);
            double seconds = Math.Ceiling(Math.Max(0.0, lengthMetres) / speed) + 3.0;
            return (int)Math.Max(MinClearanceSeconds, Math.Min(MaxClearanceSeconds, seconds));
        }

        /// <summary>One full turn: green and all-red each way.</summary>
        public static int CycleSeconds(int green, int clearance) => CycleSeconds(green, green, clearance);

        /// <summary>One full turn with a green of its own each way: both greens and two all-reds.</summary>
        public static int CycleSeconds(int greenAlong, int greenAgainst, int clearance) =>
            Math.Max(1, greenAlong) + Math.Max(1, greenAgainst) + 2 * Math.Max(0, clearance);

        /// <summary>The phase at <paramref name="second"/> of the simulation clock; <paramref name="offset"/> staggers roads.</summary>
        public static AlternatingPhase PhaseAt(long second, long offset, int green, int clearance) =>
            PhaseAt(second, offset, green, green, clearance);

        /// <summary>The phase with a green of its own each way.</summary>
        public static AlternatingPhase PhaseAt(long second, long offset, int greenAlong, int greenAgainst, int clearance)
        {
            greenAlong = Math.Max(1, greenAlong);
            greenAgainst = Math.Max(1, greenAgainst);
            clearance = Math.Max(0, clearance);
            long cycle = CycleSeconds(greenAlong, greenAgainst, clearance);
            long t = ((second + offset) % cycle + cycle) % cycle;
            if (t < greenAlong) return AlternatingPhase.Along;
            if (t < greenAlong + clearance) return AlternatingPhase.ClearingAlong;
            if (t < (long)greenAlong + clearance + greenAgainst) return AlternatingPhase.Against;
            return AlternatingPhase.ClearingAgainst;
        }

        /// <summary>A green the player asked for, kept within <see cref="MinGreenSeconds"/> to <see cref="MaxGreenSeconds"/>; the default for 0.</summary>
        public static int GreenOrDefault(int seconds) =>
            seconds <= 0 ? GreenSeconds : Math.Max(MinGreenSeconds, Math.Min(MaxGreenSeconds, seconds));

        /// <summary>
        /// Whether the signals let traffic in going <paramref name="along"/> (or the other way): in
        /// that way's green, and only once nobody going the other way is still on the road, so the
        /// road clears before it changes way however long the last ones take.
        /// </summary>
        public static bool Releases(AlternatingPhase phase, bool along, bool otherWayClear) =>
            otherWayClear && phase == (along ? AlternatingPhase.Along : AlternatingPhase.Against);

        /// <summary>
        /// The mean wait of a vehicle that comes up to the signals at a random moment: red for
        /// R = cycle - green of every cycle C, so R² / 2C seconds. Routes count it to enter the road.
        /// </summary>
        public static float ExpectedWaitSeconds(int green, int clearance) => ExpectedWaitSeconds(green, green, clearance);

        /// <summary>The mean wait to enter the way whose green is <paramref name="green"/>, the other way's being <paramref name="otherGreen"/>.</summary>
        public static float ExpectedWaitSeconds(int green, int otherGreen, int clearance)
        {
            double cycle = CycleSeconds(green, otherGreen, clearance);
            double red = cycle - Math.Max(1, green);
            return (float)(red * red / (2.0 * cycle));
        }

        /// <summary>A stagger for a road's cycle from its key, so neighbouring roads do not turn at the same second.</summary>
        public static long OffsetOf(ulong key, int cycle) => cycle <= 0 ? 0 : (long)(key % (ulong)cycle);

        // ---------------------------------------------------------------- which strip

        /// <summary>
        /// The <paramref name="nth"/> (1 for the first) driving lane running <paramref name="way"/>,
        /// counted from the middle of the road: from the lanes the other way, or on a one-way road
        /// from its centre line. Side of the road free, so a deck names its lanes the same way in
        /// a game driving on the left or the right. -1 when there is no such lane.
        /// </summary>
        public static int NthFromMiddle(IReadOnlyList<(LaneType Type, LaneDirection Direction)> strips, LaneDirection way, int nth)
        {
            if (strips == null || nth < 1 || way == LaneDirection.Both) return -1;
            var opposite = new List<int>();
            var mine = new List<int>();
            for (int i = 0; i < strips.Count; i++)
            {
                if (strips[i].Type != LaneType.Driving || strips[i].Direction == LaneDirection.Both) continue;
                (strips[i].Direction == way ? mine : opposite).Add(i);
            }

            if (nth > mine.Count) return -1;
            double middle = (strips.Count - 1) * 0.5;
            var order = new List<(double Distance, int Index)>(mine.Count);
            foreach (int i in mine)
            {
                double d = double.MaxValue;
                foreach (int j in opposite) d = Math.Min(d, Math.Abs(i - j));
                if (opposite.Count == 0) d = Math.Abs(i - middle);
                order.Add((d, i));
            }

            order.Sort((a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Index.CompareTo(b.Index));
            return order[nth - 1].Index;
        }

        /// <summary>The way each strip runs with its reversible lanes set as <paramref name="applied"/> gives (strip and way); others as drawn.</summary>
        public static LaneDirection[] AppliedDirections(IReadOnlyList<(LaneType Type, LaneDirection Direction)> strips,
            IEnumerable<(int Strip, LaneDirection Applied)> applied)
        {
            var result = new LaneDirection[strips.Count];
            for (int i = 0; i < strips.Count; i++) result[i] = strips[i].Direction;
            if (applied == null) return result;
            foreach ((int strip, LaneDirection way) in applied)
            {
                if (strip >= 0 && strip < strips.Count && CanReverse(strips[strip].Type, strips[strip].Direction) && way != LaneDirection.Both)
                {
                    result[strip] = way;
                }
            }

            return result;
        }

        /// <summary>
        /// The strip boundaries a moveable barrier stands on: between two driving lanes next to each
        /// other that run opposite ways (index i: between strip i and strip i + 1).
        /// </summary>
        public static List<int> BarrierBoundaries(IReadOnlyList<LaneType> types, IReadOnlyList<LaneDirection> ways)
        {
            var found = new List<int>();
            for (int i = 0; i + 1 < types.Count && i + 1 < ways.Count; i++)
            {
                if (types[i] == LaneType.Driving && types[i + 1] == LaneType.Driving &&
                    ways[i] != LaneDirection.Both && ways[i + 1] != LaneDirection.Both && ways[i] != ways[i + 1])
                {
                    found.Add(i);
                }
            }

            return found;
        }

        /// <summary>Whether a road can be taken in turns: it carries road vehicles both ways.</summary>
        public static bool CanAlternate(IReadOnlyList<(LaneType Type, LaneDirection Direction)> strips)
        {
            bool forward = false, backward = false;
            if (strips == null) return false;
            foreach ((LaneType type, LaneDirection direction) in strips)
            {
                if (type != LaneType.Driving && type != LaneType.Bus) continue;
                forward |= direction == LaneDirection.Forward;
                backward |= direction == LaneDirection.Backward;
            }

            return forward && backward;
        }

        /// <summary>Why a lane control cannot be set on a road with these strips; <see cref="LaneControlProblem.None"/> when it can.</summary>
        public static LaneControlProblem Problem(IReadOnlyList<(LaneType Type, LaneDirection Direction)> strips, LaneControlKind kind, int strip, LaneWindow window) =>
            Problem(strips, kind, strip, window, window.Complement, GreenSeconds, GreenSeconds);

        /// <summary>
        /// As above, with the player's hours its drawn way (<paramref name="drawnWay"/>: not empty, apart
        /// from <paramref name="otherWay"/>) and the greens of a road taken in turns.
        /// </summary>
        public static LaneControlProblem Problem(IReadOnlyList<(LaneType Type, LaneDirection Direction)> strips, LaneControlKind kind, int strip,
            LaneWindow otherWay, LaneWindow drawnWay, int greenForward, int greenBackward)
        {
            LaneControlProblem basic = BasicProblem(strips, kind, strip, otherWay);
            if (basic != LaneControlProblem.None) return basic;
            if (kind == LaneControlKind.Reversible)
            {
                if (drawnWay.IsEmpty) return LaneControlProblem.NoHours;
                if (Overlap(drawnWay, otherWay)) return LaneControlProblem.HoursOverlap;
            }

            if (kind == LaneControlKind.Alternating &&
                (greenForward < MinGreenSeconds || greenForward > MaxGreenSeconds || greenBackward < MinGreenSeconds || greenBackward > MaxGreenSeconds))
            {
                return LaneControlProblem.BadGreen;
            }

            return LaneControlProblem.None;
        }

        static LaneControlProblem BasicProblem(IReadOnlyList<(LaneType Type, LaneDirection Direction)> strips, LaneControlKind kind, int strip, LaneWindow window)
        {
            switch (kind)
            {
                case LaneControlKind.None:
                    return LaneControlProblem.None;
                case LaneControlKind.Alternating:
                    return CanAlternate(strips) ? LaneControlProblem.None : LaneControlProblem.NotBothWays;
                case LaneControlKind.Reversible:
                    if (strips == null || strip < 0 || strip >= strips.Count || !CanReverse(strips[strip].Type, strips[strip].Direction))
                    {
                        return LaneControlProblem.NotAGeneralLane;
                    }

                    return window.IsEmpty ? LaneControlProblem.NoHours : LaneControlProblem.None;
                default:
                    return LaneControlProblem.NotAControl;
            }
        }
    }
}
