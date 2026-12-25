using System.Collections.Generic;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The drawn platforms an area bulldoze takes (#1580). They go with roads and tracks, with no filter of their own
    /// (Tiago, 23 Dec 2026); underground ones with the Underground filter, as their tunnel does. A platform goes when all of
    /// its deck is inside (an island: both faces) and nothing keeps it: no line stops at it, and it is not a landmark's.
    /// The platforms of a station go as one thing, before any road, with the track beside them that is wholly inside, so
    /// one undo brings it all back.
    /// </summary>
    static class AreaBulldozePlatforms
    {
        /// <summary>Adds an item for each station's platforms inside; <paramref name="platforms"/> and <paramref name="tracks"/> get what they take.</summary>
        public static void Add(EntityManager em, in AreaSelection area, AreaBulldoze.Found found, bool asState, HashSet<Entity> platforms, HashSet<Entity> tracks)
        {
            if (!StationQueries.Any(em)) return;
            var groups = new List<Group>();
            foreach (Entity e in StationQueries.Platforms(em))
            {
                Platform p = em.GetComponentData<Platform>(e);
                if (p.Legacy || platforms.Contains(e) || !Inside(em, area, e)) continue;   // an old station's go with it
                // Track, not a monorail station's beam (#1400): that platform goes with its station.
                if (p.Segment == Entity.Null || !em.Exists(p.Segment) || !em.HasComponent<RoadSegment>(p.Segment)) continue;
                Entity other = IslandFaces.Other(em, e);
                if (other != Entity.Null && !Inside(em, area, other)) continue;
                float3 at = PlatformBuilds.DeckMiddle(em, e);
                if (p.Exempt || LinePlatforms.RemovalRefusal(em, e) != null || StationQueries.PlatformAt(em, at, 0f) != e)
                {
                    found.Staying.Add(e);
                    continue;
                }

                Group g = GroupOf(groups, p.Station, KindOf(em, p.Segment));
                Take(em, g, platforms, e, at);
                if (other != Entity.Null) Take(em, g, platforms, other, PlatformBuilds.DeckMiddle(em, other));
            }

            foreach (Group g in groups)
            {
                foreach (Entity e in g.Platforms)
                {
                    Entity track = em.GetComponentData<Platform>(e).Segment;
                    if (tracks.Contains(track) || !ClearPlatformsCommand.CanGoWith(em, track, g.Platforms)) continue;
                    Bezier3 curve = em.GetComponentData<RoadSegment>(track).Curve;
                    if (!AreaBulldoze.AllOf(area, curve) || !AreaBulldoze.PointOn(em, track, curve, out float3 at)) continue;
                    // What this player may not take is left to its own item, which says so.
                    var alone = new BulldozeRoadCommand(at, AreaBulldoze.PickRadius) { AsState = asState };
                    if (AreaBulldoze.StateRefusal(em, alone) != null || !Allowed(em, alone)) continue;
                    tracks.Add(track);
                    g.TrackPoints.Add(at);
                    g.Shapes.Add(curve);
                }

                found.Items.Add(new AreaBulldoze.Item(g.Kind, new ClearPlatformsCommand(g.Points.ToArray(), g.TrackPoints.ToArray()) { AsState = asState },
                    g.Shapes[0], g.HalfWidth, g.Shapes.ToArray(), pieces: g.Platforms.Count + g.TrackPoints.Count));
            }
        }

        sealed class Group
        {
            public Entity Station;
            public DemolitionFilter Kind;
            public float HalfWidth;
            public readonly HashSet<Entity> Platforms = new HashSet<Entity>();
            public readonly List<float3> Points = new List<float3>(), TrackPoints = new List<float3>();
            public readonly List<Bezier3> Shapes = new List<Bezier3>();
        }

        static Group GroupOf(List<Group> groups, Entity station, DemolitionFilter kind)
        {
            foreach (Group g in groups)
            {
                if (g.Station == station && g.Kind == kind && g.Platforms.Count < AreaSelection.MaxItems / 2) return g;
            }

            var made = new Group { Station = station, Kind = kind };
            groups.Add(made);
            return made;
        }

        static void Take(EntityManager em, Group g, HashSet<Entity> platforms, Entity e, float3 at)
        {
            Platform p = em.GetComponentData<Platform>(e);
            platforms.Add(e);
            g.Platforms.Add(e);
            g.Points.Add(at);
            float middle = (p.From + p.To) * 0.5f;
            float3 a = PlatformBuilds.DeckMiddle(em, p.Segment, p.From, p.From, p.Side, p.Width), b = PlatformBuilds.DeckMiddle(em, p.Segment, p.To, p.To, p.Side, p.Width);
            float3 m = PlatformBuilds.DeckMiddle(em, p.Segment, middle, middle, p.Side, p.Width);
            g.Shapes.Add(Bezier3.Line(a, m));
            g.Shapes.Add(Bezier3.Line(m, b));
            g.HalfWidth = math.max(g.HalfWidth, p.Width * 0.5f);
        }

        static bool Allowed(EntityManager em, BulldozeRoadCommand road)
        {
            foreach (string needed in road.PermissionsIn(em))
            {
                if (needed != null && !GovernanceSession.LocalMay(needed)) return false;
            }

            return true;
        }

        static bool Inside(EntityManager em, in AreaSelection area, Entity platform)
        {
            List<float2> outline = StationQueries.Outline(em, platform);
            foreach (float2 p in outline)
            {
                if (!area.Contains(p.x, p.y)) return false;
            }

            return outline.Count >= 3;
        }

        /// <summary>The filter a piece of road or track goes with: underground in a tunnel, else roads and tracks.</summary>
        public static DemolitionFilter KindOf(EntityManager em, Entity segment)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            float ground = MapSession.HasMap ? MapSession.Current.HeightAt(s.Curve.Position(0.5f).xz) : 0f;
            return s.InTunnelAt(0.5f, ground, UndergroundTunnels.TunnelFrom(em, segment)) ? DemolitionFilter.Underground : DemolitionFilter.Roads;
        }
    }
}
