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
        /// <see cref="StationQueries.PlatformsOf"/>). A station is staffed while its staffing state is set (the staff lane,
        /// #1377; 0 until then).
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
                var linkedPlatforms = new List<int>();
                var linkedParts = new List<int>();
                if (part.Platform != Entity.Null && platformIndex.TryGetValue(part.Platform, out int on)) linkedPlatforms.Add(on);
                foreach (Entity target in StationEditor.LinksOf(em, e))
                {
                    if (platformIndex.TryGetValue(target, out int p) && !linkedPlatforms.Contains(p)) linkedPlatforms.Add(p);
                    else if (partIndex.TryGetValue(target, out int q) && !linkedParts.Contains(q)) linkedParts.Add(q);
                }

                if (part.Kind == StationPartKind.MiniHigh && linkedPlatforms.Count > 0)
                {
                    WalkPlatform marked = walkPlatforms[linkedPlatforms[0]];
                    marked.MiniHigh = true;
                    walkPlatforms[linkedPlatforms[0]] = marked;
                }

                walkParts.Add(new WalkPart
                {
                    Kind = part.Kind, X = part.Position.x, Z = part.Position.z, Level = part.Level, Length = part.Length, Rise = part.Rise,
                    Platforms = linkedPlatforms.ToArray(), Parts = linkedParts.ToArray(),
                });
            }

            bool staffed = em.GetComponentData<Station>(station).Staffing != 0;
            return StationWalk.Build(walkPlatforms, walkParts, rules, staffed);
        }

        /// <summary>
        /// The walk graphs of drawn stations, by stop key (the station's persistent id), for <c>TransitGraph.SetStationWalk</c>.
        /// An old station's (legacy, a facility of its own) is left out: it keeps today's way in (X18).
        /// </summary>
        public static void AddTo(EntityManager em, IDictionary<long, StationWalk> into, PlatformRules rules = null)
        {
            foreach (Entity station in StationQueries.Stations(em))
            {
                if (em.GetComponentData<Station>(station).Facility != Entity.Null) continue;
                into[(long)PersistentIds.Of(em, station)] = Build(em, station, null, rules);
            }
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
