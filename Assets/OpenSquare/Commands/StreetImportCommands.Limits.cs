using System.Collections.Generic;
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
    /// A motorway or trunk piece refused for a limit is adjusted, then built (#1238), as one refused piece cut every route
    /// along its road:
    /// <list type="number">
    /// <item>a pier in its way is moved along its bridge, or left out (<see cref="RoadNetworkEditor.MovePiersFor"/>);</item>
    /// <item>over water OSM does not tag as a bridge, it gets one over the wet stretch, from bank to bank;</item>
    /// <item>a bridge too low over a road, water or boats is raised at its free ends (<see cref="RoadNetworkEditor.RaiseNeeded"/>);</item>
    /// <item>still refused, it is built as mapped over its limit (<see cref="RoadNetworkEditor.WithImportThrough{T}"/>),
    /// whole, or straight by straight where its curve was the trouble, and the audit warns
    /// (<c>import-built-over-limit</c>, with the limit and the numbers).</item>
    /// </list>
    /// A tunnel too steep is not adjusted: its ends are where its roads are. Buildings, a road already there, the map's edge
    /// and a deck with less than <see cref="ImportLimits.LeastHeadroom"/> over another road still refuse it. Other roads
    /// and railways keep every rule. Part of <see cref="ImportStreetsCommand"/>.
    /// </summary>
    public sealed partial class ImportStreetsCommand
    {
        /// <summary>The tries at raising a bridge: the second clears what the first rise met.</summary>
        const int RaiseTries = 2;

        /// <summary>Motorway and trunk pieces built within their limits after an adjustment (#1238): a pier moved, a bridge raised, water bridged.</summary>
        public int Adjusted { get; private set; }

        // Pieces of the batch being applied built after an adjustment, for Adjusted.
        static int s_Adjusted;

        /// <summary>Whether a refusal is a limit an imported motorway or trunk piece is adjusted for, then built over (#1238).</summary>
        public static bool Adjustable(RoadPlan.Problem refusal) => refusal switch
        {
            RoadPlan.Problem.Pier => true,
            RoadPlan.Problem.Water => true,
            RoadPlan.Problem.Bridge => true,
            RoadPlan.Problem.CrossingHeight => true,
            RoadPlan.Problem.Tunnel => true,
            _ => false,
        };

        /// <summary>Whether a piece is of a road kept whole (#1238): a motorway or a trunk road, or a slip road of one.</summary>
        static bool KeepsWhole(OsmStreetPiece piece) =>
            piece.Profile != null && piece.Profile.Rail == null && ImportLimits.KeepsWhole(piece.Profile.Class);

        /// <summary>
        /// A motorway or trunk piece refused for a limit, adjusted and built whole, else built whole over its limit (#1238).
        /// Returns the segments made; 0 for any other piece or refusal, or where it stays refused.
        /// </summary>
        static int BuildAdjusted(EntityManager em, OsmStreetPiece piece, CrossSection section, RoadVerticalMode mode, float2 heights, Bezier3 curve)
        {
            if (!KeepsWhole(piece) || !Adjustable(s_FirstRefusal)) return 0;
            int created = s_FirstRefusal == RoadPlan.Problem.Water && mode == RoadVerticalMode.FollowTerrain
                ? BuildOverWater(em, piece, section, curve, gaps: true)
                : AdjustAndBuild(em, piece, section, mode, curve, PieceEnds(em, piece, heights, mode), s_FirstRefusal);
            if (created > 0 && s_Gaps == 0 && s_OverLimit == RoadPlan.Problem.None) s_Adjusted++;
            return created;
        }

        /// <summary>
        /// Adjusts a stretch of a piece refused for <paramref name="refusal"/>: the pier in its way moved, its free ends raised;
        /// and where that is not enough builds it over its limit. <paramref name="ends"/>: how high it stands at its ends.
        /// </summary>
        static int AdjustAndBuild(EntityManager em, OsmStreetPiece piece, CrossSection section, RoadVerticalMode mode, Bezier3 curve, float2 ends, RoadPlan.Problem refusal)
        {
            int created = 0;
            if (refusal == RoadPlan.Problem.Pier && RoadNetworkEditor.MovePiersFor(em, WithHeights(curve, ends), section, mode) > 0)
            {
                created = BuildAt(em, curve, section, mode, piece, ends);
                if (created > 0) return created;
                refusal = RoadNetworkEditor.LastRefusal;
            }

            float2 highest = ends;
            bool startFree = !JoinedHeight(em, new NVector2(curve.A.x, curve.A.z), out _), endFree = !JoinedHeight(em, new NVector2(curve.D.x, curve.D.z), out _);
            for (int tried = 0; tried < RaiseTries && mode.Elevates() && !mode.Tunnels(); tried++)
            {
                if (refusal != RoadPlan.Problem.Bridge && refusal != RoadPlan.Problem.CrossingHeight) break;
                float raise = RoadNetworkEditor.RaiseNeeded(RoadNetworkEditor.LastRefusedPlan, out float at);
                (float start, float end) = ImportLimits.Ends(raise, at, startFree, endFree);
                if (start <= 0f && end <= 0f) break;
                highest = new float2(ends.x + start, ends.y + end);
                created = BuildAt(em, curve, section, mode, piece, highest);
                if (created > 0) return created;
                refusal = RoadNetworkEditor.LastRefusal;
                if (Adjustable(refusal)) ends = highest;   // else too steep so high: built over its limit as it was
            }

            created = RoadNetworkEditor.WithImportThrough(() => BuildAt(em, curve, section, mode, piece, ends));
            // As mapped too low for any car under it: as high as it needs, if steeper than its grade.
            if (created == 0 && math.any(highest != ends)) created = RoadNetworkEditor.WithImportThrough(() => BuildAt(em, curve, section, mode, piece, highest));
            NoteBuiltOver(created);
            return created;
        }

        /// <summary>How far past the water's edge a bridge over it lands, and the shortest road on the ground left beside one, metres.</summary>
        const float BankReach = 12f, LeastOnGround = 2f * RoadSpec.MinSegmentLength;

        /// <summary>
        /// A road on the ground refused for water OSM does not tag as a bridge: a bridge over each wet stretch, from bank to
        /// bank (the banks are graded to their planned heights, <see cref="ImportHeights"/>), and the road on its ground between.
        /// <paramref name="gaps"/>: a stretch that stays refused is counted as a gap of the piece.
        /// </summary>
        static int BuildOverWater(EntityManager em, OsmStreetPiece piece, CrossSection section, Bezier3 curve, bool gaps)
        {
            float length = curve.Length();
            int steps = math.max(2, (int)math.ceil(length / 4f));
            var wet = new List<(float from, float to)>();
            for (int k = 0; k <= steps; k++)
            {
                float t = k / (float)steps;
                if (!MapSession.HasMap || !MapSession.Current.IsWater(curve.Position(t).xz)) continue;
                float from = t * length - BankReach, to = t * length + BankReach;
                if (from < LeastOnGround) from = 0f;
                if (length - to < LeastOnGround) to = length;
                if (wet.Count > 0 && from - wet[wet.Count - 1].to < LeastOnGround) wet[wet.Count - 1] = (wet[wet.Count - 1].from, to);
                else wet.Add((from, to));
            }

            if (wet.Count == 0) wet.Add((0f, length));   // the editor's samples found what these did not
            int created = 0;
            float done = 0f;
            foreach ((float from, float to) in wet)
            {
                if (from > done) created += Stretch(done, from, RoadVerticalMode.FollowTerrain);
                created += Stretch(from, to, RoadVerticalMode.ConstantSlopeElevated);
                done = to;
            }

            if (done < length) created += Stretch(done, length, RoadVerticalMode.FollowTerrain);
            if (created == 0 && gaps)
            {
                s_Straights = s_Gaps = 0;
                s_GapLength = 0f;
            }

            return created;

            int Stretch(float a, float d, RoadVerticalMode mode)
            {
                Bezier3 part = a <= 0f && d >= length ? curve : curve.Sub(a / length, d / length);
                var ends = new float2(EndHeight(em, new NVector2(part.A.x, part.A.z), 0), EndHeight(em, new NVector2(part.D.x, part.D.z), 0));
                int made = BuildAt(em, part, section, mode, piece, ends);
                if (made == 0 && RoadNetworkEditor.LastRefusal != RoadPlan.Problem.None)
                {
                    if (RoadNetworkEditor.LastRefusal == RoadPlan.Problem.Water) mode = RoadVerticalMode.ConstantSlopeElevated;
                    made = AdjustAndBuild(em, piece, section, mode, part, ends, RoadNetworkEditor.LastRefusal);
                }

                if (!gaps) return made;
                s_Straights++;
                if (made == 0 && RoadNetworkEditor.LastRefusal != RoadPlan.Problem.None) NoteGap(d - a);
                return made;
            }
        }

        /// <summary>
        /// The points a piece is laid straight between: its OSM points, for a motorway or trunk road without those so close
        /// that the straight to them is shorter than a road may be, each of which was a gap (#1238).
        /// </summary>
        static NVector2[] StraightPoints(OsmStreetPiece piece) =>
            KeepsWhole(piece) ? ImportLimits.Apart(piece.Points, RoadSpec.MinSegmentLength + 0.5f) : piece.Points;

        /// <summary>Notes a stretch of the piece being built that stayed refused (#1248): a gap, with the first one's reason.</summary>
        static void NoteGap(float length)
        {
            if (s_Gaps == 0)
            {
                s_GapProblem = RoadNetworkEditor.LastRefusal;
                s_GapDetail = RoadNetworkEditor.LastRefusalDetail;
            }

            s_Gaps++;
            s_GapLength += length;
        }

        /// <summary>
        /// One straight of a motorway or trunk piece, refused on its own, built over its limits so that no gap is left inside
        /// its way (#1238), on the even grade between the piece's ends, over water on a bridge. 0 where it stays refused.
        /// </summary>
        static int BuildStraightOver(EntityManager em, OsmStreetPiece piece, CrossSection section, RoadVerticalMode mode, float2 heights,
            NVector2 a, float alongA, NVector2 d, float alongD)
        {
            if (!KeepsWhole(piece)) return 0;
            Bezier3 line = Bezier3.Line(At(a), At(d));
            if (mode == RoadVerticalMode.FollowTerrain && RoadNetworkEditor.LastRefusal == RoadPlan.Problem.Water) return BuildOverWater(em, piece, section, line, gaps: false);
            float2 ends = PieceEnds(em, piece, heights, mode);
            float length = math.max(piece.EndAlong - piece.StartAlong, 0.01f);
            var at = new float2(math.lerp(ends.x, ends.y, math.saturate((alongA - piece.StartAlong) / length)),
                math.lerp(ends.x, ends.y, math.saturate((alongD - piece.StartAlong) / length)));
            return AdjustAndBuild(em, piece, section, mode, line, at, RoadNetworkEditor.LastRefusal);
        }

        /// <summary>Keeps the first limit a piece was built over, for the audit.</summary>
        static void NoteBuiltOver(int created)
        {
            if (created == 0 || s_OverLimit != RoadPlan.Problem.None) return;
            s_OverLimit = RoadNetworkEditor.LastOverLimit;
            s_OverLimitDetail = RoadNetworkEditor.LastOverLimitDetail;
        }

        /// <summary>The heights of a piece's two ends: on its bridge's or tunnel's even grade; on the ground, those of the nodes there, else as planned, else the ground's.</summary>
        static float2 PieceEnds(EntityManager em, OsmStreetPiece piece, float2 heights, RoadVerticalMode mode)
        {
            if (mode == RoadVerticalMode.FollowTerrain) return new float2(EndHeight(em, piece.A, 0), EndHeight(em, piece.D, 0));
            return new float2(Ground(piece.A) + Elevation(piece, heights, piece.A, piece.StartAlong, mode),
                Ground(piece.D) + Elevation(piece, heights, piece.D, piece.EndAlong, mode));
        }

        static Bezier3 WithHeights(Bezier3 curve, float2 ends)
        {
            curve.A.y = ends.x;
            curve.D.y = ends.y;
            return curve;
        }

        /// <summary>Builds a piece, or a straight of one, with its ends at the heights <paramref name="ends"/> where no node holds them.</summary>
        static int BuildAt(EntityManager em, Bezier3 curve, CrossSection section, RoadVerticalMode mode, OsmStreetPiece piece, float2 ends)
        {
            RoadShape shape = default;
            if (mode != RoadVerticalMode.FollowTerrain)
            {
                float lowest = mode.Tunnels() ? -RoadShape.MaxDepth : 0f;
                float startGround = Ground(new NVector2(curve.A.x, curve.A.z)), endGround = Ground(new NVector2(curve.D.x, curve.D.z));
                shape = new RoadShape(StyleOf(piece), math.clamp(ends.x - startGround, lowest, RoadShape.MaxElevation), math.clamp(ends.y - endGround, lowest, RoadShape.MaxElevation));
                // The ends' heights, so an end at two decks one over the other takes the one at its height (#925).
                curve.A.y = startGround + shape.StartElevation;
                curve.D.y = endGround + shape.EndElevation;
            }

            return RoadNetworkEditor.BuildRoad(em, curve, section, mode, TerraformContext.ScenarioEditor, out _, out _, null, TunnelLayout.Auto, shape, s_Created);
        }
    }
}
