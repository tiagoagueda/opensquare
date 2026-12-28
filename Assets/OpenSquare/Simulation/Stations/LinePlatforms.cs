using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// Lines at drawn platforms (#1392, plan P6): which platform each call of a line stands at (<see cref="LineCall"/>),
    /// the line tool's checks of every platform (the longest train, which platform sets it, refusal, #1346), and where
    /// trains stand. A call names a stop as before: a drawn <see cref="Station"/>, or an old station's facility whose
    /// station has legacy platforms (<see cref="Station.Facility"/>). The game picks a free platform there that fits the
    /// train, on a track that runs the line's way where there is one, and keeps it; the player may pin another (A1).
    /// A stop without drawn platforms
    /// (a bus or tram stop in the street, an old station not given platforms yet) is left as it was: its length is
    /// <see cref="RailStations.Fits"/>'s, and its trains stand where they always did. The Unity-free rules are
    /// <see cref="LineCalls"/>.
    /// </summary>
    public static class LinePlatforms
    {
        // ---- stops and their stations --------------------------------------------------------------------

        /// <summary>The station a line's stop is: itself when it is a drawn station, else the station standing for that facility (legacy, A4); null for none.</summary>
        public static Entity StationOfStop(EntityManager em, Entity stop)
        {
            if (stop == Entity.Null || !em.Exists(stop)) return Entity.Null;
            if (em.HasComponent<Station>(stop)) return stop;
            if (!em.HasComponent<TransportFacility>(stop)) return Entity.Null;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Station>());
            if (q.IsEmptyIgnoreFilter) return Entity.Null;
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            using NativeArray<Station> data = q.ToComponentDataArray<Station>(Allocator.Temp);
            Entity best = Entity.Null;
            int number = int.MaxValue;
            for (int i = 0; i < all.Length; i++)
            {
                if (data[i].Facility != stop || data[i].Number >= number) continue;
                best = all[i];
                number = data[i].Number;
            }

            return best;
        }

        /// <summary>The drawn platforms at a line's stop (in persistent-id order); empty for a stop without.</summary>
        public static List<Entity> PlatformsAt(EntityManager em, Entity stop)
        {
            Entity station = StationOfStop(em, stop);
            return station == Entity.Null ? new List<Entity>() : StationQueries.PlatformsOf(em, station);
        }

        /// <summary>Whether a line's trains stand at drawn platforms at this stop (the platform lookup: everything else stays as it was).</summary>
        public static bool AtPlatforms(EntityManager em, Entity stop) => StationQueries.Any(em) && PlatformsAt(em, stop).Count > 0;

        /// <summary>Whether a line may name this as a stop: a transport facility, or a drawn station with a platform.</summary>
        public static bool IsStop(EntityManager em, Entity stop) =>
            stop != Entity.Null && em.Exists(stop) && (em.HasComponent<TransportFacility>(stop) || (em.HasComponent<Station>(stop) && PlatformsAt(em, stop).Count > 0));

        /// <summary>
        /// Where a stop is, for the line's builder, the map and the panels: a facility's place, or a drawn station's: the
        /// middle of its first platform's track. False when it is neither (gone).
        /// </summary>
        public static bool PositionOf(EntityManager em, Entity stop, out float3 position)
        {
            position = float3.zero;
            if (stop == Entity.Null || !em.Exists(stop)) return false;
            if (em.HasComponent<TransportFacility>(stop))
            {
                position = em.GetComponentData<TransportFacility>(stop).Position;
                return true;
            }

            if (!em.HasComponent<Station>(stop)) return false;
            List<Entity> platforms = StationQueries.PlatformsOf(em, stop);
            if (platforms.Count == 0) return false;
            position = StationQueries.Extent(em, platforms[0]).Middle;
            return true;
        }

        /// <summary>As <see cref="PositionOf(EntityManager, Entity, out float3)"/>; the origin for a stop that is gone.</summary>
        public static float3 PositionOf(EntityManager em, Entity stop) => PositionOf(em, stop, out float3 at) ? at : float3.zero;

        /// <summary>
        /// The stop a train line takes for a click on a drawn platform within <paramref name="radius"/> (the line tool, and
        /// commands given points): its station's old facility where it stands for one, else the station; null for none.
        /// </summary>
        public static Entity StopAt(EntityManager em, float3 point, float radius) => StopAt(em, point, radius, out _, out _);

        /// <summary>A point this near a stop's own place names it, metres: a command given the place a stop has, whatever its radius (#1764).</summary>
        public const float NamedWithin = 0.5f;

        /// <summary>The distance of a stop a point names: nearer than one it only lies in.</summary>
        public const float Named = -1f;

        /// <summary>
        /// As above, with the platform and how far the point is from it: 0 on it, <see cref="Named"/> when the point is the
        /// middle of its track, where <see cref="PositionOf(EntityManager, Entity, out float3)"/> puts a drawn station (beside
        /// the platform, so a small radius would miss it; of platforms over each other the one at the point's height).
        /// </summary>
        public static Entity StopAt(EntityManager em, float3 point, float radius, out Entity platform, out float away)
        {
            platform = Entity.Null;
            away = float.PositiveInfinity;
            if (!StationQueries.Any(em)) return Entity.Null;
            platform = StationQueries.PlatformNamed(em, point, NamedWithin);
            if (platform != Entity.Null) away = Named;
            else
            {
                platform = StationQueries.PlatformAt(em, point, radius, out away);
            }

            Entity station = StationQueries.StationOf(em, platform);
            if (station == Entity.Null) return Entity.Null;
            Entity facility = em.GetComponentData<Station>(station).Facility;
            return facility != Entity.Null && em.Exists(facility) && em.HasComponent<TransportFacility>(facility) ? facility : station;
        }

        // ---- what a line asks ------------------------------------------------------------------------------

        /// <summary>What a line of <paramref name="types"/> (its own first, then its mixed fleet's) asks of a platform at a call; the kind is null for road vehicles.</summary>
        public static CallNeeds NeedsOf(IReadOnlyList<TransitVehicleType> types, bool terminus)
        {
            TransitVehicleType own = types != null && types.Count > 0 ? types[0] : null;
            PlatformKind kind = own != null && LineCalls.KindOf(own.Mode) is PlatformKind k ? k : PlatformKind.Heavy;
            float longest = 0f;
            var doors = new List<DoorLayout>();
            foreach (TransitVehicleType t in types ?? new List<TransitVehicleType>())
            {
                if (t == null) continue;
                longest = math.max(longest, t.LengthMetres);
                DoorLayout d = DoorLayout.Of(t);
                if (!d.IsNone && !doors.Contains(d)) doors.Add(d);
            }

            bool airlocks = own != null && TrainRoutes.KindOf(own.Mode) is RailKind rail && RailRules.Current.NeedsAirlocks(rail);
            return new CallNeeds { Kind = kind, TrainMetres = longest, Terminus = terminus, NeedsAirlocks = airlocks, Doors = doors.ToArray() };
        }

        /// <summary>A line's vehicle types: its own, then the other types of its mixed fleet (#190).</summary>
        public static List<TransitVehicleType> TypesOf(EntityManager em, Entity line)
        {
            var types = new List<TransitVehicleType>();
            if (line == Entity.Null || !em.Exists(line) || !em.HasComponent<BusLine>(line)) return types;
            if (TransitVehicleCatalog.Type(em.GetComponentData<BusLine>(line).VehicleTypeId) is TransitVehicleType own) types.Add(own);
            foreach ((string type, int _) in TransportEditor.MixOf(em, line))
            {
                if (TransitVehicleCatalog.Type(type) is TransitVehicleType other) types.Add(other);
            }

            return types;
        }

        /// <summary>The lines calling at each platform now (number and door layout), but one: what <see cref="CallPlatform.OtherLines"/> and the screen doors' first line are read from.</summary>
        public sealed class Uses
        {
            readonly Dictionary<Entity, List<(int number, DoorLayout doors)>> m_At = new Dictionary<Entity, List<(int, DoorLayout)>>();

            public Uses(EntityManager em, Entity except)
            {
                foreach ((Entity e, BusLine line) in TransportEditor.Lines(em))
                {
                    if (e == except || !em.HasBuffer<LineCall>(e)) continue;
                    DoorLayout doors = DoorLayout.Of(TransitVehicleCatalog.Type(line.VehicleTypeId));
                    var seen = new HashSet<Entity>();
                    foreach (LineCall c in em.GetBuffer<LineCall>(e, true))
                    {
                        Add(c.Platform);
                        Add(c.PlatformBack);
                    }

                    void Add(Entity platform)
                    {
                        if (platform == Entity.Null || !seen.Add(platform)) return;
                        if (!m_At.TryGetValue(platform, out List<(int, DoorLayout)> list)) m_At[platform] = list = new List<(int, DoorLayout)>();
                        list.Add((line.Number, doors));
                    }
                }
            }

            /// <summary>Lines calling at the platform, but the one asked for.</summary>
            public int Count(Entity platform) => m_At.TryGetValue(platform, out List<(int, DoorLayout)> list) ? list.Count : 0;

            /// <summary>The door layout of the platform's first line (the lowest number) before <paramref name="number"/>; none when the asking line would be first.</summary>
            public DoorLayout FirstDoors(Entity platform, int number)
            {
                if (!m_At.TryGetValue(platform, out List<(int number, DoorLayout doors)> list)) return DoorLayout.None;
                int first = int.MaxValue;
                DoorLayout doors = DoorLayout.None;
                foreach ((int n, DoorLayout d) in list)
                {
                    if (n < number && n < first)
                    {
                        first = n;
                        doors = d;
                    }
                }

                return doors;
            }
        }

        /// <summary>
        /// What the line's check knows of a platform for one call (#1392): its kind, length, grade, parts (airlocks, screen
        /// doors), whether its track runs the line's way, <paramref name="travel"/> (the way along the map its trains come
        /// through the stop; null for either), how busy it is, and how it stands up to the line's kind's limits (A6).
        /// </summary>
        public static CallPlatform Describe(EntityManager em, Entity platform, in CallNeeds needs, float2? travel, Uses uses, int lineNumber, PlatformRules rules = null)
        {
            Platform p = em.GetComponentData<Platform>(platform);
            PlatformPlan plan = StationQueries.Plan(em, platform, rules);
            var data = new CallPlatform
            {
                Id = (long)PersistentIds.Of(em, platform),
                Kind = p.Kind,
                Length = p.Length,
                Exempt = p.Exempt,
                Grade = plan.Grade,
                OtherLines = uses?.Count(platform) ?? 0,
                AsLineKind = Judgement.Ok,
            };

            PlatformTrack track = StationQueries.Track(em, p.Segment);
            LaneDirection direction = LaneDirection.Both;
            data.OnRoute = track != null && LineCalls.TrackBeside(track.Section, p.Side, out _, out direction);
            data.AgainstWay = data.OnRoute && travel is float2 way && !Serves(track, p, direction, way);
            data.RunningSide = data.OnRoute && !data.AgainstWay && OnRunningSide(em, p, track, travel);   // #1397
            if (needs.Kind != p.Kind && track != null)
            {
                // A6: judged again as the line's kind, at the track's speed.
                PlatformPlan asLine = StationQueries.Check(em, p.Segment, p.From, p.To, p.Side, p.Width, needs.Kind, track.SpeedKmh, StationQueries.OptionsOf(p), rules);
                data.AsLineKind = asLine.Refusal?.Judgement ?? asLine.Worst;
            }

            foreach (Entity part in StationQueries.PartsOf(em, p.Station))
            {
                StationPart s = em.GetComponentData<StationPart>(part);
                if (!OnPlatform(em, part, s, platform)) continue;
                if (s.Kind == StationPartKind.Airlock) data.Airlocks = true;
                if (s.Kind == StationPartKind.ScreenDoorsHalf || s.Kind == StationPartKind.ScreenDoorsFull) data.ScreenDoors = true;
            }

            if (data.ScreenDoors) data.Doors = uses?.FirstDoors(platform, lineNumber) ?? DoorLayout.None;
            return data;
        }

        /// <summary>Whether a part stands on or along the platform, or links it.</summary>
        static bool OnPlatform(EntityManager em, Entity part, in StationPart s, Entity platform)
        {
            if (s.Platform == platform) return true;
            if (!em.HasBuffer<StationPartLink>(part)) return false;
            foreach (StationPartLink link in em.GetBuffer<StationPartLink>(part, true))
            {
                if (link.Target == platform) return true;
            }

            return false;
        }

        /// <summary>Whether trains coming through the platform's stretch the way <paramref name="travel"/> run the way of its track (A1).</summary>
        static bool Serves(PlatformTrack track, in Platform p, LaneDirection direction, float2 travel)
        {
            if (direction == LaneDirection.Both) return true;
            float t = track.Arc.TAt((p.From + p.To) * 0.5f);
            float2 along = math.normalizesafe(track.Curve.Direction(t).xz);
            float2 way = math.normalizesafe(travel);
            float d = math.dot(along, way);
            // Across the track (a call whose neighbours lie to one side): either way.
            if (math.abs(d) < 0.2f) return true;
            return LineCalls.Runs(direction, d > 0f);
        }

        /// <summary>The way along the map a line comes through call <paramref name="i"/> of <paramref name="at"/>: from the call before to the one after (at an end, to or from its neighbour); reversed for the way back.</summary>
        public static float2? TravelAt(IReadOnlyList<float3> at, int i, bool back)
        {
            if (at == null || at.Count < 2 || i < 0 || i >= at.Count) return null;
            float3 from = at[math.max(0, i - 1)], to = at[math.min(at.Count - 1, i + 1)];
            float2 way = (to - from).xz;
            if (math.lengthsq(way) < 1e-4f) return null;
            return back ? -way : way;
        }

        /// <summary>
        /// Which way a line's trains come through its calls (<see cref="TravelAt"/>), and whether it ends at any: a line with both
        /// ends beyond the map (#1414) comes from one edge and goes on to the other, so no call of its is an end, and one alone has a way too.
        /// </summary>
        readonly struct LineWay
        {
            readonly List<float3> m_At;

            /// <summary>Whether both ends are beyond the map.</summary>
            public readonly bool Through;

            /// <param name="ends">The map edges of a line through the map that is not made yet; else the line's own say.</param>
            public LineWay(EntityManager em, Entity line, IReadOnlyList<Entity> stops, (float2 near, float2 far)? ends = null)
            {
                if (!ends.HasValue && line != Entity.Null && em.Exists(line) && em.HasComponent<BusLine>(line) && em.GetComponentData<BusLine>(line) is { IsThrough: true } data)
                {
                    ends = (data.NearAt, data.OutsideAt);
                }

                Through = ends.HasValue;
                m_At = new List<float3>(stops.Count + 2);
                if (Through) m_At.Add(new float3(ends.Value.near.x, 0f, ends.Value.near.y));
                foreach (Entity s in stops) m_At.Add(PositionOf(em, s));
                if (Through) m_At.Add(new float3(ends.Value.far.x, 0f, ends.Value.far.y));
            }

            public float2? At(int call, bool back) => TravelAt(m_At, Through ? call + 1 : call, back);
        }

        // ---- choosing and checking -------------------------------------------------------------------------

        /// <summary>The chosen platform of one call (null when none takes it, with the reason).</summary>
        public readonly struct Choice
        {
            public readonly Entity Platform;
            public readonly CallVerdict? Why;
            public readonly float LongestMetres;
            public readonly Entity Longest;

            public Choice(Entity platform, CallVerdict? why, float longestMetres, Entity longest)
            {
                Platform = platform;
                Why = why;
                LongestMetres = longestMetres;
                Longest = longest;
            }
        }

        /// <summary>
        /// Picks the platform for a call at <paramref name="stop"/> (A1, <see cref="LineCalls.Choose"/>): pinned, else kept,
        /// else the freest that takes the line; and the longest train the stop's platforms take for it.
        /// </summary>
        public static Choice Choose(EntityManager em, Entity stop, in CallNeeds needs, float2? travel, Entity kept, Entity pinned, Uses uses, int lineNumber,
            PlatformRules rules = null)
        {
            List<Entity> platforms = PlatformsAt(em, stop);
            var data = new List<CallPlatform>(platforms.Count);
            foreach (Entity p in platforms) data.Add(Describe(em, p, needs, travel, uses, lineNumber, rules));
            long Id(Entity e) => e != Entity.Null && em.Exists(e) && em.HasComponent<Platform>(e) && platforms.Contains(e) ? (long)PersistentIds.Of(em, e) : 0;
            long pin = Id(pinned);
            int i = LineCalls.Choose(data, needs, Id(kept), pin, out CallVerdict? why, rules);
            (float metres, long longest) = LineCalls.LongestAt(data, needs, pin, rules);
            Entity longestPlatform = Entity.Null;
            for (int k = 0; k < data.Count; k++)
            {
                if (data[k].Id == longest) longestPlatform = platforms[k];
            }

            return new Choice(i >= 0 ? platforms[i] : Entity.Null, why, metres, longestPlatform);
        }

        /// <summary>
        /// Why a train line of <paramref name="types"/> (its own first) cannot call at <paramref name="stops"/> in that order,
        /// or null (#1392): at each stop with drawn platforms, no platform takes it (too short, another kind's limits A6,
        /// too steep to end at A7, no airlocks A17, screen doors for other doors P2, no track A1) or the pinned one
        /// refuses; stops without are left to the old checks. <paramref name="limit"/> is the longest train it can take and
        /// where that is set. A road line is never refused here.
        /// </summary>
        public static string Refusal(EntityManager em, IReadOnlyList<Entity> stops, IReadOnlyList<TransitVehicleType> types, LineShape shape, Entity line,
            out LineTrainLimit limit, PlatformRules rules = null, (float2 near, float2 far)? ends = null)
        {
            limit = LineTrainLimit.Unlimited;
            TransitVehicleType own = types != null && types.Count > 0 ? types[0] : null;
            if (own == null || stops == null || LineCalls.KindOf(own.Mode) == null || !StationQueries.Any(em)) return null;
            int number = line != Entity.Null && em.Exists(line) && em.HasComponent<BusLine>(line) ? em.GetComponentData<BusLine>(line).Number : int.MaxValue;
            var uses = new Uses(em, line);
            var way = new LineWay(em, line, stops, ends);
            List<LineCall> calls = Calls(em, line, stops);
            var longest = new List<(float, long)>(stops.Count);
            string refused = null;
            for (int i = 0; i < stops.Count; i++)
            {
                if (!AtPlatforms(em, stops[i]))
                {
                    TransportFacilityType station = em.HasComponent<TransportFacility>(stops[i])
                        ? TransportCatalog.Type(em.GetComponentData<TransportFacility>(stops[i]).Type.ToString()) : null;
                    longest.Add((station != null && station.PlatformMetres > 0f ? station.PlatformMetres : float.PositiveInfinity, 0));
                    continue;
                }

                // Lines call only at an open station (#1362, B3): every underground platform with a way to the street and two ways out.
                if (refused == null && NotOpen(em, stops[i]) is string shut) refused = AtStop(i, shut);

                bool terminus = !way.Through && LineCalls.IsTerminus(i, stops.Count, shape);
                CallNeeds needs = NeedsOf(types, terminus);
                LineCall call = calls[i];
                Choice there = Choose(em, stops[i], needs, way.At(i, false), call.Platform, call.Pinned ? call.Platform : Entity.Null, uses, number, rules);
                longest.Add((there.LongestMetres, there.Longest != Entity.Null ? (long)PersistentIds.Of(em, there.Longest) : 0));
                refused ??= Said(there, i);
                if (shape == LineShape.TwoWay && !terminus)
                {
                    Choice back = Choose(em, stops[i], needs, way.At(i, true), call.PlatformBack, call.PinnedBack ? call.PlatformBack : Entity.Null, uses, number, rules);
                    refused ??= Said(back, i);
                }
            }

            limit = LineCalls.TrainLimit(longest);
            return refused;
        }

        /// <summary>
        /// Why the drawn station at <paramref name="stop"/> is not open to lines (<see cref="StationPartPlacer.Opening"/>,
        /// English, marked), or null: open, not a drawn station, or an old station still on its legacy platforms (they keep
        /// today's way in, X18; a converted one, #1396, is judged by its parts).
        /// </summary>
        public static string NotOpen(EntityManager em, Entity stop)
        {
            Entity station = StationOfStop(em, stop);
            if (station == Entity.Null || StationWalks.StopKeyOf(em, station) == null) return null;
            Judgement opening = StationPartPlacer.Opening(em, station);
            return opening.IsRefused ? opening.Reason : null;
        }

        /// <summary>
        /// Lays every platform's screen doors for its lowest-numbered line (P2, Tiago 22 Dec 2026), on the parts
        /// (<see cref="StationPartPlacer.SetScreenDoorLayout"/>): the layout the lines' check judges the others by. A platform
        /// no line calls at keeps what it had. Run when the lines are built again.
        /// </summary>
        public static void LayScreenDoors(EntityManager em)
        {
            if (!StationQueries.Any(em)) return;
            var uses = new Uses(em, Entity.Null);
            foreach (Entity platform in StationQueries.Platforms(em))
            {
                if (uses.Count(platform) == 0 || !StationPartPlacer.HasScreenDoors(em, platform)) continue;
                DoorLayout first = uses.FirstDoors(platform, int.MaxValue);
                if (first.IsSet) StationPartPlacer.SetScreenDoorLayout(em, platform, first, replace: true);
            }
        }

        /// <summary>The reason a call's choice gives, naming the stop; null when it has a platform that takes it.</summary>
        static string Said(in Choice c, int call)
        {
            if (c.Platform != Entity.Null && c.Why == null) return null;
            return AtStop(call, c.Why?.Judgement.Reason ?? LineCalls.TrainTooLong);
        }

        static string AtStop(int call, string why) =>
            // TRANSLATORS: A text in the line tool. {0} is the number of a stop on the line (from 1); {1} why its station is not open, or why no platform there takes the line's trains.
            Translations.T("Stop {0}: {1}", call + 1, Translations.T(why));

        /// <summary>
        /// Why a line of <paramref name="type"/> cannot call at the drawn platforms of <paramref name="stop"/> as its stop number
        /// <paramref name="call"/> (from 0, where it ends), whichever way it comes; null when it can, or the stop has none. The
        /// line tool asks before a click (#1764); <see cref="Refusal"/> asks the whole line.
        /// </summary>
        public static string CallRefusal(EntityManager em, Entity stop, TransitVehicleType type, int call, Uses uses = null)
        {
            if (type == null || !AtPlatforms(em, stop)) return null;
            if (NotOpen(em, stop) is string shut) return AtStop(call, shut);
            return Said(Choose(em, stop, NeedsOf(new[] { type }, call == 0), null, Entity.Null, Entity.Null, uses ?? new Uses(em, Entity.Null), int.MaxValue), call);
        }

        /// <summary>The longest train a line can take, and which call and platform set it (#1346; the lines panel shows it).</summary>
        public static LineTrainLimit Limit(EntityManager em, Entity line)
        {
            if (line == Entity.Null || !em.Exists(line) || !em.HasBuffer<BusLineStop>(line)) return LineTrainLimit.Unlimited;
            var stops = new List<Entity>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(line, true)) stops.Add(s.Stop);
            List<TransitVehicleType> types = TypesOf(em, line);
            if (types.Count == 0 || TrainRoutes.KindOf(types[0].Mode) == null) return LineTrainLimit.Unlimited;
            Refusal(em, stops, types, (LineShape)em.GetComponentData<BusLine>(line).Shape, line, out LineTrainLimit limit);
            if (limit.IsLimited) return limit;

            // No drawn platforms at all: the old stations' platforms (RailStations.Fits).
            var legacy = new List<(float, long)>();
            foreach (Entity s in stops)
            {
                TransportFacilityType station = em.HasComponent<TransportFacility>(s) ? TransportCatalog.Type(em.GetComponentData<TransportFacility>(s).Type.ToString()) : null;
                legacy.Add((station != null && station.PlatformMetres > 0f ? station.PlatformMetres : float.PositiveInfinity, 0));
            }

            return LineCalls.TrainLimit(legacy);
        }

        /// <summary>The platform entity a limit names (by its persistent id), or null.</summary>
        public static Entity PlatformOf(EntityManager em, in LineTrainLimit limit)
        {
            if (limit.Platform == 0) return Entity.Null;
            foreach (Entity p in StationQueries.Platforms(em))
            {
                if ((long)PersistentIds.Of(em, p) == limit.Platform) return p;
            }

            return Entity.Null;
        }

        /// <summary>
        /// The calls of a line lined up with <paramref name="stops"/> (its <see cref="LineCall"/>s for the same stops, in
        /// order; a stop called twice takes the next call there), empty ones for the rest; all empty for no line yet.
        /// </summary>
        public static List<LineCall> Calls(EntityManager em, Entity line, IReadOnlyList<Entity> stops)
        {
            var had = new List<LineCall>();
            if (line != Entity.Null && em.Exists(line) && em.HasBuffer<LineCall>(line))
            {
                foreach (LineCall c in em.GetBuffer<LineCall>(line, true)) had.Add(c);
            }

            var calls = new List<LineCall>(stops.Count);
            var used = new bool[had.Count];
            foreach (Entity stop in stops)
            {
                LineCall call = new LineCall { Stop = stop };
                for (int k = 0; k < had.Count; k++)
                {
                    if (used[k] || had[k].Stop != stop) continue;
                    used[k] = true;
                    call = had[k];
                    break;
                }

                calls.Add(call);
            }

            return calls;
        }

        /// <summary>
        /// Brings a line's <see cref="LineCall"/>s up to date with its stops and platforms (when the lines are built): one per
        /// stop, the platforms of stops still on it kept while they take the line (a pinned one always, while it stands at
        /// that stop), the others chosen again (A1). A line at no drawn platform has none. True when anything changed.
        /// </summary>
        public static bool Refresh(EntityManager em, Entity line)
        {
            if (line == Entity.Null || !em.Exists(line) || !em.HasBuffer<BusLineStop>(line)) return false;
            var stops = new List<Entity>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(line, true)) stops.Add(s.Stop);
            bool any = StationQueries.Any(em);
            bool atPlatforms = false;
            if (any)
            {
                foreach (Entity s in stops) atPlatforms |= AtPlatforms(em, s);
            }

            if (!atPlatforms)
            {
                if (!em.HasBuffer<LineCall>(line)) return false;
                em.RemoveComponent<LineCall>(line);
                return true;
            }

            BusLine data = em.GetComponentData<BusLine>(line);
            List<TransitVehicleType> types = TypesOf(em, line);
            if (types.Count == 0 || LineCalls.KindOf(types[0].Mode) == null) return false;
            var shape = (LineShape)data.Shape;
            var uses = new Uses(em, line);
            var way = new LineWay(em, line, stops);
            List<LineCall> calls = Calls(em, line, stops);
            for (int i = 0; i < stops.Count; i++)
            {
                LineCall call = calls[i];
                List<Entity> platforms = PlatformsAt(em, stops[i]);
                Entity Own(Entity p) => p != Entity.Null && platforms.Contains(p) ? p : Entity.Null;
                call.Platform = Own(call.Platform);
                call.PlatformBack = Own(call.PlatformBack);
                if (call.Platform == Entity.Null) call.Flags &= ~LineCallFlags.Pinned;
                if (call.PlatformBack == Entity.Null) call.Flags &= ~LineCallFlags.PinnedBack;
                if (platforms.Count == 0)
                {
                    calls[i] = new LineCall { Stop = stops[i] };
                    continue;
                }

                bool terminus = !way.Through && LineCalls.IsTerminus(i, stops.Count, shape);
                CallNeeds needs = NeedsOf(types, terminus);
                if (!call.Pinned) call.Platform = Choose(em, stops[i], needs, way.At(i, false), call.Platform, Entity.Null, uses, data.Number).Platform;
                if (shape != LineShape.TwoWay || terminus)
                {
                    call.PlatformBack = Entity.Null;
                    call.Flags &= ~LineCallFlags.PinnedBack;
                }
                else if (!call.PinnedBack)
                {
                    Entity back = Choose(em, stops[i], needs, way.At(i, true), call.PlatformBack, Entity.Null, uses, data.Number).Platform;
                    call.PlatformBack = back == call.Platform ? Entity.Null : back;
                }

                calls[i] = call;
            }

            DynamicBuffer<LineCall> buffer = em.HasBuffer<LineCall>(line) ? em.GetBuffer<LineCall>(line) : em.AddBuffer<LineCall>(line);
            bool changed = buffer.Length != calls.Count;
            for (int i = 0; !changed && i < calls.Count; i++)
            {
                LineCall a = buffer[i], b = calls[i];
                changed = a.Stop != b.Stop || a.Platform != b.Platform || a.PlatformBack != b.PlatformBack || a.Flags != b.Flags;
            }

            if (!changed) return false;
            buffer.Clear();
            foreach (LineCall c in calls) buffer.Add(c);
            return true;
        }

        /// <summary>
        /// Pins the platform a line calls at at its call <paramref name="call"/> (from 0), the way there or the way back
        /// (A1); a null platform takes the pin away, and the call keeps its platform while that still takes the line. Null when done, else why not (English,
        /// marked for translation): the platform is not at that stop, or it refuses the line (the reason it gives).
        /// </summary>
        public static string Pin(EntityManager em, Entity line, int call, Entity platform, bool back = false)
        {
            if (line == Entity.Null || !em.Exists(line) || !em.HasBuffer<BusLineStop>(line)) return Translations.Mark("There is no such line.");
            if (PinRefusal(em, line, call, platform, back) is string refused) return refused;
            var stops = new List<Entity>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(line, true)) stops.Add(s.Stop);
            List<LineCall> calls = Calls(em, line, stops);
            LineCall pinned = calls[call];
            if (back)
            {
                // Unpinned, the call keeps the platform it has while it takes the line (A1); only the pin goes.
                if (platform != Entity.Null) pinned.PlatformBack = platform;
                pinned.Flags = platform != Entity.Null ? pinned.Flags | LineCallFlags.PinnedBack : pinned.Flags & ~LineCallFlags.PinnedBack;
            }
            else
            {
                if (platform != Entity.Null) pinned.Platform = platform;
                pinned.Flags = platform != Entity.Null ? pinned.Flags | LineCallFlags.Pinned : pinned.Flags & ~LineCallFlags.Pinned;
            }

            calls[call] = pinned;
            DynamicBuffer<LineCall> buffer = em.HasBuffer<LineCall>(line) ? em.GetBuffer<LineCall>(line) : em.AddBuffer<LineCall>(line);
            buffer.Clear();
            foreach (LineCall c in calls) buffer.Add(c);
            Refresh(em, line);
            TransportEditor.Bump(em);
            return null;
        }

        /// <summary>Why <see cref="Pin"/> would refuse (English, marked for translation), or null: the station's card greys the platform with it before the click (#1511).</summary>
        public static string PinRefusal(EntityManager em, Entity line, int call, Entity platform, bool back = false)
        {
            if (line == Entity.Null || !em.Exists(line) || !em.HasBuffer<BusLineStop>(line)) return Translations.Mark("There is no such line.");
            var stops = new List<Entity>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(line, true)) stops.Add(s.Stop);
            if (call < 0 || call >= stops.Count) return Translations.Mark("The line has no such stop.");
            BusLine data = em.GetComponentData<BusLine>(line);
            var shape = (LineShape)data.Shape;
            var way = new LineWay(em, line, stops);
            bool terminus = !way.Through && LineCalls.IsTerminus(call, stops.Count, shape);
            if (back && (shape != LineShape.TwoWay || terminus)) return Translations.Mark("The line calls there only one way.");
            if (platform == Entity.Null) return null;
            if (!PlatformsAt(em, stops[call]).Contains(platform)) return Translations.Mark("That platform is not at this stop.");
            CallNeeds needs = NeedsOf(TypesOf(em, line), terminus);
            var uses = new Uses(em, line);
            float2? travel = way.At(call, back);
            Choice c = Choose(em, stops[call], needs, travel, Entity.Null, platform, uses, data.Number);
            if (c.Why is CallVerdict why) return why.Judgement.Reason;

            // On a track against the line's way only where the game has none better itself (#1764).
            bool Against(Entity p) => Describe(em, p, needs, travel, uses, data.Number).AgainstWay;
            if (!Against(platform)) return null;
            Entity own = Choose(em, stops[call], needs, travel, Entity.Null, Entity.Null, uses, data.Number).Platform;
            return own != Entity.Null && !Against(own) ? LineCalls.OffRoute : null;
        }

        // ---- where trains stand ----------------------------------------------------------------------------

        /// <summary>A platform as the buses get it (#1392): its middle on the track trains stand on, its length, height and screen doors.</summary>
        public static PlatformStop StopOf(EntityManager em, Entity platform, PlatformRules rules = null)
        {
            rules ??= PlatformRules.Current;
            Platform p = em.GetComponentData<Platform>(platform);
            PlatformExtent extent = StationQueries.Extent(em, platform);
            var stop = new PlatformStop { Track = extent.Middle, Length = p.Length };
            PlatformTrack track = StationQueries.Track(em, p.Segment);
            if (track != null && LineCalls.TrackBeside(track.Section, p.Side, out float offset, out _))
            {
                float t = track.Arc.TAt((p.From + p.To) * 0.5f);
                stop.Track = PlatformGeometry.Beside(track.Curve, t, offset);
            }

            // An old station's platform keeps today's boarding (X18); a drawn one its height (A5, #1393).
            PlatformKindRules k = rules.Kind(p.Kind);
            stop.HeightMm = p.Legacy ? (int?)null : p.HeightMm > 0 ? p.HeightMm : k.DefaultHeight();
            bool screenDoors = false;
            foreach (Entity part in StationQueries.PartsOf(em, p.Station))
            {
                StationPart s = em.GetComponentData<StationPart>(part);
                if ((s.Kind == StationPartKind.ScreenDoorsHalf || s.Kind == StationPartKind.ScreenDoorsFull) && OnPlatform(em, part, s, platform)) screenDoors = true;
            }

            stop.ScreenDoorSeconds = screenDoors ? k.PsdDwellSeconds : 0f;
            // Waiting room (#1399, A14): a drawn platform's area less its danger zone, and its station's concourses. An old
            // station's legacy platform has no limit (0).
            stop.Key = (long)PersistentIds.Of(em, platform);
            if (!p.Legacy)
            {
                float speed = track?.SpeedKmh ?? 0f;
                stop.WaitingM2 = PlatformCrowding.WaitingArea(p.Length, p.Width, p.EndWidth, rules.DangerZoneAt(speed));
                stop.Accesses = StationWalks.AccessesOf(em, platform);   // #1534: the crowd gathers round its stairs and entrances
                if (p.Station != Entity.Null && em.Exists(p.Station))
                {
                    foreach (Entity part in StationQueries.PartsOf(em, p.Station))
                    {
                        StationPart s = em.GetComponentData<StationPart>(part);
                        if (s.Kind == StationPartKind.Concourse || s.Kind == StationPartKind.ConcourseOverTracks || s.Kind == StationPartKind.UnitConcourseHall)
                        {
                            stop.ConcourseM2 += math.max(0f, s.Length) * math.max(0f, s.Width);
                        }
                    }
                }
            }

            // Its number in the station's walk graph (#1391: StationWalks.Build numbers them in PlatformsOf's order).
            if (p.Station != Entity.Null && em.Exists(p.Station))
            {
                int index = StationQueries.PlatformsOf(em, p.Station).IndexOf(platform);
                if (index >= 0) stop.Index = index;
            }

            return stop;
        }

        /// <summary>
        /// Gives a line's input the platform of each of its calls (#1392): the stops' keys from <paramref name="keyOf"/>, the
        /// platforms from <paramref name="calls"/> (the line's own, or chosen for a check), the way back's where it differs.
        /// </summary>
        public static void AddPlatformStops(EntityManager em, BusLineInput input, IReadOnlyList<Entity> stops, IReadOnlyList<LineCall> calls, System.Func<int, long> keyOf)
        {
            if (calls == null) return;
            for (int i = 0; i < stops.Count && i < calls.Count; i++)
            {
                LineCall c = calls[i];
                if (c.Platform == Entity.Null || !em.Exists(c.Platform) || !em.HasComponent<Platform>(c.Platform)) continue;
                PlatformStop? back = c.PlatformBack != Entity.Null && em.Exists(c.PlatformBack) && em.HasComponent<Platform>(c.PlatformBack) ? StopOf(em, c.PlatformBack) : (PlatformStop?)null;
                input.Platforms[keyOf(i)] = (StopOf(em, c.Platform), back);
            }
        }

        /// <summary>
        /// The platforms a line of <paramref name="types"/> would call at at <paramref name="stops"/>, chosen as for a new line
        /// (for the line tool's reach check): one per stop, empty where it has no drawn platforms or none takes the line.
        /// </summary>
        public static List<LineCall> ChosenFor(EntityManager em, IReadOnlyList<Entity> stops, IReadOnlyList<TransitVehicleType> types, LineShape shape, Entity line, (float2 near, float2 far)? ends = null)
        {
            List<LineCall> calls = Calls(em, line, stops);
            if (!StationQueries.Any(em) || types == null || types.Count == 0 || LineCalls.KindOf(types[0].Mode) == null) return calls;
            int number = line != Entity.Null && em.Exists(line) && em.HasComponent<BusLine>(line) ? em.GetComponentData<BusLine>(line).Number : int.MaxValue;
            var uses = new Uses(em, line);
            var way = new LineWay(em, line, stops, ends);
            for (int i = 0; i < stops.Count; i++)
            {
                if (!AtPlatforms(em, stops[i])) continue;
                bool terminus = !way.Through && LineCalls.IsTerminus(i, stops.Count, shape);
                CallNeeds needs = NeedsOf(types, terminus);
                LineCall c = calls[i];
                c.Platform = Choose(em, stops[i], needs, way.At(i, false), c.Platform, c.Pinned ? c.Platform : Entity.Null, uses, number).Platform;
                c.PlatformBack = shape == LineShape.TwoWay && !terminus
                    ? Choose(em, stops[i], needs, way.At(i, true), c.PlatformBack, c.PinnedBack ? c.PlatformBack : Entity.Null, uses, number).Platform
                    : Entity.Null;
                calls[i] = c;
            }

            return calls;
        }

        // ---- the line's speed (A8) ---------------------------------------------------------------------------

        /// <summary>
        /// Why raising a train line's top speed to <paramref name="kmh"/> is refused (A8: the width is checked again when a
        /// line's speed is raised): a platform beside the track its trains stand on at a call would be too narrow for trains
        /// passing at that speed (no faster than the track's own limit). Null when allowed, or for a line at no drawn platform.
        /// </summary>
        public static string SpeedRefusal(EntityManager em, Entity line, float kmh)
        {
            if (line == Entity.Null || !em.Exists(line) || !em.HasBuffer<LineCall>(line) || !StationQueries.Any(em)) return null;
            var segments = new HashSet<Entity>();
            foreach (LineCall c in em.GetBuffer<LineCall>(line, true))
            {
                foreach (Entity p in new[] { c.Platform, c.PlatformBack })
                {
                    if (p != Entity.Null && em.Exists(p) && em.HasComponent<Platform>(p)) segments.Add(em.GetComponentData<Platform>(p).Segment);
                }
            }

            foreach (Entity segment in segments)
            {
                PlatformTrack track = StationQueries.Track(em, segment);
                float passing = track != null && track.SpeedKmh > 0f ? math.min(kmh, track.SpeedKmh) : kmh;
                if (PlatformGuard.SpeedRefusal(em, segment, passing) is string why) return why;
            }

            return null;
        }

        // ---- removing a platform lines use -------------------------------------------------------------------

        /// <summary>The numbers of the lines one of whose calls names <paramref name="platform"/>, chosen or pinned, either way.</summary>
        public static List<int> LinesAt(EntityManager em, Entity platform)
        {
            var numbers = new List<int>();
            if (platform == Entity.Null) return numbers;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<BusLine>(), ComponentType.ReadOnly<LineCall>());
            using NativeArray<Entity> lines = q.ToEntityArray(Allocator.Temp);
            foreach (Entity line in lines)
            {
                foreach (LineCall c in em.GetBuffer<LineCall>(line, true))
                {
                    if (c.Platform != platform && c.PlatformBack != platform) continue;
                    int number = em.GetComponentData<BusLine>(line).Number;
                    if (!numbers.Contains(number)) numbers.Add(number);
                    break;
                }
            }

            numbers.Sort();
            return numbers;
        }

        /// <summary>
        /// Why the player may not remove <paramref name="platform"/> (Tiago, 22 Dec 2026): lines stop there. Null when
        /// none do. The remove command, the station tool's remove preview and the undo of a draw ask this; a platform
        /// taken by force (<see cref="PlatformGuard.NoticeForcedRemoval"/>) goes anyway, and its lines pick again.
        /// </summary>
        public static string RemovalRefusal(EntityManager em, Entity platform)
        {
            List<int> lines = LinesAt(em, platform);
            // #1397: an island goes whole, so the lines at its other face count too.
            foreach (int n in LinesAt(em, IslandFaces.Other(em, platform)))
            {
                if (!lines.Contains(n)) lines.Add(n);
            }

            lines.Sort();
            return LineCalls.RemovalRefusal(lines) ?? MonorailStations.RemovalRefusal(em, platform);   // #1400: monorail lines too
        }

        /// <summary>
        /// Whether trains coming through an island's face going <paramref name="travel"/> run on the track their kind keeps
        /// to there (#1397, #1729), so a line on a two-way pair picks the face beside the track it keeps to. False for a
        /// side platform and for a call whose way is not known.
        /// </summary>
        static bool OnRunningSide(EntityManager em, in Platform p, PlatformTrack track, float2? travel)
        {
            if (!p.IsIsland || track == null || !(travel is float2 way)) return false;
            float t = track.Arc.TAt((p.From + p.To) * 0.5f);
            float2 along = math.normalizesafe(track.Curve.Direction(t).xz);
            float d = math.dot(along, math.normalizesafe(way));
            if (math.abs(d) < 0.2f) return false;
            OpenSquare.Core.Setup.TrafficSides sides = SegmentSides.Of(em, p.Segment); // the track's own (#1729)
            OpenSquare.Core.Setup.TrafficSide keeps = p.Kind == PlatformKind.Tram ? sides.Tram : RailRules.SideOf(RailSections.RailOf(track.Section)?.Kind ?? RailKind.Heavy, sides);
            return LineCalls.OnRunningSide(p.Side, d > 0f, keeps == OpenSquare.Core.Setup.TrafficSide.Right);
        }
    }
}
