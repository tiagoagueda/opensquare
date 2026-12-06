using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Electrifies the railway nearest a point, or takes its power off (issue
    /// #435): the stretch is rebuilt as the railway preset like its own with
    /// <see cref="To"/> (<see cref="TrackElectrification.Section"/>), through
    /// the same rebuild, permissions and prices as any change of a road's
    /// cross-section (<see cref="SetCrossSectionCommand"/>): the owner pays
    /// for the masts and wires, a state railway is the state's to change.
    /// Refused, with <see cref="Reason"/>, where there is no railway or the
    /// ruleset does not offer its kind that power.
    /// </summary>
    public sealed class SetTrackElectrificationCommand : ISimCommand, IWorldGovernedCommand, IMultiGovernedCommand, IIssuedCommand
    {
        public readonly float3 Point;
        public readonly Electrification To;
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>Done as the state (see <see cref="SetCrossSectionCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public bool Applied { get; private set; }
        public long CostCents { get; private set; }
        public string Reason { get; private set; }

        public SetTrackElectrificationCommand(float3 point, Electrification to) : this(point, to, GameSession.TerraformContext)
        {
        }

        public SetTrackElectrificationCommand(float3 point, Electrification to, TerraformContext context)
        {
            Point = point;
            To = to;
            Context = context;
        }

        /// <summary>The rebuild this asks for, or null when there is no railway there to change.</summary>
        SetCrossSectionCommand Rebuild(EntityManager em)
        {
            Entity segment = RoadNetworkEditor.FindSegment(em, Point, RoadSpec.SnapRadius, out _);
            CrossSection now = segment != Entity.Null ? SegmentCrossSection.Read(em, segment) : null;
            CrossSection becomes = TrackElectrification.Section(now, To, RailRules.Current, GameSetup.Current.TrafficSides);
            return becomes == null ? null : new SetCrossSectionCommand(Point, becomes, Context) { AsState = AsState, Issuer = Issuer };
        }

        public string PermissionIn(EntityManager em) =>
            Rebuild(em)?.PermissionIn(em) ?? RoadCharges.PermissionAt(em, Point, RoadSpec.SnapRadius, Permissions.RoadsBuild);

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            SetCrossSectionCommand rebuild = Rebuild(em);
            return rebuild != null ? rebuild.PermissionsIn(em) : new[] { PermissionIn(em) };
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            SetCrossSectionCommand rebuild = Rebuild(entityManager);
            if (rebuild == null)
            {
                Reason = Translations.Mark("This railway cannot take that power.");
                return;
            }

            rebuild.Apply(entityManager, tick);
            Applied = rebuild.Applied;
            CostCents = rebuild.CostCents;
            Reason = rebuild.Reason;
        }
    }
}
