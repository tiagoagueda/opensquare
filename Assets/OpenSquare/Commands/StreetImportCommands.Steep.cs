using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Steep links (issue #1112): a slip road or a short street that leaves a road in the air (a viaduct's end, a
    /// bridge) and is too short to come down to the ground within its grade. The road editor makes it a ramp whose
    /// free end stands on the ground, and refuses it as too steep. Here its free end stands off the ground instead,
    /// as far as the grade needs and no more than one level (a short structure, or a cutting when it climbs out of
    /// one), and the street beyond comes down from there as a ramp of its own. Part of <see cref="ImportStreetsCommand"/>.
    /// </summary>
    public sealed partial class ImportStreetsCommand
    {
        /// <summary>The share of its grade limit a steep link is laid at: the rest is room for its curve's rounding.</summary>
        public const float SteepMargin = 0.95f;

        /// <summary>Steep links laid with their free end off the ground (issue #1112).</summary>
        public int SteepLinks { get; private set; }

        // Steep links laid by the batch being applied, for SteepLinks.
        static int s_SteepLinks;

        /// <summary>
        /// Whether trying the piece again as straight lines along its OSM points may take away
        /// <paramref name="refusal"/> (issue #1100): not for what the line's shape does not change (its grade
        /// between the same ends, its cross-section, the systems it joins, a road already there), where each
        /// straight is planned again for nothing. A railway refused on a hillside planned every straight.
        /// </summary>
        public static bool StraightsMayHelp(RoadPlan.Problem refusal) => refusal switch
        {
            RoadPlan.Problem.TooSteep => false,
            RoadPlan.Problem.BadCrossSection => false,
            RoadPlan.Problem.SystemsApart => false,
            RoadPlan.Problem.Duplicate => false,
            _ => true,
        };

        /// <summary>
        /// Lays a piece refused as too steep with its free end off the ground (issue #1112): only when one end joins
        /// the network and the other is free, and the free end need not stand more than a level above or below the
        /// ground. Returns the segments made; 0 leaves it refused, with the editor's reason.
        /// </summary>
        static int BuildSteep(EntityManager em, OsmStreetPiece piece, CrossSection section, Bezier3 curve)
        {
            bool startJoins = JoinedHeight(em, piece.A, out float startHeight);
            bool endJoins = JoinedHeight(em, piece.D, out float endHeight);
            if (startJoins == endJoins) return 0;   // both ends fixed, or neither: no end to move

            Bezier3 level = curve;   // its length along the ground: the editor's grade is the rise over it
            level.A.y = level.B.y = level.C.y = level.D.y = 0f;
            float flat = level.Length();
            float fixedHeight = startJoins ? startHeight : endHeight;
            float ground = Ground(startJoins ? piece.D : piece.A);
            if (!SteepEnd(fixedHeight, ground, flat, MaxGradeOf(section), LiftPerLevel(), SinkPerLevel(section), out float elevation)) return 0;

            RoadVerticalMode mode = elevation >= 0f ? RoadVerticalMode.ConstantSlopeElevated : RoadVerticalMode.ConstantSlopeTunnel;
            var shape = new RoadShape(StyleOf(piece), startJoins ? 0f : elevation, startJoins ? elevation : 0f);
            // The ends' heights: the joined end's, so it takes the road it joins at that height (#925), and the free end's own.
            curve.A.y = startJoins ? fixedHeight : ground + elevation;
            curve.D.y = startJoins ? ground + elevation : fixedHeight;
            int created = RoadNetworkEditor.BuildRoad(em, curve, section, mode, TerraformContext.ScenarioEditor, out _, out _, null, TunnelLayout.Auto, shape, s_Created);
            if (created > 0) s_SteepLinks++;
            return created;
        }

        /// <summary>
        /// Where the free end of a steep link stands (issue #1112), metres above the ground (negative below): as near the
        /// ground as <paramref name="maxGrade"/> (at <see cref="SteepMargin"/>) allows over <paramref name="length"/> from
        /// the joined end's <paramref name="joinedHeight"/>. False when it would have to stand higher than
        /// <paramref name="mostAbove"/> or deeper than <paramref name="mostBelow"/>: that is no short link but a
        /// join at the wrong height, and it stays refused.
        /// </summary>
        public static bool SteepEnd(float joinedHeight, float ground, float length, float maxGrade, float mostAbove, float mostBelow, out float elevation)
        {
            float reach = math.max(0f, maxGrade * SteepMargin * length);
            float height = math.clamp(ground, joinedHeight - reach, joinedHeight + reach);
            elevation = height - ground;
            return elevation <= mostAbove && -elevation <= mostBelow;
        }

        /// <summary>The height of the road an end of a piece joins (a node, or a segment it would split), false when it joins none.</summary>
        static bool JoinedHeight(EntityManager em, NVector2 p, out float height)
        {
            height = 0f;
            Entity node = RoadNetworkEditor.FindNode(em, At(p), JoinRadius);
            if (node != Entity.Null)
            {
                height = em.GetComponentData<RoadNode>(node).Position.y;
                return true;
            }

            Entity segment = RoadNetworkEditor.FindSegment(em, At(p), JoinRadius, out float t);
            if (segment == Entity.Null) return false;
            height = em.GetComponentData<RoadSegment>(segment).Curve.Position(t).y;
            return true;
        }

        /// <summary>The grade a section may climb, as the road editor holds it to: a railway its kind's, a road its class's.</summary>
        static float MaxGradeOf(CrossSection section) =>
            RailSections.RailOf(section) is Core.Rail.RailCrossSection rail
                ? Core.Rail.RailRules.Current.MaxGradeOf(rail)
                : RoadEngineering.MaxGrade(section?.Class ?? RoadClass.Local, section?.Link ?? false); // a slip road its own (#1244)
    }
}
