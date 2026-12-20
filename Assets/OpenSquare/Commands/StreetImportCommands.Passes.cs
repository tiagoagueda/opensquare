using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// A street on the ground that passes under a bridge already built (issues #1205, #1206): the ground there may have been
    /// raised since the batch's heights were planned, for the bridge's approaches beside it, or be the surface model's
    /// own picture of the bridge. It is dug along the street until the street fits under the deck, just before the street is
    /// built. Part of <see cref="ImportStreetsCommand"/>.
    /// </summary>
    public sealed partial class ImportStreetsCommand
    {
        /// <summary>How far apart the ground is read along a street that passes under a deck, metres.</summary>
        const float DigStep = 4f;

        /// <summary>Digs the ground along a piece laid on it where a deck it passes under leaves it too little room.</summary>
        static void DigUnderDecks(EntityManager em, OsmStreetPiece piece, CrossSection section)
        {
            if (piece.Passes == null || section == null || !MapSession.HasMap || ModeOf(piece) != RoadVerticalMode.FollowTerrain) return;
            var curve = new Bezier3(At(piece.A), At(piece.B), At(piece.C), At(piece.D));
            List<ImportPasses.Deck> decks = RoadNetworkEditor.DecksPassedUnder(em, curve, piece.Passes, section.Class);
            if (decks == null) return;

            TerrainMap map = MapSession.Current;
            float length = curve.Length();
            int steps = math.max(2, (int)math.ceil(length / DigStep));
            var along = new float[steps + 1];
            var ground = new float[steps + 1];
            var line = new float3[steps + 1];
            for (int k = 0; k <= steps; k++)
            {
                along[k] = length * k / steps;
                line[k] = curve.Position(k / (float)steps);
                ground[k] = map.HeightAt(line[k].xz);
            }

            float[] dug = ImportPasses.Dug(along, ground, decks, MaxGradeOf(section));
            if (dug == null) return;
            for (int from = 0; from <= steps; from++)
            {
                if (!Cut(from)) continue;
                int to = from;
                while (to < steps && Cut(to + 1)) to++;
                // A point of the ground as it is each side, so the cutting meets it.
                int a = math.max(0, from - 1), d = math.min(steps, to + 1);
                var run = new float3[d - a + 1];
                for (int k = a; k <= d; k++) run[k - a] = new float3(line[k].x, dug[k], line[k].z);
                RoadGrading.GradeProfile(map, run, null, section.HalfWidth, TerraformContext.ScenarioEditor, apply: true,
                    keep: ImportHeights.KeptAlong(em, run, section.HalfWidth));
                from = to;
            }

            bool Cut(int k) => dug[k] < ground[k] && !map.IsWater(line[k].xz);
        }
    }
}
