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
    /// The heights a batch of the city import builds its railways, road bridges, motorways and trunk roads at
    /// (<see cref="ImportHeightPlan"/>, issues #1101, #1104, #1105, #1113, #1254): worked out from the
    /// map and the nodes already built when the batch is applied, so every machine gets the same.
    /// Before the batch's pieces are built, the ground at the ends of its railways, motorways and trunk
    /// roads on the ground is set to their planned height (a pad of a few metres, as a track bed graded there); a
    /// bridge's ends take the plan's height (<see cref="TryPlanned"/>). A motorway's or trunk road's piece on the ground
    /// has the ground along its whole planned line graded to it first (#1254, <see cref="ImportHeightPlan.Beds"/>), as
    /// the road editor grades a player's road: cuttings and embankments. Before all of it, the humps roofs make under
    /// ordinary streets are graded away (#1319, <see cref="ImportStreetGround"/>). Part of <see cref="ImportStreetsCommand"/>.
    /// </summary>
    public static class ImportHeights
    {
        /// <summary>How far along the track a pad reaches each way from a railway's end, and how far to each side of it, metres.</summary>
        public const float PadReach = 4f, PadHalfWidth = 3f;

        /// <summary>How far to each side of a motorway's or trunk road's end its pad reaches, metres (#1254): a carriageway, not a track.</summary>
        public const float RoadPadHalfWidth = 6f;

        /// <summary>A road node already built this far above or below the ground under it stands on a structure, metres.</summary>
        public const double OffGround = 2.0;

        /// <summary>The batch being applied's plan; null outside one.</summary>
        static ImportHeightPlan s_Plan;

        /// <summary>The last batch's plan, for tests.</summary>
        public static ImportHeightPlan Last => s_Plan;

        /// <summary>
        /// Plans the batch's heights and sets the ground at its railways' ends to them. Called once
        /// per batch, before its first piece is built.
        /// </summary>
        public static void Prepare(EntityManager em, IReadOnlyList<OsmStreetPiece> pieces, OsmStreetSections sections)
        {
            s_Plan = null;
            if (!MapSession.HasMap || pieces == null || pieces.Count == 0 || sections == null) return;
            TerrainMap map = MapSession.Current;
            var grades = new Dictionary<OsmStreetProfile, double>();
            var rules = new ImportHeightPlan.Rules
            {
                Ground = (x, z) => map.HeightAt(new float2((float)x, (float)z)),
                Existing = (x, z) =>
                {
                    Entity node = RoadNetworkEditor.FindNode(em, new float3((float)x, 0f, (float)z), ImportStreetsCommand.JoinRadius);
                    return node == Entity.Null ? (double?)null : em.GetComponentData<RoadNode>(node).Position.y;
                },
                MaxGrade = piece =>
                {
                    if (grades.TryGetValue(piece.Profile, out double grade)) return grade;
                    // Tram track of its own is planned within its trams' grade (#1327), not its street class's.
                    grade = OsmStreetSections.IsTramTrack(piece.Profile) ? Core.Rail.RailRules.Current.MaxGradeOf(piece.Profile.Rail) : GradeOf(sections.For(piece.Profile));
                    grades[piece.Profile] = grade;
                    return grade;
                },
                LiftPerLevel = _ => LiftOfALevel(),
            };

            // First the roofs' humps go from under the ordinary streets (#1319), so the plan reads the ground they leave.
            long roofs = ImportPhases.Start();
            // A node already built well off the ground stands on a viaduct or in a cutting's tunnel mouth: the
            // streets meeting it keep the ground under them, as the plan builds them up or down to it (#1350).
            double? NodeOnTheGround(double x, double z)
            {
                if (!(rules.Existing(x, z) is double built)) return null;
                return System.Math.Abs(built - rules.Ground(x, z)) > OffGround ? double.NaN : built;
            }

            foreach (ImportStreetGround.Cut cut in ImportStreetGround.Make(pieces, rules.Ground, NodeOnTheGround).Cuts)
            {
                var line = new float3[cut.X.Length];
                for (int k = 0; k < line.Length; k++) line[k] = new float3((float)cut.X[k], (float)cut.Height[k], (float)cut.Z[k]);
                RoadGrading.GradeProfile(map, line, null, (float)cut.HalfWidth, TerraformContext.ScenarioEditor, apply: true);
            }

            ImportPhases.Stop("batch: roofs taken out from under streets", roofs);
            s_Plan = ImportHeightPlan.Make(pieces, rules);

            // Each motorway's and trunk road's piece on the ground keeps to its planned line between its ends too (#1254):
            // the ground is graded to it where it stands off it, so the road editor, which follows the ground, finds it there.
            long phase = ImportPhases.Start();
            foreach (ImportHeightPlan.Bed bed in s_Plan.Beds)
            {
                foreach ((int from, int to) in ImportHeightPlan.GradedRuns(bed, rules))
                {
                    var line = new float3[to - from + 1];
                    for (int k = from; k <= to; k++) line[k - from] = new float3((float)bed.X[k], (float)bed.Height[k], (float)bed.Z[k]);
                    RoadGrading.GradeProfile(map, line, null, RoadPadHalfWidth, TerraformContext.ScenarioEditor, apply: true);
                }
            }

            ImportPhases.Stop("batch: motorway and trunk beds graded to their planned heights", phase);
            foreach (ImportHeightPlan.Pad pad in s_Plan.Pads)
            {
                float y = (float)pad.Height;
                var at = new float2((float)pad.X, (float)pad.Z);
                var along = new float2((float)pad.DirX, (float)pad.DirZ) * PadReach;
                // At a bridge's, lifted street's or tunnel's end the pad reaches along the piece only, not under the deck (#1254).
                float3[] profile = pad.Abutment
                    ? new[] { new float3(at.x, y, at.y), new float3(at.x + along.x, y, at.y + along.y) }
                    : new[]
                    {
                        new float3(at.x - along.x, y, at.y - along.y),
                        new float3(at.x, y, at.y),
                        new float3(at.x + along.x, y, at.y + along.y),
                    };

                RoadGrading.GradeProfile(map, profile, null, pad.Road ? RoadPadHalfWidth : PadHalfWidth, TerraformContext.ScenarioEditor, apply: true);
            }
        }

        /// <summary>The planned height of a piece's end at <paramref name="p"/>, false where the batch's plan has none.</summary>
        public static bool TryPlanned(NVector2 p, out float height)
        {
            height = 0f;
            if (s_Plan == null || !s_Plan.TryGet(p.X, p.Y, out double planned)) return false;
            height = (float)planned;
            return true;
        }

        /// <summary>The grade a section may climb, as the road editor holds it to: a railway its kind's, a road its class's (a slip road its class's link grade, #1244).</summary>
        static double GradeOf(CrossSection section)
        {
            if (section == null) return RoadEngineering.MaxGrade(RoadClass.Local);
            return RailSections.RailOf(section) is Core.Rail.RailCrossSection rail
                ? Core.Rail.RailRules.Current.MaxGradeOf(rail)
                : RoadEngineering.MaxGrade(section.Class, section.Link); // a slip road its own (#1244)
        }

        /// <summary>How high a lifted street stands over the ground per level, as the import has it: the most any road needs below a deck, the deck, and a margin.</summary>
        static float LiftOfALevel()
        {
            float clearance = 0f;
            for (int c = 0; c <= (int)RoadClass.Trunk; c++) clearance = math.max(clearance, RoadEngineering.MinClearance((RoadClass)c));
            return clearance + RoadEngineering.DeckDepth + 0.5f;
        }
    }
}
