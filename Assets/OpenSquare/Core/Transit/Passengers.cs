using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>One ride on one line: board at a place in the line's round, get off at a later one.</summary>
    public struct TransitLeg
    {
        public int Line;

        /// <summary>Indices into the line's <see cref="TransitLine.RoundStops"/>.</summary>
        public int BoardAt;
        public int AlightAt;

        public TransitLeg(int line, int boardAt, int alightAt)
        {
            Line = line;
            BoardAt = boardAt;
            AlightAt = alightAt;
        }
    }

    /// <summary>
    /// Someone on a public transport trip. They wait at a stop, ride, change
    /// lines, and arrive. Times are movement-clock ticks. A rider takes
    /// <see cref="Count"/> places (1, or a group travelling together).
    /// </summary>
    public sealed class Rider
    {
        /// <summary>The people model's trip, reported back when they arrive.</summary>
        public ulong TripId;

        /// <summary>Places this rider takes on a vehicle.</summary>
        public int Count = 1;

        public readonly List<TransitLeg> Legs = new List<TransitLeg>();
        public int LegIndex;

        /// <summary>Tick they reached the stop of the leg they are on, and tick they set off from home.</summary>
        public ulong WaitingSince;
        public ulong StartTick;

        /// <summary>Seconds still to walk from the last stop to the door, added when they arrive.</summary>
        public float EgressSeconds;

        /// <summary>Ticks spent waiting at stops so far, and vehicles they could not get on.</summary>
        public ulong WaitTicks;
        public int Denied;

        /// <summary>Fare paid so far, cents (for every one of <see cref="Count"/>).</summary>
        public long FarePaidCents;

        public TransitLeg Leg => Legs[LegIndex];
        public bool OnLastLeg => LegIndex >= Legs.Count - 1;
    }

    /// <summary>
    /// The people waiting for each line at each place in its round, first come
    /// first served. A stop served by three lines (or a line both ways) has a
    /// queue for each.
    /// </summary>
    public sealed class StopQueues
    {
        readonly Dictionary<(int line, int index), List<Rider>> m_Queues = new Dictionary<(int, int), List<Rider>>();

        // Drawn platforms with a waiting capacity (#1399): by place of a line's round, and the places each platform serves.
        readonly Dictionary<(int line, int index), long> m_PlatformOf = new Dictionary<(int, int), long>();
        readonly Dictionary<long, PlatformSlot> m_Slots = new Dictionary<long, PlatformSlot>();

        sealed class PlatformSlot
        {
            public float Area, ConcourseArea;
            public CrowdingRules Rules;
            public readonly List<(int line, int index)> Places = new List<(int, int)>();
        }

        /// <summary>
        /// Gives the place <paramref name="index"/> of a line's round a drawn platform (#1399): <paramref name="key"/> names
        /// the platform (lines calling at the same one share it), <paramref name="area"/> m² is the space people wait on and
        /// <paramref name="concourseArea"/> m² the station's concourse, where those who do not fit wait. No area (0 or less):
        /// no limit, as an old station's legacy platform or a stop in the street has none. Not saved: set again when a line is built.
        /// </summary>
        public void SetPlatform(int line, int index, long key, float area, float concourseArea, CrowdingRules rules)
        {
            ClearPlatform(line, index);
            if (area <= 0f || float.IsNaN(area) || rules == null) return;
            if (!m_Slots.TryGetValue(key, out PlatformSlot slot)) m_Slots[key] = slot = new PlatformSlot();
            slot.Area = area;
            slot.ConcourseArea = Math.Max(0f, float.IsNaN(concourseArea) ? 0f : concourseArea);
            slot.Rules = rules;
            slot.Places.Add((line, index));
            m_PlatformOf[(line, index)] = key;
        }

        /// <summary>Takes a place's platform off it (the line was built again, or closed).</summary>
        public void ClearPlatform(int line, int index)
        {
            if (!m_PlatformOf.TryGetValue((line, index), out long key)) return;
            m_PlatformOf.Remove((line, index));
            if (m_Slots.TryGetValue(key, out PlatformSlot slot))
            {
                slot.Places.Remove((line, index));
                if (slot.Places.Count == 0) m_Slots.Remove(key);
            }
        }

        /// <summary>How crowded a drawn platform is (#1399): who waits on it and in the concourse, its capacity and the band; null for a key without a limit.</summary>
        public PlatformLoad? Load(long key)
        {
            if (!m_Slots.TryGetValue(key, out PlatformSlot slot)) return null;
            int waiting = 0;
            foreach ((int line, int index) place in slot.Places) waiting += Waiting(place.line, place.index);
            int capacity = PlatformCrowding.Capacity(slot.Area, slot.Rules);
            (int onPlatform, int inConcourse) = PlatformCrowding.Split(waiting, capacity);
            return new PlatformLoad(onPlatform, inConcourse, capacity, PlatformCrowding.Band(slot.Area, onPlatform, slot.Rules));
        }

        /// <summary>The load of the platform the place <paramref name="index"/> of a line's round stands at; null where it has no limit.</summary>
        public PlatformLoad? LoadAt(int line, int index) => m_PlatformOf.TryGetValue((line, index), out long key) ? Load(key) : null;

        /// <summary>Seconds each boarding takes longer at a place because of crowding on its platform (#1399); 0 where there is no limit.</summary>
        public float CrowdingSecondsAt(int line, int index)
        {
            if (!m_PlatformOf.TryGetValue((line, index), out long key) || !m_Slots.TryGetValue(key, out PlatformSlot slot)) return 0f;
            return slot.Rules.ExtraBoardingSeconds(LoadAt(line, index)?.Band ?? CrowdingBand.Comfortable);
        }

        /// <summary>
        /// A rider comes to wait (#1399): at a place with a platform that is full they wait in the station's concourse,
        /// or, with none or when that is full too, they are not queued (<see cref="WaitingPlace.Leave"/>; the caller
        /// sends them off). Other places queue them as <see cref="Enqueue"/> does.
        /// </summary>
        public WaitingPlace TryEnqueue(Rider rider, ulong tick)
        {
            TransitLeg leg = rider.Leg;
            WaitingPlace place = WaitingPlace.Platform;
            if (m_PlatformOf.TryGetValue((leg.Line, leg.BoardAt), out long key) && m_Slots.TryGetValue(key, out PlatformSlot slot))
            {
                int capacity = PlatformCrowding.Capacity(slot.Area, slot.Rules);
                int waiting = 0;
                foreach ((int line, int index) p in slot.Places) waiting += Waiting(p.line, p.index);
                int concourse = slot.ConcourseArea > 0f && slot.Rules.Comfortable > 0f ? (int)(slot.ConcourseArea / slot.Rules.Comfortable) : 0;
                (int onPlatform, int inConcourse) = PlatformCrowding.Split(waiting, capacity);
                place = PlatformCrowding.Place(capacity, onPlatform, concourse, inConcourse, rider.Count);
                if (place == WaitingPlace.Leave) return place;
            }

            Enqueue(rider, tick);
            return place;
        }

        public void Enqueue(Rider rider, ulong tick)
        {
            rider.WaitingSince = tick;
            TransitLeg leg = rider.Leg;
            if (!m_Queues.TryGetValue((leg.Line, leg.BoardAt), out List<Rider> q))
            {
                m_Queues[(leg.Line, leg.BoardAt)] = q = new List<Rider>();
            }

            q.Add(rider);
        }

        /// <summary>People waiting for a line at one place of its round.</summary>
        public int Waiting(int line, int index)
        {
            if (!m_Queues.TryGetValue((line, index), out List<Rider> q))
            {
                return 0;
            }

            int n = 0;
            foreach (Rider r in q)
            {
                n += r.Count;
            }

            return n;
        }

        public IReadOnlyList<Rider> Queue(int line, int index) => m_Queues.TryGetValue((line, index), out List<Rider> q) ? q : (IReadOnlyList<Rider>)Array.Empty<Rider>();

        /// <summary>Everyone waiting for a line anywhere.</summary>
        public int WaitingFor(int line)
        {
            int n = 0;
            foreach (KeyValuePair<(int line, int index), List<Rider>> kv in m_Queues)
            {
                if (kv.Key.line == line)
                {
                    foreach (Rider r in kv.Value)
                    {
                        n += r.Count;
                    }
                }
            }

            return n;
        }

        /// <summary>
        /// Takes the riders waiting for a line at one place of its round that
        /// <paramref name="match"/> picks off the stop; returns how many people they were.
        /// </summary>
        public int RemoveWhere(int line, int index, Predicate<Rider> match)
        {
            if (!m_Queues.TryGetValue((line, index), out List<Rider> q))
            {
                return 0;
            }

            int people = 0;
            for (int i = q.Count - 1; i >= 0; i--)
            {
                if (match(q[i]))
                {
                    people += q[i].Count;
                    q.RemoveAt(i);
                }
            }

            if (q.Count == 0)
            {
                m_Queues.Remove((line, index));
            }

            return people;
        }

        /// <summary>Takes everyone waiting for a line off the stops (the line closed), in a fixed order.</summary>
        public List<Rider> RemoveLine(int line)
        {
            var keys = new List<(int line, int index)>();
            foreach ((int line, int index) k in m_Queues.Keys)
            {
                if (k.line == line)
                {
                    keys.Add(k);
                }
            }

            keys.Sort((a, b) => a.index.CompareTo(b.index));
            var held = new List<(int line, int index)>();
            foreach ((int line, int index) p in m_PlatformOf.Keys)
            {
                if (p.line == line) held.Add(p);
            }

            foreach ((int line, int index) p in held) ClearPlatform(p.line, p.index);
            var riders = new List<Rider>();
            foreach ((int line, int index) k in keys)
            {
                riders.AddRange(m_Queues[k]);
                m_Queues.Remove(k);
            }

            return riders;
        }

        /// <summary>Riders who have waited longer than <paramref name="maxWaitTicks"/> give up, in queue order.</summary>
        public List<Rider> GiveUp(ulong tick, ulong maxWaitTicks)
        {
            var gone = new List<Rider>();
            var keys = new List<(int line, int index)>(m_Queues.Keys);
            keys.Sort((a, b) => a.line != b.line ? a.line.CompareTo(b.line) : a.index.CompareTo(b.index));
            foreach ((int line, int index) k in keys)
            {
                List<Rider> q = m_Queues[k];
                for (int i = 0; i < q.Count; i++)
                {
                    if (tick - q[i].WaitingSince > maxWaitTicks)
                    {
                        gone.Add(q[i]);
                        q.RemoveAt(i--);
                    }
                }
            }

            return gone;
        }

        /// <summary>The places someone waits at, by line then place in its round (for saving).</summary>
        public List<(int line, int index)> Occupied()
        {
            var keys = new List<(int line, int index)>();
            foreach (KeyValuePair<(int line, int index), List<Rider>> kv in m_Queues)
            {
                if (kv.Value.Count > 0)
                {
                    keys.Add(kv.Key);
                }
            }

            keys.Sort((a, b) => a.line != b.line ? a.line.CompareTo(b.line) : a.index.CompareTo(b.index));
            return keys;
        }

        internal List<Rider> QueueForBoarding(int line, int index) => m_Queues.TryGetValue((line, index), out List<Rider> q) ? q : null;

        /// <summary>Everyone waiting leaves; the platforms' waiting rooms stay (a load forgets the riders, not the lines).</summary>
        public void ClearWaiting() => m_Queues.Clear();

        public void Clear()
        {
            m_Queues.Clear();
            m_PlatformOf.Clear();
            m_Slots.Clear();
        }
    }

    /// <summary>A drawn platform's crowding now (#1399): people on it and in the concourse, what it holds, and the band of the busiest stretch.</summary>
    public readonly struct PlatformLoad
    {
        public readonly int OnPlatform, InConcourse, Capacity;
        public readonly CrowdingBand Band;

        public PlatformLoad(int onPlatform, int inConcourse, int capacity, CrowdingBand band)
        {
            OnPlatform = onPlatform;
            InConcourse = inConcourse;
            Capacity = capacity;
            Band = band;
        }
    }

    /// <summary>Who is on one vehicle.</summary>
    public sealed class VehicleLoad
    {
        public readonly List<Rider> Riders = new List<Rider>();

        public int Passengers
        {
            get
            {
                int n = 0;
                foreach (Rider r in Riders)
                {
                    n += r.Count;
                }

                return n;
            }
        }
    }

    /// <summary>What happened when a vehicle called at a stop.</summary>
    public struct StopCall
    {
        public int Alighted;
        public int Boarded;

        /// <summary>People left on the stop because the vehicle was full.</summary>
        public int Denied;

        /// <summary>On board as the vehicle leaves.</summary>
        public int Load;

        /// <summary>Seconds the doors were open and the vehicle stood, from <see cref="DwellModel"/>.</summary>
        public float DwellSeconds;
    }

    /// <summary>
    /// How long a vehicle stands at a stop (#1368, #1393; TCRP Report 165, chapter 6; research on #1346, comment 36384):
    /// the doors' fixed time (opening, closing, kneeling, pulling out, and a platform's screen doors), then the time of
    /// its busiest door. A door's time is everyone who gets off, then everyone who gets on, each at their own seconds,
    /// shared by the channels the door's width gives (<see cref="VehicleSpec.BoardingChannels"/>); a door of two or more
    /// channels overlaps the two streams by <see cref="Overlap"/>, a single stream cannot. Where fares are paid on board
    /// everyone boards at the front door and gets off at the others; where they are paid off board
    /// (<see cref="StopBoarding.OffBoardFares"/>), or on trains and wide-door vehicles, every door serves both. Each step
    /// between the floor and the platform adds the same few tenths of a second to every person (<see cref="StepBoardSeconds"/>,
    /// flat until it is tuned in play, V3). Crowded vehicles board slower: above comfort load each boarding takes half as long again.
    /// </summary>
    public static class DwellModel
    {
        /// <summary>Level boarding (issue #421): each person on or off takes this share of the time, and the doors open this much sooner (no kneeling, no ramp).</summary>
        public const float LevelBoardingFactor = 0.8f;
        public const float LevelDoorSavingSeconds = 1.5f;

        /// <summary>Tickets checked off the bus (issue #421): each person boards in this share of the time, at every door.</summary>
        public const float OffBoardFareFactor = 0.75f;

        /// <summary>
        /// Fares checked on board at a validator by every door (#1549): each person boards in this share of the time it
        /// takes past the driver (TCRP Report 165, chapter 6: a smart card at the door against paying at the farebox; estimate).
        /// </summary>
        public const float OnBoardAllDoorFactor = 0.85f;

        /// <summary>How much of the shorter of getting off and getting on a door of two or more channels does at once (#1368): one stream cannot.</summary>
        public const float Overlap = 0.25f;

        /// <summary>Seconds each step adds to a person getting on, and getting off (#1393, V3: the same for every kind, tuned in play; Atkins).</summary>
        public const float StepBoardSeconds = 0.25f;
        public const float StepAlightSeconds = 0.3f;

        /// <summary>A floor within this of the platform is level (mm; research steps.level_vertical_mm).</summary>
        public const int LevelToleranceMm = 50;

        /// <summary>The height of one step, mm.</summary>
        public const int StepHeightMm = 180;

        /// <summary>
        /// People at the busiest hour who get off and on at a stop, as a share of the vehicle's comfortable load, for the
        /// timetable's planned dwell (#1393, B1): a stop turns over about a tenth of a full vehicle each way.
        /// </summary>
        public const float PeakTurnoverShare = 0.10f;

        public static float Seconds(TransitVehicleType type, int alighting, int boarding, int loadBefore) => Seconds(type, alighting, boarding, loadBefore, default);

        /// <summary>
        /// Steps between the vehicle's floor and a platform <paramref name="platformMm"/> high (#1393): 0 within
        /// <see cref="LevelToleranceMm"/>, else the difference in <see cref="StepHeightMm"/> steps, rounded up. Without a
        /// platform height (an old stop: no platform object yet, X18) or a floor of its own, the file's step-free flag
        /// answers as it always did: level, or one step; rail vehicles board at their own platforms and count none.
        /// </summary>
        public static int StepsTo(TransitVehicleType type, int? platformMm)
        {
            if (platformMm.HasValue && type.FloorMm > 0)
            {
                int diff = Math.Abs(type.FloorMm - Math.Max(0, platformMm.Value));
                return diff <= LevelToleranceMm ? 0 : (diff + StepHeightMm - 1) / StepHeightMm;
            }

            return type.StepFree || TransitModes.GuidewayOf(type.Mode) == Guideway.Rail ? 0 : 1;
        }

        /// <summary>
        /// The dwell at a stop with <paramref name="stop"/>'s boarding: at a bus rapid
        /// transit station (level platforms, tickets checked at its gates, #421) people
        /// get on through every door and quicker (TCRP Report 165, chapter 6: off-board
        /// payment and level boarding take a quarter and a fifth off each boarding); a
        /// platform height adds the steps up to it, and screen doors their own time.
        /// </summary>
        public static float Seconds(TransitVehicleType type, int alighting, int boarding, int loadBefore, in StopBoarding stop)
        {
            float door = (stop.LevelBoarding ? Math.Max(2f, type.DoorSeconds - LevelDoorSavingSeconds) : type.DoorSeconds) + Math.Max(0f, stop.ScreenDoorSeconds);
            alighting = Math.Max(0, alighting);
            boarding = Math.Max(0, boarding);
            if (alighting <= 0 && boarding <= 0)
            {
                return door;
            }

            float level = stop.LevelBoarding ? LevelBoardingFactor : 1f;
            int steps = stop.LevelBoarding && !stop.PlatformHeightMm.HasValue ? 0 : StepsTo(type, stop.PlatformHeightMm);
            // The line's fare check (#1549, FareChecks.Boarding): a line of an old save keeps the stop's own rule.
            float fare = stop.OffBoardFares ? OffBoardFareFactor : 1f;
            bool everyDoor = stop.OffBoardFares || type.AllDoorBoarding;
            (float factor, bool everyDoor)? checkedFare = FareChecks.Boarding(FareChecks.ForVehicle(stop.FareCheck, type), type.AllDoorBoarding); // a driverless vehicle of a mix at every door (#1577)
            if (checkedFare.HasValue)
            {
                fare = checkedFare.Value.factor;
                everyDoor = checkedFare.Value.everyDoor;
            }

            float getOn = type.BoardSeconds * level * fare + steps * StepBoardSeconds;
            if (loadBefore > type.ComfortCapacity)
            {
                getOn *= 1.5f;
            }

            float getOff = type.AlightSeconds * level + steps * StepAlightSeconds;
            // Assisted boarding (#1391, X14): each expected rider who waits for the ramp adds about a minute at their door, so
            // the stop grows by the busiest door's (#1520), not by everybody's one after another.
            float assisted = BusiestDoorBoardings(type, boarding, everyDoor) * stop.AssistSecondsPerBoarding;
            // A crowded platform (#1399, A14): each boarding takes a little longer through the crowd.
            float crowded = boarding * stop.CrowdingSecondsPerBoarding;
            return door + BusiestDoorSeconds(type, alighting, boarding, getOff, getOn, everyDoor) + assisted + crowded;
        }

        /// <summary>The people who get on at the busiest door (#1520): everyone at the only door or past the driver, else its share.</summary>
        static float BusiestDoorBoardings(TransitVehicleType type, int boarding, bool everyDoor)
        {
            int doors = Math.Max(1, type.Doors);
            return doors == 1 || !everyDoor ? boarding : Math.Min(boarding, boarding * type.PeakDoorShare / doors);
        }

        /// <summary>The slowest door's time: its share of everyone, each at their seconds, over its channels.</summary>
        static float BusiestDoorSeconds(TransitVehicleType type, int alighting, int boarding, float getOff, float getOn, bool everyDoor)
        {
            int doors = Math.Max(1, type.Doors);
            int channels = Math.Max(1, type.DoorChannels / doors);
            float peak = doors > 1 ? type.PeakDoorShare : 1f;
            if (doors == 1)
            {
                return Flow(alighting * getOff, boarding * getOn, channels);
            }

            if (everyDoor)
            {
                return Flow(alighting * getOff * peak / doors, boarding * getOn * peak / doors, channels);
            }

            // Fares at the driver: everyone gets on at the front door (one queue), and gets off at the others.
            float front = Flow(0f, boarding * getOn, channels);
            float rest = Flow(alighting * getOff * peak / (doors - 1), 0f, channels);
            return Math.Max(front, rest);
        }

        /// <summary>Seconds for <paramref name="off"/> and <paramref name="on"/> person-seconds through a door of <paramref name="channels"/>: one stream is one after the other, two or more overlap a little.</summary>
        static float Flow(float off, float on, int channels)
        {
            float total = off + on;
            if (channels >= 2)
            {
                total -= Overlap * Math.Min(off, on);
            }

            return total / Math.Max(1, channels);
        }

        /// <summary>
        /// Dwell a timetable allows per stop (#1393, B1): for the people of the busiest hour, a tenth of the comfortable
        /// load each way (<see cref="PeakTurnoverShare"/>), and never under the kind's shortest stop
        /// (<see cref="MinimumSeconds"/>); a call with fewer people than that still waits this long.
        /// </summary>
        public static float PlannedSeconds(TransitVehicleType type) => PlannedSeconds(type, default);

        /// <summary>The planned dwell at a stop with <paramref name="stop"/>'s platform (its height and screen doors).</summary>
        public static float PlannedSeconds(TransitVehicleType type, in StopBoarding stop)
        {
            int people = Math.Max(2, (int)Math.Round(type.ComfortCapacity * PeakTurnoverShare, MidpointRounding.AwayFromZero));
            return Math.Max(MinimumSeconds(type), Seconds(type, people, people, 0, stop));
        }

        /// <summary>The shortest stop a timetable plans for a kind of vehicle, seconds (research on #1346: bus 8, tram 12, metro 15, commuter 20, main line 30, high speed 60).</summary>
        public static float MinimumSeconds(TransitVehicleType type)
        {
            switch (type.Mode)
            {
                case TransitMode.Coach: return 60f;
                case TransitMode.Tram: return 12f;
                case TransitMode.LightRail:
                case TransitMode.Metro:
                case TransitMode.Monorail: return 15f;
                case TransitMode.CommuterRail:
                case TransitMode.RackRailway: return 20f;
                case TransitMode.HeavyRail: return 30f;
                case TransitMode.HighSpeedRail:
                case TransitMode.Maglev: return 60f;
                default: return 8f;
            }
        }
    }

    /// <summary>
    /// A vehicle calling at a stop: those whose leg ends here get off, then
    /// those waiting for this line here get on, first come first served, up to
    /// the vehicle's capacity. Riders stay together (a sampled rider of
    /// several trips boards whole or not at all, so loads stay honest).
    /// </summary>
    public static class Boarding
    {
        public static StopCall Serve(TransitVehicleType type, VehicleLoad load, StopQueues queues, int line, int roundIndex, ulong tick,
            List<Rider> alightedOut, List<Rider> boardedOut = null, StopBoarding stop = default)
        {
            var call = new StopCall();
            int before = load.Passengers;
            for (int i = 0; i < load.Riders.Count; i++)
            {
                Rider r = load.Riders[i];
                if (r.Leg.AlightAt == roundIndex)
                {
                    call.Alighted += r.Count;
                    alightedOut.Add(r);
                    load.Riders.RemoveAt(i--);
                }
            }

            int onBoard = before - call.Alighted;
            List<Rider> q = queues.QueueForBoarding(line, roundIndex);
            if (q != null)
            {
                int i = 0;
                while (i < q.Count)
                {
                    Rider r = q[i];
                    if (onBoard + r.Count > type.Capacity)
                    {
                        call.Denied += r.Count;
                        r.Denied++;
                        i++;
                        continue;
                    }

                    q.RemoveAt(i);
                    r.WaitTicks += tick - r.WaitingSince;
                    onBoard += r.Count;
                    call.Boarded += r.Count;
                    load.Riders.Add(r);
                    boardedOut?.Add(r);
                }
            }

            call.Load = onBoard;
            call.DwellSeconds = DwellModel.Seconds(type, call.Alighted, call.Boarded, before, stop);
            return call;
        }
    }

    /// <summary>
    /// How people board at a stop (issue #421): from a level platform, and with tickets checked off the vehicle (a bus rapid
    /// transit station). The default is a kerbside stop. #1393: the platform's height, when it has one (a drawn platform;
    /// null for today's stops), sets the steps from the vehicle's floor, and screen doors add their opening and closing time.
    /// </summary>
    public readonly struct StopBoarding
    {
        public readonly bool LevelBoarding;
        public readonly bool OffBoardFares;

        /// <summary>The platform's height above rail or road, mm; null when the stop has no platform of its own yet.</summary>
        public readonly int? PlatformHeightMm;

        /// <summary>Seconds the platform's screen doors add to the stop (<see cref="PlatformKindRules.PsdDwellSeconds"/>); 0 without.</summary>
        public readonly float ScreenDoorSeconds;

        /// <summary>
        /// Seconds of dwell each person boarding adds for assisted boarding (#1391, X14): the share of riders who need
        /// step-free access times the wait for the ramp, where boarding at this platform is assisted
        /// (<see cref="StepFreeBoarding.AssistDwellPerBoarding"/>); 0 where it is level or has steps.
        /// </summary>
        public readonly float AssistSecondsPerBoarding;

        /// <summary>Seconds of dwell each person boarding adds because the platform is crowded (#1399, A14: <see cref="PlatformCrowding"/>); 0 without crowding.</summary>
        public readonly float CrowdingSecondsPerBoarding;

        /// <summary>How the calling line's fares are checked here (#1549, <see cref="FareChecks.At"/>); <see cref="FareCheckAt.Legacy"/>: the stop's own rule, as before.</summary>
        public readonly FareCheckAt FareCheck;

        public StopBoarding(bool levelBoarding, bool offBoardFares, int? platformHeightMm = null, float screenDoorSeconds = 0f, float assistSecondsPerBoarding = 0f, float crowdingSecondsPerBoarding = 0f,
            FareCheckAt fareCheck = FareCheckAt.Legacy)
        {
            FareCheck = fareCheck;
            LevelBoarding = levelBoarding;
            OffBoardFares = offBoardFares;
            PlatformHeightMm = platformHeightMm;
            ScreenDoorSeconds = screenDoorSeconds;
            AssistSecondsPerBoarding = float.IsNaN(assistSecondsPerBoarding) ? 0f : Math.Max(0f, assistSecondsPerBoarding);
            CrowdingSecondsPerBoarding = float.IsNaN(crowdingSecondsPerBoarding) ? 0f : Math.Max(0f, crowdingSecondsPerBoarding);
        }

        public bool Any => LevelBoarding || OffBoardFares || PlatformHeightMm.HasValue || ScreenDoorSeconds > 0f || AssistSecondsPerBoarding > 0f || CrowdingSecondsPerBoarding > 0f
            || FareCheck != FareCheckAt.Legacy;

        /// <summary>The same boarding with the calling line's fare check here (#1549).</summary>
        public StopBoarding WithFareCheck(FareCheckAt check) =>
            new StopBoarding(LevelBoarding, OffBoardFares, PlatformHeightMm, ScreenDoorSeconds, AssistSecondsPerBoarding, CrowdingSecondsPerBoarding, check);
    }
}
