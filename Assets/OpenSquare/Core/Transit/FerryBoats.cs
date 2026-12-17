using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Shipping;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The ferry lines' vessels as boats on the water (issue #955, over the
    /// lines of #215 and the boats of #214). Each line runs the vessels its
    /// timetable needs at its busiest (<see cref="FerryService.Vessels"/>);
    /// each is a boat the boats' traffic (<see cref="BoatTraffic"/>) moves
    /// along the line's own way over the water, pier to pier, so it keeps
    /// clear of the other boats and gives way like any of them. The timetable
    /// is the line's round (<see cref="FerryService.Plan"/>), the vessels spread
    /// evenly over it as before: a vessel leaves a pier at its planned time, or,
    /// when it came in late, once its people are off and on
    /// (<see cref="FerryType.BerthSeconds"/>), so it runs late
    /// (<see cref="LateSeconds(int)"/>) until a rest at the end of the line
    /// takes the delay up. A line not running now keeps its vessels at the
    /// piers they reach. The boat type of a ferry (<see cref="BoatTypeOf"/>)
    /// gathers speed so that, on clear water, each crossing takes the time the
    /// timetable gives it (cruise speed, coming alongside and getting away).
    /// Deterministic: vessels by line and number, times in movement-clock
    /// ticks; saved with the boats (shipping.boats).
    /// </summary>
    public sealed class FerryBoats : IBoatOwner
    {
        /// <summary>The boats' owner name.</summary>
        public const string Owner = "ferries";

        /// <summary>Layout of <see cref="Write"/>.</summary>
        public const byte SaveVersion = 1;

        /// <summary>The boat types of ferries are this followed by the ferry type's id.</summary>
        public const string TypePrefix = "ferry:";

        /// <summary>A line as its vessels need it: its number, ferries, way over the water, vessels, and whether it runs now (its timetable's headway now above 0).</summary>
        public struct Line
        {
            public int Number;
            public FerryType Type;
            public FerryRoute Route;
            public int Vessels;
            public bool Running;
        }

        /// <summary>A vessel of a line. Part of the save format.</summary>
        public struct Vessel
        {
            public int Line;
            public int Index;

            /// <summary>Its boat, or 0 when it has none (yet).</summary>
            public int BoatId;

            /// <summary>The crossing it is on, or (at a pier) the next: 0 to 2 × sections − 1, out through the piers then back.</summary>
            public int Leg;

            /// <summary>At a pier, waiting to leave on <see cref="Leg"/>.</summary>
            public bool AtPier;

            /// <summary>When the timetable has it leave on <see cref="Leg"/>, and (at a pier) when it does.</summary>
            public ulong PlannedTick;
            public ulong DueTick;

            /// <summary>Seconds late leaving on its last crossing, or on its next.</summary>
            public int LateSeconds;

            /// <summary>The line's way over the water it was put on (<see cref="RouteKey"/>): another way puts it on again.</summary>
            public int RouteKey;
        }

        readonly List<Vessel> m_Vessels = new List<Vessel>();
        BoatTraffic m_Traffic;

        /// <summary>Every vessel, by line then number.</summary>
        public IReadOnlyList<Vessel> Vessels => m_Vessels;

        /// <summary>Seconds the line's latest vessel is running late (0 on time).</summary>
        public int LateSeconds(int line)
        {
            int late = 0;
            foreach (Vessel v in m_Vessels)
            {
                if (v.Line == line) late = Math.Max(late, v.LateSeconds);
            }

            return late;
        }

        /// <summary>The tag of the boat of vessel <paramref name="index"/> of a line.</summary>
        public static long TagOf(int line, int index) => ((long)line << 16) | (uint)(index & 0xFFFF);

        /// <summary>Share of a ferry's manoeuvre time that speeding up and slowing down take on clear water: the rest is the margin for coming alongside.</summary>
        public const float ManoeuvreShare = 0.8f;

        /// <summary>
        /// The boat type a ferry sails as: its model, size and cruise speed,
        /// gathering way so that speeding up and slowing down together take
        /// <see cref="ManoeuvreShare"/> of its <see cref="FerryType.ManoeuvreSeconds"/>
        /// on top of the run at cruise speed: on clear water it keeps the time
        /// the timetable counts. Registered once (again when the ferry type changes).
        /// </summary>
        public static BoatType BoatTypeOf(FerryType ferry)
        {
            if (ferry == null) return null;
            string id = TypePrefix + ferry.Id;
            float speed = Math.Max(0.1f, ferry.CruiseSpeed);
            float acceleration = speed / (ManoeuvreShare * Math.Max(1f, ferry.ManoeuvreSeconds));
            BoatType type = BoatTypes.Get(id);
            if (type != null && type.Model == ferry.AssetId && type.SpeedMs == speed && type.AccelerationMs2 == acceleration
                && type.LengthM == ferry.LengthMetres && type.BeamM == ferry.Beam && type.DraughtM == ferry.DraughtMetres && type.AirDraughtM == ferry.AirDraughtMetres)
            {
                return type;
            }

            type = new BoatType
            {
                Id = id, Name = ferry.Name, Kind = BoatKind.Ferry, Model = ferry.AssetId,
                LengthM = ferry.LengthMetres, BeamM = ferry.Beam, DraughtM = ferry.DraughtMetres, AirDraughtM = ferry.AirDraughtMetres,
                SpeedMs = speed, AccelerationMs2 = acceleration, Passengers = ferry.Passengers,
            };
            BoatTypes.Register(type);
            return type;
        }

        /// <summary>Registers the boat types of these ferries (before boats are read from a save, so theirs are known).</summary>
        public static void RegisterTypes(IEnumerable<FerryType> ferries)
        {
            if (ferries == null) return;
            foreach (FerryType f in ferries) BoatTypeOf(f);
        }

        /// <summary>A number for a line's way over the water and its ferries: the same way gives the same number on every machine.</summary>
        public static int RouteKey(in Line line)
        {
            unchecked
            {
                int h = 17;
                string id = line.Type?.Id ?? "";
                foreach (char ch in id) h = h * 31 + ch;
                FerryRoute r = line.Route;
                if (r == null) return h;
                foreach ((float x, float z) p in r.Points)
                {
                    h = h * 31 + (int)Math.Round(p.x * 4f);
                    h = h * 31 + (int)Math.Round(p.z * 4f);
                }

                foreach (int p in r.PierPoints) h = h * 31 + p;
                return h;
            }
        }

        // ------------------------------------------------------------ the timetable

        static int Legs(FerryRoute route) => 2 * route.SectionMetres.Count;

        static int SectionOf(FerryRoute route, int leg)
        {
            int sections = route.SectionMetres.Count;
            return leg < sections ? leg : 2 * sections - 1 - leg;
        }

        /// <summary>Seconds of a crossing as the timetable has it: the run, coming alongside and getting away, and the berth at its end.</summary>
        static double Span(FerryType type, FerryRoute route, int leg) => FerryService.SectionSeconds(type, route.SectionMetres[SectionOf(route, leg)]);

        /// <summary>The rest after a crossing: the line's layover at its ends, none at the piers between.</summary>
        static double Rest(FerryRoute route, in ServicePlan plan, int leg)
        {
            int sections = route.SectionMetres.Count;
            return leg == sections - 1 || leg == 2 * sections - 1 ? plan.LayoverSeconds : 0;
        }

        /// <summary>Seconds into the round a crossing leaves at.</summary>
        static double Offset(FerryType type, FerryRoute route, in ServicePlan plan, int leg)
        {
            double t = 0;
            for (int k = 0; k < leg; k++) t += Span(type, route, k) + Rest(route, plan, k);
            return t;
        }

        /// <summary>The first time, seconds on the movement clock, at or after <paramref name="notBefore"/> the timetable has vessel <paramref name="index"/> leave on <paramref name="leg"/>.</summary>
        public static double NextDeparture(in Line line, int index, int leg, double notBefore)
        {
            ServicePlan plan = FerryService.Plan(line.Type, line.Route.SectionMetres);
            double cycle = plan.CycleSeconds;
            double first = Offset(line.Type, line.Route, plan, leg) - cycle * index / Math.Max(1, line.Vessels);
            if (cycle <= 0) return notBefore;
            return first + Math.Ceiling((notBefore - first) / cycle - 1e-9) * cycle;
        }

        /// <summary>The time the timetable has vessel <paramref name="index"/> leave on <paramref name="leg"/> nearest <paramref name="around"/>, seconds.</summary>
        static double NearestDeparture(in Line line, int index, int leg, double around)
        {
            ServicePlan plan = FerryService.Plan(line.Type, line.Route.SectionMetres);
            double cycle = plan.CycleSeconds;
            double first = Offset(line.Type, line.Route, plan, leg) - cycle * index / Math.Max(1, line.Vessels);
            if (cycle <= 0) return around;
            return first + Math.Round((around - first) / cycle) * cycle;
        }

        static ulong Ticks(double seconds) => seconds <= 0 ? 0UL : (ulong)Math.Round(seconds * SimConstants.TicksPerSecond);

        static double Seconds(ulong ticks) => ticks / (double)SimConstants.TicksPerSecond;

        /// <summary>The crossing <paramref name="leg"/> of a line as a course for its boat: the way over the water from pier to pier, out or back.</summary>
        public static WaterwayRoute LegRoute(FerryRoute route, int leg)
        {
            var r = new WaterwayRoute();
            int s = SectionOf(route, leg);
            int a = route.PierPoints[s], b = route.PierPoints[s + 1];
            bool back = leg >= route.SectionMetres.Count;
            for (int i = 0; i <= b - a; i++)
            {
                (float x, float z) p = route.Points[back ? b - i : a + i];
                r.Points.Add(new System.Numerics.Vector2(p.x, p.z));
                if (i > 0) r.Limits.Add(float.PositiveInfinity);
            }

            return r;
        }

        // ------------------------------------------------------------ running

        /// <summary>
        /// Brings the vessels up to <paramref name="tick"/> after the boats have
        /// moved: vessels for the lines as they are now (those of lines gone,
        /// changed or needing fewer vessels taken off the water, new ones put on
        /// it where the timetable has them now), a vessel whose boat came in
        /// moored at its pier until its next crossing, and one whose time has
        /// come sent off on it. <paramref name="lines"/> by number.
        /// </summary>
        public void Step(BoatTraffic traffic, IReadOnlyList<Line> lines, ulong tick)
        {
            if (traffic == null) return;
            m_Traffic = traffic;
            traffic.SetOwner(Owner, this);
            lines ??= Array.Empty<Line>();
            Know(lines);

            // The vessels the lines need now; those no longer needed leave the water.
            for (int i = m_Vessels.Count - 1; i >= 0; i--)
            {
                Vessel v = m_Vessels[i];
                int li = LineIndex(lines, v.Line);
                if (li < 0 || !m_Known[li].Usable || v.Index >= lines[li].Vessels || m_Known[li].Key != v.RouteKey)
                {
                    Boat gone = Find(v);
                    if (gone != null) traffic.Despawn(gone.Id);
                    m_Vessels.RemoveAt(i);
                }
            }

            // New vessels (both lists are by line, so one walk finds the lines short of theirs).
            m_Pending.Clear();
            int j = 0;
            for (int li = 0; li < lines.Count; li++)
            {
                Line l = lines[li];
                while (j < m_Vessels.Count && m_Vessels[j].Line < l.Number) j++;
                int first = j;
                while (j < m_Vessels.Count && m_Vessels[j].Line == l.Number) j++;
                if (!m_Known[li].Usable || j - first >= l.Vessels) continue;
                for (int k = 0; k < l.Vessels; k++)
                {
                    bool there = false;
                    for (int q = first; q < j && !there; q++) there = m_Vessels[q].Index == k;
                    if (!there) m_Pending.Add(new Vessel { Line = l.Number, Index = k, RouteKey = m_Known[li].Key });
                }
            }

            if (m_Pending.Count > 0)
            {
                m_Vessels.AddRange(m_Pending);
                m_Vessels.Sort((a, b) => a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Index.CompareTo(b.Index));
            }

            m_Kept.Clear();
            for (int i = 0; i < m_Vessels.Count; i++)
            {
                Vessel v = m_Vessels[i];
                Line l = lines[LineIndex(lines, v.Line)];
                Boat boat = Find(v);
                if (boat == null)
                {
                    v = Adopt(traffic, l, v, tick, out boat);
                }
                else if (!v.AtPier && boat.State == BoatState.Docked)
                {
                    v = Arrive(l, v, tick);
                }

                if (boat != null)
                {
                    m_Kept.Add(boat.Id);
                    if (v.AtPier && tick >= v.DueTick) v = Leave(traffic, l, v, boat, tick);
                }

                m_Vessels[i] = v;
            }

            // Boats no vessel has (a line removed while no one was listening) leave the water; looked for once a second.
            if (tick % SimConstants.TicksPerSecond != 0) return;
            List<int> orphans = null;
            foreach (Boat b in traffic.Boats)
            {
                if (b.Owner == Owner && !m_Kept.Contains(b.Id)) (orphans ??= new List<int>()).Add(b.Id);
            }

            if (orphans != null)
            {
                foreach (int id in orphans) traffic.Despawn(id);
            }
        }

        /// <summary>What a line's vessels need of it, worked out again only when its way, its ferries or its vessels change.</summary>
        struct Known
        {
            public int Number;
            public FerryRoute Route;
            public FerryType Type;
            public int Vessels;
            public int Key;
            public bool Usable;
        }

        readonly List<Known> m_Known = new List<Known>();
        readonly List<Vessel> m_Pending = new List<Vessel>();
        readonly HashSet<int> m_Kept = new HashSet<int>();

        void Know(IReadOnlyList<Line> lines)
        {
            while (m_Known.Count > lines.Count) m_Known.RemoveAt(m_Known.Count - 1);
            for (int i = 0; i < lines.Count; i++)
            {
                Line l = lines[i];
                if (i < m_Known.Count)
                {
                    Known k = m_Known[i];
                    if (k.Number == l.Number && k.Route == l.Route && k.Type == l.Type && k.Vessels == l.Vessels) continue;
                }

                var known = new Known { Number = l.Number, Route = l.Route, Type = l.Type, Vessels = l.Vessels, Key = RouteKey(l), Usable = Usable(l) };
                if (i < m_Known.Count) m_Known[i] = known;
                else m_Known.Add(known);
            }
        }

        static bool Usable(in Line l) =>
            l.Type != null && l.Route != null && l.Route.Piers >= 2 && l.Route.SectionMetres.Count == l.Route.Piers - 1 && FerryService.Plan(l.Type, l.Route.SectionMetres).CycleSeconds > 0;

        /// <summary>Where the line of a number is among <paramref name="lines"/> (by number), or -1.</summary>
        static int LineIndex(IReadOnlyList<Line> lines, int number)
        {
            int lo = 0, hi = lines.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                int c = lines[mid].Number.CompareTo(number);
                if (c == 0) return mid;
                if (c < 0) lo = mid + 1;
                else hi = mid - 1;
            }

            return -1;
        }

        Boat Find(in Vessel v)
        {
            if (v.BoatId <= 0 || m_Traffic == null) return null;
            Boat b = m_Traffic.Get(v.BoatId);
            return b != null && b.Owner == Owner && b.Tag == TagOf(v.Line, v.Index) ? b : null;
        }

        /// <summary>A vessel with no boat (a new line, a game saved before ferries were boats, a boat lost) is put where the timetable has it now: on a crossing as far as it has gone, or at a pier till its next.</summary>
        Vessel Adopt(BoatTraffic traffic, in Line line, Vessel v, ulong tick, out Boat boat)
        {
            boat = null;
            v.BoatId = 0;
            if (traffic.Count >= traffic.MaxBoats) return v;
            BoatType type = BoatTypeOf(line.Type);
            ServicePlan plan = FerryService.Plan(line.Type, line.Route.SectionMetres);
            double cycle = plan.CycleSeconds;
            double now = Seconds(tick);
            double t = (now + cycle * v.Index / Math.Max(1, line.Vessels)) % cycle;
            if (t < 0) t += cycle;
            int legs = Legs(line.Route);
            for (int k = 0; k < legs; k++)
            {
                double span = Span(line.Type, line.Route, k);
                if (t < span)
                {
                    double moving = span - line.Type.BerthSeconds;
                    if (t < moving)
                    {
                        // Under way on crossing k.
                        boat = traffic.SpawnOnRoute(type, LegRoute(line.Route, k), Owner, TagOf(v.Line, v.Index));
                        if (boat == null) return v;
                        boat.Along = (float)(boat.Length * Math.Max(0.0, Math.Min(1.0, t / moving)));
                        boat.Speed = type.SpeedMs;
                        v.Leg = k;
                        v.AtPier = false;
                        v.PlannedTick = v.DueTick = Ticks(now - t);
                        v.LateSeconds = 0;
                        v.BoatId = boat.Id;
                        return v;
                    }

                    // Alongside at the end of crossing k.
                    return Moor(traffic, type, line, v, (k + 1) % legs, now + (span - t) + Rest(line.Route, plan, k), out boat);
                }

                t -= span;
                double rest = Rest(line.Route, plan, k);
                if (t < rest) return Moor(traffic, type, line, v, (k + 1) % legs, now + (rest - t), out boat);
                t -= rest;
            }

            return Moor(traffic, type, line, v, 0, NextDeparture(line, v.Index, 0, now), out boat);
        }

        Vessel Moor(BoatTraffic traffic, BoatType type, in Line line, Vessel v, int leg, double leaves, out Boat boat)
        {
            boat = traffic.SpawnOnRoute(type, LegRoute(line.Route, leg), Owner, TagOf(v.Line, v.Index));
            if (boat == null) return v;
            traffic.Dock(boat);
            v.Leg = leg;
            v.AtPier = true;
            v.PlannedTick = v.DueTick = Ticks(leaves);
            v.LateSeconds = 0;
            v.BoatId = boat.Id;
            return v;
        }

        /// <summary>
        /// A vessel came alongside: its next crossing is the one after, planned
        /// at the timetable's time for it, and it leaves then or, when it came
        /// in late, after its berth time (the rest at a line's end takes some
        /// of the delay up).
        /// </summary>
        static Vessel Arrive(in Line line, Vessel v, ulong tick)
        {
            ServicePlan plan = FerryService.Plan(line.Type, line.Route.SectionMetres);
            int next = (v.Leg + 1) % Legs(line.Route);
            double now = Seconds(tick);
            double planned = Math.Max(0.0, NearestDeparture(line, v.Index, next, now + line.Type.BerthSeconds + Rest(line.Route, plan, v.Leg)));
            ulong plannedTick = Ticks(planned);
            ulong due = Math.Max(plannedTick, tick + Ticks(line.Type.BerthSeconds));
            v.Leg = next;
            v.AtPier = true;
            v.PlannedTick = plannedTick;
            v.DueTick = due;
            v.LateSeconds = (int)((due - plannedTick) / SimConstants.TicksPerSecond);
            return v;
        }

        /// <summary>Its time to leave: off on its next crossing while the line runs; when it does not, it waits for its next time in the timetable (no delay counted).</summary>
        static Vessel Leave(BoatTraffic traffic, in Line line, Vessel v, Boat boat, ulong tick)
        {
            if (!line.Running)
            {
                v.PlannedTick = v.DueTick = Ticks(NextDeparture(line, v.Index, v.Leg, Seconds(tick) + 1.0 / SimConstants.TicksPerSecond));
                v.LateSeconds = 0;
                return v;
            }

            traffic.SendOnRoute(boat, LegRoute(line.Route, v.Leg));
            v.AtPier = false;
            v.LateSeconds = tick > v.PlannedTick ? (int)((tick - v.PlannedTick) / SimConstants.TicksPerSecond) : 0;
            return v;
        }

        /// <summary>A vessel came in at its pier: it moors there until the line sends it on.</summary>
        public void Arrived(BoatTraffic traffic, Boat boat) => traffic.Dock(boat);

        // ------------------------------------------------------------ saved games

        /// <summary>Writes every vessel, by line then number.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(SaveVersion);
            w.Write(m_Vessels.Count);
            foreach (Vessel v in m_Vessels)
            {
                w.Write(v.Line);
                w.Write(v.Index);
                w.Write(v.BoatId);
                w.Write(v.Leg);
                w.Write(v.AtPier);
                w.Write(v.PlannedTick);
                w.Write(v.DueTick);
                w.Write(v.LateSeconds);
                w.Write(v.RouteKey);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote, in place of what there was.</summary>
        public void Read(BinaryReader r)
        {
            m_Vessels.Clear();
            byte version = r.ReadByte();
            if (version < 1 || version > SaveVersion) throw new InvalidDataException($"Ferry vessel layout {version} is newer than this game ({SaveVersion}).");
            int count = r.ReadInt32();
            if (count < 0) throw new InvalidDataException("Negative ferry vessel count.");
            for (int i = 0; i < count; i++)
            {
                m_Vessels.Add(new Vessel
                {
                    Line = r.ReadInt32(), Index = r.ReadInt32(), BoatId = r.ReadInt32(), Leg = r.ReadInt32(), AtPier = r.ReadBoolean(),
                    PlannedTick = r.ReadUInt64(), DueTick = r.ReadUInt64(), LateSeconds = r.ReadInt32(), RouteKey = r.ReadInt32(),
                });
            }

            m_Vessels.Sort((a, b) => a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Index.CompareTo(b.Index));
        }

        /// <summary>No vessels (a new game, or a save from before ferries were boats: they are put on the water where the timetable has them).</summary>
        public void Clear() => m_Vessels.Clear();
    }
}
