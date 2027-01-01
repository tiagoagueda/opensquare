using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>Sorting yards (#1364): terminals found by a track of their own, without a loading place, store or gate.</summary>
    public static partial class FreightQueries
    {
        /// <summary>The track each sorting yard is found by, and its number; one whose track is gone is left out until it is followed (<see cref="FreightEditor.FollowYards"/>).</summary>
        static List<(long segment, int terminal)> YardStarts(EntityManager em)
        {
            var starts = new List<(long, int)>();
            foreach (Entity e in All<FreightTerminal>(em))
            {
                FreightTerminal t = em.GetComponentData<FreightTerminal>(e);
                if (t.Yard != 0 && YardTracks.IsSorting(RoleOf(em, t.YardTrack))) starts.Add(((long)PersistentIds.Of(em, t.YardTrack), t.Number));
            }

            return starts;
        }

        /// <summary>The tracks of each terminal, by its number: from its places (<paramref name="beside"/>) and, of a yard, from its own track.</summary>
        static Dictionary<int, List<long>> OwnTracks(EntityManager em, YardTracks tracks, List<(long segment, int terminal)> beside, HashSet<int> sidings)
        {
            List<(long segment, int terminal)> yards = YardStarts(em);
            if (yards.Count == 0) return tracks.TracksOf(beside, sidings);
            var starts = new List<(long, int)>(beside);
            starts.AddRange(yards);
            Dictionary<int, List<long>> own = tracks.TracksOf(starts, sidings);
            tracks.GiveYards(own, yards);
            return own;
        }

        /// <summary>The same for tracks read just now, before anything else is known of the terminals.</summary>
        internal static Dictionary<int, List<long>> OwnTracks(EntityManager em, YardTracks tracks)
        {
            var beside = new List<(long segment, int terminal)>();
            var sidings = new HashSet<int>();
            foreach (Entity e in All<LoadingPlace>(em))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (p.Host != LoadingHost.Track || p.Segment == Entity.Null || p.Terminal == Entity.Null || !em.Exists(p.Terminal) || !em.HasComponent<FreightTerminal>(p.Terminal)) continue;
                FreightTerminal t = em.GetComponentData<FreightTerminal>(p.Terminal);
                beside.Add(((long)PersistentIds.Of(em, p.Segment), t.Number));
                if (t.FirmBuilding != 0) sidings.Add(t.Number);
            }

            return OwnTracks(em, tracks, beside, sidings);
        }

        /// <summary>The terminals a place beside a track joins: those with a part near it (<see cref="JoinsAll"/>), else the sorting yard the track is laid in.</summary>
        internal static List<Entity> JoinsBeside(EntityManager em, List<Rect2> ground, Entity segment)
        {
            List<Entity> near = JoinsAll(em, ground, FreightPartChecks.JoinReach, parcelsToo: false);
            if (near.Count > 0 || segment == Entity.Null) return near;
            List<(long segment, int terminal)> yards = YardStarts(em);
            if (yards.Count == 0) return near;
            long id = (long)PersistentIds.Of(em, segment);
            // It becomes a loading track with the place.
            foreach (List<long> group in TracksFrom(em, new[] { segment }, new Dictionary<Entity, FreightTrackRole> { { segment, FreightTrackRole.Loading } }).Groups())
            {
                if (group.BinarySearch(id) < 0) continue;
                int number = 0;
                foreach ((long track, int terminal) in yards)
                {
                    if ((number == 0 || terminal < number) && group.BinarySearch(track) >= 0) number = terminal;
                }

                if (number != 0) near.Add(TerminalByNumber(em, number));
                break;
            }

            return near;
        }

        /// <summary>A terminal's lorry gate, on the ground; of a sorting yard the middle of the track it is found by.</summary>
        public static float3 GateOf(EntityManager em, Entity terminal)
        {
            FreightTerminal t = em.GetComponentData<FreightTerminal>(terminal);
            return new float3(t.GateX, MapSession.GroundHeight(t.GateX, t.GateZ), t.GateZ);
        }

        // Which sorting yard each track is of, for the pointer: worked out again after an edit.
        static readonly Dictionary<Entity, Entity> s_YardOf = new Dictionary<Entity, Entity>();
        static (ulong world, int version, uint roads) s_YardsFrom;

        /// <summary>The sorting yard whose track is under a point, or null: nothing else of it can be clicked.</summary>
        public static Entity YardUnder(EntityManager em, float3 point, float reach)
        {
            Entity segment = RoadNetworkEditor.FindSegment(em, point, reach, out _);
            if (RoleOf(em, segment) == FreightTrackRole.None) return Entity.Null;
            var from = (em.World.SequenceNumber, Version, RoadNetworkEditor.GetVersion(em));
            if (!from.Equals(s_YardsFrom))
            {
                s_YardsFrom = from;
                s_YardOf.Clear();
                foreach ((Entity terminal, TerminalModel model) in ModelsOf(em))
                {
                    if (!model.IsYard) continue;
                    foreach (TerminalTrack t in model.Tracks) s_YardOf[ById<RoadSegment>(em, t.Segment)] = terminal;
                }
            }

            return s_YardOf.TryGetValue(segment, out Entity yard) && em.Exists(yard) ? yard : Entity.Null;
        }

        /// <summary>The terminal goods and trains know by a key (<see cref="TerminalModel.Key"/>); Null for none.</summary>
        public static Entity TerminalByKey(EntityManager em, long key)
        {
            foreach ((Entity terminal, TerminalModel model) in ModelsOf(em))
            {
                if (model.Key == key) return terminal;
            }

            return Entity.Null;
        }

        /// <summary>The piece of track with a persistent id; Null when it is gone.</summary>
        public static Entity TrackById(EntityManager em, long segment) => ById<RoadSegment>(em, segment);

        /// <summary>Where the trains of a sorting yard stop, for its lines: the middle of the longest track they stand on (<see cref="TerminalStands.YardTracks"/>); false without one.</summary>
        internal static bool TryYardStop(EntityManager em, IReadOnlyList<StandTrack> tracks, out float2 at)
        {
            at = default;
            StandTrack longest = null;
            foreach (StandTrack t in tracks)
            {
                if (t.Place && (longest == null || t.Metres > longest.Metres)) longest = t;
            }

            Entity segment = longest == null ? Entity.Null : ById<RoadSegment>(em, longest.Pieces[longest.Pieces.Count / 2].Segment);
            if (segment == Entity.Null) return false;
            at = em.GetComponentData<RoadSegment>(segment).Curve.Position(0.5f).xz;
            return true;
        }

        /// <summary>The ends of a yard's longest track that wagons are sorted on, for its noise; its length, or 0.</summary>
        static float AlongYard(EntityManager em, TerminalModel model, out float2 a, out float2 b)
        {
            a = b = default;
            float longest = 0f;
            long track = 0;
            foreach (TerminalTrack t in model.Tracks)
            {
                if (!YardTracks.IsSorting(t.Role) || t.Length <= longest) continue;
                longest = t.Length;
                track = t.Segment;
            }

            Entity segment = track != 0 ? ById<RoadSegment>(em, track) : Entity.Null;
            if (segment == Entity.Null) return 0f;
            Bezier3 curve = em.GetComponentData<RoadSegment>(segment).Curve;
            a = curve.A.xz;
            b = curve.D.xz;
            return math.distance(a, b);
        }
    }
}
