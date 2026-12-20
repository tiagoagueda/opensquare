using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Commands
{
    /// <summary>
    /// A street on the ground that passes over a sunk one where that one, on its way up from its tunnel, lies in an open cutting
    /// (issue #1205). The sunk street is built first, so the street over it found its ground dug away: it dived into the
    /// cutting, to the sunk street's lanes, and was refused, or lay across them. A deck carries it from bank to bank at
    /// its own height, and the rest of it lies on the ground. Part of <see cref="ImportStreetsCommand"/>.
    /// </summary>
    public sealed partial class ImportStreetsCommand
    {
        /// <summary>How far apart the ground is read along a street that passes over a cutting, at most, metres.</summary>
        const float CutStep = 2f;

        /// <summary>
        /// Builds a piece on the ground with a deck over each cutting it passes over. 0 where it passes over none, or where
        /// the decks are refused: it is then built as any other piece.
        /// </summary>
        static int BuildOverCuts(EntityManager em, OsmStreetPiece piece, CrossSection section, Bezier3 curve)
        {
            if (piece.Passes == null || section == null || !MapSession.HasMap) return 0;
            bool over = false;
            foreach (OsmStreetPass pass in piece.Passes) over |= pass.Over;
            if (!over) return 0;

            float length = curve.Length();
            int steps = math.max(2, (int)math.ceil(length / CutStep));
            var ends = new float2(EndHeight(em, piece.A, 0), EndHeight(em, piece.D, 0));
            var line = new float[steps + 1];
            var ground = new float[steps + 1];
            for (int k = 0; k <= steps; k++)
            {
                float t = k / (float)steps;
                line[k] = LineAt(piece, ends, t);
                ground[k] = MapSession.Current.HeightAt(curve.Position(t).xz);
            }

            List<ImportPasses.Cut> cuts = RoadNetworkEditor.CutsPassedOver(em, curve, piece.Passes, t => LineAt(piece, ends, t));
            if (cuts == null) return 0;

            int created = 0;
            List<(float From, float To)> decks = ImportPasses.Decked(ground, line, length / steps, cuts, LeastOnGround);
            // The decks first: the road on the ground each side then ends on them, not in the cutting.
            foreach ((float from, float to) in decks) created += Deck(from, to);
            if (created == 0) return 0;
            float done = 0f;
            foreach ((float from, float to) in decks)
            {
                if (from > done) created += OnGround(done, from);
                done = to;
            }

            if (done < length) created += OnGround(done, length);
            return created;

            int Deck(float a, float d)
            {
                Bezier3 part = Part(a, d);
                var at = new float2(LineAt(piece, ends, a / length), LineAt(piece, ends, d / length));
                int made = BuildAt(em, part, section, RoadVerticalMode.ConstantSlopeElevated, piece, at);
                if (made > 0 || RoadNetworkEditor.LastRefusal == RoadPlan.Problem.None) return made;
                s_FirstRefusal = RoadNetworkEditor.LastRefusal;
                s_FirstDetail = RoadNetworkEditor.LastRefusalDetail;
                // Whatever its class: refused, it would cut the streets it joins (#1238).
                return AdjustAndBuild(em, piece, section, RoadVerticalMode.ConstantSlopeElevated, part, at, s_FirstRefusal);
            }

            int OnGround(float a, float d)
            {
                Bezier3 part = Part(a, d);
                int made = BuildAt(em, part, section, RoadVerticalMode.FollowTerrain, piece, default);
                if (made == 0 && RoadNetworkEditor.LastRefusal != RoadPlan.Problem.None)
                {
                    var at = new float2(EndHeight(em, new NVector2(part.A.x, part.A.z), 0), EndHeight(em, new NVector2(part.D.x, part.D.z), 0));
                    made = AdjustAndBuild(em, piece, section, RoadVerticalMode.FollowTerrain, part, at, RoadNetworkEditor.LastRefusal);
                }

                s_Straights++;
                if (made == 0 && RoadNetworkEditor.LastRefusal != RoadPlan.Problem.None) NoteGap(d - a);
                return made;
            }

            Bezier3 Part(float a, float d) => a <= 0f && d >= length ? curve : curve.Sub(a / length, d / length);
        }

        /// <summary>The height a piece on the ground is to stand at by a fraction of its length: as planned (#1207), between the heights its ends have.</summary>
        static float LineAt(OsmStreetPiece piece, float2 ends, float t)
        {
            float[] planned = piece.Heights;
            float even = math.lerp(ends.x, ends.y, t);
            if (planned == null || planned.Length < 2) return even;
            float at = math.saturate(t) * (planned.Length - 1);
            int k = math.min(planned.Length - 2, (int)at);
            return even + math.lerp(planned[k], planned[k + 1], at - k) - math.lerp(planned[0], planned[planned.Length - 1], t);
        }
    }
}
