using System;
using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Which stop, and from which side of the street, a bus or tram line calls at in each direction (#1321).
    /// The player names one stop; on the way back the line uses the one across the street where there is one
    /// (<see cref="OppositeStops"/>). A vehicle calls from the lane or track beside the platform where it can;
    /// where a line out and back has one stop for both ways, the way it is not beside calls from across the street.
    /// Found by the ways the line's vehicles would take (<see cref="Seconds"/>), not by angles: the stop on the way
    /// out is the one they come to first. Derived from the stops and the lanes alone, so every machine, and a
    /// loaded game, finds the same.
    /// </summary>
    public sealed class CallSides
    {
        /// <summary>A lane is as near a stop as the nearest one when it is no further than this beyond it, metres: both tracks of a central platform, both ways of a single track.</summary>
        public const float SameReachMetres = 1f;

        /// <summary>Two ways to a stop that take the same time but for this are the same, seconds.</summary>
        const float SameSeconds = 1f;

        /// <summary>A stop and the lanes it may be called at from.</summary>
        public sealed class Place
        {
            public long Key;

            /// <summary>Every lane within reach, nearest first, and those beside the platform.</summary>
            public List<(int lane, float along)> All = new List<(int, float)>();
            public List<(int lane, float along)> Own = new List<(int, float)>();
        }

        /// <summary>One call of the round: at which stop, and whether only from the lanes beside it.</summary>
        public struct Call
        {
            public long Key;
            public bool OwnSide;
        }

        /// <summary>The calls on the way out (round a loop: all of them), and on the way back from the far end to the first stop; empty for the way out reversed.</summary>
        public readonly List<Call> Out = new List<Call>(), Back = new List<Call>();

        /// <summary>Whether any stop is called at only on the way back.</summary>
        public bool HasOwnWayBack;

        /// <summary>The same stops, called at from whichever side the vehicles come to.</summary>
        public CallSides FromEitherSide()
        {
            var calls = new CallSides { HasOwnWayBack = HasOwnWayBack };
            foreach (Call c in Out) calls.Out.Add(new Call { Key = c.Key });
            foreach (Call c in Back) calls.Back.Add(new Call { Key = c.Key });
            return calls;
        }

        /// <summary>The calls in the order of the line's round (<see cref="TransitLine.RoundStops"/>): an end one stop serves both ways is one call.</summary>
        public List<Call> InRound()
        {
            var round = new List<Call>(Out);
            foreach (Call call in Back)
            {
                if (round[round.Count - 1].Key != call.Key) round.Add(call);
            }

            if (Back.Count > 0 && round.Count > 1 && round[round.Count - 1].Key == round[0].Key) round.RemoveAt(round.Count - 1);
            return round;
        }

        /// <summary>The line asked about.</summary>
        public sealed class Asked
        {
            public LineShape Shape;
            public IReadOnlyList<Place> Stops;

            /// <summary>For each of <see cref="Stops"/> the stop across the street, or null.</summary>
            public IReadOnlyList<Place> Across;

            /// <summary>The line's own way back, from its far end to its first stop (an imported line's); null to find it.</summary>
            public IReadOnlyList<Place> Return;

            /// <summary>Seconds from a place on a lane to another for the line's vehicles, below 0 for no way.</summary>
            public Func<int, float, int, float, float> Seconds;

            /// <summary>Whether its vehicles may change ends at a terminus (double-ended trams).</summary>
            public bool ChangesEnds;

            /// <summary>Keep one stop at each end (battery buses, which charge there).</summary>
            public bool OneStopEnds;
            public float DetourSeconds;
        }

        /// <summary>The lanes beside a stop, of those within reach (nearest first): as near as the nearest, or running its way.</summary>
        public static List<(int lane, float along)> Beside(TrafficNetwork network, IReadOnlyList<(int lane, float along, float away)> near)
        {
            var own = new List<(int, float)>();
            if (near.Count == 0) return own;
            float2 way = Heading(network, near[0].lane, near[0].along);
            foreach ((int lane, float along, float away) in near)
            {
                if (away <= near[0].away + SameReachMetres || math.dot(Heading(network, lane, along), way) > 0.7f) own.Add((lane, along));
            }

            return own;
        }

        static float2 Heading(TrafficNetwork network, int lane, float along)
        {
            Polyline path = network.Lanes[lane].Path;
            float3 a = path.PointAt(math.max(0f, along - 2f)), b = path.PointAt(math.min(path.Length, along + 2f));
            return math.normalizesafe(b.xz - a.xz);
        }

        /// <summary>Whether a vehicle can call at both stops on their own sides going opposite ways: their lanes run against each other, or are one track both ways.</summary>
        public static bool RunOpposite(TrafficNetwork network, Place stop, Place across)
        {
            foreach ((int lane, float along) a in stop.Own)
            {
                foreach ((int lane, float along) b in across.Own)
                {
                    if (math.dot(Heading(network, a.lane, a.along), Heading(network, b.lane, b.along)) < -0.7f) return true;
                }
            }

            return false;
        }

        /// <summary>The calls of a line's round, or null when some leg has no way even from across the street (the line keeps to what it did).</summary>
        public static CallSides Find(Asked line)
        {
            if (line.Stops.Count < 2) return null;
            var walk = new Walk(line);
            if (line.Return != null && line.Return.Count >= 2 && line.Shape == LineShape.TwoWay) return walk.BothGiven();
            return line.Shape == LineShape.TwoWay ? walk.ThereAndBack() : walk.Round();
        }

        /// <summary>A vehicle's way along the stops, one leg after the other.</summary>
        sealed class Walk
        {
            readonly Asked m_Line;
            (int lane, float along) m_At;

            /// <summary>Where it stands when it may change ends there, else null.</summary>
            Place m_Turns;

            readonly List<(int lane, float along)> m_One = new List<(int, float)>(1);

            public Walk(Asked line) => m_Line = line;

            /// <summary>Seconds from where it stands to the soonest of some lanes, below 0 for no way.</summary>
            float To(List<(int lane, float along)> lanes, out (int lane, float along) at)
            {
                at = default;
                float best = -1f;
                foreach ((int lane, float along) target in lanes)
                {
                    Try(m_At, 0f, target, ref best, ref at);
                    if (m_Turns == null) continue;
                    foreach ((int lane, float along) other in m_Turns.All)
                    {
                        if (other.lane != m_At.lane) Try(other, TramStops.ChangeEndsSeconds, target, ref best, ref at);
                    }
                }

                return best;
            }

            void Try((int lane, float along) from, float extra, (int lane, float along) target, ref float best, ref (int lane, float along) at)
            {
                float seconds = m_Line.Seconds(from.lane, from.along, target.lane, target.along);
                if (seconds < 0f || (best >= 0f && seconds + extra >= best)) return;
                best = seconds + extra;
                at = target;
            }

            /// <summary>Calls at a stop: from its own side when that costs at most <paramref name="detour"/> seconds more, else from wherever it comes to it first. False when there is no way.</summary>
            bool CallAt(Place stop, float detour, out Call call)
            {
                call = new Call { Key = stop.Key };
                float own = -1f, any = -1f;
                (int lane, float along) atOwn = default, atAny = default;
                foreach ((int lane, float along) lane in stop.All)
                {
                    m_One.Clear();
                    m_One.Add(lane);
                    float seconds = To(m_One, out _);
                    if (seconds < 0f) continue;
                    if (any < 0f || seconds < any)
                    {
                        any = seconds;
                        atAny = lane;
                    }

                    if ((own < 0f || seconds < own) && stop.Own.Contains(lane))
                    {
                        own = seconds;
                        atOwn = lane;
                    }
                }

                if (any < 0f) return false;
                call.OwnSide = own >= 0f && own <= any + detour;
                m_At = call.OwnSide ? atOwn : atAny;
                m_Turns = null;
                return true;
            }

            /// <summary>Starts beside the first stop, on the side from which it gets to the next sooner.</summary>
            bool Start(Place first, Place across, Place next, Place nextAcross, out bool fromAcross)
            {
                var to = new List<(int, float)>(next.All);
                if (nextAcross != null) to.AddRange(nextAcross.Own);
                (int, float) start = default;
                float best = -1f;
                bool other = false;
                void Look(List<(int lane, float along)> lanes, bool isAcross)
                {
                    foreach ((int lane, float along) from in lanes)
                    {
                        m_At = from;
                        float seconds = To(to, out _);
                        if (seconds < 0f || (best >= 0f && seconds >= best - SameSeconds)) continue;
                        best = seconds;
                        start = from;
                        other = isAcross;
                    }
                }

                Look(first.Own, false);
                if (across != null) Look(across.Own, true);
                else Look(first.All, false);
                if (best < 0f) Look(first.All, false);
                m_At = start;
                fromAcross = other;
                return best >= 0f;
            }

            /// <summary>Round and round: each stop from its own side where that is not too far about.</summary>
            public CallSides Round()
            {
                IReadOnlyList<Place> stops = m_Line.Stops;
                var calls = new CallSides();
                if (!Start(stops[0], null, stops[1], null, out _)) return null;
                for (int i = 1; i <= stops.Count; i++)
                {
                    if (!CallAt(stops[i % stops.Count], m_Line.DetourSeconds, out Call call)) return null;
                    if (i < stops.Count) calls.Out.Add(call);
                    else calls.Out.Insert(0, call);
                }

                return calls;
            }

            /// <summary>Its own stops each way, as an imported line's: those beside the street on the way, each from its own side.</summary>
            public CallSides BothGiven()
            {
                var calls = new CallSides { HasOwnWayBack = true };
                IReadOnlyList<Place> there = m_Line.Stops, back = m_Line.Return;
                if (!Start(there[0], null, there[1], null, out _)) return null;
                for (int i = 1; i < there.Count; i++)
                {
                    if (!CallAt(there[i], m_Line.DetourSeconds, out Call call)) return null;
                    calls.Out.Add(call);
                }

                Place far = there[there.Count - 1];
                for (int i = 0; i < back.Count; i++)
                {
                    if (i == 0 && back[0].Key == far.Key)
                    {
                        calls.Back.Add(calls.Out[calls.Out.Count - 1]);
                        if (m_Line.ChangesEnds) m_Turns = far;
                        continue;
                    }

                    if (i <= 1 && m_Line.ChangesEnds) m_Turns = i == 0 ? far : back[0];
                    if (!CallAt(back[i], m_Line.DetourSeconds, out Call call)) return null;
                    calls.Back.Add(call);
                }

                Call first = calls.Back[calls.Back.Count - 1];
                if (first.Key != there[0].Key)
                {
                    if (m_Line.ChangesEnds) m_Turns = back[back.Count - 1];
                    if (!CallAt(there[0], m_Line.DetourSeconds, out first)) return null;
                }

                calls.Out.Insert(0, first);
                return calls;
            }

            /// <summary>Out and back along one street: each way at the stop on its own side where there are two, at the one stop where there is one.</summary>
            public CallSides ThereAndBack()
            {
                IReadOnlyList<Place> stops = m_Line.Stops;
                int n = stops.Count;
                Place Across(int i) => m_Line.Across != null && i < m_Line.Across.Count ? m_Line.Across[i] : null;
                var calls = new CallSides();
                var outward = new Place[n];
                var homeward = new Place[n]; // null: the same stop
                if (!Start(stops[0], Across(0), stops[1], Across(1), out bool swapped)) return null;
                outward[0] = swapped ? Across(0) : stops[0];
                homeward[0] = Across(0) == null ? null : swapped ? stops[0] : Across(0);
                calls.Out.Add(new Call { Key = outward[0].Key, OwnSide = true }); // settled when it comes back there
                for (int i = 1; i < n; i++)
                {
                    Place stop = stops[i], across = Across(i);
                    if (across != null)
                    {
                        float here = To(stop.Own, out (int, float) atHere), there = To(across.Own, out (int, float) atThere);
                        if (here >= 0f || there >= 0f)
                        {
                            // The one it comes to first is on its way out; the other is on its way back.
                            bool other = there >= 0f && (here < 0f || (there < here - SameSeconds && !SharesLane(stop, across)));
                            outward[i] = other ? across : stop;
                            homeward[i] = other ? stop : across;
                            m_At = other ? atThere : atHere;
                            m_Turns = null;
                            calls.Out.Add(new Call { Key = outward[i].Key, OwnSide = true });
                            continue;
                        }
                    }

                    outward[i] = stop;
                    // One stop for both ways: from its own side going the way that side runs, from across the street the other way. At the end of the line it may go round to it.
                    if (!CallAt(stop, i == n - 1 ? m_Line.DetourSeconds : SameSeconds, out Call call)) return null;
                    calls.Out.Add(call);
                }

                // The far end: across to the stop of the way back, when the turn there is no long way round.
                if (m_Line.ChangesEnds) m_Turns = outward[n - 1];
                if (!Turn(homeward[n - 1], calls))
                {
                    if (outward[n - 1] != stops[n - 1])
                    {
                        outward[n - 1] = stops[n - 1];
                        calls.Out[n - 1] = new Call { Key = stops[n - 1].Key };
                    }

                    calls.Back.Add(calls.Out[n - 1]);
                }

                for (int i = n - 2; i > 0; i--)
                {
                    Place back = homeward[i];
                    if (back != null)
                    {
                        float own = To(back.Own, out (int, float) at), any = To(outward[i].All, out _);
                        if (own >= 0f && (any < 0f || own <= any + m_Line.DetourSeconds))
                        {
                            m_At = at;
                            m_Turns = null;
                            calls.Back.Add(new Call { Key = back.Key, OwnSide = true });
                            calls.HasOwnWayBack = true;
                            continue;
                        }
                    }

                    if (!OneStop(i, SameSeconds, out Call call)) return null;
                    calls.Back.Add(call);
                }

                // Home: at the stop across the street first, then over to the first stop, when neither is a long way round.
                bool split = false;
                if (homeward[0] != null && !m_Line.OneStopEnds)
                {
                    (int lane, float along) before = m_At;
                    Place turned = m_Turns;
                    float own = To(homeward[0].Own, out (int, float) at), any = To(outward[0].All, out _);
                    if (own >= 0f && (any < 0f || own <= any + m_Line.DetourSeconds))
                    {
                        m_At = at;
                        m_Turns = m_Line.ChangesEnds ? homeward[0] : null;
                        float over = To(outward[0].Own, out _);
                        split = over >= 0f && over <= m_Line.DetourSeconds;
                    }

                    if (split)
                    {
                        calls.Back.Add(new Call { Key = homeward[0].Key, OwnSide = true });
                    }
                    else
                    {
                        m_At = before;
                        m_Turns = turned;
                    }
                }

                if (!split)
                {
                    if (!OneStop(0, m_Line.DetourSeconds, out Call first)) return null;
                    calls.Out[0] = first;
                    calls.Back.Add(first);
                }

                calls.HasOwnWayBack = false;
                for (int i = 0; i < n; i++) calls.HasOwnWayBack |= calls.Back[i].Key != calls.Out[n - 1 - i].Key;
                return calls;

                // The way to the other stop is too long after all: the one the player named, for both ways.
                bool OneStop(int i, float detour, out Call call)
                {
                    if (outward[i] != stops[i]) calls.Out[i] = new Call { Key = stops[i].Key };
                    outward[i] = stops[i];
                    return CallAt(stops[i], detour, out call);
                }
            }

            /// <summary>At an end of the line: on to its other stop, when that is no long way round. False: one stop serves both.</summary>
            bool Turn(Place other, CallSides calls)
            {
                if (other == null || m_Line.OneStopEnds) return false;
                float seconds = To(other.Own, out (int, float) at);
                if (seconds < 0f || seconds > m_Line.DetourSeconds) return false;
                m_At = at;
                m_Turns = null;
                calls.Back.Add(new Call { Key = other.Key, OwnSide = true });
                if (m_Line.ChangesEnds) m_Turns = other;
                return true;
            }

            static bool SharesLane(Place a, Place b)
            {
                foreach ((int lane, float along) x in a.Own)
                {
                    foreach ((int lane, float along) y in b.Own)
                    {
                        if (x.lane == y.lane) return true;
                    }
                }

                return false;
            }
        }

        /// <summary>
        /// For a line out and back whose stops are the same but for which of a pair it calls at each way (#1321): where
        /// each place of one round (<paramref name="was"/>) is in the other, so its vehicles and riders keep theirs.
        /// Both are the calls of the same <paramref name="stops"/>: so many out, then as many back.
        /// </summary>
        public static int[] MapRound(IReadOnlyList<long> wasOut, IReadOnlyList<long> wasBack, IReadOnlyList<long> isOut, IReadOnlyList<long> isBack)
        {
            int n = wasOut.Count;
            if (n < 2 || isOut.Count != n || wasBack.Count != n || isBack.Count != n) return null;
            int[] was = Places(wasOut, wasBack, out int wasCount), now = Places(isOut, isBack, out _);
            var map = new int[wasCount];
            // The way back first, so a place both ways share (an end of the line) takes the way out's.
            for (int i = 2 * n - 1; i >= 0; i--) map[was[i]] = now[i];
            return map;
        }

        /// <summary>The place in the round of each call out, then back, as <see cref="TransitLine.RoundStops"/> lists them.</summary>
        static int[] Places(IReadOnlyList<long> there, IReadOnlyList<long> back, out int count)
        {
            int n = there.Count;
            var places = new int[2 * n];
            for (int i = 0; i < n; i++) places[i] = i;
            int last = n - 1;
            long key = there[n - 1];
            for (int i = 0; i < n; i++)
            {
                if (back[i] != key) last++;
                key = back[i];
                places[n + i] = last;
            }

            count = last + 1;
            if (key == there[0] && count > 1)
            {
                places[2 * n - 1] = 0;
                count--;
            }

            return places;
        }
    }
}
