using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// The cut-and-cover box a platform on tunnel track brings (#1390, plan P4): a <see cref="StationPartKind.StationBox"/>
    /// part on the platform, sized from it (<see cref="StationBox.For"/>: the platform's length with the end rooms, its
    /// width with the kind's <c>box_extra_width</c>, the kind's <c>box_depth</c>), fitted again whenever the platform is
    /// drawn, reshaped or carried over a track edit, and gone with it. Its price is in the platform's
    /// (<see cref="StationPricing.PlatformCents(PlatformKind, float, float, int, StationLevel, PriceFactors, StationPartCosts, PlatformRules)"/>
    /// at <see cref="StationLevel.Underground"/>), so the part itself costs nothing. It is an underground volume like the
    /// old stations' boxes (<see cref="AddVolumes"/>, index source "76 drawn station boxes"). The player builds the way to
    /// the street; a station opens only when every platform has one (<see cref="StationPartPlacer.Opening"/>).
    /// Platforms of old placed stations (<see cref="PlatformFlags.Legacy"/>) keep their facility's box and get none.
    /// A platform whose offer was a mined cavern (#1398, <see cref="PlatformStructure"/>: rails deeper than
    /// <c>platforms.structures.cavern_below</c>) gets a <see cref="StationPartKind.Cavern"/> of the same envelope instead.
    /// </summary>
    public static class StationBoxes
    {
        /// <summary>The box's back wall stands this far behind the platform's back, m.</summary>
        public const float BackWall = 0.5f;

        /// <summary>The box (or the cavern, #1398) on a platform, or null.</summary>
        public static Entity BoxOf(EntityManager em, Entity platform)
        {
            if (platform == Entity.Null) return Entity.Null;
            foreach (Entity part in StationPartPlacer.PartsOn(em, platform))
            {
                if (StationPartKinds.IsEnvelope(em.GetComponentData<StationPart>(part).Kind)) return part;
            }

            return Entity.Null;
        }

        /// <summary>
        /// Why a platform <paramref name="from"/>–<paramref name="to"/> m along <paramref name="segment"/> cannot have its box
        /// (the track too shallow for its roof, or too deep for a box: English, marked for translation), or null; null too
        /// where the track is not in a tunnel. The tool shows it while drawing.
        /// </summary>
        public static string Problem(EntityManager em, Entity segment, float from, float to, float width, PlatformKind kind, PlatformRules rules = null)
        {
            if (StationPartPlacer.LevelAt(em, segment, from, to, out float railDepth, out _) != StationLevel.Underground) return null;
            return StationBox.For(kind, math.abs(to - from), width, rules).DepthProblem(railDepth);
        }

        /// <summary>The level a platform not yet built would stand at, for its price (<see cref="StationPricing.PlatformCents(PlatformKind, float, float, int, StationLevel, PriceFactors, StationPartCosts, PlatformRules)"/>).</summary>
        public static StationLevel LevelAt(EntityManager em, Entity segment, float from, float to) => StationPartPlacer.LevelAt(em, segment, from, to, out _, out _);

        /// <summary>
        /// Makes, resizes or removes a platform's box to match the platform as it stands: one on tunnel track (not an old
        /// station's), none elsewhere. Returns the box, or null.
        /// </summary>
        public static Entity Fit(EntityManager em, Entity platform, PlatformRules rules = null)
        {
            if (platform == Entity.Null || !em.Exists(platform) || !em.HasComponent<Platform>(platform)) return Entity.Null;
            Platform p = em.GetComponentData<Platform>(platform);
            Entity box = BoxOf(em, platform);
            StationLevel level = StationPartPlacer.LevelOf(em, platform, out _, out float railLevel);
            if (p.Legacy || level != StationLevel.Underground || p.Segment == Entity.Null || !em.Exists(p.Segment))
            {
                if (box != Entity.Null)
                {
                    StationEditor.RemovePart(em, box);
                    StationPartPlacer.Touch();
                }

                return Entity.Null;
            }

            StationPart part = Layout(em, p, platform, railLevel, rules);
            // #1398: a mined cavern where the platform's offer was one; a box otherwise (and for platforms drawn before).
            if (PlatformSites.CarrierOf(em, platform) == PlatformCarrier.Cavern) part.Kind = StationPartKind.Cavern;
            if (box != Entity.Null && em.GetComponentData<StationPart>(box).Kind != part.Kind)
            {
                StationEditor.RemovePart(em, box);
                box = Entity.Null;
            }

            if (box == Entity.Null)
            {
                box = StationEditor.AddPart(em, part);
            }
            else
            {
                part.CostCents = em.GetComponentData<StationPart>(box).CostCents;
                em.SetComponentData(box, part);
            }

            StationPartPlacer.Touch();
            return box;
        }

        /// <summary>The box a platform brings, laid out: centred on the platform's middle, from its back wall across the track.</summary>
        public static StationPart Layout(EntityManager em, in Platform p, Entity platform, float railLevel, PlatformRules rules = null)
        {
            StationBox size = StationBox.For(p.Kind, p.Length, p.Width, rules);
            Bezier3 curve = em.GetComponentData<RoadSegment>(p.Segment).Curve;
            var arc = new ArcLength(curve);
            float t = arc.TAt((p.From + p.To) * 0.5f);
            float edge = PlatformGeometry.EdgeOffset(SegmentCrossSection.Read(em, p.Segment), p.Side);
            if (float.IsNaN(edge)) edge = PlatformGeometry.TrackToEdge;
            float across = edge + p.Width + BackWall - size.Width * 0.5f;
            float3 centre = PlatformGeometry.Beside(curve, t, p.Side * across);
            centre.y = railLevel;
            float3 direction = curve.Direction(t);
            return new StationPart
            {
                Kind = StationPartKind.StationBox,
                Station = p.Station,
                Position = centre,
                Yaw = math.atan2(direction.x, direction.z),
                Level = -1,
                Length = size.Length,
                Width = size.Width,
                Rise = size.Depth,
                Platform = platform,
                From = p.From,
                To = p.To,
            };
        }

        /// <summary>The box's envelope for the underground index and view (its rails at <see cref="StationPart.Position"/>'s height).</summary>
        public static UndergroundVolume Volume(long id, in StationPart box) =>
            new StationBox(box.Length, box.Width, box.Rise).Volume(id, box.Position.x, box.Position.z,
                new System.Numerics.Vector2(math.sin(box.Yaw), math.cos(box.Yaw)), box.Position.y);

        /// <summary>Index source (#1390): every drawn station box and cavern (#1398), by persistent id.</summary>
        public static void AddVolumes(EntityManager em, List<UndergroundVolume> into)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in UndergroundIndex.InOrder(em, entities))
            {
                StationPart part = em.GetComponentData<StationPart>(e);
                if (StationPartKinds.IsEnvelope(part.Kind) && part.Length > 0f && part.Width > 0f) into.Add(Volume(UndergroundIndex.OwnerId(em, e), part));
            }
        }
    }
}
