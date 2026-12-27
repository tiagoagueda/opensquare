using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// What carries a drawn platform as it was built (#1398): the offer's carrier, what the carrier cost (it is in the
    /// platform's <see cref="Platform.CostCents"/> too) and its size. Saved by block <c>platforms.structure</c>
    /// (<see cref="PlatformStructureBlock"/>). Platforms drawn before #1398, those of old stations not
    /// converted and of presets put down before #1537 have none: they are carried as before (a box on tunnel track, nothing else).
    /// </summary>
    public struct PlatformStructure : IComponentData
    {
        public PlatformCarrier Carrier;
        public long CostCents;
        /// <summary>Deck added to a viaduct, m², and ground dug, m³ (a box's, a cavern's, a cutting's).</summary>
        public float AreaM2, VolumeM3;
    }

    /// <summary>
    /// The offers of #1398 on built track (plan I2): where a platform is drawn (<see cref="Site"/>: in a tunnel and how
    /// deep, on which bridge, how much ground stands above the rails behind it and what cutting it back would dig), the
    /// offer for it (<see cref="Offer"/>, judged and priced in Core by <see cref="PlatformOffers.For"/>), and building the
    /// offer with the platform (<see cref="Build"/>: the slope cut back, the box or cavern fitted, the carrier kept). The
    /// station tool's preview and the draw and resize commands call the same functions.
    /// </summary>
    public static class PlatformSites
    {
        /// <summary>Samples along a platform for its depth and its bridge: both ends and between.</summary>
        const int Samples = 5;

        /// <summary>The ground is cut back this far beyond the platform's back, m, so its back face stands clear of the slope.</summary>
        public const float CutMargin = 0.5f;

        /// <summary>
        /// The place <paramref name="plan"/> beside <paramref name="segment"/> stands at, sampled from the track and the ground;
        /// the ground its cutting takes is what is left once that of <paramref name="dugFirst"/> (an island's other face, #1709) is dug.
        /// </summary>
        public static PlatformSite Site(EntityManager em, Entity segment, PlatformPlan plan, PlatformPlan dugFirst = null)
        {
            var site = new PlatformSite();
            if (plan == null || !(plan.Length > 0f) || segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return site;
            site.Level = PlatformBuilds.LevelOf(em, segment, plan.From, plan.To);
            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            var arc = new ArcLength(road.Curve);
            switch (site.Level)
            {
                case StationLevel.Underground:
                    site.ShallowestRailDepth = float.PositiveInfinity;
                    for (int i = 0; i < Samples; i++)
                    {
                        float3 p = road.Curve.Position(arc.TAt(math.lerp(plan.From, plan.To, i / (float)(Samples - 1))));
                        float depth = MapSession.GroundHeight(p.x, p.z) - p.y;
                        site.ShallowestRailDepth = math.min(site.ShallowestRailDepth, depth);
                        site.DeepestRailDepth = math.max(site.DeepestRailDepth, depth);
                    }

                    break;
                case StationLevel.Elevated:
                    site.SharedDeck = em.HasComponent<SharedStructure>(segment);
                    site.MeetsDeck = MeetsCarriedDeck(em, segment, plan);
                    site.FixedDeck = FixedDeckUnder(em, segment, arc.TAt(plan.From), arc.TAt(plan.To));
                    break;
                default:
                    if (!MapSession.HasMap) break;
                    float rise = math.max(0, plan.HeightMm) / 1000f;
                    foreach (float3 back in plan.BackPoints)
                    {
                        site.CutDepth = math.max(site.CutDepth, MapSession.GroundHeight(back.x, back.z) - (back.y - rise));
                    }

                    if (site.CutDepth >= PlatformOffers.CuttingFrom) site.CutVolume = (float)Cut(plan, apply: false, dugFirst).Cut;
                    break;
            }

            return site;
        }

        /// <summary>
        /// The offer for <paramref name="plan"/> beside <paramref name="segment"/>: its carrier, price and refusal. For a
        /// resize, <paramref name="platform"/> is the platform reshaped: a cutting already dug for it counts with what is
        /// left to dig (<see cref="PlatformOffers.WithCutAlready"/>). For <paramref name="dugFirst"/> see <see cref="Site"/>.
        /// </summary>
        public static PlatformOffer Offer(EntityManager em, Entity segment, PlatformPlan plan, Entity platform = default, PlatformPlan dugFirst = null)
        {
            PlatformOffer offer = PlatformOffers.For(plan, Site(em, segment, plan, dugFirst));
            if (CarrierOf(em, platform) == PlatformCarrier.Cutting)
            {
                PlatformStructure before = em.GetComponentData<PlatformStructure>(platform);
                offer = PlatformOffers.WithCutAlready(offer, before.CostCents, before.VolumeM3);
            }

            offer.Danger = Freight.FreightZones.PlatformJudgement(em, segment, plan, platform);
            return offer;
        }

        /// <summary>
        /// Builds a platform's offer (#1398) once the platform stands: cuts the slope back beside it (the ground lowered to
        /// the rails over the platform and <see cref="CutMargin"/> past its back, the 1:1.5 slope beyond; never raised),
        /// keeps the carrier on the platform and fits its box or cavern (<see cref="StationBoxes.Fit"/>). The ground dug is
        /// kept under <paramref name="step"/> for the undo (#1536: 0 the platform drawn, which gets the next number, else its resize's).
        /// </summary>
        public static void Build(EntityManager em, Entity platform, PlatformPlan plan, PlatformOffer offer, int step = 0)
        {
            if (platform == Entity.Null || !em.Exists(platform) || offer == null) return;
            if (offer.Carrier == PlatformCarrier.Cutting && plan != null && MapSession.HasMap)
            {
                TerrainMap map = MapSession.Current;
                map.Recording = new GroundRecord();
                try
                {
                    Cut(plan, apply: true);
                    PlatformCuttings.Keep(em, platform, step, map.Recording);
                }
                finally
                {
                    map.Recording = null;
                }
            }

            var structure = new PlatformStructure
            {
                Carrier = offer.Carrier,
                CostCents = offer.StructureCents,
                AreaM2 = offer.AreaM2,
                VolumeM3 = offer.VolumeM3,
            };
            if (em.HasComponent<PlatformStructure>(platform)) em.SetComponentData(platform, structure);
            else em.AddComponentData(platform, structure);
            StationBoxes.Fit(em, platform);
        }

        /// <summary>
        /// The offers of an island's two faces (#1609), each refused where a platform's is
        /// (<see cref="PlatformOffers.Judge"/>: the plan is then refused with it). The station tool's preview and the draw
        /// and resize commands all ask this, before anything is changed or paid. For a resize, <paramref name="near"/> and
        /// <paramref name="far"/> are the faces reshaped, as in <see cref="Offer"/>. Where both faces are cuttings the near one
        /// is dug first (<see cref="BuildIsland"/>), so the slope both would cut is counted and paid with it, once (#1709).
        /// </summary>
        public static (PlatformOffer near, PlatformOffer far) OfferIsland(EntityManager em, Entity nearSegment, Entity farSegment, IslandPlan plan,
            Entity near = default, Entity far = default)
        {
            PlatformOffer nearOffer = Offer(em, nearSegment, plan.Near, near);
            PlatformOffer farOffer = Offer(em, farSegment, plan.Far, far, nearOffer.Carrier == PlatformCarrier.Cutting ? plan.Near : null);
            PlatformOffers.Judge(plan.Near, nearOffer);
            PlatformOffers.Judge(plan.Far, farOffer);
            return (nearOffer, farOffer);
        }

        /// <summary>
        /// Builds the offers of an island's two faces (#1609) once they stand, the near one first (as they are priced,
        /// <see cref="OfferIsland"/>), as <see cref="Build"/> does a platform's: each
        /// face's cutting is dug beside the track it stands at now, which may have been moved apart since its offer was priced.
        /// Both faces must have their build day (<c>NetworkBuilt</c>) by then, or the ground kept for the undo is forgotten.
        /// </summary>
        public static void BuildIsland(EntityManager em, Entity near, PlatformOffer nearOffer, Entity far, PlatformOffer farOffer)
        {
            Build(em, near, StationQueries.Plan(em, near), nearOffer);
            Build(em, far, StationQueries.Plan(em, far), farOffer);
        }

        /// <summary>The carrier a built platform was given, or null for one built before #1398 (carried as before).</summary>
        public static PlatformCarrier? CarrierOf(EntityManager em, Entity platform) =>
            platform != Entity.Null && em.Exists(platform) && em.HasComponent<PlatformStructure>(platform) ? em.GetComponentData<PlatformStructure>(platform).Carrier : (PlatformCarrier?)null;

        /// <summary>
        /// The grading that makes room for <paramref name="plan"/> in a cutting: along the deck's middle at the rails'
        /// level, flat across the platform and <see cref="CutMargin"/> beyond, cut only (a path on a "structure" with no
        /// depth, as a viaduct's corridor is). Priced in the platform's offer, so graded for nothing here. With
        /// <paramref name="dugFirst"/> it is only measured, as if that one's cutting were dug already (#1709).
        /// </summary>
        static TerraformResult Cut(PlatformPlan plan, bool apply, PlatformPlan dugFirst = null)
        {
            if (!MapSession.HasMap || !CutPath(plan, out float3[] path, out bool[] cutOnly, out float half)) return default;
            if (dugFirst != null && CutPath(dugFirst, out float3[] first, out bool[] firstCutOnly, out float firstHalf))
            {
                return Terraformer.MeasureCorridorAfter(MapSession.Current, first, firstCutOnly, firstHalf, path, cutOnly, 0f, half, TerraformContext.ScenarioEditor);
            }

            return Terraformer.GradeCorridor(MapSession.Current, path, cutOnly, 0f, half, TerraformContext.ScenarioEditor, double.PositiveInfinity, apply);
        }

        /// <summary>The line a platform's cutting is graded along and how far it is flat to each side; false for a plan with no length.</summary>
        static bool CutPath(PlatformPlan plan, out float3[] path, out bool[] cutOnly, out float half)
        {
            int n = math.min(plan.EdgePoints.Count, plan.BackPoints.Count);
            path = new float3[n];
            cutOnly = new bool[n];
            half = plan.Width * 0.5f + CutMargin;
            if (n < 2) return false;
            float rise = math.max(0, plan.HeightMm) / 1000f;
            for (int i = 0; i < n; i++)
            {
                float3 middle = (plan.EdgePoints[i] + plan.BackPoints[i]) * 0.5f;
                middle.y -= rise;
                path[i] = middle;
                cutOnly[i] = true;
            }

            return true;
        }

        /// <summary>
        /// Whether the deck widened for <paramref name="plan"/> would run into a deck another structure's segment carries
        /// (#1539). Every carried deck is looked at, not only those naming <paramref name="segment"/> as their host: a
        /// structure cut in two hands each deck to the nearer piece, and the platform may stand on the other.
        /// </summary>
        static bool MeetsCarriedDeck(EntityManager em, Entity segment, PlatformPlan plan)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SharedStructure>(), ComponentType.ReadOnly<RoadSegment>());
            if (plan == null || plan.EdgePoints.Count == 0 || query.IsEmptyIgnoreFilter) return false;
            var reach = new float4(float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity);
            foreach (float3 p in plan.EdgePoints) reach = new float4(math.min(reach.xy, p.xz), math.max(reach.zw, p.xz));
            foreach (float3 p in plan.BackPoints) reach = new float4(math.min(reach.xy, p.xz), math.max(reach.zw, p.xz));
            using NativeArray<Entity> decks = query.ToEntityArray(Allocator.Temp);
            foreach (Entity deck in decks)
            {
                if (deck == segment) continue;
                // Far from it: not looked at along the platform (the station tool's preview asks every frame).
                if (PlatformGeometry.Gap(reach, em.GetComponentData<RoadSegment>(deck).Curve.BoundsXZ()) > 60f) continue;
                if (PlatformOffers.MeetsDeck(plan, em.GetComponentData<RoadSegment>(deck).Curve, SegmentCrossSection.Read(em, deck)?.HalfWidth ?? 0f)) return true;
            }

            return false;
        }

        /// <summary>Whether a deck beside <paramref name="host"/>, on the right (or the left), would run into a platform drawn on that side of it: the same clash as <see cref="MeetsCarriedDeck"/>, the platform first (#1539).</summary>
        public static bool PlatformOnSide(EntityManager em, Entity host, bool left)
        {
            foreach (Entity platform in StationQueries.PlatformsOn(em, host))
            {
                if (em.GetComponentData<Platform>(platform).Side < 0 == left) return true;
            }

            return false;
        }

        /// <summary>Whether a span of <paramref name="segment"/>'s bridge between t0 and t1 is of a type whose deck is not widened (only viaducts and girders are).</summary>
        static bool FixedDeckUnder(EntityManager em, Entity segment, float t0, float t1)
        {
            if (!em.HasBuffer<RoadBridgeSpan>(segment)) return false;
            foreach (RoadBridgeSpan span in em.GetBuffer<RoadBridgeSpan>(segment, true))
            {
                if (span.T1 <= t0 || span.T0 >= t1) continue;
                if (span.Type != BridgeType.Viaduct && span.Type != BridgeType.Girder) return true;
            }

            return false;
        }
    }
}
