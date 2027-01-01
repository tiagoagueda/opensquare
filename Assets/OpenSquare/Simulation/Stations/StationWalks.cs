using System.Collections.Generic;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// Walking inside drawn stations (#1391, plan P5): the Unity-free <see cref="StationWalk"/> of a station from its
    /// platforms and parts, the walk graphs the journey planner reaches drawn stations through (by stop key: the
    /// station's persistent id), and the accessibility mark on each station's card (<see cref="Station.Access"/>).
    /// Reads only, but for the mark; nothing here is saved beyond the mark (the graph is built again from the parts).
    /// </summary>
    public static class StationWalks
    {
        /// <summary>
        /// A station's walk graph; <paramref name="platforms"/> gets its platforms in the graph's order (the order of
        /// <see cref="StationQueries.PlatformsOf"/>). A station is staffed while its staffing state is
        /// <see cref="StationStaffState.Staffed"/> (#1377: <see cref="StationStaffSystem"/> writes it; unstaffed, closed and
        /// not yet worked out are not); the train's crew may still assist (<see cref="StationStaffing.AssistAvailable"/>).
        /// </summary>
        public static StationWalk Build(EntityManager em, Entity station, List<Entity> platforms = null, PlatformRules rules = null)
        {
            rules ??= PlatformRules.Current;
            List<Entity> own = StationQueries.PlatformsOf(em, station);
            platforms?.Clear();
            platforms?.AddRange(own);
            List<Entity> parts = StationQueries.PartsOf(em, station);
            var platformIndex = new Dictionary<Entity, int>();
            var partIndex = new Dictionary<Entity, int>();
            for (int i = 0; i < own.Count; i++) platformIndex[own[i]] = i;
            for (int i = 0; i < parts.Count; i++) partIndex[parts[i]] = i;

            var walkPlatforms = new List<WalkPlatform>(own.Count);
            foreach (Entity e in own)
            {
                Platform p = em.GetComponentData<Platform>(e);
                PlatformExtent x = StationQueries.Extent(em, e);
                float3 middle = (x.EdgeStart + x.EdgeEnd) * 0.5f;
                float radius = float.PositiveInfinity;
                if (!p.Legacy)
                {
                    float r = StationQueries.Plan(em, e, rules).MinRadius;
                    if (r > 0f && !float.IsNaN(r)) radius = r;
                }

                walkPlatforms.Add(new WalkPlatform
                {
                    X = middle.x, Z = middle.z, Kind = p.Kind, HeightMm = p.HeightMm, Legacy = p.Legacy, MinRadius = radius,
                });
            }

            var walkParts = new List<WalkPart>(parts.Count);
            foreach (Entity e in parts)
            {
                StationPart part = em.GetComponentData<StationPart>(e);
                (List<int> linkedPlatforms, List<int> linkedParts) = LinksOf(em, e, part, own, platformIndex, partIndex);
                int on = -1;
                bool standing = part.Platform != Entity.Null && platformIndex.TryGetValue(part.Platform, out on);
                int raised = standing ? on : linkedPlatforms.Count > 0 ? linkedPlatforms[0] : -1;
                if (part.Kind == StationPartKind.MiniHigh && raised >= 0)
                {
                    WalkPlatform marked = walkPlatforms[raised];
                    marked.MiniHigh = true;
                    walkPlatforms[raised] = marked;
                }

                walkParts.Add(new WalkPart
                {
                    Kind = part.Kind, X = part.Position.x, Z = part.Position.z, Level = part.Level, Length = part.Length, Rise = part.Rise,
                    Platforms = linkedPlatforms.ToArray(), Parts = linkedParts.ToArray(),
                });
            }

            // Staff on duty put out the ramp (X9): staffed only, not unstaffed or closed (#1377, StationStaffState).
            var staffing = (StationStaffState)em.GetComponentData<Station>(station).Staffing;
            StationWalk walk = StationWalk.Build(walkPlatforms, walkParts, rules, staffing == StationStaffState.Staffed);
            // Ticket gates take a moment on the way in, unless they stand open (#1520, D5).
            if (walkParts.Exists(p => p.Kind == StationPartKind.TicketGate) && StationStaffing.GatesChecked(staffing)) walk.GateSeconds = rules.Fares.GateSeconds;
            return walk;
        }

        /// <summary>The platforms and parts of its station a part opens onto, by their place in <paramref name="platformIndex"/> and <paramref name="partIndex"/>.</summary>
        static (List<int> platforms, List<int> parts) LinksOf(EntityManager em, Entity e, in StationPart part, List<Entity> own,
            Dictionary<Entity, int> platformIndex, Dictionary<Entity, int> partIndex)
        {
            var linkedPlatforms = new List<int>();
            var linkedParts = new List<int>();
            // Standing on a platform opens onto it only for a way off it, as the station's routes to the street (#1390,
            // StationPartPlacer.WalksFrom); anything else reaches a platform by its links.
            if (part.Platform != Entity.Null && platformIndex.TryGetValue(part.Platform, out int on) && StationPartPlacer.WalksFrom(part.Kind)) linkedPlatforms.Add(on);
            foreach (Entity target in StationEditor.LinksOf(em, e))
            {
                if (platformIndex.TryGetValue(target, out int p))
                {
                    // A station building opens straight onto a platform on the ground only (#1605), as in the routes to the street.
                    if (!linkedPlatforms.Contains(p) && StationPartChecks.OpensOnto(part.Kind, StationPartPlacer.LevelOf(em, target))) linkedPlatforms.Add(p);
                }
                else if (partIndex.TryGetValue(target, out int q) && !linkedParts.Contains(q))
                {
                    linkedParts.Add(q);
                }
            }

            // #1397: an island's two faces are one floor, so a part that reaches one face reaches the other.
            for (int i = linkedPlatforms.Count - 1; i >= 0; i--)
            {
                Entity otherFace = IslandFaces.Other(em, own[linkedPlatforms[i]]);
                if (otherFace != Entity.Null && platformIndex.TryGetValue(otherFace, out int f) && !linkedPlatforms.Contains(f)) linkedPlatforms.Add(f);
            }

            return (linkedPlatforms, linkedParts);
        }

        /// <summary>
        /// Where people come onto a platform (#1534): the stairs, lifts, crossings and entrances that reach it
        /// (<see cref="StationWalk.AccessPoints"/>), as shares of its length from its start, for the crowd round them
        /// (<see cref="PlatformCrowding.AtAccesses"/>). Empty when nothing reaches it.
        /// </summary>
        public static List<float> AccessesOf(EntityManager em, Entity platform)
        {
            var shares = new List<float>();
            Platform p = em.GetComponentData<Platform>(platform);
            if (p.Station == Entity.Null || !em.Exists(p.Station) || p.Length <= 0f || !StationQueries.CurveOf(em, p.Segment, p.Side, out Core.Roads.Bezier3 curve, out _)) return shares;
            List<Entity> own = StationQueries.PlatformsOf(em, p.Station), parts = StationQueries.PartsOf(em, p.Station);
            var platformIndex = new Dictionary<Entity, int>();
            var partIndex = new Dictionary<Entity, int>();
            for (int i = 0; i < own.Count; i++) platformIndex[own[i]] = i;
            for (int i = 0; i < parts.Count; i++) partIndex[parts[i]] = i;
            var walkParts = new List<WalkPart>(parts.Count);
            foreach (Entity e in parts)
            {
                StationPart part = em.GetComponentData<StationPart>(e);
                (List<int> linkedPlatforms, List<int> linkedParts) = LinksOf(em, e, part, own, platformIndex, partIndex);
                walkParts.Add(new WalkPart { Kind = part.Kind, X = part.Position.x, Z = part.Position.z, Platforms = linkedPlatforms.ToArray(), Parts = linkedParts.ToArray() });
            }

            var arc = new Core.Roads.ArcLength(curve);
            foreach ((float x, float z) in StationWalk.AccessPoints(walkParts, platformIndex[platform]))
            {
                shares.Add(math.saturate((arc.DistanceAt(curve.ClosestT(new float3(x, 0f, z))) - p.From) / p.Length));
            }

            return shares;
        }

        /// <summary>
        /// The walk graphs of drawn stations, by stop key (the station's persistent id), for <c>TransitGraph.SetStationWalk</c>.
        /// An old station not converted (legacy platforms, a facility of its own) is left out: it keeps today's way in
        /// (X18: the facility's stair heads, <c>BusService.StopAccess</c>), so trips there do not move. A converted one
        /// (#1396) walks through its preset's parts, under its facility's key, which its lines stop at.
        /// </summary>
        public static void AddTo(EntityManager em, IDictionary<long, StationWalk> into, PlatformRules rules = null)
        {
            foreach (Entity station in StationQueries.Stations(em))
            {
                if (StopKeyOf(em, station) is long key) into[key] = Build(em, station, null, rules);
            }
        }

        /// <summary>
        /// The stop key lines know a station by when it is walked through its parts: a drawn station's own persistent id,
        /// a converted old station's facility's (#1396); null for an old station still on its legacy platforms.
        /// </summary>
        public static long? StopKeyOf(EntityManager em, Entity station)
        {
            Entity facility = em.GetComponentData<Station>(station).Facility;
            if (facility == Entity.Null) return (long)PersistentIds.Of(em, station);
            if (!em.Exists(facility) || !LegacyStations.IsConverted(em, station)) return null;
            return (long)PersistentIds.Of(em, facility);
        }

        /// <summary>
        /// Works out every station's accessibility mark (#1391): the step-free ways from the street to each platform and
        /// the boarding there of the vehicles of the lines calling (<paramref name="vehiclesAt"/>, by platform; the lines
        /// lane's <c>LineCall</c> knows them; a platform not there counts its way only). An old station keeps today's
        /// answer: its platforms are reached as today, and boarding is the vehicles' own step-free flag (X18).
        /// </summary>
        public static void RefreshMarks(EntityManager em, IReadOnlyDictionary<Entity, List<BoardingVehicle>> vehiclesAt = null, PlatformRules rules = null)
        {
            rules ??= PlatformRules.Current;
            var platforms = new List<Entity>();
            foreach (Entity station in StationQueries.Stations(em))
            {
                StationWalk walk = Build(em, station, platforms, rules);
                var boarding = new BoardingAccess?[platforms.Count];
                for (int p = 0; p < platforms.Count; p++)
                {
                    if (vehiclesAt == null || !vehiclesAt.TryGetValue(platforms[p], out List<BoardingVehicle> vehicles) || vehicles == null || vehicles.Count == 0) continue;
                    BoardingAccess worst = BoardingAccess.Level;
                    foreach (BoardingVehicle v in vehicles) worst = StepFreeBoarding.Worst(worst, StepFreeBoarding.At(walk.Platforms[p], v, walk.Staffed, rules));
                    boarding[p] = worst;
                }

                StationAccess mark = StepFreeBoarding.Mark(walk, boarding);
                Station s = em.GetComponentData<Station>(station);
                if (s.Access == mark) continue;
                s.Access = mark;
                em.SetComponentData(station, s);
            }
        }
    }
}
