using System;
using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    // A line's stops each way (#1321): which stop of a pair, and which side of the street, its vehicles call at.
    // Found by CallSides from the stops and the lanes whenever the lines are built; nothing of it is saved.
    public sealed partial class BusService
    {
        public sealed partial class Line
        {
            /// <summary>The stops the player named, in order, and for a line there and back those called at each way (the way back from the far end to the first stop); null where each way is as named.</summary>
            public long[] Named, There, Back;

            /// <summary>Whether the line calls at a stop, either way: one the player named, or one it found across the street.</summary>
            public bool CallsAt(long key) => Round.Exists(p => p.Key == key);

            /// <summary>The stop across the street from the one the player named at place <paramref name="i"/>, which the line calls at the other way; null when one stop serves both ways.</summary>
            public Point? OtherStop(int i)
            {
                if (Named == null || There.Length != Named.Length || Back.Length != Named.Length || i < 0 || i >= Named.Length) return null;
                long there = There[i], back = Back[Back.Length - 1 - i], other = there != Named[i] ? there : back;
                int at = other != Named[i] ? Round.FindIndex(p => p.Key == other) : -1;
                return at >= 0 ? Round[at] : (Point?)null;
            }
        }

        /// <summary>
        /// Chooses the stop and the side of the street of each call of a line's round (#1321), into
        /// <see cref="BusLineInput.Calls"/>: the line's own way back where it has one, else the stops across the street.
        /// True when its vehicles can serve all of it (<see cref="Reachable"/>); false, with nothing chosen, leaves
        /// the line as its stops are named, called at from whichever side its vehicles come to.
        /// </summary>
        static bool ChooseCalls(TrafficSim sim, LaneLocator locator, BusLineInput input, ref Pathfinder finder)
        {
            input.Calls = null;
            if (!input.ChoosesSides || input.Outside.HasValue || input.Stops.Count < 2) return false;
            Line line = Build(locator, input);
            if (line.Travel == TravelMode.Train || line.Depot.Candidates.Count == 0) return false;

            CallSides.Place PlaceOf(long key, float2 at)
            {
                if (input.Platforms.TryGetValue(key, out (PlatformStop there, PlatformStop? back) platforms))
                {
                    // A drawn station (#1516): the tracks beside its platforms, each way's; which of them is StopAtPlatforms' to say.
                    List<(int lane, float along)> tracks = PlacesAt(line, platforms.there, locator);
                    if (platforms.back.HasValue)
                    {
                        foreach ((int lane, float along) place in PlacesAt(line, platforms.back.Value, locator))
                        {
                            if (!tracks.Exists(t => t.lane == place.lane)) tracks.Add(place);
                        }
                    }

                    if (tracks.Count > 0) return new CallSides.Place { Key = key, All = tracks, Own = tracks };
                }

                float? level = input.Levels.TryGetValue(key, out (float y, bool offGround) l) ? l.y : (float?)null;
                Point p = Locate(locator, line, key, at, StopReach, level);
                return p.Reachable ? new CallSides.Place { Key = key, All = p.Candidates, Own = OwnLanes(locator, input, p) } : null;
            }

            var stops = new List<CallSides.Place>(input.Stops.Count);
            foreach ((long key, float2 at) in input.Stops)
            {
                CallSides.Place place = PlaceOf(key, at);
                if (place == null) return false;
                stops.Add(place);
            }

            var across = new List<CallSides.Place>(stops.Count);
            for (int i = 0; i < stops.Count; i++)
            {
                CallSides.Place other = i < input.Across.Count && input.Across[i] is (long key, float2 at) ? PlaceOf(key, at) : null;
                across.Add(other != null && CallSides.RunOpposite(locator.Network, stops[i], other) ? other : null);
            }

            List<CallSides.Place> back = null;
            if (input.Return.Count >= 2 && input.Shape == LineShape.TwoWay)
            {
                back = new List<CallSides.Place>(input.Return.Count);
                foreach ((long key, float2 at) in input.Return)
                {
                    CallSides.Place place = PlaceOf(key, at);
                    if (place == null)
                    {
                        back = null;
                        break;
                    }

                    back.Add(place);
                }
            }

            // Ways without the day's traffic, so that the same streets always give the same stops.
            Pathfinder ways = finder ??= new Pathfinder(sim.Network);
            float Seconds(int fromLane, float fromAlong, int toLane, float toAlong)
            {
                Route way = ways.Find(line.Travel, line.Profile.MaxSpeed, fromLane, fromAlong, toLane, toAlong, line.Profile.BannedTurns, line.Profile.LaneFilter, VehicleClasses.None, line.Profile.RoadClassCost);
                if (way == null && line.OffWire != null) way = ways.Find(line.Travel, line.OffWire.MaxSpeed, fromLane, fromAlong, toLane, toAlong, null, line.OffWire.LaneFilter);
                return way?.Seconds ?? -1f;
            }

            var asked = new CallSides.Asked
            {
                Shape = input.Shape,
                Stops = stops,
                Across = across,
                Return = back,
                Seconds = Seconds,
                ChangesEnds = line.Travel == TravelMode.Tram && line.Type.DoubleEnded,
                OneStopEnds = input.OneStopEnds,
                DetourSeconds = TransitRules.Current.OwnSideDetourSeconds,
            };
            bool Serves(CallSides calls)
            {
                if (calls == null) return false;
                input.Calls = calls;
                if (Reachable(sim, input, out _, out _)) return true;

                // The stops are right, but a vehicle cannot keep to its side all the way: from either side then.
                if (calls.HasOwnWayBack)
                {
                    input.Calls = calls.FromEitherSide();
                    if (Reachable(sim, input, out _, out _)) return true;
                }

                input.Calls = null;
                return false;
            }

            if (back != null)
            {
                if (Serves(CallSides.Find(asked))) return true;
                asked.Return = null;
            }

            return Serves(CallSides.Find(asked));
        }

        /// <summary>The lanes beside a stop; all within reach where vehicles come in from either way (a bay off the street).</summary>
        static List<(int lane, float along)> OwnLanes(LaneLocator locator, BusLineInput input, Point stop)
        {
            if (input.EitherSide.Contains(stop.Key)) return stop.Candidates;
            var near = new List<(int lane, float along, float away)>(stop.Candidates.Count);
            foreach ((int lane, float along) in stop.Candidates)
            {
                near.Add((lane, along, math.distance(locator.Network.Lanes[lane].Path.PointAt(along).xz, stop.Position)));
            }

            if (input.Ways != null && input.Ways.TryGetValue(stop.Key, out float2 way))
            {
                // On a median both roadways are about as near: only the one its buses run on is beside it (#1579).
                List<(int lane, float along, float away)> its = near.FindAll(l => math.dot(locator.Network.Lanes[l.lane].Path.DirectionAt(l.along).xz, way) > 0f);
                if (its.Count > 0) near = its;
            }

            return CallSides.Beside(locator.Network, near);
        }

        /// <summary>Puts the calls chosen for a line (<see cref="ChooseCalls"/>) into its definition, before its round is laid out.</summary>
        static void TakeCalls(Line line, TransitLine def, BusLineInput input, Dictionary<long, float2> positions)
        {
            if (input.Shape != LineShape.TwoWay || input.Outside.HasValue) return;
            line.Named = def.Outbound.ToArray();
            line.There = line.Named;
            line.Back = line.Named.Clone() as long[];
            Array.Reverse(line.Back);
            if (input.Calls == null || !input.Calls.HasOwnWayBack) return;
            foreach ((long key, float2 at)? other in input.Across)
            {
                if (other is (long key, float2 at)) positions[key] = at;
            }

            foreach ((long key, float2 at) in input.Return) positions[key] = at;
            def.Outbound.Clear();
            foreach (CallSides.Call call in input.Calls.Out) def.Outbound.Add(call.Key);
            foreach (CallSides.Call call in input.Calls.Back) def.Return.Add(call.Key);
            line.There = def.Outbound.ToArray();
            line.Back = def.Return.ToArray();
        }

        /// <summary>Keeps each call of a round to the lanes beside its stop, where the line calls from there only. A vehicle that changes ends there may still leave from any (<see cref="Point.All"/>).</summary>
        static void KeepToSides(Line line, BusLineInput input, LaneLocator locator)
        {
            if (input.Calls == null) return;
            List<CallSides.Call> calls = input.Calls.InRound();
            if (calls.Count != line.Round.Count) return;
            for (int i = 0; i < calls.Count; i++)
            {
                Point stop = line.Round[i];
                if (!calls[i].OwnSide || calls[i].Key != stop.Key || stop.Candidates.Count < 2) continue;
                List<(int lane, float along)> own = OwnLanes(locator, input, stop);
                if (own.Count == stop.Candidates.Count) continue;
                stop.All = stop.Candidates;
                stop.Candidates = own;
                stop.Lane = own[0].lane;
                stop.Distance = own[0].along;
                line.Round[i] = stop;
            }
        }

        /// <summary>
        /// A tram stands along the platform, centred on its stop, as a train does (#1322): its front half its length past it,
        /// so every door is at a platform built as long as it (<see cref="Core.Transit.TramStops.PlatformLength"/>); at a drawn
        /// stop (#1401, <see cref="BusLineInput.StopFronts"/>) at its far end, the next tram's berth behind it; no
        /// further than its lane goes. Once the sides are chosen, which is by the places beside the stop.
        /// </summary>
        static void CentreOnPlatforms(Line line, BusLineInput input, LaneLocator locator)
        {
            if (line.Travel != TravelMode.Tram) return;
            float half = line.Profile.Length * 0.5f;
            void Centre(List<(int lane, float along)> places, float ahead)
            {
                for (int c = 0; places != null && c < places.Count; c++)
                {
                    (int lane, float along) = places[c];
                    places[c] = (lane, math.max(along, math.min(along + ahead, locator.Network.Lanes[lane].Length - LaneEndRoom)));
                }
            }

            for (int i = 0; i < line.Round.Count; i++)
            {
                Point stop = line.Round[i];
                // A drawn stop (#1401): the front at its far end, so the berths stand behind it.
                float ahead = input?.StopFronts != null && input.StopFronts.TryGetValue(stop.Key, out float front) ? math.max(half, front) : half;
                Centre(stop.Candidates, ahead);
                if (stop.All != stop.Candidates) Centre(stop.All, ahead);
                if (stop.Candidates == null || stop.Candidates.Count == 0) continue;
                stop.Distance = stop.Candidates[0].along;
                line.Round[i] = stop;
            }
        }

        /// <summary>A tram stops this far short of its lane's end, clear of the junction's crossing, metres.</summary>
        const float LaneEndRoom = 1f;

        /// <summary>
        /// Where each place of a round is in the line's round now (#1321), when only which stop of a pair it calls at each
        /// way has changed (a stop was built or pulled down across the street, or a line saved before there were pairs);
        /// null when its stops have.
        /// </summary>
        static int[] MovedPlaces(IReadOnlyList<long> there, IReadOnlyList<long> back, Line now) =>
            now.There == null || there == null || back == null ? null : CallSides.MapRound(there, back, now.There, now.Back);

        static int[] MovedPlaces(Line before, Line now)
        {
            if (before.Type != now.Type || before.Named == null || now.Named == null || before.Named.Length != now.Named.Length) return null;
            for (int i = 0; i < now.Named.Length; i++)
            {
                if (before.Named[i] != now.Named[i]) return null;
            }

            return MovedPlaces(before.There, before.Back, now);
        }

        /// <summary>As above for a saved round: only one that called at each stop as named, both ways.</summary>
        static int[] MovedPlaces(IReadOnlyList<long> savedRound, Line now)
        {
            if (now.Named == null) return null;
            var plain = new TransitLine { Shape = LineShape.TwoWay };
            plain.Outbound.AddRange(now.Named);
            List<long> round = plain.RoundStops();
            if (round.Count != savedRound.Count) return null;
            for (int i = 0; i < round.Count; i++)
            {
                if (round[i] != savedRound[i]) return null;
            }

            var back = new List<long>(now.Named);
            back.Reverse();
            return MovedPlaces(now.Named, back, now);
        }

        /// <summary>Leg times learnt on the old round, for the legs of the new one that join the same two places.</summary>
        static void KeepLegTimes(IReadOnlyList<float> was, int[] places, List<float> now)
        {
            for (int i = 0; i < places.Length && i < was.Count; i++)
            {
                int next = places[(i + 1) % places.Length];
                if (next == (places[i] + 1) % now.Count) now[places[i]] = was[i];
            }
        }

        /// <summary>Moves riders' journeys, and those waiting, to the new places of the lines whose stops moved over the street.</summary>
        void MoveRiders(Dictionary<int, int[]> moved)
        {
            if (moved.Count == 0) return;
            var done = new HashSet<Rider>();
            void Move(Rider rider)
            {
                if (!done.Add(rider)) return;
                for (int i = 0; i < rider.Legs.Count; i++)
                {
                    TransitLeg leg = rider.Legs[i];
                    if (!moved.TryGetValue(leg.Line, out int[] places)) continue;
                    rider.Legs[i] = new TransitLeg(leg.Line, NewPlace(places, leg.BoardAt), NewPlace(places, leg.AlightAt));
                }
            }

            foreach (Line line in m_Lines)
            {
                foreach (Run run in line.Runs)
                {
                    foreach (Rider rider in run.Load.Riders) Move(rider);
                }
            }

            foreach ((int number, int place) in Queues.Occupied())
            {
                foreach (Rider rider in Queues.Queue(number, place)) Move(rider);
            }

            foreach (int number in moved.Keys)
            {
                List<Rider> waiting = Queues.RemoveLine(number);
                foreach (Rider rider in waiting) Queues.Enqueue(rider, rider.WaitingSince);
            }
        }

        static int NewPlace(int[] places, int place) => place >= 0 && place < places.Length ? places[place] : place;

        /// <summary>Whether a tram pulls in here at the end of its way out and goes on to its stop for the way back, or the same at the first stop (#1321): it may change ends between them.</summary>
        static bool BeforeOtherEnd(Line line, int index)
        {
            int next = (index + 1) % line.Round.Count;
            return line.Back != null && line.IsTerminus(next) && !line.IsTerminus(index) && line.Round.Count > 2 && HasPair(line, index, next);
        }

        static bool HasPair(Line line, int index, int next)
        {
            long a = line.Round[index].Key, b = line.Round[next].Key;
            int n = line.There.Length, m = line.Back.Length;
            return (a == line.There[n - 1] && b == line.Back[0]) || (a == line.Back[m - 1] && b == line.There[0]);
        }
    }
}
