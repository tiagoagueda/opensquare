using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>A long road just built over hills is cut in pieces whose curves keep near the ground (#1345, <see cref="CrestSplits"/>).</summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>
        /// Cuts each of the roads and tracks just built (<paramref name="built"/>, their ground graded and what was paid for them
        /// noted) that follows the terrain over more hills than one curve can, and puts the pieces in its place in the list.
        /// Returns how many more segments there are. Nothing else changes: the ground is as it was graded, the pieces share what
        /// was paid by their length, and their joints are what a road drawn in several clicks has. A road the ground
        /// does not carry all along, or between retaining walls, stays whole.
        /// </summary>
        public static int CutAtCrests(EntityManager em, List<Entity> built)
        {
            if (!MapSession.HasMap || built == null) return 0;
            var touched = new HashSet<Entity>();
            int before = built.Count;
            for (int i = built.Count - 1; i >= 0; i--)
            {
                List<Entity> pieces = CutAtCrests(em, built[i], touched);
                if (pieces == null) continue;
                built.RemoveAt(i);
                built.InsertRange(i, pieces);
            }

            if (touched.Count > 0) Commit(em, touched);
            return built.Count - before;
        }

        /// <summary>The pieces one road was cut into, in order along it; null when it stays whole.</summary>
        static List<Entity> CutAtCrests(EntityManager em, Entity segment, HashSet<Entity> touched)
        {
            if (!em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return null;
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            if (data.Vertical != RoadVerticalMode.FollowTerrain || em.HasComponent<LandmarkDeck>(segment) || IsWalled(em, segment)) return null;

            float3[] ground = RoadGrading.CurveProfile(data.Curve);
            for (int k = 1; k + 1 < ground.Length; k++)
            {
                if (MapSession.Current.IsWater(ground[k].xz)) return null;
                ground[k].y = MapSession.Current.HeightAt(ground[k].xz);
            }

            // Trains and trams keep to their track's own steepest grade; a road is as steep as its ground.
            CrossSection section = SegmentCrossSection.Read(em, segment);
            float most = section.Network == TrackNetwork.Road ? float.PositiveInfinity
                : RailSections.RailOf(section) is Core.Rail.RailCrossSection rail ? Core.Rail.RailRules.Current.MaxGradeOf(rail)
                : RoadEngineering.MaxGrade(section.Class, section.Link);
            List<Bezier3> curves = CrestSplits.Pieces(data.Curve, ground, most, out List<float> cuts);
            if (curves == null) return null;

            // Cut from its start on, each time what is left of it.
            var pieces = new List<Entity>();
            Entity rest = segment;
            float done = 0f;
            foreach (float cut in cuts)
            {
                Entity node = SplitSegment(em, rest, (cut - done) / (1f - done), touched);
                foreach (NodeSegment arm in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
                {
                    if (em.GetComponentData<RoadSegment>(arm.Segment).End == node) pieces.Add(arm.Segment);
                    else rest = arm.Segment;
                }

                done = cut;
            }

            pieces.Add(rest);

            // Each is given its fitted heights: at a joint the two run on at one slope.
            float metres = 0f;
            for (int i = 0; i < pieces.Count; i++)
            {
                RoadSegment piece = em.GetComponentData<RoadSegment>(pieces[i]);
                piece.Curve.B.y = curves[i].B.y;
                piece.Curve.C.y = curves[i].C.y;
                piece.Length = piece.Curve.Length();
                metres += piece.Length;
                em.SetComponentData(pieces[i], piece);
            }

            // What was paid for the whole is theirs by length, to the cent.
            float upTo = 0f;
            long given = 0;
            foreach (Entity piece in pieces)
            {
                if (!em.HasComponent<RoadBuilt>(piece)) continue;
                RoadBuilt paid = em.GetComponentData<RoadBuilt>(piece);
                if (paid.PaidCents <= 0) continue;
                float length = em.GetComponentData<RoadSegment>(piece).Length;
                upTo += length;
                long share = (long)math.round(paid.PaidCents * (double)(upTo / metres)) - given;
                given += share;
                paid.PaidCents = share;
                paid.PaidMetres = length;
                em.SetComponentData(piece, paid);
            }

            return pieces;
        }
    }
}
