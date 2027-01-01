using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// A drawn platform a line calls at (#1392, plan P6), as the line's builder hands it to the buses: the middle of the
    /// platform on the centre of the track beside it, the platform's length, its height and its screen doors' time.
    /// </summary>
    public struct PlatformStop
    {
        /// <summary>The platform's middle on the centre line of the track trains stand on beside it, at the track's height.</summary>
        public float3 Track;

        /// <summary>The platform's length, m.</summary>
        public float Length;

        /// <summary>Its height above the rails, mm, for the steps (#1393); null for an old station's (X18: today's answer kept).</summary>
        public int? HeightMm;

        /// <summary>Seconds its screen doors add to each stop (<see cref="PlatformKindRules.PsdDwellSeconds"/>); 0 without.</summary>
        public float ScreenDoorSeconds;

        /// <summary>
        /// Its place among its station's platforms (<c>StationQueries.PlatformsOf</c>'s order, as the station's walk graph
        /// numbers them, #1391): the platform riders board this call at (<see cref="TransitGraph.SetCallPlatform"/>). Null
        /// when unknown.
        /// </summary>
        public int? Index;

        /// <summary>
        /// Extra dwell seconds per person boarding where step-free riders board assisted here (X14,
        /// <see cref="StepFreeBoarding.AssistDwellPerBoarding"/>): set by <see cref="BusService.SetAssist"/> from the
        /// station's walk graph and the line's vehicles; 0 where boarding is level or has steps.
        /// </summary>
        public float AssistSecondsPerBoarding;

        /// <summary>
        /// Crowding (#1399, A14): the platform's persistent id, the m² people wait on (0: no limit, an old station's legacy
        /// platform) and the station's concourse m² where those who do not fit wait. <c>StopQueues.SetPlatform</c> takes them.
        /// </summary>
        public long Key;
        public float WaitingM2, ConcourseM2;

        /// <summary>Where people come onto it (#1534): shares of its length from its start, one for each way in; null or empty when none is known.</summary>
        public List<float> Accesses;
    }

    public sealed partial class BusService
    {
        public sealed partial class Line
        {
            /// <summary>The drawn platform of each place of the round, or null where it calls at none (#1392).</summary>
            public PlatformStop?[] Platforms;

            /// <summary>The platform the line stands at in place <paramref name="index"/> of its round, or null.</summary>
            public PlatformStop? PlatformAt(int index) => Platforms != null && index >= 0 && index < Platforms.Length ? Platforms[index] : null;
        }

        /// <summary>A platform's track lies within this many metres of the lane trains stand on beside it.</summary>
        const float PlatformTrackReach = 1.5f;

        /// <summary>
        /// Trains stand at their call's drawn platform (#1392): on the track beside it, centred on its extent rather than on
        /// the station's point, so every door is at the platform (the line tool refuses trains longer than it). Each place of
        /// the round takes the platform of its way: the way back's on a line there and back after its far terminus. A call
        /// whose platform's track has no lane the line may stop on keeps the place found from the station; where the platforms'
        /// own tracks do not join up, the station's others serve too (BusService.OtherTracks.cs); a call without a
        /// platform (a bus or tram stop in the street, an old station not converted) is not touched.
        /// </summary>
        static void StopAtPlatforms(Line line, BusLineInput input, LaneLocator locator)
        {
            if (input.Platforms.Count == 0) return;
            int far = line.Termini != null && line.Termini.Count > 1 ? line.Termini[1] : int.MaxValue;
            bool twoWay = line.Def != null && line.Def.Shape == LineShape.TwoWay;
            for (int i = 0; i < line.Round.Count; i++)
            {
                Point stop = line.Round[i];
                if (!input.Platforms.TryGetValue(stop.Key, out (PlatformStop there, PlatformStop? back) pair)) continue;
                PlatformStop at = twoWay && i > far && pair.back.HasValue ? pair.back.Value : pair.there;
                List<(int lane, float along)> places = PlacesAt(line, at, locator);
                line.Platforms ??= new PlatformStop?[line.Round.Count];
                line.Platforms[i] = at;
                if (places.Count == 0) continue;
                stop.Candidates = places;
                stop.All = null;
                stop.Lane = places[0].lane;
                stop.Distance = places[0].along;
                line.Round[i] = stop;
            }
        }

        /// <summary>Where a line's trains stand at a drawn platform: on the track beside it, by lane, none when it has no lane they may stop on.</summary>
        static List<(int lane, float along)> PlacesAt(Line line, in PlatformStop at, LaneLocator locator)
        {
            var places = new List<(int lane, float along)>();
            List<(int lane, float along, float away)> near = locator.Nearby(at.Track.xz, line.Travel, PlatformTrackReach);
            near.Sort((a, b) => a.away != b.away ? a.away.CompareTo(b.away) : a.lane.CompareTo(b.lane));
            foreach ((int lane, float along, float away) n in near)
            {
                Lane l = locator.Network.Lanes[n.lane];
                if (!CanStopOn(line, l) || math.abs(l.Path.PointAt(n.along).y - at.Track.y) > StopLaneLevel) continue;
                places.Add((n.lane, LineCalls.FrontAt(n.along, line.Profile.Length, l.Length)));
                if (places.Count == 4) break;
            }

            return places;
        }

        /// <summary>
        /// Gives each place of a line's round that calls at a drawn platform its waiting room (#1399, A14): the platform's
        /// area and its station's concourse, in <see cref="Queues"/>. Places without a platform, or at an old station's
        /// legacy platform (no area), have no limit and board as before.
        /// </summary>
        void SetWaitingRooms(Line line)
        {
            for (int i = 0; i < line.Round.Count; i++)
            {
                if (line.PlatformAt(i) is PlatformStop p && p.WaitingM2 > 0f)
                {
                    Queues.SetPlatform(line.Number, i, p.Key, p.WaitingM2, p.ConcourseM2, PlatformCrowding.AtAccesses(PlatformRules.Current.Crowding, p.Accesses));
                }
                else
                {
                    Queues.ClearPlatform(line.Number, i);
                }
            }
        }

        /// <summary>How people board at place <paramref name="index"/> of a line's round: the stop's own way (#421), with its drawn platform's height and screen doors (#1393) where it has one.</summary>
        StopBoarding BoardingAt(Line line, int index)
        {
            if (index < 0 || index >= line.Round.Count) return default;
            StopBoarding own = BerthsOf(line.Round[index].Key).Boarding;
            FareCheckAt fare = line.FareAt(index, own.OffBoardFares); // the line's fare check here (#1549)
            return line.PlatformAt(index) is PlatformStop p
                ? new StopBoarding(own.LevelBoarding, own.OffBoardFares, p.HeightMm, p.ScreenDoorSeconds, p.AssistSecondsPerBoarding, Queues.CrowdingSecondsAt(line.Number, index), fare)
                : own.WithFareCheck(fare);
        }

        /// <summary>
        /// How long assisted boarding holds a line's trains at each drawn platform it calls at (#1391, X14): the boarding of
        /// the worst of <paramref name="vehicles"/> (the line's own type and its mix) at the call's platform in the station's
        /// walk graph (<paramref name="walks"/>, by stop key), given as <see cref="PlatformStop.AssistSecondsPerBoarding"/>.
        /// A call at a station without a walk graph (an old station's legacy platforms) is left at 0.
        /// </summary>
        public static void SetAssist(BusLineInput input, IReadOnlyDictionary<long, StationWalk> walks, IReadOnlyList<BoardingVehicle> vehicles, PlatformRules rules = null)
        {
            if (input == null || walks == null || vehicles == null || vehicles.Count == 0 || input.Platforms.Count == 0) return;
            var keys = new List<long>(input.Platforms.Keys);
            foreach (long key in keys)
            {
                if (!walks.TryGetValue(key, out StationWalk walk) || walk == null) continue;
                (PlatformStop there, PlatformStop? back) pair = input.Platforms[key];
                pair.there.AssistSecondsPerBoarding = AssistAt(pair.there, walk, vehicles, rules);
                if (pair.back is PlatformStop b)
                {
                    b.AssistSecondsPerBoarding = AssistAt(b, walk, vehicles, rules);
                    pair.back = b;
                }

                input.Platforms[key] = pair;
            }
        }

        static float AssistAt(in PlatformStop stop, StationWalk walk, IReadOnlyList<BoardingVehicle> vehicles, PlatformRules rules)
        {
            if (!(stop.Index is int at) || at < 0 || at >= walk.PlatformCount) return 0f;
            BoardingAccess worst = BoardingAccess.Level;
            foreach (BoardingVehicle v in vehicles) worst = StepFreeBoarding.Worst(worst, StepFreeBoarding.At(walk.Platforms[at], v, walk.Staffed, rules));
            return StepFreeBoarding.AssistDwellPerBoarding(worst, rules);
        }

        /// <summary>
        /// Gives the journey planner each call's platform at a drawn station (#1391, #1392): riders board and get off there,
        /// not at any platform of the station. Calls without a platform index, or at stops without a walk graph, are left
        /// to board anywhere, as before.
        /// </summary>
        void SetCallPlatforms(TransitGraph g)
        {
            foreach (Line line in m_Lines)
            {
                if (line.Platforms == null || line.Def == null || line.Freight || CarriesVehicles(line)) continue;
                for (int i = 0; i < line.Round.Count; i++)
                {
                    long key = line.Round[i].Key;
                    if (line.PlatformAt(i) is PlatformStop p && p.Index is int at && DrawnStations.ContainsKey(key)) g.SetCallPlatform(key, line.Def.Id, i, at);
                }
            }
        }
    }
}
