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
    /// <see cref="Also"/> takes more stretches in the same go, each by its
    /// middle: the rest of a run, or of a stretch the player dragged along.
    /// Refused, with <see cref="Reason"/>, where there is no railway or the
    /// ruleset does not offer its kind that power; the other stretches still
    /// change.
    /// </summary>
    public sealed class SetTrackElectrificationCommand : ISimCommand, IWorldGovernedCommand, IMultiGovernedCommand, IIssuedCommand, IValidatedCommand, Core.Notifications.ICommandOutcome
    {
        public readonly float3 Point;
        public readonly Electrification To;
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>More stretches to change with the first, each by its middle.</summary>
        public readonly float3[] Also;

        /// <summary>Done as the state (see <see cref="SetCrossSectionCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public bool Applied { get; private set; }
        public long CostCents { get; private set; }
        public string Reason { get; private set; }

        public bool DidSomething => Applied;

        /// <summary>What it rebuilt, stretch by stretch, for its undo (<see cref="NetworkEditUndo"/>).</summary>
        [Net.NotSent] public List<SectionEdit> Edits { get; private set; } = new List<SectionEdit>();

        public SetTrackElectrificationCommand(float3 point, Electrification to) : this(point, to, GameSession.TerraformContext)
        {
        }

        public SetTrackElectrificationCommand(float3 point, Electrification to, TerraformContext context, float3[] also = null)
        {
            Point = point;
            To = to;
            Context = context;
            Also = also ?? System.Array.Empty<float3>();
        }

        public string Validate() => CommandLimits.Count("Also", Also, Core.Networks.NetworkRuns.MaxPieces);

        /// <summary>Every stretch it changes, by its middle: <see cref="Point"/>, then <see cref="Also"/>.</summary>
        public IEnumerable<float3> Points()
        {
            yield return Point;
            foreach (float3 p in Also ?? System.Array.Empty<float3>()) yield return p;
        }

        /// <summary>The rebuild this asks for at a point, or null when there is no railway there to change.</summary>
        SetCrossSectionCommand Rebuild(EntityManager em, float3 point)
        {
            Entity segment = RoadNetworkEditor.FindSegment(em, point, RoadSpec.SnapRadius, out _);
            CrossSection now = segment != Entity.Null ? SegmentCrossSection.Read(em, segment) : null;
            CrossSection becomes = TrackElectrification.Section(now, To, RailRules.Current, segment != Entity.Null ? SegmentSides.Of(em, segment) : SegmentSides.OfMap);   // #1729
            return becomes == null ? null : new SetCrossSectionCommand(point, becomes, Context) { AsState = AsState, Issuer = Issuer };
        }

        public string PermissionIn(EntityManager em) =>
            Rebuild(em, Point)?.PermissionIn(em) ?? RoadCharges.PermissionAt(em, Point, RoadSpec.SnapRadius, Permissions.RoadsBuild);

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new List<string>();
            foreach (float3 p in Points())
            {
                SetCrossSectionCommand rebuild = Rebuild(em, p);
                IEnumerable<string> needs = rebuild != null
                    ? rebuild.PermissionsIn(em)
                    : new[] { RoadCharges.PermissionAt(em, p, RoadSpec.SnapRadius, Permissions.RoadsBuild) };
                foreach (string permission in needs)
                {
                    if (!seen.Contains(permission)) seen.Add(permission);
                }
            }

            return seen;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Edits = new List<SectionEdit>();
            foreach (float3 p in Points())
            {
                SetCrossSectionCommand rebuild = Rebuild(entityManager, p);
                if (rebuild == null)
                {
                    Reason ??= Translations.Mark("This railway cannot take that power.");
                    continue;
                }

                Entity segment = RoadNetworkEditor.FindSegment(entityManager, p, RoadSpec.SnapRadius, out _);
                CrossSection was = SegmentCrossSection.Read(entityManager, segment);
                rebuild.Apply(entityManager, tick);
                if (!rebuild.Applied)
                {
                    Reason ??= rebuild.Reason;
                    continue;
                }

                Applied = true;
                CostCents += rebuild.CostCents;
                Entity after = RoadNetworkEditor.FindSegment(entityManager, p, RoadSpec.SnapRadius, out _);
                Edits.Add(new SectionEdit(p, was, after != Entity.Null ? SegmentCrossSection.Read(entityManager, after) : rebuild.Section, rebuild.CostCents, 0));
            }
        }
    }
}
