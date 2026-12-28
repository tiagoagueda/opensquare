using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>Where trains stand on a terminal's tracks (#1760, <see cref="TerminalStands"/>): beside their places, in line with a lorry ramp, and whether that shuts a running line.</summary>
    public static partial class FreightQueries
    {
        /// <summary>What a terminal has beside one segment of track, metres along it.</summary>
        struct TrackPlaces
        {
            public float From, To;
            public bool Any;
            public float RampFrom, RampTo;
            public bool Ramp;
            public uint Classes;

            /// <summary>Puts where trains are worked into the track.</summary>
            public void Put(EntityManager em, Entity segment, ref TerminalTrack track)
            {
                track.Classes = Classes;
                PlatformTrack drawn = StationQueries.Track(em, segment);
                if (drawn == null || (!Any && !Ramp)) return;
                float2 At(float along)
                {
                    float2 at = drawn.Curve.Position(drawn.Arc.TAt(math.clamp(along, 0f, drawn.Length))).xz;
                    return new float2(FreightSpans.Round(at.x), FreightSpans.Round(at.y));
                }

                if (Ramp)
                {
                    // It stands at the end where nothing goes on, on the rails: trains have the track up to its foot.
                    bool atStart = RampFrom < drawn.Length - RampTo;
                    track.RampMetres = atStart ? RampTo : drawn.Length - RampFrom;
                    float2 foot = At(atStart ? RampTo : RampFrom);
                    (track.FootX, track.FootZ) = (foot.x, foot.y);
                }

                if (!Any) return;
                float2 spot = At((From + To) * 0.5f);
                track.HasSpot = true;
                (track.SpotX, track.SpotZ) = (spot.x, spot.y);
            }
        }

        /// <summary>The places beside each segment that work trains, by the segment and the terminal's number.</summary>
        static Dictionary<(long, int), TrackPlaces> PlacesByTrack(EntityManager em)
        {
            FreightPlaceRules rules = FreightPlaceRules.Current;
            var found = new Dictionary<(long, int), TrackPlaces>();
            foreach (Entity e in All<LoadingPlace>(em))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                bool ramp = p.Kind == LoadingPlaceKind.RollingRoadRamp;
                if (p.Host != LoadingHost.Track || p.Segment == Entity.Null || (!ramp && !LoadingPlaceKinds.WorksTrains(p.Kind))) continue;
                if (p.Terminal == Entity.Null || !em.Exists(p.Terminal) || !em.HasComponent<FreightTerminal>(p.Terminal)) continue;
                var key = ((long)PersistentIds.Of(em, p.Segment), em.GetComponentData<FreightTerminal>(p.Terminal).Number);
                found.TryGetValue(key, out TrackPlaces t);
                if (ramp)
                {
                    (t.RampFrom, t.RampTo, t.Ramp) = (p.From, p.To, true);
                }
                else
                {
                    t.From = t.Any ? math.min(t.From, p.From) : p.From;
                    t.To = t.Any ? math.max(t.To, p.To) : p.To;
                    t.Any = true;
                    PlaceRule rule = rules.Of(p.Kind);
                    for (int s = 1; rule != null && s < StockClasses.Count; s++)
                    {
                        if (rule.Works((StockClass)s, p.Product)) t.Classes |= 1u << s;
                    }
                }

                found[key] = t;
            }

            return found;
        }

        /// <summary>The ends of the tracks that rolling roads' ramps stand on, where lorries drive on and no buffer stop is.</summary>
        public static void RampEnds(EntityManager em, List<float2> into)
        {
            foreach (Entity e in All<LoadingPlace>(em))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                PlatformTrack track = p.Kind == LoadingPlaceKind.RollingRoadRamp && p.Segment != Entity.Null ? StationQueries.Track(em, p.Segment) : null;
                if (track != null) into.Add(track.Curve.Position(p.From < track.Length - p.To ? 0f : 1f).xz);
            }
        }

        /// <summary>The nodes other trains go to: the railway's ends at the map's edge and drawn platforms (terminal 0), and the tracks with places of each terminal.</summary>
        static List<(int terminal, long node)> BusyNodes(EntityManager em, YardTracks tracks, List<(long segment, int terminal)> beside, List<long> ends)
        {
            var nodes = new List<(int, long)>();
            foreach (long end in ends) nodes.Add((0, end));
            foreach (Entity e in StationQueries.Platforms(em)) Add(0, (long)PersistentIds.Of(em, em.GetComponentData<Platform>(e).Segment));
            foreach ((long segment, int terminal) in beside) Add(terminal, segment);
            return nodes;

            void Add(int terminal, long segment)
            {
                if (!tracks.TryArc(segment, out YardArc arc)) return;
                nodes.Add((terminal, arc.Start));
                nodes.Add((terminal, arc.End));
            }
        }

        static HashSet<long> BusyFor(List<(int terminal, long node)> busy, int terminal)
        {
            var nodes = new HashSet<long>();
            foreach ((int of, long node) in busy)
            {
                if (of != terminal || of == 0) nodes.Add(node);
            }

            return nodes;
        }

        /// <summary>
        /// Whether trains worked at a new place beside a segment would keep the others of a running line waiting: the track is
        /// the only way between two places trains go to (<see cref="YardTracks.CutsLine"/>). For the tool's warning.
        /// </summary>
        static bool KeepsLineWaiting(EntityManager em, Entity segment, LoadingPlaceKind kind, Entity terminal)
        {
            if (!LoadingPlaceKinds.WorksTrains(kind) && kind != LoadingPlaceKind.RollingRoadRamp) return false;
            YardTracks tracks = TracksFrom(em, new[] { segment }, new Dictionary<Entity, FreightTrackRole> { { segment, FreightTrackRole.Loading } });
            var beside = new List<(long segment, int terminal)>();
            foreach (Entity e in All<LoadingPlace>(em))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (p.Host == LoadingHost.Track && p.Segment != Entity.Null) beside.Add(((long)PersistentIds.Of(em, p.Segment), NumberOf(p.Terminal)));
            }

            var ends = new List<long>();
            foreach ((long id, float _, float _) in Transport.TransportEditor.MapEdgeEnds(em, Core.Roads.Lanes.TrackNetwork.Rail)) ends.Add(id);
            return tracks.CutsLine((long)PersistentIds.Of(em, segment), BusyFor(BusyNodes(em, tracks, beside, ends), NumberOf(terminal)));

            int NumberOf(Entity t) => t != Entity.Null && em.Exists(t) && em.HasComponent<FreightTerminal>(t) ? em.GetComponentData<FreightTerminal>(t).Number : 0;
        }
    }
}
