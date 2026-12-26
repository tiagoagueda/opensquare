using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// A resize of a platform the station tool made (#1389), kept for its undo: when (the calendar millisecond, as
    /// <see cref="Core.Networks.NetworkBuilt"/>), what it charged, and the shape before. Newest last; a few at most.
    /// Saved only while it can be undone (<see cref="PlatformUndoBlock"/>).
    /// </summary>
    [InternalBufferCapacity(1)]
    public struct PlatformResize : IBufferElementData
    {
        public long CalendarMs;
        public long PaidCents;
        public float From, To, Width, EndWidth;

        /// <summary>The resize's number among all platforms' builds (<see cref="PlatformCuttings.NextStep"/>): the ground it dug is kept under it (<see cref="PlatformCutSample.Step"/>, #1536).</summary>
        public int Step;

        /// <summary>Whether the platform had <see cref="Structure"/> before, and what it was (#1536).</summary>
        public bool Carried;
        public PlatformStructure Structure;

        /// <summary>The most resizes kept per platform.</summary>
        public const int Kept = 8;
    }

    /// <summary>
    /// What the station tool and its commands (#1389) ask of a platform drawn or resized on built track: the level it is
    /// priced at (in a tunnel, on a viaduct or on the ground, from the track's own vertical mode and the ground under
    /// it) and its price (<see cref="PlatformDrawing.PriceCents(PlatformPlan, StationLevel, PriceFactors, StationPartCosts, PlatformRules)"/>).
    /// The preview and the command call the same functions, so the cost on the cursor is what is charged.
    /// </summary>
    public static class PlatformBuilds
    {
        /// <summary>Samples along a platform for its level: both ends and the middle.</summary>
        const int LevelSamples = 3;

        /// <summary>The level a platform from <paramref name="from"/> to <paramref name="to"/> metres along <paramref name="segment"/> is priced at.</summary>
        public static StationLevel LevelOf(EntityManager em, Entity segment, float from, float to)
        {
            if (MonorailStations.IsBeam(em, segment)) return StationLevel.Elevated;   // #1400: a monorail station stands up on its beam
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return StationLevel.Surface;
            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            var arc = new ArcLength(road.Curve);
            float tunnelFrom = UndergroundTunnels.TunnelFrom(em, segment);
            bool tunnel = float.IsNegativeInfinity(tunnelFrom), structure = false; // a tunnel stretch is in its tunnel end to end
            for (int i = 0; i < LevelSamples; i++)
            {
                float t = arc.TAt(math.lerp(from, to, i / (float)(LevelSamples - 1)));
                float3 p = road.Curve.Position(t);
                float ground = MapSession.GroundHeight(p.x, p.z);
                tunnel |= road.InTunnelAt(t, ground, tunnelFrom);
                structure |= road.OnStructureAt(t, ground);
            }

            return PlatformDrawing.LevelOf(tunnel, structure);
        }

        /// <summary>
        /// What a platform as <paramref name="plan"/> beside <paramref name="segment"/> costs, cents: its edge and deck and
        /// what carries it (#1398: the widened viaduct deck, the box or cavern, the ground cut from a slope, <see cref="PlatformSites.Offer"/>).
        /// For a resize, <paramref name="platform"/> is the platform reshaped, whose cutting already dug counts.
        /// </summary>
        public static long PriceCents(EntityManager em, Entity segment, PlatformPlan plan, Entity platform = default) =>
            plan == null ? 0 : PriceCents(plan, PlatformSites.Offer(em, segment, plan, platform));

        /// <summary>A plan's price with its offer already worked out (#1398).</summary>
        public static long PriceCents(PlatformPlan plan, PlatformOffer offer) => plan == null ? 0 : PlatformOffers.PriceCents(plan, offer);

        /// <summary>
        /// The track nearest <paramref name="point"/> within <paramref name="radius"/> a platform would stand beside: a
        /// railway's or tram track of its own (the nearer), else any segment (a street, which the check then sends to the
        /// street stop tool, C5); null for none.
        /// </summary>
        public static Entity FindTrack(EntityManager em, float3 point, float radius)
        {
            Entity rail = Roads.RoadNetworkEditor.FindSegment(em, point, radius, out _, Core.Roads.Lanes.TrackNetwork.Rail);
            Entity tram = Roads.RoadNetworkEditor.FindSegment(em, point, radius, out _, Core.Roads.Lanes.TrackNetwork.Tram);
            // #1400: a monorail station's stretch of beam, unless railway or tram track is nearer (a street under it is not).
            Entity beam = MonorailStations.FindBeam(em, point, radius);
            if (beam != Entity.Null)
            {
                float db = em.GetComponentData<MonorailStationBeam>(beam).Curve.DistanceXZ(point);
                bool nearer = true;
                if (rail != Entity.Null && em.GetComponentData<RoadSegment>(rail).Curve.DistanceXZ(point) < db) nearer = false;
                if (tram != Entity.Null && em.GetComponentData<RoadSegment>(tram).Curve.DistanceXZ(point) < db) nearer = false;
                if (nearer) return beam;
            }

            if (rail != Entity.Null && tram != Entity.Null)
            {
                float dr = em.GetComponentData<RoadSegment>(rail).Curve.DistanceXZ(point), dt = em.GetComponentData<RoadSegment>(tram).Curve.DistanceXZ(point);
                return dt < dr ? tram : rail;
            }

            if (rail != Entity.Null) return rail;
            if (tram != Entity.Null) return tram;
            return Roads.RoadNetworkEditor.FindSegment(em, point, radius, out _);
        }

        /// <summary>A platform already beside <paramref name="segment"/> on <paramref name="side"/> that a stretch from <paramref name="from"/> to <paramref name="to"/> would overlap, other than <paramref name="except"/>; null for none.</summary>
        public static Entity Overlapping(EntityManager em, Entity segment, int side, float from, float to, Entity except = default)
        {
            foreach (Entity p in StationQueries.PlatformsOn(em, segment))
            {
                if (p == except) continue;
                Platform data = em.GetComponentData<Platform>(p);
                if (data.Side == (side < 0 ? -1 : 1) && data.From < to - 0.01f && data.To > from + 0.01f) return p;
            }

            return Freight.FreightQueries.Overlapping(em, segment, side, from, to); // #1363: a freight loading place
        }

        /// <summary>Another platform stands there (#1389): two platforms on one side of a track never overlap.</summary>
        public static readonly string Overlaps = Core.Localization.Translations.Mark("Another platform stands there.");

        /// <summary>The middle of a built platform's deck on the ground plane at its top: what its undo and resize name it by.</summary>
        public static float3 DeckMiddle(EntityManager em, Entity platform)
        {
            Platform p = em.GetComponentData<Platform>(platform);
            if (!StationQueries.CurveOf(em, p.Segment, p.Side, out _, out _)) return float3.zero;   // #1400: track or a monorail beam
            return DeckMiddle(em, p.Segment, p.From, p.To, p.Side, p.Width);
        }

        /// <summary>The middle of a deck from <paramref name="from"/> to <paramref name="to"/> beside <paramref name="segment"/>, half its width from the edge.</summary>
        public static float3 DeckMiddle(EntityManager em, Entity segment, float from, float to, int side, float width)
        {
            StationQueries.CurveOf(em, segment, side, out Bezier3 curve, out float edge);   // #1400: track or a monorail beam
            float t = new ArcLength(curve).TAt((from + to) * 0.5f);
            return PlatformGeometry.Beside(curve, t, (side < 0 ? -1f : 1f) * (edge + width * 0.5f));
        }

        /// <summary>The simulation's calendar millisecond, or <see cref="Core.Undo.BuildRecords.Unknown"/> without a clock.</summary>
        public static long CalendarMs(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
            return q.TryGetSingleton(out Core.SimClock clock) ? clock.CalendarMs : Core.Undo.BuildRecords.Unknown;
        }

        /// <summary>Notes a resize for its undo (newest last; the oldest dropped past <see cref="PlatformResize.Kept"/>).</summary>
        public static void NoteResize(EntityManager em, Entity platform, in PlatformResize resize)
        {
            DynamicBuffer<PlatformResize> list = em.HasBuffer<PlatformResize>(platform) ? em.GetBuffer<PlatformResize>(platform) : em.AddBuffer<PlatformResize>(platform);
            list.Add(resize);
            while (list.Length > PlatformResize.Kept) list.RemoveAt(0);
        }
    }
}
