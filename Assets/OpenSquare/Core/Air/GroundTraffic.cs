using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The ground vehicles of an airport of parts on its apron roads (issue
    /// #1455; docs/AVIATION.md "Ground handling"): they queue behind each other
    /// and give way, and never drive through one another. The roads as blocks
    /// are in GroundTraffic.Roads.cs, the planning of a drive in
    /// GroundTraffic.Plan.cs.
    ///
    /// A vehicle's whole drive is planned when it is needed: for each block of
    /// its way the time it is in it, waiting at the end of a block (in the queue,
    /// at the junction, for the other to come through) or before it sets off until
    /// the next is free. A drive keeps its times once planned, and every drive ends
    /// off the road, so a later one always finds a way after them: there is no
    /// deadlock, and the first planned goes first. A vehicle leaves its yard
    /// earlier when the way is busy, and comes late when that is not enough; the
    /// turnaround's own times are not changed by it.
    ///
    /// Seconds are the movement clock's. Worked out from the turns' visits
    /// (<see cref="GroundMovements.Visits"/>) in a fixed order; nothing of it is saved.
    /// </summary>
    public sealed partial class GroundTraffic
    {
        /// <summary>A vehicle comes round a corner, to its side and to its place over this many metres either way.</summary>
        const float SmoothM = 3f, SideSmoothM = 5f, PlaceSmoothM = 8f;

        /// <summary>A vehicle that came late stays at least this long at its place, seconds.</summary>
        const double LeastStayS = 30;

        /// <summary>One vehicle of a turn: its drive out, its time at its place and its drive back.</summary>
        sealed class Stay
        {
            public GroundMovements.Visit Visit;
            public Drive Out, Back;
            public double From, Until;

            /// <summary>A tug stays until it is let go (<see cref="Release"/>), then has the place it let go at.</summary>
            public bool Tug, Pushing, LetGo;

            public GsePose Uncoupled;
        }

        sealed class Turn
        {
            public int Stand, Yard;
            public readonly List<Stay> Stays = new List<Stay>();
        }

        readonly Dictionary<int, Turn> m_Turns = new Dictionary<int, Turn>();

        /// <summary>Whether a plane's turn is planned.</summary>
        public bool Has(int plane) => m_Turns.ContainsKey(plane);

        /// <summary>The gap a vehicle leaves behind it when it clears a block, metres: its tail comes round a corner after it.</summary>
        const float GapM = 1f;

        /// <summary>How far a vehicle reaches before and behind its middle, its trailers and the gap behind with it, metres.</summary>
        static (float front, float rear) Reach(GroundMovements.Visit v)
        {
            float half = v.Type.LengthM * 0.5f;
            return (half, half + GapM + (v.Trailer != null ? v.Trailers * (v.Trailer.LengthM + GroundMovements.TrailerGapM) : 0f));
        }

        /// <summary>
        /// Plans the drives of a plane's turn: <paramref name="visits"/> at
        /// <paramref name="stand"/>, whose minute 0 was at second <paramref name="start"/>. What is
        /// over by <paramref name="now"/> is left out; a drive begun before it is found on its way.
        /// The tug stays until <see cref="Release"/>.
        /// </summary>
        public void Begin(int plane, int stand, IReadOnlyList<GroundMovements.Visit> visits, double start, double now)
        {
            if (visits == null || m_Turns.ContainsKey(plane)) return;
            Prune(now);
            var turn = new Turn { Stand = stand, Yard = m_Ground?.YardOf(stand)?.Part.Id ?? 0 };
            m_Turns[plane] = turn;
            var jobs = new List<(double at, int order, bool back, Stay stay, Way way)>();
            foreach (GroundMovements.Visit v in visits)
            {
                if (v.Model.Length == 0) continue;
                var s = new Stay { Visit = v, From = start + v.Arrive * 60, Until = start + v.Leave * 60, Tug = v.Task == TurnTask.Close && v.Type.Pool == (int)GroundPool.Tug };
                turn.Stays.Add(s);
                Way way = v.Route.Count >= 2 && m_Edges.Length > 0 ? WayOut(v.Route, turn.Yard, stand, 1, GroundVehicles.IsWide(v.Type)) : null;
                if (way == null) continue;
                double drive = Time(way, way.Length);
                if (s.From > now) jobs.Add((s.From - drive, jobs.Count, false, s, way));
                if (!s.Tug && s.Until + drive > now) jobs.Add((s.Until, jobs.Count, true, s, WayBack(way)));
            }

            // In the order they set off, so the first away goes first.
            jobs.Sort((a, b) => a.at != b.at ? a.at.CompareTo(b.at) : a.order.CompareTo(b.order));
            foreach ((double _, int _, bool back, Stay s, Way way) in jobs)
            {
                (float front, float rear) = Reach(s.Visit);
                if (back)
                {
                    s.Back = Plan(way, front, rear, s.Out != null ? Math.Max(s.Until, s.Out.End + LeastStayS) : s.Until);
                    Take(s.Back, front, rear);
                    continue;
                }

                // Off earlier when the way is busy, so as to be there in time.
                double depart = s.From - Time(way, way.Length);
                Drive best = null;
                for (int k = 0; k < 5; k++)
                {
                    Drive d = Plan(way, front, rear, depart);
                    if (best == null || d.End < best.End - 0.5) best = d;
                    if (d.End <= s.From + 1) break;
                    depart -= Math.Max(5, d.End - s.From);
                }

                s.Out = best;
                Take(best, front, rear);
            }
        }

        /// <summary>The plane is being pushed back: its tug is with it (the caller draws it, <see cref="GroundMovements.PushTug"/>).</summary>
        public void Push(int plane)
        {
            if (!m_Turns.TryGetValue(plane, out Turn turn)) return;
            foreach (Stay s in turn.Stays) s.Pushing = s.Tug && !s.LetGo;
        }

        /// <summary>The tug of a plane's turn, or null when it has none or it was let go.</summary>
        public GroundMovements.Visit TugOf(int plane)
        {
            if (!m_Turns.TryGetValue(plane, out Turn turn)) return null;
            foreach (Stay s in turn.Stays)
            {
                if (s.Tug && !s.LetGo) return s.Visit;
            }

            return null;
        }

        /// <summary>The pushback is over: the tug lets go where it is, <paramref name="at"/> (null: at its place, the plane is gone), and drives home over the empty stand.</summary>
        public void Release(int plane, GsePose? at, double now)
        {
            if (!m_Turns.TryGetValue(plane, out Turn turn)) return;
            foreach (Stay s in turn.Stays)
            {
                if (!s.Tug || s.LetGo) continue;
                GroundMovements.Visit v = s.Visit;
                s.Pushing = false;
                s.LetGo = true;
                // One that had not come yet goes on from where it would have stood.
                s.Uncoupled = at ?? PlaceOf(v);
                double free = at == null && s.Out != null ? Math.Max(now, s.Out.End) : now;
                if (at != null) s.Out = null;
                if (v.Route.Count < 2 || m_Edges.Length == 0) continue;
                var line = new List<(float x, float z)>(v.Route);
                int slow = 1;
                if (at != null)
                {
                    // In at the stand's tail, where the plane went out.
                    AirportPart part = m_Ground.Plan?.Find(turn.Stand);
                    line[line.Count - 1] = (at.Value.X, at.Value.Z);
                    if (part != null)
                    {
                        (float x, float z) tail = GroundService.EndsOf(part).tail;
                        if (Dist(tail, line[line.Count - 2]) > 1f)
                        {
                            line.Insert(line.Count - 1, tail);
                            slow = 2;
                        }
                    }
                }

                Way way = WayOut(line, turn.Yard, turn.Stand, slow, GroundVehicles.IsWide(v.Type));
                if (way == null) continue;
                (float front, float rear) = Reach(v);
                s.Back = Plan(WayBack(way), front, rear, free);
                Take(s.Back, front, rear);
            }
        }

        /// <summary>Whether any vehicle of a plane's turn is still out.</summary>
        public bool Active(int plane, double now)
        {
            if (!m_Turns.TryGetValue(plane, out Turn turn)) return false;
            foreach (Stay s in turn.Stays)
            {
                if (s.Tug && !s.LetGo) return true;
                if (s.Back != null ? now <= s.Back.End : !s.Tug && now <= s.Until) return true;
            }

            return false;
        }

        public void Forget(int plane) => m_Turns.Remove(plane);

        /// <summary>The seconds the drives of a plane's turn wait on the road, together (0 on empty roads).</summary>
        public double WaitedS(int plane)
        {
            double sum = 0;
            if (m_Turns.TryGetValue(plane, out Turn turn))
            {
                foreach (Stay s in turn.Stays) sum += (s.Out?.WaitedS ?? 0) + (s.Back?.WaitedS ?? 0);
            }

            return sum;
        }

        /// <summary>How long after it was due the latest vehicle of a plane's turn comes to its place, seconds.</summary>
        public double LateS(int plane)
        {
            double late = 0;
            if (m_Turns.TryGetValue(plane, out Turn turn))
            {
                foreach (Stay s in turn.Stays) late = Math.Max(late, s.Out != null ? s.Out.End - s.From : 0);
            }

            return late;
        }

        // ---------------------------------------------------------------- drawing

        /// <summary>
        /// Where the vehicles of a plane's turn are at second <paramref name="now"/>,
        /// their trailers with them: driving out, at their places, driving back. The tug that
        /// pushes the plane is not among them. <paramref name="driving"/> (may be null) gets
        /// for each pose added whether it is on a drive.
        /// </summary>
        public void Poses(int plane, double now, List<GsePose> into, List<bool> driving = null)
        {
            if (into == null || !m_Turns.TryGetValue(plane, out Turn turn)) return;
            foreach (Stay s in turn.Stays)
            {
                if (s.Pushing) continue;
                GroundMovements.Visit v = s.Visit;
                int before = into.Count;
                bool moving = true;
                if (s.Out != null && now < s.Out.End)
                {
                    if (now >= s.Out.Start) Driving(s.Out, v, now, true, PlaceOf(v), into);
                }
                else if (s.Back != null && now >= s.Back.Start)
                {
                    if (now < s.Back.End) Driving(s.Back, v, now, false, s.LetGo ? s.Uncoupled : PlaceOf(v), into);
                }
                else if (s.LetGo)
                {
                    // Waiting for its way home; without one it is not seen again.
                    if (s.Back != null) into.Add(s.Uncoupled);
                }
                else if (now >= s.From && (s.Tug || s.Back != null || now <= s.Until))
                {
                    moving = false;
                    GsePose place = PlaceOf(v);
                    into.Add(place);
                    for (int i = 0; i < v.Trailers; i++) into.Add(TrailerAt(v, place, i));
                }

                if (driving == null) continue;
                for (int i = before; i < into.Count; i++) driving.Add(moving);
            }
        }

        static GsePose PlaceOf(GroundMovements.Visit v) => new GsePose(v.Model, v.X, v.Z, v.YawDeg, v.Colour);

        /// <summary>How far a trailer's middle is behind its tractor's, metres.</summary>
        static float Behind(GroundMovements.Visit v, int trailer) =>
            v.Type.LengthM * 0.5f + GroundMovements.TrailerGapM + v.Trailer.LengthM * 0.5f + trailer * (v.Trailer.LengthM + GroundMovements.TrailerGapM);

        static GsePose TrailerAt(GroundMovements.Visit v, in GsePose tractor, int i)
        {
            double h = tractor.YawDeg * Math.PI / 180;
            float off = Behind(v, i);
            return new GsePose(v.Trailer.Model(false), tractor.X - (float)Math.Sin(h) * off, tractor.Z - (float)Math.Cos(h) * off, tractor.YawDeg, v.Colour);
        }

        void Driving(Drive d, GroundMovements.Visit v, double now, bool arriving, in GsePose place, List<GsePose> into)
        {
            float s = d.At(now), left = arriving ? d.Way.Length - s : s;
            // Turned between the way it drives and the way it stands over the last (first) metres.
            float t = Math.Max(0f, 1f - left / PlaceSmoothM);
            t = t * t * (3f - 2f * t);
            into.Add(Blend(OnWay(d.Way, s, v.Model, v.Colour), place, t));
            for (int i = 0; i < v.Trailers; i++) into.Add(Blend(OnWay(d.Way, s - Behind(v, i), v.Trailer.Model(false), v.Colour), TrailerAt(v, place, i), t));
        }

        GsePose OnWay(Way w, float s, string model, uint colour)
        {
            (float x, float z) a = w.PointAt(s - SmoothM), b = w.PointAt(s + SmoothM);
            float dx = b.x - a.x, dz = b.z - a.z, l = (float)Math.Sqrt(dx * dx + dz * dz);
            if (l < 1e-3f) return new GsePose(model, a.x, a.z, 0f, colour);
            float side = m_Side * w.SideAt(s, SideSmoothM);
            return new GsePose(model, (a.x + b.x) * 0.5f + dz / l * side, (a.z + b.z) * 0.5f - dx / l * side,
                AirportRunway.NormaliseDegrees((float)(Math.Atan2(dx, dz) * 180 / Math.PI)), colour);
        }

        static GsePose Blend(in GsePose a, in GsePose b, float t)
        {
            if (t <= 0f) return a;
            float turn = AirportRunway.NormaliseDegrees(b.YawDeg - a.YawDeg);
            if (turn > 180f) turn -= 360f;
            return new GsePose(a.Model, a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t, AirportRunway.NormaliseDegrees(a.YawDeg + turn * t), a.Colour);
        }

        static float Dist((float x, float z) a, (float x, float z) b) => (float)Math.Sqrt((a.x - b.x) * (double)(a.x - b.x) + (a.z - b.z) * (double)(a.z - b.z));
    }
}
