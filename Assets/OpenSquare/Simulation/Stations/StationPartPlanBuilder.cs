using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// Lays out one requested part (#1390) for <see cref="StationPartPlacer.Plan"/>: on its platform (its stretch, its
    /// distance from the edge, its rise to what it links, its place in the world) or between what it links (a footbridge,
    /// an underpass or a people's crossing between platforms; a hall, a building or an entrance by its platforms), then
    /// judges it with <see cref="StationPartChecks"/> and prices it with <see cref="StationPricing.PartCents"/>.
    /// </summary>
    sealed class StationPartPlanBuilder
    {
        readonly EntityManager m_Em;
        readonly PartRequest m_Request;
        readonly PlatformRules m_Rules;
        readonly StationPartCosts m_Costs;
        readonly PriceFactors m_Factors;
        readonly StationPartPlan m_Plan;
        readonly List<(Entity thing, float3 point)> m_Linked = new List<(Entity, float3)>();

        public StationPartPlanBuilder(EntityManager em, in PartRequest request, PlatformRules rules, StationPartCosts costs, PriceFactors factors)
        {
            m_Em = em;
            m_Request = request;
            m_Rules = rules;
            m_Costs = costs;
            m_Factors = factors;
            m_Plan = new StationPartPlan { Request = request };
        }

        PartPlan Checks => m_Plan.Checks;

        public StationPartPlan Build()
        {
            StationPartKind kind = m_Request.Kind;
            if (!StationPartChecks.IsPlaceable(kind))
            {
                Checks.Refuse(PartCheck.Kind, StationPartChecks.NotPlaceable);
                return m_Plan;
            }

            ResolveLinks();
            Entity platform = StationPartChecks.StandsOnPlatform(kind) ? StationQueries.PlatformAt(m_Em, m_Request.Point, StationPartPlacer.PlatformReach) : Entity.Null;
            PartMeasure measure;
            if (platform != Entity.Null)
            {
                measure = OnPlatform(platform);
            }
            else if (StationPartChecks.StandsOnPlatform(kind) && !InHall(kind))
            {
                Checks.Refuse(PartCheck.Platform, StationPartChecks.NeedsPlatform);
                return m_Plan;
            }
            else
            {
                measure = OnItsOwn();
            }

            string key = StationPartKinds.CostKey(kind);
            Checks.Cents = key != null && m_Costs.Has(key) ? StationPricing.PartCents(key, measure, 0, m_Factors, m_Costs) : 0;
            return m_Plan;
        }

        /// <summary>Ticket gates, validators, machines and staff points may stand in a hall instead of on a platform.</summary>
        static bool InHall(StationPartKind kind) =>
            kind == StationPartKind.TicketGate || kind == StationPartKind.Validator || kind == StationPartKind.TicketMachine || kind == StationPartKind.StaffPoint;

        void ResolveLinks()
        {
            foreach (float3 p in m_Request.Links ?? System.Array.Empty<float3>())
            {
                if (!math.all(math.isfinite(p))) continue;
                Entity e = StationPartPlacer.ThingAt(m_Em, p);
                if (e == Entity.Null || m_Linked.Exists(l => l.thing == e)) continue;
                m_Linked.Add((e, p));
                m_Plan.Links.Add(e);
            }
        }

        bool IsPlatform(Entity e) => e != Entity.Null && m_Em.HasComponent<Platform>(e);

        /// <summary>The floor of what a part links (a footbridge's deck, a hall's floor), or NaN for a platform.</summary>
        float FloorOf(Entity e) => m_Em.HasComponent<StationPart>(e) ? m_Em.GetComponentData<StationPart>(e).Position.y : float.NaN;

        static float Ground(float3 p, float fallback) => MapSession.HasMap ? MapSession.GroundHeight(p.x, p.z) : fallback;

        // ---- on a platform ---------------------------------------------------------------------------------------

        PartMeasure OnPlatform(Entity platform)
        {
            StationPartKind kind = m_Request.Kind;
            Platform p = m_Em.GetComponentData<Platform>(platform);
            StationQueries.CurveOf(m_Em, p.Segment, p.Side, out Bezier3 curve, out float beside);   // #1400: track or a monorail beam
            var arc = new ArcLength(curve);
            float along = float.IsNaN(m_Request.Along) ? arc.DistanceAt(curve.ClosestT(m_Request.Point)) : m_Request.Along;
            StationLevel level = StationPartPlacer.LevelOf(m_Em, platform, out float railDepth, out float railLevel);
            float top = railLevel + p.HeightMm / 1000f;
            float rise = RiseFrom(platform, top, level, railDepth);
            (float length, float width) = StationPartChecks.Footprint(kind, rise, m_Rules, m_Costs);

            float from, to;
            if (kind == StationPartKind.Canopy || StationPartChecks.IsScreenDoors(kind))
            {
                from = m_Request.Length > 0f ? along : p.From;
                to = m_Request.Length > 0f ? along + m_Request.Length : p.To;
            }
            else if (StationPartChecks.AtPlatformEnd(kind))
            {
                from = to = along - p.From < p.To - along ? p.From : p.To;
            }
            else
            {
                from = along - length * 0.5f;
                to = along + length * 0.5f;
            }

            PartPlatform pp = StationPartPlacer.PartPlatformOf(m_Em, platform, from, to);
            pp.Level = level;
            if (kind == StationPartKind.Canopy) width = pp.Width;
            if (StationPartChecks.AtPlatformEnd(kind))
            {
                width = pp.Width;
                length = kind == StationPartKind.EndRamp ? StationPartChecks.EndRampLength(p.HeightMm, m_Rules) : 0.3f;
            }

            // #1397: an island has no back, so its columns and parts stand down the middle.
            float fromEdge = !float.IsNaN(m_Request.FromEdge) ? m_Request.FromEdge
                : kind == StationPartKind.Canopy ? (pp.Island ? pp.Width * 0.5f : math.max(0f, pp.Width - StationPartChecks.CanopyColumnsFromBack))
                : StationPartChecks.OnEdge(kind) || StationPartChecks.AtPlatformEnd(kind) ? 0f
                : pp.Island ? math.max(0f, (pp.Width - width) * 0.5f)
                : math.max(0f, pp.Width - width);

            var others = new List<PartSpot>();
            foreach (Entity part in StationPartPlacer.PartsOn(m_Em, platform))
            {
                if (!StationPartKinds.IsEnvelope(m_Em.GetComponentData<StationPart>(part).Kind)) others.Add(StationPartPlacer.SpotOf(m_Em, part));
            }

            // #1546: an island's two faces share its floor, so the parts on the other face stand in the way too.
            foreach (Entity part in StationPartPlacer.PartsOn(m_Em, IslandFaces.Other(m_Em, platform)))
            {
                if (!StationPartKinds.IsEnvelope(m_Em.GetComponentData<StationPart>(part).Kind)) others.Add(AcrossTheIsland(platform, curve, arc, part));
            }

            var spot = new PartSpot { Kind = kind, From = from, To = to, FromEdge = fromEdge, Width = kind == StationPartKind.Canopy ? 0.3f : width, Rise = rise };
            PartPlan checks = StationPartChecks.CheckOnPlatform(pp, spot, others, TrackLevelAccess(platform, level), m_Rules, m_Costs);
            m_Plan.Checks = checks;

            if (StationPartChecks.IsScreenDoors(kind))
            {
                // B5: with screen doors the stricter radius applies to the whole platform.
                var options = StationQueries.OptionsOf(p);
                options.ScreenDoors = true;
                PlatformPlan withDoors = StationQueries.Check(m_Em, p.Segment, p.From, p.To, p.Side, p.Width, p.Kind, pp.SpeedKmh, options, m_Rules);
                foreach (PlatformJudgement j in withDoors.Judgements)
                {
                    if (j.Check == PlatformCheck.Radius && j.Judgement.IsRefused) checks.Add(PartCheck.ScreenDoors, j.Judgement);
                }
            }

            // In the world: the middle of its footprint, at the platform's top.
            float edge = beside;
            if (float.IsNaN(edge)) edge = PlatformGeometry.TrackToEdge;
            float t = arc.TAt(math.clamp((from + to) * 0.5f, 0f, arc.Length));
            float across = StationPartChecks.AtPlatformEnd(kind) || kind == StationPartKind.Canopy ? pp.Width * 0.5f : fromEdge + width * 0.5f;
            float3 position = PlatformGeometry.Beside(curve, t, p.Side * (edge + across), p.HeightMm / 1000f);
            float3 direction = curve.Direction(t);
            m_Plan.Part = new StationPart
            {
                Kind = kind,
                Station = p.Station,
                Position = position,
                Yaw = math.atan2(direction.x, direction.z),
                Level = LevelNumber(level),
                Length = math.max(length, to - from),
                Width = width,
                Rise = rise,
                Platform = platform,
                From = from,
                To = to,
            };
            m_Plan.Detail = new StationPartDetail { FromEdge = fromEdge };

            switch (kind)
            {
                case StationPartKind.Stairs:
                case StationPartKind.Escalator:
                case StationPartKind.Lift:
                    return new PartMeasure(rise: rise);
                case StationPartKind.Ramp:
                    return new PartMeasure(area: length * width);
                case StationPartKind.Canopy:
                    return new PartMeasure(area: math.max(0f, to - from) * pp.Width);
                case StationPartKind.ScreenDoorsHalf:
                case StationPartKind.ScreenDoorsFull:
                    return new PartMeasure(length: math.max(0f, to - from));
                default:
                    return PartMeasure.One;
            }
        }

        /// <summary>A part on the other face of the island <paramref name="platform"/> is a face of, seen from this face: <paramref name="curve"/> is this face's track (#1546).</summary>
        PartSpot AcrossTheIsland(Entity platform, in Bezier3 curve, ArcLength arc, Entity part)
        {
            PartSpot spot = StationPartPlacer.SpotOf(m_Em, part);
            Platform q = m_Em.GetComponentData<Platform>(m_Em.GetComponentData<StationPart>(part).Platform);
            StationQueries.CurveOf(m_Em, q.Segment, q.Side, out Bezier3 theirs, out _);
            var theirArc = new ArcLength(theirs);
            float a = arc.DistanceAt(curve.ClosestT(theirs.Position(theirArc.TAt(spot.From)), 64));
            float b = arc.DistanceAt(curve.ClosestT(theirs.Position(theirArc.TAt(spot.To)), 64));
            float width = StationPartPlacer.PartPlatformOf(m_Em, platform, math.min(a, b), math.max(a, b)).Width;
            return StationPartChecks.FromOtherFace(spot, a, b, width);
        }

        /// <summary>
        /// The rise of a way up or down from a platform whose top is at <paramref name="top"/>: to the floor of what it links
        /// (a footbridge's deck, an underpass, a hall, an entrance), else to the street (a sunk or raised platform) or to a
        /// footbridge over its own track (one on the ground).
        /// </summary>
        float RiseFrom(Entity platform, float top, StationLevel level, float railDepth)
        {
            if (!StationPartChecks.IsVertical(m_Request.Kind)) return 0f;
            foreach (var (thing, _) in m_Linked)
            {
                if (thing == platform || IsPlatform(thing)) continue;
                float floor = FloorOf(thing);
                if (!float.IsNaN(floor)) return math.abs(floor - top);
            }

            Platform p = m_Em.GetComponentData<Platform>(platform);
            switch (level)
            {
                case StationLevel.Underground:
                case StationLevel.Elevated:
                    return math.abs(railDepth + p.HeightMm / 1000f);
                default:
                    float clearance = StationPartPlacer.RailOf(m_Em, platform)?.Clearance ?? 0f;
                    return StationPartChecks.FootbridgeRise(clearance, p.HeightMm, m_Rules);
            }
        }

        /// <summary>A platform's end is reached at track level: on the ground, with a people's crossing to it or a building or entrance at ground level beside it.</summary>
        bool TrackLevelAccess(Entity platform, StationLevel level)
        {
            if (level != StationLevel.Surface) return false;
            foreach (Entity part in StationQueries.PartsOf(m_Em, StationQueries.StationOf(m_Em, platform)))
            {
                StationPart sp = m_Em.GetComponentData<StationPart>(part);
                bool atGround = sp.Kind == StationPartKind.FootCrossing || (StationPartChecks.ReachesStreet(sp.Kind) && sp.Level == 0);
                if (atGround && StationEditor.LinksOf(m_Em, part).Contains(platform)) return true;
            }

            return false;
        }

        static sbyte LevelNumber(StationLevel level) => (sbyte)(level switch
        {
            StationLevel.Underground => -1,
            StationLevel.Elevated => 1,
            _ => 0,
        });

        // ---- on its own ---------------------------------------------------------------------------------------------

        PartMeasure OnItsOwn()
        {
            StationPartKind kind = m_Request.Kind;
            var platforms = new List<(Entity platform, float3 point)>();
            foreach (var (thing, point) in m_Linked)
            {
                if (IsPlatform(thing)) platforms.Add((thing, point));
            }

            Entity station = m_Linked.Count > 0 ? StationQueries.StationOf(m_Em, m_Linked[0].thing) : Entity.Null;
            float3 position = m_Request.Point;
            float yaw = m_Request.Yaw, length = m_Request.Length, width = m_Request.Width, rise = 0f;
            sbyte level = 0;
            position.y = Ground(position, position.y);

            if (StationPartChecks.IsCrossing(kind))
            {
                if (m_Linked.Count < 2 || platforms.Count == 0)
                {
                    Checks.Refuse(PartCheck.Platform, StationPartChecks.NeedsTwoPlatforms);
                }
                else
                {
                    float3 a = m_Linked[0].point, b = m_Linked[m_Linked.Count - 1].point;
                    float2 d = b.xz - a.xz;
                    length = math.length(d);
                    yaw = length > 1e-3f ? math.atan2(d.x, d.y) : yaw;
                    position = (a + b) * 0.5f;
                    float railLevel = float.NegativeInfinity, clearance = 0f;
                    foreach (var (platform, _) in platforms)
                    {
                        StationLevel at = StationPartPlacer.LevelOf(m_Em, platform, out _, out float rail);
                        if (at != StationLevel.Surface) Checks.Refuse(PartCheck.Level, CrossingsOnTheGroundOnly);
                        railLevel = math.max(railLevel, rail);
                        RailCrossSection section = StationPartPlacer.RailOf(m_Em, platform);
                        clearance = math.max(clearance, section?.Clearance ?? 0f);
                        if (kind == StationPartKind.FootCrossing)
                        {
                            Platform p = m_Em.GetComponentData<Platform>(platform);
                            float speed = StationQueries.Track(m_Em, p.Segment)?.SpeedKmh ?? 0f;
                            bool thirdRail = section != null && section.Electrification == Electrification.ThirdRail;
                            Checks.Add(PartCheck.FootCrossing, StationPartChecks.JudgeFootCrossing(p.Kind, speed, thirdRail, m_Rules));
                        }
                    }

                    width = width > 0f ? width : StationPartPlacer.WayWidth;
                    switch (kind)
                    {
                        case StationPartKind.Footbridge:
                            rise = clearance + m_Rules.Stairs.DeckDepth;
                            position.y = railLevel + rise;
                            level = 1;
                            break;
                        case StationPartKind.Underpass:
                            rise = m_Rules.Stairs.UnderpassHeadroom + m_Rules.Stairs.UnderpassSlab;
                            position.y = railLevel - rise;
                            level = -1;
                            break;
                        default:
                            position.y = railLevel;
                            float warning = StationPartChecks.WarningSeconds(length, rules: m_Rules);
                            Checks.WarningSeconds = warning;
                            m_Plan.Detail.WarningSeconds = warning;
                            Checks.Add(PartCheck.Warning, StationPartChecks.JudgeWarning(warning, length, rules: m_Rules));
                            break;
                    }
                }
            }
            else if (StationPartChecks.IsHall(kind))
            {
                bool over = kind == StationPartKind.ConcourseOverTracks;
                if (m_Linked.Count == 0 || (over && platforms.Count < 2)) Checks.Refuse(PartCheck.Platform, over ? StationPartChecks.NeedsTwoPlatforms : NeedsLink);
                bool building = kind == StationPartKind.Building;
                length = length > 0f ? length : building ? StationPartPlacer.BuildingLength : StationPartPlacer.ConcourseLength;
                width = width > 0f ? width : over ? StationPartPlacer.OverTracksWidth : building ? StationPartPlacer.BuildingWidth : StationPartPlacer.ConcourseWidth;
                float underRail = float.NaN, overRail = float.NegativeInfinity, clearance = 0f;
                foreach (var (platform, _) in platforms)
                {
                    StationLevel at = StationPartPlacer.LevelOf(m_Em, platform, out _, out float rail);
                    if (at == StationLevel.Underground) underRail = float.IsNaN(underRail) ? rail : math.max(underRail, rail);
                    overRail = math.max(overRail, rail);
                    clearance = math.max(clearance, StationPartPlacer.RailOf(m_Em, platform)?.Clearance ?? 0f);
                }

                if (over && platforms.Count >= 2)
                {
                    float3 a = platforms[0].point, b = platforms[platforms.Count - 1].point;
                    float2 d = b.xz - a.xz;
                    if (m_Request.Length <= 0f) length = math.max(length, math.length(d));
                    yaw = math.length(d) > 1e-3f ? math.atan2(d.x, d.y) : yaw;
                    position = (a + b) * 0.5f;
                    position.y = overRail + clearance + m_Rules.Stairs.DeckDepth;
                    level = 1;
                }
                else if (!building && !float.IsNaN(underRail))
                {
                    // Over the platforms in the box: the concourse level of an underground station.
                    position.y = underRail + UndergroundStations.PlatformHall;
                    level = -1;
                }
            }
            else if (StationPartChecks.ReachesStreet(kind))
            {
                if (m_Linked.Count == 0) Checks.Refuse(PartCheck.Platform, NeedsLink);
                (float l, float w) = StationPartChecks.Footprint(kind, 0f, m_Rules, m_Costs);
                length = length > 0f ? length : l > 0f ? l : UndergroundStations.EntranceLength;
                width = width > 0f ? width : w > 0f ? w : UndergroundStations.EntranceWidth;
                if (kind == StationPartKind.StreetEntranceStairs && m_Linked.Count > 0)
                {
                    float floor = FloorOf(m_Linked[0].thing);
                    if (float.IsNaN(floor) && IsPlatform(m_Linked[0].thing))
                    {
                        StationPartPlacer.LevelOf(m_Em, m_Linked[0].thing, out _, out float rail);
                        floor = rail + m_Em.GetComponentData<Platform>(m_Linked[0].thing).HeightMm / 1000f;
                    }

                    rise = float.IsNaN(floor) ? UndergroundStations.EntranceDepth : math.max(UndergroundStations.EntranceDepth, position.y - floor);
                }
            }
            else
            {
                // Gates and machines in a hall, the control room, the vacuum plant.
                Entity hall = Entity.Null;
                foreach (var (thing, _) in m_Linked)
                {
                    if (m_Em.HasComponent<StationPart>(thing) && StationPartChecks.IsHall(m_Em.GetComponentData<StationPart>(thing).Kind)) hall = thing;
                }

                if (InHall(kind) && hall == Entity.Null) Checks.Refuse(PartCheck.Platform, NeedsHall);
                else if (m_Linked.Count == 0) Checks.Refuse(PartCheck.Platform, NeedsLink);
                if (kind == StationPartKind.VacuumPlant && (station == Entity.Null || !m_Em.GetComponentData<Station>(station).Kinds.Has(PlatformKind.VacuumTube)))
                {
                    Checks.Refuse(PartCheck.Kind, NeedsTube);
                }

                if (hall != Entity.Null) position.y = FloorOf(hall);
                (float l, float w) = StationPartChecks.Footprint(kind, 0f, m_Rules, m_Costs);
                length = length > 0f ? length : math.max(l, 2f);
                width = width > 0f ? width : math.max(w, 2f);
            }

            m_Plan.Part = new StationPart
            {
                Kind = kind,
                Station = station,
                Position = position,
                Yaw = yaw,
                Level = level,
                Length = length,
                Width = width,
                Rise = rise,
            };
            if (Freight.FreightZones.StationRefusal(m_Em, m_Plan.Part) is string goods) Checks.Refuse(PartCheck.Overlap, goods); // #1363

            switch (kind)
            {
                case StationPartKind.Footbridge:
                case StationPartKind.Concourse:
                case StationPartKind.ConcourseOverTracks:
                case StationPartKind.Building:
                    return new PartMeasure(area: length * width);
                case StationPartKind.Underpass:
                    return new PartMeasure(length: length);
                default:
                    return PartMeasure.One;
            }
        }

        public static readonly string NeedsLink = Translations.Mark("Join it to a platform or a hall.");
        public static readonly string NeedsHall = Translations.Mark("Place it on a platform or in a hall.");
        public static readonly string NeedsTube = Translations.Mark("Only vacuum tube stations have a vacuum plant.");
        public static readonly string CrossingsOnTheGroundOnly = Translations.Mark("Footbridges, underpasses and crossings join platforms on the ground or in a cutting.");
    }
}
