using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// A monorail station's stretch of beam (#1400): what its platforms stand beside (their <see cref="Platform.Segment"/>),
    /// as a track segment is for a railway's. One for each station a line has of its own (a station shared with the line
    /// a branch starts or ends on is that line's, #1145). Its curve is worked out from the line's beam as built
    /// (<see cref="MonorailPlatforms.Stretch(MonorailType, IReadOnlyList{MonorailSupport}, int)"/>) and kept, as the beam
    /// is. Saved by <c>transport.monorails</c> (version 5).
    /// </summary>
    public struct MonorailStationBeam : IComponentData
    {
        /// <summary>The line whose beam it is on, and the station's place among that line's stations (0 the first).</summary>
        public Entity Line;
        public int Index;

        /// <summary>The station's point on the beam (the middle line between the two beams, at the running surface).</summary>
        public float3 At;

        /// <summary>The stretch, from half the station before its point to half after, in the line's direction.</summary>
        public Bezier3 Curve;

        /// <summary>From the curve to either side's platform edge, m (<see cref="MonorailPlatforms.EdgeOffset"/>), and the trains' top speed, km/h.</summary>
        public float EdgeOffset;
        public float SpeedKmh;

        /// <summary>The platforms the station was built with (its model draws them): beside the beam the line's trains take going out (+1, right) and coming back.</summary>
        public Entity Right, Left;
    }

    /// <summary>
    /// Monorail stations as platforms (#1400, plan I4). A monorail line's stations were points of its beam; now each is a
    /// <see cref="Station"/> with a <see cref="Platform"/> beside each beam (<see cref="PlatformKind.Monorail"/>), standing
    /// beside a <see cref="MonorailStationBeam"/>. A new line's are made when it is built and pass the monorail kind's
    /// platform rules (the layout keeps to them: A16's radius, the platform grade, <see cref="MonorailLayout.Plan(MonorailType, IReadOnlyList{MonorailWaypoint}, System.Func{float, float, float})"/>);
    /// an old save's lines get theirs at load as <b>legacy, exempt</b> platforms, as #1396 did for old rail stations
    /// (<see cref="AdoptAll"/>), so they keep running as they were. A line's calls are a <see cref="LineCall"/> buffer on
    /// the <see cref="MonorailLine"/>, one a station: the station, the platform its trains stand at going out and coming
    /// back. A platform a line calls at cannot be removed while it runs; the platforms a station was built with are drawn
    /// by its model and keep their shape. They go with their line.
    /// </summary>
    public static class MonorailStations
    {
        /// <summary>How close a station's point must be to a stretch's to be that station, m (a branch finds its host's station).</summary>
        const float Match = 1f;

        /// <summary>Whether an entity is a monorail station's stretch of beam.</summary>
        public static bool IsBeam(EntityManager em, Entity e) => e != Entity.Null && em.Exists(e) && em.HasComponent<MonorailStationBeam>(e);

        /// <summary>The track a platform beside a stretch is checked against (<see cref="StationQueries.Track"/>), or null.</summary>
        public static PlatformTrack Track(EntityManager em, Entity beam)
        {
            if (!IsBeam(em, beam)) return null;
            MonorailStationBeam b = em.GetComponentData<MonorailStationBeam>(beam);
            return new PlatformTrack
            {
                Curve = b.Curve,
                Beam = true,
                BeamKind = PlatformKind.Monorail,
                BeamEdgeOffset = b.EdgeOffset,
                BeamSpeedKmh = b.SpeedKmh,
            };
        }

        /// <summary>Every stretch, in persistent-id order.</summary>
        public static List<Entity> Beams(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<MonorailStationBeam>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            var order = new List<(ulong id, Entity e)>(all.Length);
            foreach (Entity e in all) order.Add((PersistentIds.Of(em, e), e));
            order.Sort((a, b) => a.id.CompareTo(b.id));
            return order.ConvertAll(o => o.e);
        }

        /// <summary>A line's own stretches, in order along it.</summary>
        public static List<Entity> BeamsOf(EntityManager em, Entity line)
        {
            var list = new List<(int index, Entity e)>();
            foreach (Entity e in Beams(em))
            {
                MonorailStationBeam b = em.GetComponentData<MonorailStationBeam>(e);
                if (b.Line == line) list.Add((b.Index, e));
            }

            list.Sort((a, b) => a.index.CompareTo(b.index));
            return list.ConvertAll(x => x.e);
        }

        /// <summary>The stretch of the station whose point is at <paramref name="xz"/> (any line's), or null.</summary>
        public static Entity BeamAt(EntityManager em, float2 xz)
        {
            Entity best = Entity.Null;
            float bestDistance = Match;
            foreach (Entity e in Beams(em))
            {
                float d = math.distance(em.GetComponentData<MonorailStationBeam>(e).At.xz, xz);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = e;
                }
            }

            return best;
        }

        /// <summary>The stretch whose curve passes nearest <paramref name="point"/> on the map within <paramref name="radius"/> (the station tool's pick), or null.</summary>
        public static Entity FindBeam(EntityManager em, float3 point, float radius)
        {
            Entity best = Entity.Null;
            float bestDistance = radius;
            foreach (Entity e in Beams(em))
            {
                float d = em.GetComponentData<MonorailStationBeam>(e).Curve.DistanceXZ(point);
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = e;
                }
            }

            return best;
        }

        /// <summary>Whether a platform is one a monorail station was built with (drawn by its model; it keeps its shape).</summary>
        public static bool IsBuiltWithStation(EntityManager em, Entity platform)
        {
            if (platform == Entity.Null || !em.Exists(platform) || !em.HasComponent<Platform>(platform)) return false;
            Entity segment = em.GetComponentData<Platform>(platform).Segment;
            if (!IsBeam(em, segment)) return false;
            MonorailStationBeam b = em.GetComponentData<MonorailStationBeam>(segment);
            return b.Right == platform || b.Left == platform;
        }

        // ---- making and removing -------------------------------------------------------------------------------

        /// <summary>
        /// Gives a line's own stations without a stretch theirs, each a station with its platforms (the line's when
        /// <paramref name="legacy"/> is false: built now, under the rules; an old save's when true: legacy and exempt,
        /// #1396), then its calls. Returns how many stations it made.
        /// </summary>
        public static int Make(EntityManager em, Entity line, bool legacy)
        {
            if (line == Entity.Null || !em.Exists(line) || !em.HasComponent<MonorailLine>(line)) return 0;
            MonorailLine l = em.GetComponentData<MonorailLine>(line);
            MonorailType type = MonorailCatalog.Type(l.TypeId);
            if (type == null)
            {
                if (!em.HasBuffer<LineCall>(line)) em.AddBuffer<LineCall>(line);   // no calls to give: asked once
                return 0;
            }

            List<MonorailSupport> supports = MonorailEditor.Supports(em, line);
            List<int> stations = MonorailPlatforms.StationIndices(supports);
            int made = 0;
            foreach (int k in MonorailPlatforms.OwnStations(stations.Count, l.Shared > 0, l.EndShared > 0))
            {
                int i = stations[k];
                var at = new float3(supports[i].X, supports[i].Y, supports[i].Z);
                if (BeamAt(em, at.xz) != Entity.Null) continue;
                MonorailStretch stretch = MonorailPlatforms.Stretch(type, supports, i);
                Entity beam = em.CreateEntity();
                em.AddComponentData(beam, new MonorailStationBeam
                {
                    Line = line,
                    Index = k,
                    At = at,
                    Curve = stretch.Curve,
                    EdgeOffset = MonorailPlatforms.EdgeOffset(type),
                    SpeedKmh = type.TopSpeedMs * 3.6f,
                });
                PersistentIds.Assign(em, beam);

                Entity station = StationEditor.CreateStation(em);
                var options = new PlatformOptions { Exempt = legacy, Legacy = legacy };
                Entity right = Entity.Null, left = Entity.Null;
                foreach (MonorailPlatformPlan p in MonorailPlatforms.Platforms(type, stretch))
                {
                    Entity platform = StationEditor.CreatePlatform(em, beam, p.From, p.To, p.Side, p.Width, PlatformKind.Monorail, options, 0, station, merge: false);
                    if (p.Side > 0) right = platform;
                    else left = platform;
                }

                MonorailStationBeam made1 = em.GetComponentData<MonorailStationBeam>(beam);
                made1.Right = right;
                made1.Left = left;
                em.SetComponentData(beam, made1);
                made++;
            }

            RefreshCalls(em, line);
            return made;
        }

        /// <summary>
        /// Gives every line's stations without a stretch theirs as legacy, exempt platforms (an old save's, #1396), and every
        /// line its calls; once a game is loaded, and when the monorails change. Returns how many stations it made.
        /// </summary>
        public static int AdoptAll(EntityManager em)
        {
            int made = 0;
            List<(Entity entity, MonorailLine line)> lines = MonorailEditor.Lines(em);
            foreach ((Entity e, MonorailLine _) in lines) made += Make(em, e, legacy: true);
            // A branch's calls at its host's station need the host's stretch: all made, call again.
            if (made > 0)
            {
                foreach ((Entity e, MonorailLine _) in lines) RefreshCalls(em, e);
            }

            return made;
        }

        /// <summary>A line taken down: its stations' stretches go, with every platform beside them (and the stations left with none).</summary>
        public static void LineRemoved(EntityManager em, Entity line)
        {
            foreach (Entity beam in BeamsOf(em, line))
            {
                StationEditor.SegmentGone(em, beam);
                em.DestroyEntity(beam);
            }
        }

        // ---- calls ---------------------------------------------------------------------------------------------

        /// <summary>
        /// A line's calls (#1392's <see cref="LineCall"/>, one a station in order): the station, the platform beside the
        /// beam its trains take going out (to the right of the line's way) and the one coming back; a platform the
        /// station was built with gone, another on that side that takes the train.
        /// </summary>
        public static void RefreshCalls(EntityManager em, Entity line)
        {
            if (line == Entity.Null || !em.Exists(line) || !em.HasComponent<MonorailLine>(line)) return;
            MonorailType type = MonorailCatalog.Type(em.GetComponentData<MonorailLine>(line).TypeId);
            List<MonorailSupport> supports = MonorailEditor.Supports(em, line);
            List<int> stations = MonorailPlatforms.StationIndices(supports);
            var calls = new List<LineCall>(stations.Count);
            for (int k = 0; k < stations.Count; k++)
            {
                int i = stations[k];
                Entity beam = BeamAt(em, new float2(supports[i].X, supports[i].Z));
                if (beam == Entity.Null)
                {
                    calls.Add(default);
                    continue;
                }

                MonorailStationBeam b = em.GetComponentData<MonorailStationBeam>(beam);
                // The line's way at the station against the stretch's (a branch may meet its host's station the other way).
                MonorailStretch own = MonorailPlatforms.Stretch(type, supports, i);
                float3 a = own.Curve.Direction(0.5f), c = b.Curve.Direction(0.5f);
                bool same = math.dot(a.xz, c.xz) >= 0f;
                Entity outward = Pick(em, beam, same ? b.Right : b.Left, same ? 1 : -1, type);
                Entity back = Pick(em, beam, same ? b.Left : b.Right, same ? -1 : 1, type);
                Entity station = StationQueries.StationOf(em, outward != Entity.Null ? outward : back);
                calls.Add(new LineCall { Stop = station, Platform = outward, PlatformBack = back });
            }

            DynamicBuffer<LineCall> buffer = em.HasBuffer<LineCall>(line) ? em.GetBuffer<LineCall>(line) : em.AddBuffer<LineCall>(line);
            buffer.Clear();
            foreach (LineCall c in calls) buffer.Add(c);
        }

        // The platform a call stands at on one side: the one the station was built with, else the first there the train fits.
        static Entity Pick(EntityManager em, Entity beam, Entity built, int side, MonorailType type)
        {
            if (built != Entity.Null && em.Exists(built) && em.HasComponent<Platform>(built)) return built;
            float train = type?.TrainLengthM ?? 0f;
            foreach (Entity p in StationQueries.PlatformsOn(em, beam))
            {
                Platform data = em.GetComponentData<Platform>(p);
                if (data.Side == side && data.Length + RailStations.ToleranceMetres >= train) return p;
            }

            return Entity.Null;
        }

        /// <summary>The numbers of the monorail lines one of whose calls names <paramref name="platform"/>.</summary>
        public static List<int> LinesAt(EntityManager em, Entity platform)
        {
            var numbers = new List<int>();
            if (platform == Entity.Null) return numbers;
            foreach ((Entity e, MonorailLine line) in MonorailEditor.Lines(em))
            {
                if (!em.HasBuffer<LineCall>(e)) continue;
                foreach (LineCall c in em.GetBuffer<LineCall>(e, true))
                {
                    if (c.Platform != platform && c.PlatformBack != platform) continue;
                    if (!numbers.Contains(line.Number)) numbers.Add(line.Number);
                    break;
                }
            }

            numbers.Sort();
            return numbers;
        }

        /// <summary>Why a monorail platform may not be removed (a monorail line calls at it), translated, or null.</summary>
        public static string RemovalRefusal(EntityManager em, Entity platform)
        {
            List<int> numbers = LinesAt(em, platform);
            if (numbers.Count == 0) return null;
            // TRANSLATORS: Refusing to remove a monorail station's platform its lines stop at (#1400). {1} is the line numbers, e.g. "3" or "3 and 7"
            return Translations.N(numbers.Count, "Monorail {1} stops here: take the line down first.",
                "Monorails {1} stop here: take the lines down first.", LineCalls.NumberList(numbers));
        }

        /// <summary>Why a platform may not be reshaped: it is one a monorail station was built with (its model draws it). Null otherwise.</summary>
        public static string ReshapeRefusal(EntityManager em, Entity platform) =>
            IsBuiltWithStation(em, platform) ? BuiltWithStation : null;

        public static readonly string BuiltWithStation = Translations.Mark("A monorail station's own platforms keep the shape it was built with.");
    }
}
