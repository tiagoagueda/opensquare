using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Builds a path drawn freehand (issue #701; <see cref="FreePaths"/>): its pieces end to end, each
    /// priced, paid and joined to what it meets like one drawn with the road tool
    /// (<see cref="BuildRoadCommand"/>), following the ground. Only roads of the footway class: paths,
    /// trails, cycle routes, stairs. Refused whole when the city cannot pay for it; a piece that cannot
    /// be built where it runs is left out, and <see cref="Reason"/> says so.
    /// </summary>
    public sealed class BuildFreePathCommand : ISimCommand, IGovernedCommand, IIssuedCommand, IValidatedCommand, Core.Notifications.ICommandOutcome
    {
        public readonly Bezier3[] Pieces;

        /// <summary>The path's cross-section; null for the footpath.</summary>
        public readonly CrossSection Section;
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public int SegmentsCreated { get; private set; }

        /// <summary>Pieces that could not be built.</summary>
        public int PiecesRefused { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>Why it was not built, or not all of it (marked for translation, or translated), or null.</summary>
        public string Reason { get; private set; }

        public bool DidSomething => SegmentsCreated > 0;

        /// <summary>Points on each new segment, for undo (issue #484).</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>Where it split an older road, for undo to join it again (#1604).</summary>
        public float3[] UndoSplits { get; private set; } = System.Array.Empty<float3>();

        public string Permission => RoadCosts.PermissionFor(Section ?? Footpath, Permissions.RoadsBuild);

        static CrossSection Footpath => RoadPresets.Get(RoadPresets.Footpath);

        public BuildFreePathCommand(Bezier3[] pieces, CrossSection section = null) : this(pieces, section, GameSession.TerraformContext)
        {
        }

        public BuildFreePathCommand(Bezier3[] pieces, CrossSection section, TerraformContext context)
        {
            Pieces = pieces;
            Section = section?.Clone();
            Context = context;
        }

        /// <summary>Whether a road may be drawn freehand: a path for walking or cycling.</summary>
        public static bool Takes(CrossSection section) => section != null && section.Class == RoadClass.Footway && section.Network == TrackNetwork.Road;

        public string Validate()
        {
            string problem = CommandLimits.Count("Pieces", Pieces, FreePaths.MaxPieces, nullable: false);
            if (problem != null) return problem;
            if (Pieces.Length == 0) return "Pieces is empty";
            if (Section != null && !Takes(Section)) return "Section is not a path";
            foreach (Bezier3 piece in Pieces)
            {
                problem = new BuildRoadCommand(piece, Context).Validate();
                if (problem != null) return problem;
            }

            return null;
        }

        /// <summary>What the municipality would pay for the pieces, each with its earthworks; 0 in the scenario editor.</summary>
        public static long BillCents(EntityManager em, IReadOnlyList<Bezier3> pieces, CrossSection section, TerraformContext context,
            List<Core.Forestry.ForestStands.Felling> wood = null)
        {
            section ??= Footpath;
            long cents = 0;
            wood ??= new List<Core.Forestry.ForestStands.Felling>();
            foreach (Bezier3 piece in pieces)
            {
                cents += RoadBills.RoadCents(em, piece, section, RoadVerticalMode.FollowTerrain, context, out Core.Forestry.ForestStands.Felling felled);
                wood.Add(felled);
            }

            return math.max(0L, cents - Simulation.Zoning.WoodlandWorks.SharedCents(wood));   // #1823
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            CrossSection section = Section ?? Footpath;
            if (Pieces == null || Pieces.Length == 0 || !Takes(section)) return;
            if (Context != TerraformContext.ScenarioEditor)
            {
                var wood = new List<Core.Forestry.ForestStands.Felling>();
                long bill = BillCents(entityManager, Pieces, section, Context, wood);
                if (FellingPermit.Refuse(Issuer, wood.ToArray()) is string permit)   // the whole path is one work (#1823)
                {
                    Reason = permit;
                    return;
                }

                if (!RoadCharges.CanAfford(RoadCosts.OwnerOf(section), bill))
                {
                    Reason = RoadCharges.Refuse(entityManager, Issuer, Translations.Mark("The city cannot afford this path."));
                    return;
                }
            }

            var points = new List<float3>();
            var splits = new List<float3>();
            string first = null;
            foreach (Bezier3 piece in Pieces)
            {
                var road = new BuildRoadCommand(piece, Context, section) { Issuer = Issuer };
                road.Apply(entityManager, tick);
                SegmentsCreated += road.SegmentsCreated;
                CostCents += road.CostCents;
                points.AddRange(road.UndoPoints);
                splits.AddRange(road.UndoSplits);
                if (road.SegmentsCreated > 0) continue;
                PiecesRefused++;
                first ??= road.Reason;
            }

            UndoPoints = points.ToArray();
            UndoSplits = splits.ToArray();
            if (PiecesRefused > 0) Reason = SegmentsCreated == 0 && first != null ? first : Translations.Mark("Part of the path could not be built.");
        }
    }
}
