using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// Old stations as drawn platforms (#1396, plan P10; A4, E5, X18): every pre-modelled rail station (the 160, 240 and
    /// 400 m stations, the underground ones) gets a <see cref="Station"/> standing for its transport facility
    /// (<see cref="Station.Facility"/>) and <b>legacy platforms</b> worked out from today's geometry
    /// (<see cref="LegacyPlatforms"/>): the same 20 m sections the building lays beside the track that runs past its front,
    /// joined into one platform for each unbroken stretch, or the underground box's two sides. They are marked
    /// <see cref="PlatformFlags.Legacy"/> and <see cref="PlatformFlags.Exempt"/>, keep today's step-free result, and the
    /// track under them stays free to change, as it always was (<see cref="PlatformGuard"/> leaves legacy platforms out).
    /// An underground station's stair heads become street-entrance parts of the station. Lines, stopping and walking then
    /// have one code path. Nothing about the building changes: it stays pre-modelled until the player converts it
    /// (<see cref="LegacyConversions"/>, free, once a preset stands for its type). Saved by the station sections as any
    /// platform; the game works them out for a facility that has none (an old save, a station placed or imported later,
    /// track laid after it) by <see cref="LegacyStationSystem"/>.
    /// </summary>
    public static class LegacyStations
    {
        /// <summary>How far from the middle of a section a track may be found: wide enough for a platform beside the widest railway (as the building draws it).</summary>
        const float Reach = 30f;

        /// <summary>Whether a facility type is an old station whose platforms are worked out here: a rail station with a platform.</summary>
        public static bool IsOldStation(TransportFacilityType type) =>
            type != null && type.Kind == TransportFacilityKind.RailStation && type.PlatformMetres > 0f;

        /// <summary>The station standing for each old station's facility, by facility (the lower number where two do).</summary>
        public static Dictionary<Entity, Entity> StationsByFacility(EntityManager em)
        {
            var map = new Dictionary<Entity, Entity>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Station>());
            if (q.IsEmptyIgnoreFilter) return map;
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            using NativeArray<Station> data = q.ToComponentDataArray<Station>(Allocator.Temp);
            var numbers = new Dictionary<Entity, int>();
            for (int i = 0; i < all.Length; i++)
            {
                Entity f = data[i].Facility;
                if (f == Entity.Null) continue;
                if (numbers.TryGetValue(f, out int n) && n <= data[i].Number) continue;
                numbers[f] = data[i].Number;
                map[f] = all[i];
            }

            return map;
        }

        /// <summary>
        /// Gives every old station without a station its legacy platforms; returns how many stations it made. Stations a
        /// facility has already are left as they are, so lines keep the platforms they were given.
        /// </summary>
        public static int AdoptAll(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<TransportFacility>());
            if (q.IsEmptyIgnoreFilter) return 0;
            using NativeArray<Entity> facilities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<TransportFacility> data = q.ToComponentDataArray<TransportFacility>(Allocator.Temp);
            Dictionary<Entity, Entity> have = null;
            int made = 0;
            for (int i = 0; i < facilities.Length; i++)
            {
                if (!IsOldStation(TransportCatalog.Type(data[i].Type.ToString()))) continue;
                have ??= StationsByFacility(em);
                if (have.ContainsKey(facilities[i])) continue;
                if (Make(em, facilities[i], 0f) != Entity.Null) made++;
            }

            return made;
        }

        /// <summary>
        /// Makes the station and legacy platforms of one old station (and its entrances); Entity.Null when it has no
        /// platform to give (no track beside it yet) or already has a station. With <paramref name="importedTrainMetres"/>
        /// above 0 the station is an imported one (E4): its platforms are that long, the line's train length (or the
        /// type's platform where that is shorter).
        /// </summary>
        public static Entity Adopt(EntityManager em, Entity facility, float importedTrainMetres = 0f)
        {
            if (facility == Entity.Null || !em.Exists(facility) || StationsByFacility(em).ContainsKey(facility)) return Entity.Null;
            return Make(em, facility, importedTrainMetres);
        }

        static Entity Make(EntityManager em, Entity facility, float importedTrainMetres)
        {
            if (facility == Entity.Null || !em.Exists(facility) || !em.HasComponent<TransportFacility>(facility)) return Entity.Null;
            TransportFacility f = em.GetComponentData<TransportFacility>(facility);
            TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
            if (!IsOldStation(type)) return Entity.Null;

            var platforms = new List<(Entity segment, LegacyRun run)>();
            if (type.IsUndergroundStation) UndergroundPlatforms(em, f, type, platforms);
            else SurfacePlatforms(em, f, type, platforms);
            if (platforms.Count == 0) return Entity.Null;

            float metres = importedTrainMetres > 0f ? LegacyPlatforms.ImportedMetres(importedTrainMetres, type.PlatformMetres) : 0f;
            Entity station = StationEditor.CreateStation(em, null, facility);
            foreach ((Entity segment, LegacyRun run0) in platforms)
            {
                LegacyRun run = metres > 0f ? LegacyPlatforms.Trimmed(run0, metres) : run0;
                CrossSection section = SegmentCrossSection.Read(em, segment);
                var options = new PlatformOptions
                {
                    Exempt = true,
                    Legacy = true,
                    HeightMm = type.IsUndergroundStation ? LegacyPlatforms.UndergroundHeightMm : 0,
                };
                StationEditor.CreatePlatform(em, segment, run.From, run.To, run.Side, TransportFacilityType.PlatformWidth,
                    section != null ? PlatformTrack.KindOf(section) : PlatformKind.Heavy, options, 0, station, merge: false);
            }

            if (type.IsUndergroundStation) MapEntrances(em, facility, station);
            return station;
        }

        /// <summary>A removed old station takes its legacy platforms, entrances and station with it (a station merged with drawn platforms keeps those, and no longer stands for the facility).</summary>
        public static void FacilityRemoved(EntityManager em, Entity facility)
        {
            if (facility == Entity.Null || !StationQueries.Any(em)) return;
            foreach (Entity station in StationQueries.Stations(em))
            {
                if (em.GetComponentData<Station>(station).Facility != facility) continue;
                foreach (Entity p in StationQueries.PlatformsOf(em, station))
                {
                    if (em.GetComponentData<Platform>(p).Legacy) StationEditor.RemovePlatform(em, p);
                }

                if (!em.Exists(station)) continue;
                foreach (Entity part in StationQueries.PartsOf(em, station))
                {
                    if (em.GetComponentData<StationPart>(part).Platform == Entity.Null && em.GetComponentData<StationPart>(part).Kind == StationPartKind.StreetEntranceStairs)
                    {
                        StationEditor.RemovePart(em, part);
                    }
                }

                Station s = em.GetComponentData<Station>(station);
                s.Facility = Entity.Null;
                em.SetComponentData(station, s);
                StationEditor.RemoveStationIfEmpty(em, station);
            }
        }

        // ---- converting to a preset ----------------------------------------------------------------------

        /// <summary>Whether a station is an old one converted to a preset's parts: it still stands for its facility, and none of its platforms is a legacy one.</summary>
        public static bool IsConverted(EntityManager em, Entity station)
        {
            if (station == Entity.Null || !em.Exists(station) || !em.HasComponent<Station>(station)) return false;
            if (em.GetComponentData<Station>(station).Facility == Entity.Null) return false;
            List<Entity> platforms = StationQueries.PlatformsOf(em, station);
            if (platforms.Count == 0) return false;
            foreach (Entity p in platforms)
            {
                if (em.GetComponentData<Platform>(p).Legacy) return false;
            }

            return true;
        }

        /// <summary>The old facilities whose station was converted: their pre-modelled building is not drawn, staffed or priced any more (counted once, by the parts).</summary>
        public static HashSet<Entity> ConvertedFacilities(EntityManager em)
        {
            var set = new HashSet<Entity>();
            foreach (Entity s in StationQueries.Stations(em))
            {
                if (IsConverted(em, s)) set.Add(em.GetComponentData<Station>(s).Facility);
            }

            return set;
        }

        /// <summary>Whether the card offers "convert to preset" for this old station: a preset rebuilds its type (#1381) and it is not converted yet.</summary>
        public static bool CanConvert(EntityManager em, Entity facility)
        {
            if (facility == Entity.Null || !em.Exists(facility) || !em.HasComponent<TransportFacility>(facility)) return false;
            string type = em.GetComponentData<TransportFacility>(facility).Type.ToString();
            return IsOldStation(TransportCatalog.Type(type)) && Core.Blueprints.BlueprintCatalog.Current != null && StationPresets.ForFacilityType(type) != null && !ConvertedFacilities(em).Contains(facility);
        }

        /// <summary>
        /// "Convert to preset" (A4, X3): free; the old station's legacy platforms go and the preset the type is rebuilt as
        /// (<see cref="StationPresets.Convert"/>) stands in their place, its value the sum of its parts. The facility stays as
        /// what lines stop at (the new station stands for it) but its building is no longer drawn or staffed, nor its
        /// underground box or stair heads kept; lines pick their platforms again. Returns the new station, or null with the reason.
        /// </summary>
        public static Entity Convert(EntityManager em, Entity facility, out string reason)
        {
            if (!CanConvert(em, facility))
            {
                reason = StationPresets.NoPresetFor;
                return Entity.Null;
            }

            Entity station = StationPresets.Convert(em, facility, out reason, out _);
            if (station == Entity.Null) return Entity.Null;
            TransportFacility f = em.GetComponentData<TransportFacility>(facility);
            f.CostCents = 0; // its value is the parts' now (X3)
            em.SetComponentData(facility, f);
            if (em.HasComponent<UndergroundStation>(facility)) em.RemoveComponent<UndergroundStation>(facility);
            if (em.HasBuffer<StationEntrance>(facility)) em.RemoveComponent<StationEntrance>(facility);
            foreach ((Entity line, BusLine _) in TransportEditor.Lines(em)) LinePlatforms.Refresh(em, line);
            TransportEditor.Bump(em);
            return station;
        }

        // ---- surface stations ----------------------------------------------------------------------------

        static void SurfacePlatforms(EntityManager em, in TransportFacility f, TransportFacilityType type, List<(Entity segment, LegacyRun run)> into)
        {
            int count = StationPlatforms.Sections(type.PlatformMetres);
            var sections = new List<LegacySection>();
            var ids = new Dictionary<long, Entity>();
            var lengths = new Dictionary<long, float>();
            for (int i = 0; i < count; i++)
            {
                (double mx, double mz) = LegacyPlatforms.SectionMiddle(f.Position.x, f.Position.z, f.Yaw, type.Depth, i, count);
                var middle = new float3((float)mx, 0f, (float)mz);
                if (!Section(em, middle, f.Position, Entity.Null, out Entity track, out float along, out int side, out float3 at, out float2 normal, out float offset)) continue;
                Note(em, track, sections, ids, lengths, along, side);
                // Its twin across the line, where the same track serves it (as the building draws it).
                float3 across = at - new float3(normal.x, 0f, normal.y) * offset;
                if (Section(em, across, across, track, out Entity other, out float along2, out int side2, out _, out _, out _) && other == track)
                {
                    Note(em, track, sections, ids, lengths, along2, side2);
                }
            }

            foreach (LegacyRun run in LegacyPlatforms.Runs(sections, id => lengths[id])) into.Add((ids[run.Track], run));
        }

        static void Note(EntityManager em, Entity track, List<LegacySection> sections, Dictionary<long, Entity> ids, Dictionary<long, float> lengths, float along, int side)
        {
            long id = ((long)track.Index << 32) | (uint)track.Version;
            if (!ids.ContainsKey(id))
            {
                ids[id] = track;
                lengths[id] = new ArcLength(em.GetComponentData<RoadSegment>(track).Curve).Length;
            }

            sections.Add(new LegacySection(id, along, side));
        }

        /// <summary>
        /// One platform section whose middle would be at <paramref name="middle"/>, beside the nearest railway (only
        /// <paramref name="only"/> when given), on its side towards <paramref name="towards"/>: the track, metres along it,
        /// the side, and where the section stands (the track's point, the unit normal towards the platform, the offset).
        /// The test the building's own drawing makes (<see cref="StationPlatforms.Serves"/>).
        /// </summary>
        static bool Section(EntityManager em, float3 middle, float3 towards, Entity only, out Entity track, out float along, out int side, out float3 at, out float2 normal, out float offset)
        {
            along = 0f;
            side = 1;
            at = default;
            normal = default;
            offset = 0f;
            track = RoadNetworkEditor.FindSegment(em, new float3(middle.x, 0f, middle.z), Reach, out float t, TrackNetwork.Rail);
            if (track == Entity.Null || (only != Entity.Null && track != only)) return false;
            Bezier3 curve = em.GetComponentData<RoadSegment>(track).Curve;
            at = curve.Position(t);
            float3 direction = curve.Derivative(t);
            CrossSection section = SegmentCrossSection.Read(em, track);
            float edge = RailSections.PlatformEdge(section);
            float2 flat = math.normalizesafe(direction.xz), off = middle.xz - at.xz;
            double acrossD = math.abs(flat.x * off.y - flat.y * off.x), alongD = math.dot(off, flat);
            if (!StationPlatforms.Serves(acrossD, alongD, edge)) return false;
            float2 right = math.normalizesafe(curve.Right(t).xz);
            float towardsRight = math.dot(towards.xz - at.xz, right);
            side = towardsRight >= 0f ? 1 : -1;
            normal = right * side;
            offset = (float)StationPlatforms.Offset(edge);
            along = new ArcLength(curve).DistanceAt(t);
            return true;
        }

        // ---- underground stations -------------------------------------------------------------------------

        static void UndergroundPlatforms(EntityManager em, in TransportFacility f, TransportFacilityType type, List<(Entity segment, LegacyRun run)> into)
        {
            Entity track = UndergroundStationEditor.NearestTunnelTrack(em, f.Position, out float t);
            if (track == Entity.Null) return;
            var arc = new ArcLength(em.GetComponentData<RoadSegment>(track).Curve);
            foreach (LegacyRun run in LegacyPlatforms.UndergroundRuns(0, arc.DistanceAt(t), arc.Length, type.PlatformMetres)) into.Add((track, run));
        }

        /// <summary>Old stair heads become street-entrance parts of the station (A4), linked to all its platforms.</summary>
        static void MapEntrances(EntityManager em, Entity facility, Entity station)
        {
            if (!em.HasBuffer<StationEntrance>(facility)) return;
            var platforms = StationQueries.PlatformsOf(em, station);
            float rail = em.HasComponent<UndergroundStation>(facility) ? em.GetComponentData<UndergroundStation>(facility).RailLevel : 0f;
            (sbyte level, float length, float width) = LegacyPlatforms.EntranceShape();
            foreach (StationEntrance e in em.GetBuffer<StationEntrance>(facility, true))
            {
                StationEditor.AddPart(em, new StationPart
                {
                    Kind = StationPartKind.StreetEntranceStairs,
                    Station = station,
                    Position = e.Position,
                    Yaw = e.Yaw,
                    Level = level,
                    Length = length,
                    Width = width,
                    Rise = math.max(0f, e.Position.y - rail),
                }, platforms);
            }
        }
    }

    /// <summary>
    /// Works out the legacy platforms of old stations that have none (#1396): once a game is loaded or started, when track is
    /// laid or a station is placed, imported or removed. A station's platforms are not worked out again once made, so lines
    /// keep their platforms; they go with their track (<see cref="StationEditor.SegmentGone"/>), and are made again if the
    /// track returns.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    public sealed partial class LegacyStationSystem : SystemBase
    {
        ulong m_Seen = ulong.MaxValue;
        uint m_SeenMonorails = uint.MaxValue;
        EntityQuery m_MonorailsWithoutCalls;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            m_MonorailsWithoutCalls = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<MonorailLine>() },
                None = new[] { ComponentType.ReadOnly<LineCall>() },
            });
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            // #1400: an old save's monorail stations get their legacy platforms, and every monorail line its calls.
            uint monorails = MonorailEditor.Version(em);
            if (monorails != m_SeenMonorails || !m_MonorailsWithoutCalls.IsEmptyIgnoreFilter)
            {
                m_SeenMonorails = monorails;
                MonorailStations.AdoptAll(em);
            }

            ulong now = ((ulong)RoadNetworkEditor.GetVersion(em) << 32) | TransportEditor.Version(em);
            if (now == m_Seen) return;
            m_Seen = now;
            LegacyStations.AdoptAll(em);
        }
    }
}
