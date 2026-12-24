using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Air
{
    /// <summary>What a light aircraft is doing (issue #1430). Saved by number: append only.</summary>
    public enum LightPhase : byte
    {
        /// <summary>At its stand between flights.</summary>
        Parked,

        /// <summary>Pushed back by hand off the stand, tail first.</summary>
        Pushback,

        /// <summary>To the holding point.</summary>
        TaxiOut,

        /// <summary>Waiting there for the runway.</summary>
        Holding,

        /// <summary>Onto the runway.</summary>
        LineUp,

        /// <summary>The take-off run.</summary>
        TakeOff,

        /// <summary>Round the circuit, from lift-off to touchdown.</summary>
        Circuit,

        /// <summary>The run of a touch-and-go.</summary>
        Touch,

        /// <summary>The landing run.</summary>
        Landing,

        /// <summary>Turning off the runway.</summary>
        Vacate,

        /// <summary>Waiting off the runway for its way to the stand.</summary>
        Exit,

        /// <summary>To its stand.</summary>
        TaxiIn,

        /// <summary>Flying out to the map's edge.</summary>
        Leave,

        /// <summary>Beyond the map on a private flight (not drawn).</summary>
        Away,

        /// <summary>In from the map's edge to join the circuit and land.</summary>
        Join,

        /// <summary>From the holding point back to its stand: it was too late to take off, or never got the runway.</summary>
        TaxiBack,

        /// <summary>One round on the downwind leg while an airliner lands.</summary>
        Orbit,

        /// <summary>From there in to touchdown.</summary>
        Final,
    }

    /// <summary>One light aircraft (issue #1430). Its path is derived from what is saved (<see cref="LightTraffic.PathOf"/>).</summary>
    public sealed class LightAircraft
    {
        public int Id;
        public uint TypeKey;
        public long AirfieldId;

        /// <summary>Its runway's and its stand's ids (<see cref="Airfield.RunwayId"/>, <see cref="Airfield.StandId"/>).</summary>
        public int RunwayId, StandId;

        public bool FromA = true;

        /// <summary>Based at the airfield (else a visitor, gone for good after it leaves).</summary>
        public bool Based;

        public LightPhase Phase;
        public FlyingAgent Agent;

        /// <summary>Seconds left parked or away (below 0: ready for that long); seconds waited so far at the exit or the holding point.</summary>
        public double Wait;

        /// <summary>Landings left of the flight it is on; 0 on the way out of a private flight.</summary>
        public int LandingsLeft;

        /// <summary>Which way it leaves or comes in, degrees clockwise from north.</summary>
        public double Bearing;

        /// <summary>Where the leg it flies started (lift-off, or where it went around).</summary>
        public FlightPoint From;

        /// <summary>Go-arounds, and rounds waited on the downwind leg, since its last landing.</summary>
        public int Missed;

        /// <summary>Litres burnt since it last took on fuel.</summary>
        public double Burnt;

        /// <summary>
        /// Seconds to its touchdown (infinite while it is not coming in), the ids of the runways it is taxiing across and the seconds until it is
        /// clear of them. Saved, though they follow from its path: the airliners ask before the path is there again after a load.
        /// </summary>
        public double ToLandS = double.PositiveInfinity;

        public readonly List<int> Crossing = new List<int>();
        public double CrossingS;

        /// <summary>The runways its path on the ground crosses, and the path they were worked out for. Not saved.</summary>
        internal List<RunwayCrossing> Ways;
        internal FlightPath WaysFor;

        /// <summary>Its type and its runway's place, looked up each step, and its path (null while it stands still), with the airfield it was built for. Not saved.</summary>
        public LightAircraftType Type;
        public int Runway = -1;
        public FlightPath Path;
        internal Airfield PathFor;

        public bool OnRunway => Phase == LightPhase.LineUp || Phase == LightPhase.TakeOff || Phase == LightPhase.Touch ||
                                Phase == LightPhase.Landing || Phase == LightPhase.Vacate;

        public bool Airborne => Phase == LightPhase.Circuit || Phase == LightPhase.Leave || Phase == LightPhase.Join ||
                                Phase == LightPhase.Orbit || Phase == LightPhase.Final;

        /// <summary>Whether it is somewhere on the map (not away on a private flight).</summary>
        public bool OnMap => Phase != LightPhase.Away;

        /// <summary>Seconds until it is off the runway, at the most (0 when it is not on it): from the phase only, so it is the same right after a load.</summary>
        internal double SecondsOnRunway
        {
            get
            {
                switch (Phase)
                {
                    case LightPhase.LineUp: return 50;
                    case LightPhase.TakeOff: return 25;
                    case LightPhase.Touch: return 12;
                    case LightPhase.Landing: return 35;
                    case LightPhase.Vacate: return 15;
                    default: return 0;
                }
            }
        }
    }

    /// <summary>What the light aircraft fly in now: whether they may take off by the light, the hour and the weather, and the map's edge.</summary>
    public readonly struct LightConditions
    {
        public readonly bool Open;
        public readonly FlightBounds Bounds;
        public readonly uint Seed;

        public LightConditions(bool open, FlightBounds bounds, uint seed = 0)
        {
            Open = open;
            Bounds = bounds;
            Seed = seed;
        }
    }

    /// <summary>
    /// The light aircraft over the city (issue #1430; docs/AVIATION.md "Light
    /// aircraft"): some are based on the stands too small for an airliner and
    /// fly training circuits or private flights off the map, others visit.
    /// They share the runways with the airliners and always give way to them
    /// (<see cref="AirTraffic"/> asks <see cref="ClearAt"/> whether one of them
    /// is on a runway or crossing it), hold short of the runways they taxi across,
    /// turn in to land only when no airliner is due before them or close behind,
    /// take off by day in good weather only, keep to the
    /// airport's closures and to the crosswind they can take, and go round again
    /// when the runway is not clear. One of them at a time moves on an
    /// airfield's taxiways. On the airliners' clock, true to speed. Deterministic:
    /// airfields by id, aircraft by id, chance from a hash of the seed, the
    /// airfield and a counter. Plain C#.
    /// </summary>
    public sealed class LightTraffic : IRunwayOccupancy
    {
        /// <summary>Stands with a widest wingspan up to this are light aircraft's (code letter B), metres.</summary>
        public const double MaxStandSpanM = 24;

        /// <summary>The runway must be clear this long before touchdown, seconds, or it goes around.</summary>
        public const double DecisionS = 8;

        /// <summary>An airliner this close to touching down has the runway to itself, and they keep off it this long after one took off or landed (wake), seconds.</summary>
        public const double AirlinerGapS = 90, WakeGapS = 120;

        /// <summary>No airliner starts to taxi across a runway this long before one of them lands on it, seconds; one further off goes around for it.</summary>
        public const double CrossGapS = 25;

        /// <summary>After this many go-arounds or rounds in a row it flies away to land elsewhere.</summary>
        public const int MaxMissed = 5;

        /// <summary>They wait this long for airliners on the taxiways, seconds, then go.</summary>
        public const double TaxiPatienceS = 180;

        /// <summary>At the holding point they turn back to the stand after this long once the field is dark or shut, and after this long at a runway that is never free, seconds.</summary>
        public const double HoldShutS = 300, HoldBusyS = 1800;

        /// <summary>Closer than this behind another they slow down, metres.</summary>
        public const double FollowM = 700;

        /// <summary>Between two aircraft leaving the same airfield, seconds at least.</summary>
        public const double DepartureGapS = 60;

        const double AirAccel = 1.0, AirDecel = 0.5, TaxiAccel = 0.5, TaxiDecel = 1.0;

        /// <summary>An airfield's light stands, kept while the airfield and the types on offer stay the same.</summary>
        sealed class StandList
        {
            public Airfield Field;
            public IReadOnlyList<LightAircraftType> Types;
            public IReadOnlyList<AircraftType> Airliners;
            public readonly List<int> Stands = new List<int>();
        }

        /// <summary>One airfield's state.</summary>
        public sealed class FieldState
        {
            public long Id;
            public ulong Draws;

            /// <summary>When the next visitor comes, and from when the next flight may leave (the movements an hour), seconds of the airliners' clock.</summary>
            public double NextVisitor, NextFlight;

            /// <summary>Seconds the next flight has been kept at its stand by airliners on the taxiways (<see cref="TaxiPatienceS"/>).</summary>
            public double Delayed;
        }

        readonly List<LightAircraft> m_Aircraft = new List<LightAircraft>();
        readonly SortedDictionary<long, FieldState> m_States = new SortedDictionary<long, FieldState>();
        readonly Dictionary<long, Airfield> m_Fields = new Dictionary<long, Airfield>();
        readonly Dictionary<uint, LightAircraftType> m_Types = new Dictionary<uint, LightAircraftType>();
        readonly List<LightAircraftType> m_Candidates = new List<LightAircraftType>();
        readonly List<long> m_Gone = new List<long>();
        readonly List<LightAircraft> m_Ready = new List<LightAircraft>();
        readonly Dictionary<long, StandList> m_Stands = new Dictionary<long, StandList>();
        IReadOnlyList<LightAircraftType> m_TypeList;
        IReadOnlyList<AircraftType> m_Airliners;
        AerodromeRules m_Rules = new AerodromeRules();
        LightConditions m_Now;

        /// <summary>The airliners they share the runways with. Not saved: set before the airliners' first step, so <see cref="ClearAt"/> answers alike right after a load.</summary>
        public AirTraffic Air;

        /// <summary>The next aircraft's id.</summary>
        public int NextId = 1;

        /// <summary>Take-offs and landings so far (a touch-and-go is one of each), and litres of fuel taken on.</summary>
        public long TakeOffs, Landings;
        public double Litres;

        /// <summary>Called when one lands (true: a touch-and-go), and when one parks and takes on the litres it burnt; or null. Not saved.</summary>
        public Action<LightAircraft, bool> Landed;
        public Action<LightAircraft, double> Refuelled;

        /// <summary>Every light aircraft, by id.</summary>
        public IReadOnlyList<LightAircraft> Aircraft => m_Aircraft;

        public bool IsEmpty => m_Aircraft.Count == 0 && m_States.Count == 0;

        public void Clear()
        {
            m_Aircraft.Clear();
            m_States.Clear();
            m_Fields.Clear();
            m_Stands.Clear();
            NextId = 1;
            TakeOffs = Landings = 0;
            Litres = 0;
        }

        // ---------------------------------------------------------------- who flies where

        /// <summary>The places of the stands light aircraft use: too small for every airliner on offer, big enough for some light aircraft; in order.</summary>
        public static void LightStands(Airfield f, IReadOnlyList<LightAircraftType> types, IReadOnlyList<AircraftType> airliners, List<int> into)
        {
            into.Clear();
            for (int i = 0; i < f.Stands.Count; i++)
            {
                Stand s = f.Stands[i];
                if (!(s.MaxWingspan > 0) || s.MaxWingspan > MaxStandSpanM + 1e-6) continue;
                bool airliner = false, light = false;
                if (airliners != null)
                {
                    foreach (AircraftType t in airliners) airliner |= s.Takes(t) && f.Takes(t);
                }

                if (types != null)
                {
                    foreach (LightAircraftType t in types) light |= s.Takes(t.Airframe) && RunwayFor(f, t) >= 0;
                }

                if (light && !airliner) into.Add(i);
            }
        }

        /// <summary>The place of the runway a type flies from at an airfield: the shortest one that takes both arrivals and departures, is long enough and admits it; -1 for none.</summary>
        public static int RunwayFor(Airfield f, LightAircraftType t)
        {
            if (f == null || t == null || !f.Takes(t.Airframe)) return -1;
            int best = -1;
            for (int i = 0; i < f.Runways.Count; i++)
            {
                Runway r = f.Runways[i];
                if (!r.TakesArrivals || !r.TakesDepartures || r.Length + 1e-6 < t.RunwayNeeded) continue;
                if (f.AdmitsOn != null && !f.AdmitsOn(t.Airframe, i)) continue;
                if (best < 0 || r.Length < f.Runways[best].Length - 1e-6) best = i;
            }

            return best;
        }

        /// <summary>How many of an airfield's <paramref name="stands"/> light stands have an aircraft based there.</summary>
        public static int BasedCount(int stands, AerodromeRules rules) =>
            stands <= 0 || !(rules.LightBasedPct > 0) ? 0 : Math.Max(1, (int)Math.Floor(stands * rules.LightBasedPct / 100 + 1e-9));

        /// <summary>
        /// Take-offs and landings an hour an airfield's light aircraft make while they may fly, as planned: each based
        /// aircraft flies one flight after another, and each visitor lands and leaves; at most the rules' movements an hour.
        /// What the noise contours reckon with.
        /// </summary>
        public static double ExpectedPerHour(int lightStands, double runwayM, AerodromeRules rules)
        {
            int based = BasedCount(lightStands, rules);
            double train = rules.LightTrainingPct / 100, perFlight = TrainingMovements(rules) * train + 2 * (1 - train);
            double lap = (2 * (runwayM + LightPlans.UpwindBeyondM + LightPlans.FinalM) + 2 * LightPlans.CircuitOffsetM) / 45 / 60;
            double cycle = rules.LightGroundMin + 8 + train * rules.LightLandingsPerTraining * lap + (1 - train) * (rules.LightTripMin + 6);
            double visitors = lightStands > based && rules.LightVisitorMin > 0 ? 2 * 60 / rules.LightVisitorMin : 0;
            return Math.Min(rules.LightMovementsPerHour, based * perFlight * 60 / Math.Max(1, cycle) + visitors);
        }

        static int TrainingMovements(AerodromeRules rules) => 2 * Math.Max(1, rules.LightLandingsPerTraining);

        // ---------------------------------------------------------------- the step

        double Clock => Air.Clock;

        /// <summary>
        /// Flies <paramref name="seconds"/> at the airfields <paramref name="air"/> last flew at, after it: new
        /// aircraft, visitors, and each one on its way. The airliners' clock, wind, closures and curfew hold.
        /// </summary>
        public void Step(double seconds, AirTraffic air, IReadOnlyList<Airfield> fields, IReadOnlyList<LightAircraftType> types,
            IReadOnlyList<AircraftType> airliners, in LightConditions now, AerodromeRules rules)
        {
            if (!(seconds > 0) || air == null) return;
            Air = air;
            m_Now = now;
            m_Rules = rules ?? new AerodromeRules();
            m_Airliners = airliners;
            Sync(fields, types);
            foreach (FieldState s in m_States.Values)
            {
                Populate(s, m_Fields[s.Id]);
                Depart(s, m_Fields[s.Id], seconds);
            }

            for (int i = 0; i < m_Aircraft.Count; i++)
            {
                if (Advance(m_Aircraft[i], seconds)) continue;
                m_Aircraft.RemoveAt(i);
                i--;
            }
        }

        /// <summary>Takes in the airfields and types of this step; drops aircraft whose airfield, stand or type has gone, and parks those whose runway has.</summary>
        void Sync(IReadOnlyList<Airfield> fields, IReadOnlyList<LightAircraftType> types)
        {
            m_TypeList = types;
            m_Types.Clear();
            if (types != null)
            {
                foreach (LightAircraftType t in types) m_Types[t.Key] = t;
            }

            m_Fields.Clear();
            if (fields != null)
            {
                foreach (Airfield f in fields)
                {
                    if (f == null || f.Runways.Count == 0) continue;
                    if (StandsOf(f).Count > 0) m_Fields[f.Id] = f;
                }
            }

            m_Gone.Clear();
            foreach (long id in m_States.Keys)
            {
                if (!m_Fields.ContainsKey(id)) m_Gone.Add(id);
            }

            foreach (long id in m_Gone)
            {
                m_States.Remove(id);
                m_Stands.Remove(id);
            }

            foreach (long id in m_Fields.Keys)
            {
                // One state each, in a sorted table: the order they are added in does not matter.
                if (!m_States.ContainsKey(id)) m_States[id] = new FieldState { Id = id, NextVisitor = Clock, NextFlight = Clock };
            }

            for (int i = 0; i < m_Aircraft.Count; i++)
            {
                LightAircraft a = m_Aircraft[i];
                if (!m_Fields.TryGetValue(a.AirfieldId, out Airfield f) || f.StandIndex(a.StandId) < 0 || !m_Types.TryGetValue(a.TypeKey, out LightAircraftType t))
                {
                    m_Aircraft.RemoveAt(i);
                    i--;
                    continue;
                }

                if (!ReferenceEquals(a.Type, t) || !ReferenceEquals(a.PathFor, f))
                {
                    a.Type = t;
                    a.PathFor = f;
                    a.Path = null;
                }

                a.Runway = f.RunwayIndex(a.RunwayId);
                if (a.Runway < 0)
                {
                    // Its runway has gone: it is back at its stand.
                    a.Runway = Math.Max(0, RunwayFor(f, t));
                    a.RunwayId = f.RunwayId(a.Runway);
                    if (a.Phase != LightPhase.Away) Park(a, 60);
                }

                // All of them before any moves: they look at one another.
                if (a.Path == null) a.Path = PathOf(a, f);
            }
        }

        List<int> StandsOf(Airfield f)
        {
            if (!m_Stands.TryGetValue(f.Id, out StandList l)) m_Stands[f.Id] = l = new StandList();
            if (!ReferenceEquals(l.Field, f) || !ReferenceEquals(l.Types, m_TypeList) || !ReferenceEquals(l.Airliners, m_Airliners))
            {
                l.Field = f;
                l.Types = m_TypeList;
                l.Airliners = m_Airliners;
                LightStands(f, m_TypeList, m_Airliners, l.Stands);
            }

            return l.Stands;
        }

        /// <summary>A number from 0 (inclusive) to 1 (exclusive) for this airfield's next draw.</summary>
        double Draw(FieldState s)
        {
            s.Draws++;
            ulong z = (ulong)s.Id * 0xD6E8FEB86659FD93UL ^ s.Draws * 0xBF58476D1CE4E5B9UL ^ m_Now.Seed * 0x94D049BB133111EBUL ^ 0x1430UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (z >> 11) * (1.0 / (1UL << 53));
        }

        /// <summary>Seconds around <paramref name="minutes"/>: half to one and a half times it.</summary>
        double Spread(FieldState s, double minutes) => minutes * 60 * (0.5 + Draw(s));

        /// <summary>Adds the aircraft based here that are missing, and a visitor when one is due.</summary>
        void Populate(FieldState s, Airfield f)
        {
            List<int> stands = StandsOf(f);
            int based = 0;
            foreach (LightAircraft a in m_Aircraft)
            {
                if (a.AirfieldId == s.Id && a.Based) based++;
            }

            for (int want = BasedCount(stands.Count, m_Rules); based < want; based++)
            {
                LightAircraft a = New(s, f, true);
                if (a == null) break;
                a.Phase = LightPhase.Parked;
                a.Wait = Draw(s) * m_Rules.LightGroundMin * 60;
            }

            if (Clock < s.NextVisitor) return;
            if (!(m_Rules.LightVisitorMin > 0))
            {
                s.NextVisitor = Clock + 600;
                return;
            }

            // Not now (dark, closed, full, no stand): look again in a minute.
            s.NextVisitor = Clock + 60;
            if (!MayCome(s.Id) || !HasRoom(s.Id) || !HasFreeStand(f)) return;
            LightAircraft v = New(s, f, false);
            if (v == null) return;
            v.Bearing = Draw(s) * 360;
            if (!TryUse(v, f))
            {
                m_Aircraft.Remove(v);
                return;
            }

            v.LandingsLeft = 1;
            Enter(v, LightPhase.Join, v.Type.CruiseSpeed);
            s.NextVisitor = Clock + Spread(s, m_Rules.LightVisitorMin);
        }

        bool HasFreeStand(Airfield f)
        {
            foreach (int stand in StandsOf(f))
            {
                if (IsFree(f, f.StandId(stand))) return true;
            }

            return false;
        }

        bool IsFree(Airfield f, int standId)
        {
            foreach (LightAircraft a in m_Aircraft)
            {
                if (a.AirfieldId == f.Id && a.StandId == standId) return false;
            }

            foreach (Aircraft a in Air.Aircraft)
            {
                if (a.AirfieldId == f.Id && a.Stand == standId) return false;
            }

            return true;
        }

        /// <summary>A new aircraft with the first free light stand and a type that fits it; null when there is none.</summary>
        LightAircraft New(FieldState s, Airfield f, bool based)
        {
            foreach (int stand in StandsOf(f))
            {
                int id = f.StandId(stand);
                if (!IsFree(f, id)) continue;
                m_Candidates.Clear();
                foreach (LightAircraftType t in m_TypeList)
                {
                    if (f.Stands[stand].Takes(t.Airframe) && RunwayFor(f, t) >= 0) m_Candidates.Add(t);
                }

                if (m_Candidates.Count == 0) continue;
                LightAircraftType type = m_Candidates[Math.Min(m_Candidates.Count - 1, (int)(Draw(s) * m_Candidates.Count))];
                int runway = RunwayFor(f, type);
                var a = new LightAircraft
                {
                    Id = NextId++, Type = type, TypeKey = type.Key, AirfieldId = f.Id, StandId = id, Based = based,
                    Runway = runway, RunwayId = f.RunwayId(runway), PathFor = f,
                };
                m_Aircraft.Add(a);
                return a;
            }

            return null;
        }

        // ---------------------------------------------------------------- the rules of the air

        /// <summary>Whether aircraft may leave for or come to an airfield now: by day, in good weather, and while it is open.</summary>
        bool MayCome(long airfieldId) =>
            m_Now.Open && m_Rules.LightMovementsPerHour > 0 && !(Air.Shut != null && Air.Shut(airfieldId)) && !(Air.Gate != null && Air.Gate.Closed(airfieldId));

        /// <summary>Whether the circuit has room for another.</summary>
        bool HasRoom(long airfieldId)
        {
            int n = 0;
            foreach (LightAircraft a in m_Aircraft)
            {
                if (a.AirfieldId != airfieldId) continue;
                if (a.Phase == LightPhase.Join || a.Phase == LightPhase.Circuit || a.Phase == LightPhase.Touch || a.Phase == LightPhase.Orbit || a.Phase == LightPhase.Final) n++;
                else if (a.LandingsLeft > 0 && a.Phase >= LightPhase.Pushback && a.Phase <= LightPhase.TakeOff) n++;
            }

            return n < m_Rules.LightMaxInCircuit;
        }

        /// <summary>
        /// Gives an aircraft its runway and the way it is used now, the airliners' way into the wind; false while the
        /// crosswind is more than it takes, while the runway waits to be turned round (<see cref="AirTraffic.TurnWanted"/>), or
        /// while others still fly the other way round (they land first).
        /// </summary>
        bool TryUse(LightAircraft a, Airfield f)
        {
            int r = RunwayFor(f, a.Type);
            if (r < 0) return false;
            if (f.CrosswindLimitKt != null && Air.CrosswindKt(f.Runways[r]) > f.CrosswindLimitKt(a.Type.Airframe)) return false;
            if (Air.TurnWanted(f.Id, r)) return false;
            AirTraffic.AirfieldState air = Air.StateOf(f.Id);
            bool fromA = air == null || r >= air.Runways.Count || air.Runways[r].FromA;
            int id = f.RunwayId(r);
            foreach (LightAircraft b in m_Aircraft)
            {
                if (b == a || b.AirfieldId != a.AirfieldId || b.RunwayId != id || b.FromA == fromA) continue;
                if (Uses(b)) return false;
            }

            a.Runway = r;
            a.RunwayId = id;
            a.FromA = fromA;
            return true;
        }

        /// <summary>Whether an aircraft is on its way to its runway, on it, or round it in the air.</summary>
        static bool Uses(LightAircraft b) => b.Phase != LightPhase.Parked && b.Phase != LightPhase.Away && b.Phase != LightPhase.TaxiIn &&
                                             b.Phase != LightPhase.TaxiBack && b.Phase != LightPhase.Leave;

        /// <summary>Whether an aircraft off the runway may taxi to its stand now: no other light one is moving on the ground, and no airliner is on the taxiways (unless it has waited long).</summary>
        bool GroundClear(LightAircraft a, double waited) =>
            LightGroundClear(a.AirfieldId, a, false) && (waited >= TaxiPatienceS || !AirlinerTaxies(a.AirfieldId));

        /// <summary>Whether no light aircraft but <paramref name="a"/> moves on an airfield's ground, nor waits for the runway or comes off it when the one asking is <paramref name="leaving"/> its stand.</summary>
        bool LightGroundClear(long airfieldId, LightAircraft a, bool leaving)
        {
            foreach (LightAircraft b in m_Aircraft)
            {
                if (b == a || b.AirfieldId != airfieldId) continue;
                if (b.Phase == LightPhase.Pushback || b.Phase == LightPhase.TaxiOut || b.Phase == LightPhase.TaxiIn || b.Phase == LightPhase.TaxiBack) return false;
                // Only one waits at the holding point, and landed ones go first.
                if (leaving && (b.Phase == LightPhase.Holding || b.Phase == LightPhase.LineUp || b.Phase == LightPhase.Landing ||
                                b.Phase == LightPhase.Vacate || b.Phase == LightPhase.Exit)) return false;
            }

            return true;
        }

        bool AirlinerTaxies(long airfieldId)
        {
            foreach (Aircraft b in Air.Aircraft)
            {
                if (b.AirfieldId == airfieldId && (b.Phase == FlightPhase.Pushback || b.Phase == FlightPhase.TaxiOut || b.Phase == FlightPhase.TaxiIn)) return true;
            }

            return false;
        }

        static bool Shares(Airfield f, int runway, int other, bool fromA) =>
            runway == other || RunwayLayout.SharesGround(f.LinkOf(runway, other, fromA));

        /// <summary>Whether the runway is an aircraft's to use: nobody else on it or on one that crosses it, no airliner about to land there, and the wake of the last one gone.</summary>
        bool RunwayFree(LightAircraft a, Airfield f)
        {
            foreach (LightAircraft b in m_Aircraft)
            {
                if (b == a || b.AirfieldId != a.AirfieldId) continue;
                if ((b.OnRunway || b.Phase == LightPhase.Exit) && Shares(f, a.Runway, b.Runway, a.FromA)) return false;
                if (b.Crossing.Contains(a.RunwayId)) return false;
            }

            foreach (Aircraft b in Air.Aircraft)
            {
                if (b.AirfieldId != a.AirfieldId || !Shares(f, a.Runway, b.Runway, a.FromA)) continue;
                if (b.OnRunway) return false;
                if (b.Phase == FlightPhase.Approach && b.Path != null &&
                    (b.Path.Length - b.Agent.Distance) / Math.Max(1, b.Agent.Speed) < AirlinerGapS) return false;
            }

            RunwayBlock ground = Air.RunwayBlockOf(a.AirfieldId, a.Runway);
            if (ground != null && !ground.IsFree) return false;
            AirTraffic.AirfieldState s = Air.StateOf(a.AirfieldId);
            if (s == null || a.Runway >= s.Runways.Count) return true;
            AirTraffic.RunwayState rs = s.Runways[a.Runway];
            return !(Clock < rs.LastTakeOff + WakeGapS) && !(Clock >= rs.LastArrival && Clock < rs.LastArrival + WakeGapS);
        }

        /// <summary>
        /// Whether an aircraft may turn in from the downwind leg: no airliner lands before it or less than <see cref="AirlinerGapS"/>
        /// after it, so none comes up behind it on the final approach, and the wake of the last one will be gone.
        /// </summary>
        bool FinalClear(LightAircraft a, Airfield f)
        {
            double left = LightPlans.DecideToLandM / ((a.Type.CircuitSpeed + a.Type.ApproachSpeed) * 0.5);
            foreach (Aircraft b in Air.Aircraft)
            {
                if (b.AirfieldId == a.AirfieldId && Shares(f, a.Runway, b.Runway, a.FromA) && GoAround.SecondsToTouchdown(b) < left + AirlinerGapS) return false;
            }

            AirTraffic.AirfieldState s = Air.StateOf(a.AirfieldId);
            if (s == null || a.Runway >= s.Runways.Count) return true;
            // The last arrival is the one booked, still to come while it is on the approach: that one was looked at above.
            double last = s.Runways[a.Runway].LastArrival;
            return !(Clock >= last && Clock + left < last + WakeGapS);
        }

        /// <summary>
        /// Whether an aircraft may taxi across the runway at a place, <paramref name="seconds"/> until it is clear of it: nobody on it
        /// or crossing it, and no landing on it until well after.
        /// </summary>
        bool MayTaxiAcross(LightAircraft a, Airfield f, int runway, double seconds)
        {
            int id = f.RunwayId(runway);
            foreach (LightAircraft b in m_Aircraft)
            {
                if (b == a || b.AirfieldId != a.AirfieldId) continue;
                if (b.Crossing.Contains(id) || (b.RunwayId == id && (b.OnRunway || b.ToLandS < seconds + DecisionS))) return false;
            }

            double gap = Math.Max(FlightPlans.ArrivalGapS, seconds + GoAround.DecisionS + DecisionS);
            foreach (Aircraft b in Air.Aircraft)
            {
                if (b.AirfieldId == a.AirfieldId && b.Runway == runway && (b.OnRunway || GoAround.SecondsToTouchdown(b) < gap)) return false;
            }

            RunwayBlock ground = Air.RunwayBlockOf(a.AirfieldId, runway);
            return ground == null || ground.IsFree;
        }

        /// <summary>Whether an airliner may start across the runway (<see cref="AirTraffic.RunwayOccupancy"/>): no light aircraft on it or about to land on it.</summary>
        public bool MayCross(long airfieldId, int runway, double clock)
        {
            if (ClearAt(airfieldId, runway, clock) > clock) return false;
            int id = Air?.AirfieldOf(airfieldId)?.RunwayId(runway) ?? 0;
            foreach (LightAircraft a in m_Aircraft)
            {
                if (a.AirfieldId == airfieldId && a.RunwayId == id && a.ToLandS < CrossGapS) return false;
            }

            return true;
        }

        /// <summary>Whether a light aircraft still uses the runway the way it is used now (<see cref="AirTraffic.RunwayOccupancy"/>).</summary>
        public bool InUse(long airfieldId, int runway)
        {
            int id = Air?.AirfieldOf(airfieldId)?.RunwayId(runway) ?? 0;
            foreach (LightAircraft a in m_Aircraft)
            {
                if (a.AirfieldId == airfieldId && a.RunwayId == id && Uses(a)) return true;
            }

            return false;
        }

        /// <summary>When a light aircraft on the runway, on one that crosses it, or taxiing across it, is off it (<see cref="AirTraffic.RunwayOccupancy"/>); <paramref name="clock"/> when none is.</summary>
        public double ClearAt(long airfieldId, int runway, double clock)
        {
            double at = clock;
            foreach (LightAircraft a in m_Aircraft)
            {
                if (a.AirfieldId != airfieldId || (!a.OnRunway && a.Crossing.Count == 0)) continue;
                Airfield f = Air?.AirfieldOf(airfieldId);
                if (f != null && a.Crossing.Contains(f.RunwayId(runway))) at = Math.Max(at, clock + a.CrossingS);
                if (!a.OnRunway) continue;
                bool shares = f == null || a.Runway < 0 || runway >= f.Runways.Count || Shares(f, runway, a.Runway, true);
                if (shares) at = Math.Max(at, clock + a.SecondsOnRunway);
            }

            return at;
        }

        // ---------------------------------------------------------------- one aircraft

        /// <summary>The path of an aircraft's phase, or null while it stands still or is away.</summary>
        public FlightPath PathOf(LightAircraft a, Airfield f)
        {
            if (a?.Type == null || f == null || a.Runway < 0 || a.Runway >= f.Runways.Count) return null;
            Runway r = f.Runways[a.Runway];
            int stand = f.StandIndex(a.StandId);
            switch (a.Phase)
            {
                case LightPhase.Pushback: return FlightPlans.Pushback(f, r, a.FromA, a.Type.Airframe, stand);
                case LightPhase.TaxiOut:
                case LightPhase.Holding: return LightPlans.TaxiOut(f, r, a.FromA, a.Type, stand, a.Runway);
                case LightPhase.LineUp: return LightPlans.LineUp(f, r, a.FromA, a.Runway);
                case LightPhase.TakeOff: return LightPlans.TakeOff(r, a.FromA, a.Type);
                case LightPhase.Circuit: return LightPlans.Circuit(r, a.FromA, a.From, m_Rules.LightCircuitHeightM);
                case LightPhase.Touch: return LightPlans.Touch(r, a.FromA);
                case LightPhase.Landing: return LightPlans.Landing(r, a.FromA, a.Type);
                case LightPhase.Vacate:
                case LightPhase.Exit: return LightPlans.Vacate(f, r, a.FromA, a.Type, a.Runway);
                case LightPhase.TaxiIn: return LightPlans.TaxiIn(f, r, a.FromA, a.Type, stand, a.Runway);
                case LightPhase.TaxiBack: return LightPlans.TaxiBack(f, r, a.FromA, a.Type, stand, a.Runway);
                case LightPhase.Leave: return LightPlans.Leave(r, a.FromA, a.From, a.Bearing, m_Now.Bounds, m_Rules.LightCircuitHeightM);
                case LightPhase.Orbit: return LightPlans.Orbit(r, a.FromA, a.From);
                case LightPhase.Final: return LightPlans.Arrive(r, a.FromA, a.From, m_Rules.LightCircuitHeightM);
                case LightPhase.Join: return LightPlans.Join(r, a.FromA, a.Bearing, m_Now.Bounds, m_Rules.LightCircuitHeightM);
                default: return null;
            }
        }

        /// <summary>Where an aircraft is now; false while it is away, or before its first step after a load.</summary>
        public static bool TryPose(LightAircraft a, out FlightPose pose)
        {
            pose = default;
            Airfield f = a?.PathFor;
            if (f == null || a.Type == null || !a.OnMap) return false;
            if (a.Path != null)
            {
                pose = a.Agent.Pose(a.Path);
                // Pushed back: it moves tail first.
                if (a.Phase == LightPhase.Pushback) pose = new FlightPose(pose.X, pose.Y, pose.Z, pose.Yaw + Math.PI, 0);
                return true;
            }

            int i = f.StandIndex(a.StandId);
            if (i < 0 || a.Phase != LightPhase.Parked) return false;
            FlightPoint at = f.Stands[i].ParkedAt(a.Type.Airframe);
            pose = new FlightPose(at.X, at.Y, at.Z, f.Stands[i].Yaw, 0);
            return true;
        }

        void Enter(LightAircraft a, LightPhase phase, double speed)
        {
            a.Phase = phase;
            a.Agent = new FlyingAgent(0, speed);
            a.Wait = 0;
            a.Path = PathOf(a, a.PathFor);
            a.Crossing.Clear();
        }

        void Park(LightAircraft a, double wait)
        {
            a.Phase = LightPhase.Parked;
            a.Agent = default;
            a.Path = null;
            a.Wait = wait;
            a.LandingsLeft = 0;
            a.Missed = 0;
            a.Crossing.Clear();
        }

        /// <summary>Moves one aircraft and says when it lands; false when it is gone (a visitor off the map).</summary>
        bool Advance(LightAircraft a, double seconds)
        {
            bool stays = Move(a, seconds);
            bool lands = a.Path != null && (a.Phase == LightPhase.Circuit || a.Phase == LightPhase.Join || a.Phase == LightPhase.Final);
            a.ToLandS = lands ? (a.Path.Length - a.Agent.Distance) / Math.Max(1, a.Agent.Speed) : double.PositiveInfinity;
            return stays;
        }

        bool Move(LightAircraft a, double seconds)
        {
            Airfield f = m_Fields[a.AirfieldId];
            FieldState s = m_States[a.AirfieldId];
            LightAircraftType t = a.Type;
            if (a.Airborne) a.Burnt += t.LitresPerHour * seconds / 3600;
            switch (a.Phase)
            {
                case LightPhase.Parked:
                    a.Wait -= seconds; // ready at 0: Depart sends it
                    return true;
                case LightPhase.Pushback:
                    if (a.Agent.Step(a.Path, seconds, LightPlans.PushbackSpeed, 0, 0.3, 0.5)) Enter(a, LightPhase.TaxiOut, 0);
                    return true;
                case LightPhase.TaxiOut:
                    if (Taxi(a, f, seconds)) a.Phase = LightPhase.Holding;
                    return true;
                case LightPhase.Holding:
                    a.Wait += seconds;
                    // The runway waits to be turned round: back to the stand, and out to the other end later.
                    bool turn = Air.TurnWanted(a.AirfieldId, a.Runway), may = MayCome(a.AirfieldId) && !turn;
                    double limit = turn ? 0 : may ? HoldBusyS : HoldShutS;
                    if (may && RunwayFree(a, f)) Enter(a, LightPhase.LineUp, 0);
                    else if (a.Wait >= limit && GroundClear(a, a.Wait - limit)) Enter(a, LightPhase.TaxiBack, 0);
                    return true;
                case LightPhase.LineUp:
                    if (a.Agent.Step(a.Path, seconds, LightPlans.TaxiSpeed, 0, TaxiAccel, TaxiDecel)) Enter(a, LightPhase.TakeOff, 0);
                    return true;
                case LightPhase.TakeOff:
                case LightPhase.Touch:
                    if (a.Agent.Step(a.Path, seconds, t.RotationSpeed, t.RotationSpeed, t.Airframe.Acceleration, t.Airframe.Braking)) LiftOff(a);
                    return true;
                case LightPhase.Circuit:
                case LightPhase.Orbit:
                case LightPhase.Final:
                    Circle(a, f, t.CircuitSpeed, seconds);
                    return true;
                case LightPhase.Join:
                    // At its cruising speed until the circuit's last third, then as the others.
                    Circle(a, f, a.Path.Length - a.Agent.Distance > 7_000 ? t.CruiseSpeed : t.CircuitSpeed, seconds);
                    return true;
                case LightPhase.Landing:
                    if (a.Agent.Step(a.Path, seconds, t.ApproachSpeed, LightPlans.TurnOffSpeed, 0.1, t.Airframe.Braking)) Enter(a, LightPhase.Vacate, a.Agent.Speed);
                    return true;
                case LightPhase.Vacate:
                    if (a.Agent.Step(a.Path, seconds, LightPlans.TurnOffSpeed, 0, TaxiAccel, TaxiDecel))
                    {
                        a.Phase = LightPhase.Exit;
                        a.Wait = 0;
                    }

                    return true;
                case LightPhase.Exit:
                    a.Wait += seconds;
                    if (GroundClear(a, a.Wait)) Enter(a, LightPhase.TaxiIn, 0);
                    return true;
                case LightPhase.TaxiIn:
                case LightPhase.TaxiBack:
                    if (!Taxi(a, f, seconds)) return true;
                    if (a.Burnt > 0)
                    {
                        Litres += a.Burnt;
                        Refuelled?.Invoke(a, a.Burnt);
                        a.Burnt = 0;
                    }

                    Park(a, Spread(s, m_Rules.LightGroundMin));
                    return true;
                case LightPhase.Leave:
                    if (!a.Agent.Step(a.Path, seconds, t.CruiseSpeed, t.CruiseSpeed, AirAccel, AirDecel)) return true;
                    if (!a.Based) return false;
                    a.Phase = LightPhase.Away;
                    a.Agent = default;
                    a.Path = null;
                    a.Missed = 0;
                    a.Wait = Spread(s, m_Rules.LightTripMin);
                    a.Burnt += t.LitresPerHour * a.Wait / 3600;
                    return true;
                default: // away: it comes back when it can
                    a.Wait -= seconds;
                    if (a.Wait > 0 || !MayCome(a.AirfieldId) || !HasRoom(a.AirfieldId) || !TryUse(a, f)) return true;
                    a.LandingsLeft = 1;
                    Enter(a, LightPhase.Join, t.CruiseSpeed);
                    return true;
            }
        }

        /// <summary>Taxies on, short of each runway on its way until that is its to cross; true at the path's end.</summary>
        bool Taxi(LightAircraft a, Airfield f, double seconds)
        {
            if (!ReferenceEquals(a.WaysFor, a.Path))
            {
                a.Ways = LightPlans.Crossings(f, a.Path, a.Runway, a.Type.Airframe.Length);
                a.WaysFor = a.Path;
            }

            double d = a.Agent.Distance, v = a.Agent.Speed, limit = double.PositiveInfinity;
            bool crossing = false;
            foreach (RunwayCrossing x in a.Ways)
            {
                if (d >= x.Clear) continue;
                double needs = (x.Clear - d) / LightPlans.TaxiSpeed + LightPlans.TaxiSpeed / TaxiAccel;
                // Past where it waits it goes on across (it was given the runway there, or the airport changed round it).
                bool goes = d > x.Stop + 1 || (a.Crossing.Count > 0 && x.Runways.TrueForAll(r => a.Crossing.Contains(f.RunwayId(r))));
                if (!goes && !crossing && x.Stop - d <= v * v / (2 * TaxiDecel) + v * seconds + 1) goes = x.Runways.TrueForAll(r => MayTaxiAcross(a, f, r, needs));
                if (!goes)
                {
                    limit = x.Stop;
                    break;
                }

                crossing = true;
                a.Crossing.Clear();
                foreach (int r in x.Runways) a.Crossing.Add(f.RunwayId(r));
                a.CrossingS = needs;
            }

            if (!crossing) a.Crossing.Clear();
            if (!TaxiBlocks.Step(ref a.Agent, a.Path, limit, seconds, LightPlans.TaxiSpeed, TaxiAccel, TaxiDecel)) return false;
            a.Crossing.Clear();
            return true;
        }

        /// <summary>The longest ready first, then by id: a total order, so every machine sends the same one.</summary>
        static readonly Comparison<LightAircraft> s_LongestReady = (a, b) => a.Wait != b.Wait ? a.Wait.CompareTo(b.Wait) : a.Id.CompareTo(b.Id);

        /// <summary>
        /// Sends an airfield's next flight when one may go: of the aircraft ready at their stands the one that has waited
        /// longest and can take the wind, so none is left standing where the movements an hour are fewer than they would fly.
        /// </summary>
        void Depart(FieldState s, Airfield f, double seconds)
        {
            if (Clock < s.NextFlight || !MayCome(s.Id)) return;
            m_Ready.Clear();
            foreach (LightAircraft a in m_Aircraft)
            {
                if (a.AirfieldId == s.Id && a.Phase == LightPhase.Parked && a.Wait <= 0) m_Ready.Add(a);
            }

            if (m_Ready.Count == 0 || !LightGroundClear(s.Id, null, true)) return;
            // Airliners first, for as long as they are patient: counted from when it could go, not from when it was ready.
            if (s.Delayed < TaxiPatienceS && AirlinerTaxies(s.Id))
            {
                s.Delayed += seconds;
                return;
            }

            m_Ready.Sort(s_LongestReady);
            foreach (LightAircraft a in m_Ready)
            {
                if (!TryUse(a, f)) continue;
                SendOff(a, s);
                return;
            }
        }

        /// <summary>Leaves the stand on its next flight: a visitor goes home, one based here trains or flies out.</summary>
        void SendOff(LightAircraft a, FieldState s)
        {
            s.Delayed = 0;
            // The draw is made once the flight can go, so waiting draws nothing.
            bool train = a.Based && Draw(s) * 100 < m_Rules.LightTrainingPct;
            if (train && !HasRoom(a.AirfieldId)) train = false;
            a.LandingsLeft = train ? Math.Max(1, m_Rules.LightLandingsPerTraining) : 0;
            a.Bearing = Draw(s) * 360;
            a.Missed = 0;
            int movements = train ? TrainingMovements(m_Rules) : 2;
            s.NextFlight = Clock + Math.Max(DepartureGapS, movements * 3600 / m_Rules.LightMovementsPerHour);
            Enter(a, LightPhase.Pushback, 0);
        }

        void LiftOff(LightAircraft a)
        {
            TakeOffs++;
            a.From = a.Path.End;
            Enter(a, a.LandingsLeft > 0 ? LightPhase.Circuit : LightPhase.Leave, a.Agent.Speed);
        }

        /// <summary>Whether an aircraft came past the place on the downwind leg where it decides to turn in, <paramref name="was"/> metres along its path before this step.</summary>
        static bool Decides(LightAircraft a, Airfield f, double was)
        {
            double left = a.Path.Length - a.Agent.Distance;
            if ((a.Phase != LightPhase.Circuit && a.Phase != LightPhase.Join) || left < 2_000 || left > 5_000) return false;
            Runway r = f.Runways[a.Runway];
            FlightPoint before = a.Path.PointAt(was), now = a.Path.PointAt(a.Agent.Distance);
            return LightPlans.LeftOf(r, a.FromA, now) > LightPlans.CircuitOffsetM * 0.5 &&
                   LightPlans.AlongOf(r, a.FromA, before) > LightPlans.DecideAlongM && LightPlans.AlongOf(r, a.FromA, now) <= LightPlans.DecideAlongM;
        }

        /// <summary>From the downwind leg: in to land when the final approach is clear, else one more round there, or away after too many.</summary>
        void TurnIn(LightAircraft a, Airfield f)
        {
            a.From = a.Path.PointAt(a.Agent.Distance);
            if (FinalClear(a, f))
            {
                Enter(a, LightPhase.Final, a.Agent.Speed);
                return;
            }

            a.Missed++;
            if (a.Missed >= MaxMissed) a.LandingsLeft = 0;
            Enter(a, a.Missed >= MaxMissed ? LightPhase.Leave : LightPhase.Orbit, a.Agent.Speed);
        }

        /// <summary>Flies the circuit (or in to it), keeping behind the one ahead, and lands, touches and goes, or goes around.</summary>
        void Circle(LightAircraft a, Airfield f, double cruise, double seconds)
        {
            if (Follows(a)) cruise = Math.Max(a.Type.ApproachSpeed, cruise * 0.8);
            double was = a.Agent.Distance;
            bool round = a.Phase == LightPhase.Orbit;
            bool down = a.Agent.Step(a.Path, seconds, cruise, round ? cruise : a.Type.ApproachSpeed, AirAccel, AirDecel);
            if (round ? down : Decides(a, f, was) && !FinalClear(a, f))
            {
                TurnIn(a, f);
                return;
            }

            if (round) return;
            double left = (a.Path.Length - a.Agent.Distance) / Math.Max(1, a.Agent.Speed);
            if ((down || left < DecisionS) && !RunwayFree(a, f))
            {
                a.From = a.Path.PointAt(a.Agent.Distance);
                a.Missed++;
                // Turned away too often, it lands elsewhere; one based here comes back later.
                if (a.Missed >= MaxMissed) a.LandingsLeft = 0;
                Enter(a, a.Missed >= MaxMissed ? LightPhase.Leave : LightPhase.Circuit, a.Agent.Speed);
                return;
            }

            if (!down) return;
            Landings++;
            a.Missed = 0;
            // Too late, or shut, or the runway to be turned round, to take off again: this landing is the last.
            a.LandingsLeft = MayCome(a.AirfieldId) && !Air.TurnWanted(a.AirfieldId, a.Runway) ? a.LandingsLeft - 1 : 0;
            bool touch = a.LandingsLeft > 0;
            Landed?.Invoke(a, touch);
            Enter(a, touch ? LightPhase.Touch : LightPhase.Landing, a.Agent.Speed);
        }

        /// <summary>Whether another light aircraft flies close ahead, the same way.</summary>
        bool Follows(LightAircraft a)
        {
            FlightPose p = a.Agent.Pose(a.Path);
            double ux = Math.Sin(p.Yaw), uz = Math.Cos(p.Yaw);
            foreach (LightAircraft b in m_Aircraft)
            {
                if (b == a || b.AirfieldId != a.AirfieldId || !b.Airborne || b.Path == null) continue;
                FlightPose q = b.Agent.Pose(b.Path);
                double dx = q.X - p.X, dz = q.Z - p.Z, d = Math.Sqrt(dx * dx + dz * dz);
                if (d >= FollowM || Math.Cos(q.Yaw - p.Yaw) < 0) continue;
                double ahead = dx * ux + dz * uz;
                // Side by side, the lower number goes first.
                if (ahead > 0.3 * d + 1 || (Math.Abs(ahead) <= 0.3 * d + 1 && b.Id < a.Id)) return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- saving

        /// <summary>The layout <see cref="Write"/> writes (the save section's version).</summary>
        /// <remarks>2: each aircraft's seconds to touchdown and the runways it is taxiing across, appended.</remarks>
        public const int FormatVersion = 2;

        public void Write(BinaryWriter w)
        {
            w.Write(NextId);
            w.Write(TakeOffs);
            w.Write(Landings);
            w.Write(Litres);
            w.Write(m_States.Count);
            foreach (FieldState s in m_States.Values)
            {
                w.Write(s.Id);
                w.Write(s.Draws);
                w.Write(s.NextVisitor);
                w.Write(s.NextFlight);
                w.Write(s.Delayed);
            }

            w.Write(m_Aircraft.Count);
            foreach (LightAircraft a in m_Aircraft)
            {
                w.Write(a.Id);
                w.Write(a.TypeKey);
                w.Write(a.AirfieldId);
                w.Write(a.RunwayId);
                w.Write(a.Runway);
                w.Write(a.StandId);
                w.Write(a.FromA);
                w.Write(a.Based);
                w.Write((byte)a.Phase);
                w.Write(a.Agent.Distance);
                w.Write(a.Agent.Speed);
                w.Write(a.Wait);
                w.Write(a.LandingsLeft);
                w.Write(a.Bearing);
                w.Write(a.From.X);
                w.Write(a.From.Y);
                w.Write(a.From.Z);
                w.Write(a.Missed);
                w.Write(a.Burnt);
                w.Write(a.ToLandS);
                w.Write(a.CrossingS);
                w.Write((byte)a.Crossing.Count);
                foreach (int id in a.Crossing) w.Write(id);
            }
        }

        /// <summary>Puts back a state written by <see cref="Write"/>. Types and paths come back on the next step.</summary>
        public void Read(BinaryReader r, int version)
        {
            Clear();
            NextId = r.ReadInt32();
            TakeOffs = r.ReadInt64();
            Landings = r.ReadInt64();
            Litres = r.ReadDouble();
            int fields = r.ReadInt32();
            for (int i = 0; i < fields; i++)
            {
                var s = new FieldState { Id = r.ReadInt64(), Draws = r.ReadUInt64(), NextVisitor = r.ReadDouble(), NextFlight = r.ReadDouble(), Delayed = r.ReadDouble() };
                m_States[s.Id] = s;
            }

            int aircraft = r.ReadInt32();
            for (int i = 0; i < aircraft; i++)
            {
                var a = new LightAircraft
                {
                    Id = r.ReadInt32(), TypeKey = r.ReadUInt32(), AirfieldId = r.ReadInt64(), RunwayId = r.ReadInt32(), Runway = r.ReadInt32(),
                    StandId = r.ReadInt32(), FromA = r.ReadBoolean(), Based = r.ReadBoolean(), Phase = (LightPhase)r.ReadByte(),
                };
                a.Agent = new FlyingAgent(r.ReadDouble(), r.ReadDouble());
                a.Wait = r.ReadDouble();
                a.LandingsLeft = r.ReadInt32();
                a.Bearing = r.ReadDouble();
                a.From = new FlightPoint(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
                a.Missed = r.ReadInt32();
                a.Burnt = r.ReadDouble();
                if (version >= 2)
                {
                    a.ToLandS = r.ReadDouble();
                    a.CrossingS = r.ReadDouble();
                    for (int k = r.ReadByte(); k > 0; k--) a.Crossing.Add(r.ReadInt32());
                }
                else if (a.Phase == LightPhase.Circuit || a.Phase == LightPhase.Join) a.ToLandS = 0; // about to land, until its first step says when

                m_Aircraft.Add(a);
            }
        }
    }
}
