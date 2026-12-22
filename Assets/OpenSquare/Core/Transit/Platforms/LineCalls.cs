using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Where a train's doors are along it (#1392, P2 of the second audit): its cars' length and the doorways each car has
    /// a side. A platform with screen doors takes the layout of its first line; a line whose trains' doors would not line
    /// up with them is refused there. <see cref="None"/> for a vehicle without cars of its own (road vehicles).
    /// </summary>
    public readonly struct DoorLayout : IEquatable<DoorLayout>
    {
        /// <summary>One car's length, in tenths of a metre (rounded: two cars of one model are the same).</summary>
        public readonly int CarDecimetres;

        /// <summary>Doorways of one car, one side.</summary>
        public readonly int DoorsPerCar;

        public DoorLayout(int carDecimetres, int doorsPerCar)
        {
            CarDecimetres = carDecimetres;
            DoorsPerCar = doorsPerCar;
        }

        public static readonly DoorLayout None = default;

        public bool IsNone => CarDecimetres <= 0 || DoorsPerCar <= 0;

        /// <summary>The layout of a train type: its car length and doorways a car (its doors a side over its cars).</summary>
        public static DoorLayout Of(TransitVehicleType type)
        {
            if (type == null || type.Cars < 1 || type.LengthMetres <= 0f) return None;
            int doors = (int)math.round(math.max(1, type.Doors) / (float)type.Cars);
            return new DoorLayout((int)math.round(type.CarMetres * 10f), math.max(1, doors));
        }

        /// <summary>Two layouts line up: the same doorways a car, cars within half a metre of each other's length.</summary>
        public bool LinesUpWith(DoorLayout other) =>
            IsNone || other.IsNone || (DoorsPerCar == other.DoorsPerCar && math.abs(CarDecimetres - other.CarDecimetres) <= 5);

        public bool Equals(DoorLayout other) => CarDecimetres == other.CarDecimetres && DoorsPerCar == other.DoorsPerCar;
        public override bool Equals(object obj) => obj is DoorLayout o && Equals(o);
        public override int GetHashCode() => CarDecimetres * 31 + DoorsPerCar;
        public override string ToString() => IsNone ? "none" : $"{CarDecimetres / 10f:0.#} m cars, {DoorsPerCar} doors";
    }

    /// <summary>What a line's check knows of one platform at one of its calls (#1392); the Unity side fills it in.</summary>
    public struct CallPlatform
    {
        /// <summary>The platform's id (its persistent id): ties are broken by it, so every machine picks the same.</summary>
        public long Id;

        /// <summary>Its kind (its track's, A6).</summary>
        public PlatformKind Kind;

        /// <summary>Its length along the track, m.</summary>
        public float Length;

        /// <summary>The line's vehicles can stand beside it going the way this call is made (its track runs that way, A1).</summary>
        public bool OnRoute;

        /// <summary>Other lines calling at it now: the game picks a free one first (A1).</summary>
        public int OtherLines;

        /// <summary>A landmark's or an import's platform: its limits warn but never refuse (X1, E4).</summary>
        public bool Exempt;

        /// <summary>The steepest grade along it (a fraction): a line ending there needs the parking grade (A7).</summary>
        public float Grade;

        /// <summary>It has an airlock part (A17): a vacuum tube line calls only at such platforms.</summary>
        public bool Airlocks;

        /// <summary>It has screen doors (B5), with the door layout of its first line (<see cref="DoorLayout.None"/>: no line yet).</summary>
        public bool ScreenDoors;
        public DoorLayout Doors;

        /// <summary>
        /// The platform judged as the line's kind, where that is not its own (A6: radius, grade and width by that kind's
        /// limits; Ok when the kinds are the same); the caller runs <see cref="PlatformPlan.Check(PlatformTrack, float, float, int, float, PlatformKind, float, in PlatformOptions, PlatformRules)"/>.
        /// </summary>
        public Judgement AsLineKind;
    }

    /// <summary>What a line asks of the platform at one call (#1392).</summary>
    public struct CallNeeds
    {
        /// <summary>The kind of platform the line's vehicles need (A6).</summary>
        public PlatformKind Kind;

        /// <summary>Its longest train, m (every type of a mixed fleet).</summary>
        public float TrainMetres;

        /// <summary>The line ends here (a terminus: trains stand while they turn, A7).</summary>
        public bool Terminus;

        /// <summary>Its vehicles board only through airlocks (a vacuum tube, A17).</summary>
        public bool NeedsAirlocks;

        /// <summary>Its trains' door layouts (every type it runs); empty for none.</summary>
        public DoorLayout[] Doors;
    }

    /// <summary>Which of a line's needs a platform fails at a call. Append only: the panel shows a picture per check.</summary>
    public enum LineCallCheck : byte
    {
        /// <summary>The train is longer than the platform.</summary>
        Length,
        /// <summary>The platform breaks the line's kind's limits (A6).</summary>
        Kind,
        /// <summary>Too steep for trains to stand where the line ends (A7).</summary>
        ParkingGrade,
        /// <summary>No airlock for a vacuum tube's pods (A17).</summary>
        Airlocks,
        /// <summary>Screen doors laid out for another train's doors (P2).</summary>
        ScreenDoors,
        /// <summary>Its track does not run the way the line calls (A1).</summary>
        Route,
    }

    /// <summary>One check a platform fails for a call.</summary>
    public readonly struct CallVerdict
    {
        public readonly LineCallCheck Check;
        public readonly Judgement Judgement;

        public CallVerdict(LineCallCheck check, Judgement judgement)
        {
            Check = check;
            Judgement = judgement;
        }

        public override string ToString() => $"{Check}: {Judgement}";
    }

    /// <summary>
    /// The longest train a line can take (#1346: the line tool says it, and which platform sets it): metres, the call
    /// (its place in the line, from 0) and the platform there (its id; 0 for a station without drawn platforms).
    /// <see cref="Unlimited"/> when nothing limits it.
    /// </summary>
    public readonly struct LineTrainLimit
    {
        public readonly float Metres;
        public readonly int Call;
        public readonly long Platform;

        public LineTrainLimit(float metres, int call, long platform)
        {
            Metres = metres;
            Call = call;
            Platform = platform;
        }

        public static readonly LineTrainLimit Unlimited = new LineTrainLimit(float.PositiveInfinity, -1, 0);

        public bool IsLimited => !float.IsPositiveInfinity(Metres);

        /// <summary>Whether a train this long fits (the tolerance of <see cref="RailStations.ToleranceMetres"/> for buffers and couplings).</summary>
        public bool Takes(float trainMetres) => trainMetres <= Metres + RailStations.ToleranceMetres;

        public override string ToString() => IsLimited ? $"{Metres:0.#} m at call {Call} (platform {Platform})" : "unlimited";
    }

    /// <summary>
    /// Lines at drawn platforms (#1392, plan P6), Unity-free: a call names a station, and the game picks a platform there
    /// that fits the train and lies on the route, and keeps it; the player may pin another (A1). A platform of another
    /// kind than the line's is refused where it breaks that kind's limits (A6); a terminus must be within the parking
    /// grade (A7); a vacuum tube line needs airlocks (A17); screen doors take the first line's door layout and refuse
    /// lines whose doors do not line up (P2). The line tool also says the longest train the line can take and which
    /// platform sets that (#1346).
    /// </summary>
    public static class LineCalls
    {
        /// <summary>Every check the platform fails for the call (warnings too), in <see cref="LineCallCheck"/> order.</summary>
        public static List<CallVerdict> Judge(in CallPlatform p, in CallNeeds needs, PlatformRules rules = null, bool withLength = true)
        {
            rules ??= PlatformRules.Current;
            var verdicts = new List<CallVerdict>();
            bool exempt = p.Exempt;
            void Add(LineCallCheck check, Judgement j)
            {
                if (j.IsOk) return;
                // An exempt platform (a landmark, an import) warns where it would refuse (X1, E4): it counts as existing.
                if (exempt && j.IsRefused && check != LineCallCheck.Route && check != LineCallCheck.Airlocks) j = new Judgement(LimitVerdict.Warn, j.Reason, j.Value, j.Bound);
                verdicts.Add(new CallVerdict(check, j));
            }

            if (withLength && needs.TrainMetres > p.Length + RailStations.ToleranceMetres)
            {
                Add(LineCallCheck.Length, new Judgement(LimitVerdict.Refuse, TrainTooLong, needs.TrainMetres, p.Length));
            }

            if (needs.Kind != p.Kind) Add(LineCallCheck.Kind, p.AsLineKind);
            if (needs.Terminus)
            {
                // The parking grade of the kinds that stand there: the platform's own and the line's (A6, A7).
                Limit parked = Limit.Stricter(rules.Kind(p.Kind).ParkingGradeLimit(drawing: false), rules.Kind(needs.Kind).ParkingGradeLimit(drawing: false));
                Add(LineCallCheck.ParkingGrade, parked.Judge(p.Grade, PlatformPlan.TooSteepToPark, TooSteepToEnd));
            }

            if (needs.NeedsAirlocks && !p.Airlocks) Add(LineCallCheck.Airlocks, new Judgement(LimitVerdict.Refuse, NoAirlocks, 0f, 1f));
            if (p.ScreenDoors && !p.Doors.IsNone && needs.Doors != null)
            {
                foreach (DoorLayout d in needs.Doors)
                {
                    if (d.LinesUpWith(p.Doors)) continue;
                    Add(LineCallCheck.ScreenDoors, new Judgement(LimitVerdict.Refuse, DoorsDoNotLineUp, d.CarDecimetres / 10f, p.Doors.CarDecimetres / 10f));
                    break;
                }
            }

            if (!p.OnRoute) Add(LineCallCheck.Route, new Judgement(LimitVerdict.Refuse, OffRoute, 0f, 0f));
            return verdicts;
        }

        /// <summary>The first refusal of <see cref="Judge"/>, or null when the platform takes the call.</summary>
        public static CallVerdict? Refusal(in CallPlatform p, in CallNeeds needs, PlatformRules rules = null, bool withLength = true)
        {
            foreach (CallVerdict v in Judge(p, needs, rules, withLength))
            {
                if (v.Judgement.IsRefused) return v;
            }

            return null;
        }

        /// <summary>Whether the platform takes the call.</summary>
        public static bool Takes(in CallPlatform p, in CallNeeds needs, PlatformRules rules = null) => Refusal(p, needs, rules) == null;

        /// <summary>
        /// The platform for a call (A1), as its place in <paramref name="platforms"/>, or -1 when none takes it:
        /// the one the player pinned (<paramref name="pinned"/>, an id; kept even when it refuses, so the refusal is said),
        /// else the one chosen before (<paramref name="kept"/>) while it still takes the call, else the freest that takes
        /// it (fewest other lines), the shortest of those (longer platforms stay free for longer trains), then by id.
        /// <paramref name="why"/> is the refusal of the pinned platform, or of the best one when none takes the call.
        /// </summary>
        public static int Choose(IReadOnlyList<CallPlatform> platforms, in CallNeeds needs, long kept, long pinned, out CallVerdict? why, PlatformRules rules = null)
        {
            why = null;
            if (platforms == null || platforms.Count == 0) return -1;
            if (pinned != 0)
            {
                for (int i = 0; i < platforms.Count; i++)
                {
                    if (platforms[i].Id != pinned) continue;
                    why = Refusal(platforms[i], needs, rules);
                    return i;
                }
            }

            if (kept != 0)
            {
                for (int i = 0; i < platforms.Count; i++)
                {
                    if (platforms[i].Id == kept && Takes(platforms[i], needs, rules)) return i;
                }
            }

            int best = -1;
            for (int i = 0; i < platforms.Count; i++)
            {
                CallPlatform p = platforms[i];
                if (!Takes(p, needs, rules)) continue;
                if (best < 0 || Better(p, platforms[best])) best = i;
            }

            if (best >= 0) return best;

            // None takes it: the reason of the one nearest to taking it (on the route, the longest).
            int nearest = 0;
            for (int i = 1; i < platforms.Count; i++)
            {
                CallPlatform p = platforms[i], n = platforms[nearest];
                if (p.OnRoute != n.OnRoute ? p.OnRoute : p.Length > n.Length + 1e-3f) nearest = i;
            }

            why = Refusal(platforms[nearest], needs, rules);
            return -1;
        }

        static bool Better(in CallPlatform a, in CallPlatform b)
        {
            if (a.OtherLines != b.OtherLines) return a.OtherLines < b.OtherLines;
            if (math.abs(a.Length - b.Length) > 1e-3f) return a.Length < b.Length;
            return a.Id < b.Id;
        }

        /// <summary>
        /// The longest train a call's platforms take, but for their length (what else a platform refuses rules it out):
        /// the longest such platform, or the pinned one alone. Unlimited when no platform could take the line at all
        /// (the call is refused for another reason, said elsewhere).
        /// </summary>
        public static (float metres, long platform) LongestAt(IReadOnlyList<CallPlatform> platforms, in CallNeeds needs, long pinned = 0, PlatformRules rules = null)
        {
            float most = float.NegativeInfinity;
            long which = 0;
            if (platforms == null) return (float.PositiveInfinity, 0);
            foreach (CallPlatform p in platforms)
            {
                if (pinned != 0 && p.Id != pinned) continue;
                if (Refusal(p, needs, rules, withLength: false) != null) continue;
                if (p.Length > most + 1e-3f || (math.abs(p.Length - most) <= 1e-3f && p.Id < which))
                {
                    most = p.Length;
                    which = p.Id;
                }
            }

            return float.IsNegativeInfinity(most) ? (float.PositiveInfinity, 0) : (most, which);
        }

        /// <summary>The shortest of each call's longest (<see cref="LongestAt"/>, or a fixed length for a station without platforms): what limits the line, and where.</summary>
        public static LineTrainLimit TrainLimit(IReadOnlyList<(float metres, long platform)> calls)
        {
            LineTrainLimit limit = LineTrainLimit.Unlimited;
            if (calls == null) return limit;
            for (int i = 0; i < calls.Count; i++)
            {
                (float metres, long platform) = calls[i];
                if (metres < limit.Metres - 1e-3f) limit = new LineTrainLimit(metres, i, platform);
            }

            return limit;
        }

        /// <summary>
        /// The kind of platform a line's vehicles call at (A6): trams (on street track or of their own) at tram platforms,
        /// trains at their rail kind's; null for road vehicles (their stops are street stops, phase 4).
        /// </summary>
        public static PlatformKind? KindOf(TransitMode mode)
        {
            if (TransitSystems.Of(mode).StreetTrack) return PlatformKind.Tram;
            return TrainRoutes.KindOf(mode) is RailKind rail ? PlatformKinds.OfRail(rail) : (PlatformKind?)null;
        }

        /// <summary>Which calls of a line are termini (A7): the first always (trains rest there); the last on a line there and back.</summary>
        public static bool IsTerminus(int call, int calls, LineShape shape) => call == 0 || (shape == LineShape.TwoWay && call == calls - 1);

        // ---- the track beside a platform ----------------------------------------------------------------

        /// <summary>
        /// The track a platform on <paramref name="side"/> serves: the outermost track lane on that side of the section,
        /// its centre's offset from the segment's centre line (signed, + right) and the way it runs; false without track.
        /// Trains stop on it (<see cref="StopOffset"/>), and a call made the other way along a one-way track is off the route.
        /// </summary>
        public static bool TrackBeside(CrossSection section, int side, out float offset, out LaneDirection direction)
        {
            offset = 0f;
            direction = LaneDirection.Both;
            if (section == null) return false;
            int s = side < 0 ? -1 : 1;
            float outer = float.NegativeInfinity;
            bool any = false;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneType type = section.Lanes[i].Type;
                if (type != LaneType.Rail && type != LaneType.LightRail) continue;
                float2 edges = section.LaneEdges(i);
                float centre = (edges.x + edges.y) * 0.5f;
                if (any && s * centre <= outer) continue;
                outer = s * centre;
                offset = centre;
                direction = section.Lanes[i].Direction;
                any = true;
            }

            return any;
        }

        /// <summary>Whether a train going along its segment (<paramref name="forward"/>: from its start to its end) may stand on a track running <paramref name="direction"/>.</summary>
        public static bool Runs(LaneDirection direction, bool forward) =>
            direction == LaneDirection.Both || (direction == LaneDirection.Forward) == forward;

        /// <summary>
        /// Where a train's front stops beside a platform, metres along its lane (#1392): centred on the platform, so its
        /// doors are all at the platform when it is no longer (the line tool refuses longer ones), never past the lane's
        /// end. <paramref name="middle"/> is the platform's middle along the lane.
        /// </summary>
        public static float FrontAt(float middle, float trainMetres, float laneLength) =>
            math.max(0f, math.min(middle + trainMetres * 0.5f, laneLength));

        /// <summary>
        /// Why the player cannot remove a platform that lines stop at (#1392, Tiago 22 Dec 2026), translated, or null
        /// when <paramref name="lineNumbers"/> is empty. The numbers are sorted and each named once.
        /// </summary>
        public static string RemovalRefusal(IEnumerable<int> lineNumbers)
        {
            var numbers = new SortedSet<int>(lineNumbers ?? Array.Empty<int>());
            if (numbers.Count == 0) return null;
            // TRANSLATORS: Refusing to remove a drawn platform that lines stop at (#1392). {1} is the line numbers, e.g. "3" or "3 and 7"
            return Translations.N(numbers.Count, "Line {1} stops here: re-route or pin it elsewhere first.",
                "Lines {1} stop here: re-route or pin them elsewhere first.", NumberList(new List<int>(numbers)));
        }

        /// <summary>"3", "3 and 7", "3, 5 and 7": numbers joined as a sentence, translated.</summary>
        public static string NumberList(IReadOnlyList<int> numbers)
        {
            if (numbers == null || numbers.Count == 0) return "";
            string text = Translations.Format("{0}", numbers[0]);
            for (int i = 1; i < numbers.Count; i++)
            {
                // TRANSLATORS: Joining a list of numbers (#1392): {0} the list so far, {1} the next one; ", " between all but the last two
                text = i == numbers.Count - 1 ? Translations.T("{0} and {1}", text, numbers[i]) : Translations.T("{0}, {1}", text, numbers[i]);
            }

            return text;
        }

        // ---- reasons (English, marked for translation) ----------------------------------------------------

        public static readonly string TrainTooLong = Translations.Mark("The trains are longer than the platform.");
        public static readonly string TooSteepToEnd = Translations.Mark("Too steep for trains to stand: a line cannot end at this platform.");
        public static readonly string NoAirlocks = Translations.Mark("A vacuum tube line calls only at platforms with airlocks.");
        public static readonly string DoorsDoNotLineUp = Translations.Mark("The platform's screen doors are laid out for other trains' doors.");
        public static readonly string OffRoute = Translations.Mark("The trains cannot stand at this platform going this way.");
    }
}
