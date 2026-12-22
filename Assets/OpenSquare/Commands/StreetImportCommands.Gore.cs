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
    /// No one-sided gore after a refusal (#1245, also #1212 and #1232). The first piece built on an edge fixes the heights
    /// at its joined ends, so a later piece may find its ends at heights it cannot join within its grade; refused, it left
    /// the gore it starts or ends at with arms on one side only, and cars stopped there. A road piece the editor refuses
    /// for an engineering reason (too steep, a curve too tight), after the usual fallbacks:
    /// <list type="number">
    /// <item>is tried once more with its free end re-planned from its joined end (<see cref="ImportGores.FreeEndHeight"/>):
    /// as near its planned height as its grade reaches, on a structure or in a cutting as far as needed;</item>
    /// <item>still refused, it is built as mapped over its limit (<see cref="RoadNetworkEditor.WithImportOverLimit{T}"/>),
    /// and the audit warns (<c>import-built-over-limit</c>, with the grade or radius and the limit);</item>
    /// <item>still refused, it was a real clash (a road already there; for other than motorways and trunk roads, whose
    /// limits StreetImportCommands.Limits.cs lets through, also a pier): a node it leaves with car arms on one side
    /// only is reported (<c>import-gap</c>).</item>
    /// </list>
    /// Railways keep their kinds' limits. Part of <see cref="ImportStreetsCommand"/>.
    /// </summary>
    public sealed partial class ImportStreetsCommand
    {
        /// <summary>Road pieces built after their free end was re-planned from their joined end (#1245).</summary>
        public int Replanned { get; private set; }

        /// <summary>Road pieces built as mapped over a limit (#1245; a motorway's or trunk road's any, #1238); counted in <see cref="Built"/>.</summary>
        public int OverLimitBuilt { get; private set; }

        /// <summary>Nodes a refused piece left with car arms on one side only (#1245).</summary>
        public int GoreGaps { get; private set; }

        /// <summary>The pieces this batch built over their limits, with the limit in <see cref="StreetRefusal.First"/>; filled while <see cref="KeepRefusals"/>.</summary>
        [Net.NotSent] public List<StreetRefusal> OverLimit { get; private set; } = new List<StreetRefusal>();

        /// <summary>The refused pieces that left a node one-sided, at that node's end (<see cref="StreetRefusal.AX"/>); filled while <see cref="KeepRefusals"/>.</summary>
        [Net.NotSent] public List<StreetRefusal> Gaps { get; private set; } = new List<StreetRefusal>();

        /// <summary>The road pieces this batch refused whole, in order, with why, for <see cref="CheckGores"/>.</summary>
        [Net.NotSent] List<StreetRefusal> m_RefusedRoads = new List<StreetRefusal>();

        // The piece being built: the limit it was built over, and why (none when it kept to its limits).
        static RoadPlan.Problem s_OverLimit;
        static string s_OverLimitDetail;

        // Pieces of the batch being applied built with their free end re-planned, for Replanned.
        static int s_Replanned;

        /// <summary>Whether a refusal is an engineering limit an imported road may be built over (#1245), not a clash with what stands there.</summary>
        public static bool Engineering(RoadPlan.Problem refusal) =>
            refusal == RoadPlan.Problem.TooSteep || refusal == RoadPlan.Problem.TooTightCurve;

        /// <summary>
        /// What is tried for a road piece the fallbacks left refused for an engineering reason (#1245): its free end
        /// re-planned, then the piece as mapped over its limit. Returns the segments made; 0 leaves it refused.
        /// </summary>
        static int BuildOverLimits(EntityManager em, OsmStreetPiece piece, CrossSection section, RoadVerticalMode mode, float2 heights, Bezier3 curve)
        {
            if (piece.Profile == null || (piece.Profile.Rail != null && !OsmStreetSections.IsTramTrack(piece.Profile))) return 0;   // railways keep their kinds' limits; tram track (#1327) is built as mapped
            bool whole = KeepsWhole(piece);   // a motorway or trunk road: over any limit it may be built over (#1238)
            if (!Engineering(s_FirstRefusal) && !Engineering(RoadNetworkEditor.LastRefusal)) return 0;

            long phase = ImportPhases.Start();
            int created = BuildReplanned(em, piece, section, mode, heights, curve);
            ImportPhases.Stop("piece: free end re-planned", phase);
            if (created > 0)
            {
                s_Replanned++;
                return created;
            }

            phase = ImportPhases.Start();
            System.Func<int> asMapped = () => Build(em, curve, section, mode, piece, heights, piece.A, piece.StartAlong, piece.D, piece.EndAlong);
            created = whole ? RoadNetworkEditor.WithImportThrough(asMapped) : RoadNetworkEditor.WithImportOverLimit(asMapped);
            ImportPhases.Stop("piece: built over its limit", phase);
            NoteBuiltOver(created);

            return created;
        }

        /// <summary>
        /// A piece with one end joined and the other free (#1245), tried with the free end as near its planned height (the
        /// ground, or its bridge's or tunnel's even grade) as its grade reaches from the joined end: on a structure where that
        /// is above the ground, in a cutting or tunnel where below. Both ends joined, the straight grade between them was the
        /// first try; neither joined, there is no height to plan from. Returns the segments made.
        /// </summary>
        static int BuildReplanned(EntityManager em, OsmStreetPiece piece, CrossSection section, RoadVerticalMode mode, float2 heights, Bezier3 curve)
        {
            bool startJoins = JoinedHeight(em, piece.A, out float startHeight);
            bool endJoins = JoinedHeight(em, piece.D, out float endHeight);
            if (startJoins == endJoins) return 0;

            Bezier3 level = curve;   // its length along the ground: the editor's grade is the rise over it
            level.A.y = level.B.y = level.C.y = level.D.y = 0f;
            float flat = level.Length();
            NVector2 free = startJoins ? piece.D : piece.A;
            float ground = Ground(free);
            float planned = mode == RoadVerticalMode.FollowTerrain
                ? ground
                : ground + Elevation(piece, heights, free, startJoins ? piece.EndAlong : piece.StartAlong, mode);
            float height = ImportGores.FreeEndHeight(startJoins ? startHeight : endHeight, planned, flat, MaxGradeOf(section), SteepMargin);
            float elevation = math.clamp(height - ground, -RoadShape.MaxDepth, RoadShape.MaxElevation);

            RoadVerticalMode shaped = elevation >= 0f ? RoadVerticalMode.ConstantSlopeElevated : RoadVerticalMode.ConstantSlopeTunnel;
            var shape = new RoadShape(StyleOf(piece), startJoins ? 0f : elevation, startJoins ? elevation : 0f);
            curve.A.y = startJoins ? startHeight : ground + elevation;
            curve.D.y = startJoins ? ground + elevation : endHeight;
            return RoadNetworkEditor.BuildRoad(em, curve, section, shaped, TerraformContext.ScenarioEditor, out _, out _, null, TunnelLayout.Auto, shape, s_Created);
        }

        /// <summary>What the audit is told about a piece built over its limit (#1245): the limit, and the numbers.</summary>
        static StreetRefusal OverLimitOf(OsmStreetPiece piece)
        {
            StreetRefusal r = RefusalOf(piece);
            r.First = r.Last = s_OverLimit;
            r.FirstDetail = r.LastDetail = s_OverLimitDetail;
            return r;
        }

        /// <summary>Notes a road piece refused whole, with why, whose ends <see cref="CheckGores"/> then looks at.</summary>
        void NoteRefusedRoad(OsmStreetPiece piece)
        {
            if (piece.Profile == null || piece.Profile.Rail != null) return;
            m_RefusedRoads ??= new List<StreetRefusal>();
            m_RefusedRoads.Add(RefusalOf(piece));
        }

        /// <summary>
        /// Reports each node a refused road piece leaves with car arms on one side only (#1245): two or more, all one way,
        /// all arriving or all leaving. The piece was refused for a clash (its engineering limits were let through),
        /// so the gap is reported, not hidden. In the order the pieces came, each node once.
        /// </summary>
        void CheckGores(EntityManager em)
        {
            if (m_RefusedRoads == null || m_RefusedRoads.Count == 0) return;
            var seen = new HashSet<Entity>();
            var arms = new List<GoreArm>();
            foreach (StreetRefusal refused in m_RefusedRoads)
            {
                CheckGore(em, refused, false, seen, arms);
                CheckGore(em, refused, true, seen, arms);
            }

            m_RefusedRoads.Clear();
        }

        void CheckGore(EntityManager em, StreetRefusal refused, bool atEnd, HashSet<Entity> seen, List<GoreArm> arms)
        {
            var end = atEnd ? new NVector2(refused.DX, refused.DZ) : new NVector2(refused.AX, refused.AZ);
            Entity node = RoadNetworkEditor.FindNode(em, At(end), JoinRadius);
            if (node == Entity.Null || !seen.Add(node) || !em.HasBuffer<NodeSegment>(node)) return;
            ArmsOf(em, node, arms);
            GoreSides sides = ImportGores.Sides(arms);
            if (sides == GoreSides.Through) return;
            GoreGaps++;
            if (!KeepRefusals) return;
            int cars = 0;
            foreach (GoreArm arm in arms)
            {
                if (arm.Vehicles) cars++;
            }

            // The node's end of the piece first: where the gap is.
            StreetRefusal r = refused;
            if (atEnd)
            {
                r.AX = refused.DX;
                r.AZ = refused.DZ;
                r.DX = refused.AX;
                r.DZ = refused.AZ;
            }

            RoadPlan.Problem why = refused.First != RoadPlan.Problem.None ? refused.First : refused.Last;
            string detail = refused.First != RoadPlan.Problem.None ? refused.FirstDetail : refused.LastDetail;
            r.First = r.Last = why;
            r.FirstDetail = r.LastDetail = cars + " car arms, all " + (sides == GoreSides.OnlyArriving ? "arriving" : "leaving") +
                                           "; the piece on was refused: " + why + (detail != null ? " (" + detail + ")" : string.Empty);
            Gaps.Add(r);
        }

        /// <summary>The car arms of a node, one way or not, and which way (forward lanes run from a segment's start to its end).</summary>
        static void ArmsOf(EntityManager em, Entity node, List<GoreArm> arms)
        {
            arms.Clear();
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (!em.Exists(s.Segment)) continue;
                CrossSection section = SegmentCrossSection.Read(em, s.Segment);
                bool vehicles = section.Has(LaneType.Driving) || section.Has(LaneType.Bus);
                bool forward = section.Count(LaneType.Driving, LaneDirection.Forward) > 0;
                RoadSegment data = em.GetComponentData<RoadSegment>(s.Segment);
                arms.Add(new GoreArm(vehicles, section.IsOneWay, forward ? data.End == node : data.Start == node));
            }
        }
    }
}
