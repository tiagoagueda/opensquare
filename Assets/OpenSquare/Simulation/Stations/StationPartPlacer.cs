using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// What a placed part keeps besides <see cref="StationPart"/> (#1390): how far its near side stands from the platform
    /// edge, a people's crossing's warning time (B8), and screen doors' door layout (P1, P2: set by the first line). Saved
    /// in the part's <c>parts.detail</c> block (<see cref="StationPartDetailBlock"/>).
    /// </summary>
    public struct StationPartDetail : IComponentData
    {
        public float FromEdge;
        public float WarningSeconds;
        public float DoorCarMetres;
        public int DoorsPerCar;
        public int DoorWidthMm;

        public readonly DoorLayout Doors => new DoorLayout(DoorCarMetres, DoorsPerCar, DoorWidthMm);
    }

    /// <summary>
    /// What the player asks for when placing a part (#1390), as the parts mode and <c>PlacePartCommand</c> both give it:
    /// its kind; <see cref="Point"/> on the platform it stands on (or the middle of a part standing on its own);
    /// <see cref="Along"/> metres along the platform's segment (NaN: from the point); a stretch's or hall's
    /// <see cref="Length"/> and a hall's <see cref="Width"/> (0: the defaults); <see cref="FromEdge"/> from the platform
    /// edge (NaN: against the back, or a canopy's columns 1 m in from it); <see cref="Yaw"/> of a part on its own; and
    /// the points of what it links (platforms or parts, found where they stand).
    /// </summary>
    public struct PartRequest
    {
        public StationPartKind Kind;
        public float3 Point;
        public float Yaw;
        public float Along;
        public float Length;
        public float Width;
        public float FromEdge;
        public float3[] Links;

        public static PartRequest At(StationPartKind kind, float3 point, params float3[] links) => new PartRequest
        {
            Kind = kind,
            Point = point,
            Along = float.NaN,
            FromEdge = float.NaN,
            Links = links ?? System.Array.Empty<float3>(),
        };
    }

    /// <summary>A part judged and laid out where it would go: the part to make, what it links and the check's answer (<see cref="Checks"/>).</summary>
    public sealed class StationPartPlan
    {
        public PartRequest Request;
        public StationPart Part;
        public StationPartDetail Detail;
        public readonly List<Entity> Links = new List<Entity>();
        public PartPlan Checks = new PartPlan();

        public bool Allowed => Checks.Allowed;
        public string Reason => Checks.Reason;
        public long Cents => Checks.Cents;
    }

    /// <summary>
    /// Places and removes station parts (#1390, plan P4; #1362), Unity-side: lays out a request on its platform or between
    /// what it links, judges it with <see cref="StationPartChecks"/> (the same answer for the mode's preview and the
    /// command), prices it with <see cref="StationPricing.PartCents"/>, and makes it with <see cref="StationEditor.AddPart"/>.
    /// It also answers the station rules that need the whole station: the level of a platform (ground, raised, in a
    /// tunnel), the ways to the street (<see cref="Routes"/>), whether a station may open (<see cref="Opening"/>: every
    /// underground platform with two separate ways out, B3) and whether a removal cuts the last way (B11).
    /// </summary>
    public static class StationPartPlacer
    {
        /// <summary>How far from a point a platform or a part is found, m.</summary>
        public const float PlatformReach = 4f, PartReach = 6f;

        /// <summary>Default sizes of halls and ways across when the player gives none, m.</summary>
        public const float ConcourseLength = 20f, ConcourseWidth = 10f, BuildingLength = 20f, BuildingWidth = 12f, WayWidth = 3f, OverTracksWidth = 12f;

        // ---- platforms as parts see them ----------------------------------------------------------------------

        /// <summary>
        /// The level a platform stands at: in a tunnel (the segment tunnels and runs at least its tunnel depth under the
        /// ground at the platform's middle), raised (on a viaduct there), else on the ground; and the rails' depth under the
        /// ground there (negative above it).
        /// </summary>
        public static StationLevel LevelOf(EntityManager em, Entity platform, out float railDepth, out float railLevel)
        {
            railDepth = 0f;
            railLevel = 0f;
            if (platform == Entity.Null || !em.Exists(platform) || !em.HasComponent<Platform>(platform)) return StationLevel.Surface;
            Platform p = em.GetComponentData<Platform>(platform);
            return LevelAt(em, p.Segment, p.From, p.To, out railDepth, out railLevel);
        }

        /// <summary>As <see cref="LevelOf(EntityManager, Entity, out float, out float)"/>, for a platform not yet built: <paramref name="from"/>–<paramref name="to"/> metres along <paramref name="segment"/>.</summary>
        public static StationLevel LevelAt(EntityManager em, Entity segment, float from, float to, out float railDepth, out float railLevel)
        {
            railDepth = 0f;
            railLevel = 0f;
            if (MonorailStations.IsBeam(em, segment))
            {
                // #1400: a monorail station stands up on its beam; the running surface is its rail level.
                Bezier3 beam = em.GetComponentData<MonorailStationBeam>(segment).Curve;
                float3 mid = beam.Position(new ArcLength(beam).TAt((from + to) * 0.5f));
                railLevel = mid.y;
                railDepth = (MapSession.HasMap ? MapSession.GroundHeight(mid.x, mid.z) : 0f) - mid.y;
                return StationLevel.Elevated;
            }

            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return StationLevel.Surface;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            float t = new ArcLength(s.Curve).TAt((from + to) * 0.5f);
            float3 at = s.Curve.Position(t);
            float ground = MapSession.HasMap ? MapSession.GroundHeight(at.x, at.z) : 0f;
            railLevel = at.y;
            railDepth = ground - at.y;
            if (s.InTunnelAt(t, ground, UndergroundTunnels.TunnelFrom(em, segment))) return StationLevel.Underground;
            return KeptBridges.OnStructure(em, segment, s, t, ground) ? StationLevel.Elevated : StationLevel.Surface;
        }

        public static StationLevel LevelOf(EntityManager em, Entity platform) => LevelOf(em, platform, out _, out _);

        /// <summary>The rail section of the track a platform stands beside, or null.</summary>
        public static RailCrossSection RailOf(EntityManager em, Entity platform)
        {
            if (platform == Entity.Null || !em.HasComponent<Platform>(platform)) return null;
            Entity segment = em.GetComponentData<Platform>(platform).Segment;
            return segment == Entity.Null || !em.Exists(segment) ? null : RailSections.RailOf(SegmentCrossSection.Read(em, segment));
        }

        /// <summary>What the part checks know of a platform: kind, stretch, width (the taper's narrowest over the stretch given), height, speed, screen doors, level.</summary>
        public static PartPlatform PartPlatformOf(EntityManager em, Entity platform, float from = float.NaN, float to = float.NaN)
        {
            Platform p = em.GetComponentData<Platform>(platform);
            float width = p.Width;
            if (!float.IsNaN(from) && !float.IsNaN(to) && p.EndWidth > 0f)
            {
                width = math.min(PlatformGeometry.WidthAt(math.clamp(from, p.From, p.To), p.From, p.To, p.Width, p.EndWidth),
                    PlatformGeometry.WidthAt(math.clamp(to, p.From, p.To), p.From, p.To, p.Width, p.EndWidth));
            }

            return new PartPlatform
            {
                Kind = p.Kind,
                From = p.From,
                To = p.To,
                Width = p.IsIsland ? 2f * width : width,   // #1397: a part on an island's face may reach across the island
                HeightMm = p.HeightMm,
                SpeedKmh = StationQueries.Track(em, p.Segment)?.SpeedKmh ?? 0f,
                ScreenDoors = HasScreenDoors(em, platform),
                Level = LevelOf(em, platform),
                Exempt = p.Exempt,
                Island = p.IsIsland,
            };
        }

        /// <summary>The parts standing on or along a platform, by persistent id.</summary>
        public static List<Entity> PartsOn(EntityManager em, Entity platform)
        {
            var list = new List<Entity>();
            if (platform == Entity.Null) return list;
            foreach (Entity part in StationQueries.PartsOf(em, StationQueries.StationOf(em, platform)))
            {
                if (em.GetComponentData<StationPart>(part).Platform == platform) list.Add(part);
            }

            return list;
        }

        /// <summary>A part on a platform as the checks see it.</summary>
        public static PartSpot SpotOf(EntityManager em, Entity part)
        {
            StationPart sp = em.GetComponentData<StationPart>(part);
            float fromEdge = em.HasComponent<StationPartDetail>(part) ? em.GetComponentData<StationPartDetail>(part).FromEdge : 0f;
            return new PartSpot { Kind = sp.Kind, From = sp.From, To = sp.To, FromEdge = fromEdge, Width = sp.Width, Rise = sp.Rise };
        }

        public static bool HasScreenDoors(EntityManager em, Entity platform)
        {
            foreach (Entity part in PartsOn(em, platform))
            {
                if (StationPartChecks.IsScreenDoors(em.GetComponentData<StationPart>(part).Kind)) return true;
            }

            return false;
        }

        /// <summary>How many airlocks a platform has (A17: a vacuum tube line calls only where there is one).</summary>
        public static int Airlocks(EntityManager em, Entity platform)
        {
            int n = 0;
            foreach (Entity part in PartsOn(em, platform))
            {
                if (em.GetComponentData<StationPart>(part).Kind == StationPartKind.Airlock) n++;
            }

            return n;
        }

        /// <summary>
        /// The screen doors' door layout on a platform (P2): unset until the first line calling sets it with
        /// <see cref="SetScreenDoorLayout"/>; <see cref="DoorLayout.None"/> without screen doors.
        /// </summary>
        public static DoorLayout ScreenDoorLayout(EntityManager em, Entity platform)
        {
            foreach (Entity part in PartsOn(em, platform))
            {
                if (StationPartChecks.IsScreenDoors(em.GetComponentData<StationPart>(part).Kind) && em.HasComponent<StationPartDetail>(part))
                {
                    DoorLayout d = em.GetComponentData<StationPartDetail>(part).Doors;
                    if (d.IsSet) return d;
                }
            }

            return DoorLayout.None;
        }

        /// <summary>
        /// The first line calling sets the screen doors' layout (P2); a set layout is kept, unless <paramref name="replace"/>
        /// (the lines lay it for the platform's lowest-numbered line, Tiago 22 Dec 2026: <see cref="LinePlatforms.LayScreenDoors"/>).
        /// Returns the layout now in force.
        /// </summary>
        public static DoorLayout SetScreenDoorLayout(EntityManager em, Entity platform, in DoorLayout train, bool replace = false)
        {
            DoorLayout now = ScreenDoorLayout(em, platform);
            if (!train.IsSet || (now.IsSet && (!replace || now.Equals(train)))) return now;
            foreach (Entity part in PartsOn(em, platform))
            {
                if (!StationPartChecks.IsScreenDoors(em.GetComponentData<StationPart>(part).Kind)) continue;
                StationPartDetail d = em.HasComponent<StationPartDetail>(part) ? em.GetComponentData<StationPartDetail>(part) : default;
                d.DoorCarMetres = train.CarMetres;
                d.DoorsPerCar = train.DoorsPerCar;
                d.DoorWidthMm = train.DoorWidthMm;
                if (em.HasComponent<StationPartDetail>(part)) em.SetComponentData(part, d);
                else em.AddComponentData(part, d);
            }

            return train;
        }

        /// <summary>
        /// The lines lane's check for a line's train at a platform (A17, P2): refused without an airlock on a vacuum tube
        /// platform, or where the screen doors' layout is set and the train's doors do not line up.
        /// </summary>
        public static Judgement JudgeLineAt(EntityManager em, Entity platform, PlatformKind lineKind, in DoorLayout train)
        {
            Judgement air = StationPartChecks.JudgeAirlocks(lineKind, Airlocks(em, platform));
            return air.IsRefused ? air : StationPartChecks.JudgeScreenDoors(ScreenDoorLayout(em, platform), train);
        }

        // ---- finding things by where they stand -------------------------------------------------------------

        /// <summary>The part nearest a point within <paramref name="radius"/> on the ground plane (ties: the lower persistent id); null for none.</summary>
        public static Entity PartAt(EntityManager em, float3 point, float radius = PartReach, bool boxes = false)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            using NativeArray<StationPart> data = q.ToComponentDataArray<StationPart>(Allocator.Temp);
            Entity best = Entity.Null;
            float bestD = radius;
            ulong bestId = ulong.MaxValue;
            for (int i = 0; i < all.Length; i++)
            {
                if (!boxes && StationPartKinds.IsEnvelope(data[i].Kind)) continue;   // #1398: caverns as boxes
                float d = DistanceToFootprint(data[i], point.xz);
                ulong id = Core.Saving.PersistentIds.Of(em, all[i]);
                if (d < bestD - 1e-4f || (math.abs(d - bestD) <= 1e-4f && id < bestId))
                {
                    best = all[i];
                    bestD = d;
                    bestId = id;
                }
            }

            return best;
        }

        /// <summary>Distance from a point to a part's footprint on the ground plane, m (0 inside).</summary>
        public static float DistanceToFootprint(in StationPart part, float2 point)
        {
            var forward = new float2(math.sin(part.Yaw), math.cos(part.Yaw));
            var right = new float2(forward.y, -forward.x);
            float2 d = point - part.Position.xz;
            float along = math.abs(math.dot(d, forward)) - math.max(0.5f, part.Length) * 0.5f;
            float across = math.abs(math.dot(d, right)) - math.max(0.5f, part.Width) * 0.5f;
            return math.length(math.max(new float2(along, across), 0f));
        }

        /// <summary>A point in the middle of a platform's walkway, at its top (a link to it is found there).</summary>
        public static float3 PointOn(EntityManager em, Entity platform)
        {
            Platform p = em.GetComponentData<Platform>(platform);
            if (!StationQueries.CurveOf(em, p.Segment, p.Side, out Bezier3 curve, out float edge)) return float3.zero;   // #1400: or a monorail beam
            float t = new ArcLength(curve).TAt((p.From + p.To) * 0.5f);
            return PlatformGeometry.Beside(curve, t, p.Side * (edge + p.Width * 0.5f), p.HeightMm / 1000f);
        }

        /// <summary>A platform or part standing at a point: the platform there first, else the nearest part.</summary>
        public static Entity ThingAt(EntityManager em, float3 point)
        {
            Entity platform = StationQueries.PlatformAt(em, point, PlatformReach);
            return platform != Entity.Null ? platform : PartAt(em, point);
        }

        // ---- the plan --------------------------------------------------------------------------------------------

        /// <summary>
        /// Lays out and judges a part (#1390): the one function the parts mode's preview and <c>PlacePartCommand</c> call.
        /// The plan's <see cref="StationPartPlan.Part"/> is what <see cref="Place"/> makes when it is allowed.
        /// </summary>
        public static StationPartPlan Plan(EntityManager em, in PartRequest request, PlatformRules rules = null, StationPartCosts costs = null,
            PriceFactors factors = null)
        {
            rules ??= PlatformRules.Current;
            costs ??= StationPartCosts.Current;
            var plan = new StationPartPlanBuilder(em, request, rules, costs, factors).Build();
            return plan;
        }

        /// <summary>Makes a planned part (checked by the caller: <see cref="StationPartPlan.Allowed"/>), with its detail; returns it.</summary>
        public static Entity Place(EntityManager em, StationPartPlan plan, long costCents)
        {
            StationPart part = plan.Part;
            part.CostCents = costCents;
            Entity e = StationEditor.AddPart(em, part, plan.Links);
            em.AddComponentData(e, plan.Detail);
            Touch();
            return e;
        }

        // ---- the ways to the street -----------------------------------------------------------------------------

        /// <summary>
        /// The ways from a station's platforms to the street through its parts, as the pure graph
        /// (<see cref="StationRoutes"/>); <paramref name="nodes"/> maps each platform and part to its node.
        /// </summary>
        public static StationRoutes Routes(EntityManager em, Entity station, out Dictionary<Entity, int> nodes)
        {
            var routes = new StationRoutes();
            nodes = new Dictionary<Entity, int>();
            foreach (Entity p in StationQueries.PlatformsOf(em, station)) nodes[p] = routes.AddPlatform(LevelOf(em, p));
            var parts = StationQueries.PartsOf(em, station);
            foreach (Entity part in parts)
            {
                StationPart sp = em.GetComponentData<StationPart>(part);
                if (StationPartKinds.IsEnvelope(sp.Kind)) continue;
                nodes[part] = routes.AddPart(sp.Kind, sp.Level);
            }

            foreach (Entity part in parts)
            {
                if (!nodes.TryGetValue(part, out int a)) continue;
                StationPart sp = em.GetComponentData<StationPart>(part);
                // A part standing on a platform opens onto it only when it is a way off it (stairs, a lift, a crossing).
                if (sp.Platform != Entity.Null && nodes.TryGetValue(sp.Platform, out int onto) && WalksFrom(sp.Kind)) routes.Link(a, onto);
                foreach (Entity l in StationEditor.LinksOf(em, part))
                {
                    if (!nodes.TryGetValue(l, out int b)) continue;
                    if (routes.IsPlatform(b) && !StationPartChecks.OpensOnto(sp.Kind, routes.LevelOf(b))) continue; // #1605
                    routes.Link(a, b);
                }
            }

            return routes;
        }

        /// <summary>
        /// Whether people walk off a platform by a part standing on it (a way up or down, or a way across); any other part
        /// reaches a platform only by a link. The walk graph follows the same rule (#1391, <see cref="StationWalks.Build"/>).
        /// </summary>
        public static bool WalksFrom(StationPartKind kind) => StationPartChecks.IsVertical(kind) || StationPartChecks.IsCrossing(kind) || kind == StationPartKind.EndRamp;

        /// <summary>
        /// Whether a station may open (#1362, B3): every underground platform with a way to the street and two separate
        /// ways out; Ok when it may. Lines call only at an open station (the lines lane reads this).
        /// </summary>
        public static Judgement Opening(EntityManager em, Entity station) => Routes(em, station, out _).Opening();

        public static bool IsOpen(EntityManager em, Entity station) => !Opening(em, station).IsRefused;

        /// <summary>Why a part may not be removed (B11: it is the last way to a raised or sunk platform; a box goes with its platform), or null.</summary>
        public static string RemovalRefusal(EntityManager em, Entity part)
        {
            if (part == Entity.Null || !em.Exists(part) || !em.HasComponent<StationPart>(part)) return null;
            StationPart sp = em.GetComponentData<StationPart>(part);
            if (StationPartKinds.IsEnvelope(sp.Kind)) return BoxGoesWithPlatform;
            StationRoutes routes = Routes(em, sp.Station, out Dictionary<Entity, int> nodes);
            if (!nodes.TryGetValue(part, out int node)) return null;
            Judgement j = routes.Removal(node);
            return j.IsRefused ? j.Reason : null;
        }

        public static readonly string BoxGoesWithPlatform = Core.Localization.Translations.Mark("The station box goes with its platform.");

        // ---- presentation's change counter -----------------------------------------------------------------------

        static uint s_Version;

        /// <summary>Counts up each time a part is placed or removed here (the parts view redraws; it also watches the parts' count).</summary>
        public static uint Version => s_Version;

        public static void Touch() => s_Version++;
    }
}
