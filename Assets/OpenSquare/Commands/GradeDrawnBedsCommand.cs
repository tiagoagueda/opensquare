using System.Collections.Generic;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Grades the ground under some of an import's motorways where they are drawn beyond their beds (#1205, #1207, #1238),
    /// once all its streets stand (<see cref="ImportStreetsCommand.BedsToCome"/>). On a big map there are thousands of such
    /// stretches, so the import sends them a few at a time; only their number depends on the sender's speed. The stretches are
    /// worked out once, where they are sent from, and travel in the command with those beside them, so every machine grades
    /// the same ground in the same order, one that joins half-way included.
    /// </summary>
    public sealed class GradeDrawnBedsCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        /// <summary>The stretches to grade, in order.</summary>
        public readonly IReadOnlyList<RoadNetworkEditor.DrawnStrip> Beds;

        /// <summary>The others of the whole import that may meet them, whose ground stays as it is (<see cref="RoadNetworkEditor.DrawnBeside"/>).</summary>
        public readonly IReadOnlyList<RoadNetworkEditor.DrawnStrip> Beside;

        /// <summary>More of them follow; the last one ends the import's hold (<see cref="RoadImport"/>).</summary>
        public readonly bool MoreToCome;

        /// <summary>How long applying this took on this machine, seconds: for the size of the next only, never sent.</summary>
        [Net.NotSent] public double ApplySeconds { get; private set; }

        public string Permission => Permissions.StateRoads;

        public GradeDrawnBedsCommand(IReadOnlyList<RoadNetworkEditor.DrawnStrip> beds, IReadOnlyList<RoadNetworkEditor.DrawnStrip> beside, bool moreToCome)
        {
            Beds = beds ?? new List<RoadNetworkEditor.DrawnStrip>();
            Beside = beside ?? new List<RoadNetworkEditor.DrawnStrip>();
            MoreToCome = moreToCome;
        }

        public string Validate() => Problem("Beds", Beds) ?? Problem("Beside", Beside);

        static string Problem(string what, IReadOnlyList<RoadNetworkEditor.DrawnStrip> strips)
        {
            if (strips == null) return $"{what} is missing";
            foreach (RoadNetworkEditor.DrawnStrip strip in strips)
            {
                KeptBeds.Strip bed = strip?.Bed;
                if (bed?.X == null || bed.Y == null || bed.Z == null || bed.X.Length < 2 || bed.Y.Length != bed.X.Length || bed.Z.Length != bed.X.Length)
                {
                    return $"{what} has a stretch without a line";
                }

                if (!(bed.HalfWidth > 0f && bed.HalfWidth <= MaxHalfWidth)) return $"{what} has a stretch {bed.HalfWidth * 2f} m wide";
            }

            return null;
        }

        /// <summary>Wider than any road, metres.</summary>
        const float MaxHalfWidth = 100f;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long phase = ImportPhases.Start();
            try
            {
                RoadNetworkEditor.WithSpatialIndex(entityManager, () =>
                {
                    var all = new List<RoadNetworkEditor.DrawnStrip>(Beside);
                    all.AddRange(Beds);
                    RoadNetworkEditor.GradeDrawnBeds(entityManager, Beds, all);
                    if (!MoreToCome)
                    {
                        // With the last of them, once all the ground is graded: the walls where two of the roads lie side by side
                        // at different heights (#1205, RoadNetworkEditor.SideWalls.cs), as an import with no beds to send builds them.
                        long walls = ImportPhases.Start();
                        RoadNetworkEditor.BuildSideWalls(entityManager);
                        ImportPhases.Stop("import: walls between roads at different heights", walls);
                    }

                    return 0;
                }, keep: MoreToCome);
            }
            finally
            {
                if (MoreToCome) RoadImport.Hold(entityManager, tick);
                else RoadImport.Release(entityManager);
                ImportPhases.Stop("import: beds graded where the roads are drawn", phase);
                ApplySeconds = clock.Elapsed.TotalSeconds;
            }
        }
    }
}
