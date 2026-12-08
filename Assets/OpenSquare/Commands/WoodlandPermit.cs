using System;
using System.IO;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    // Natural woodland and the state's permit (M13 wave 2, decision 7: an area bulldoze clears the woods that grow on
    // the land only with a state permit). A municipality has no permit of its own: it asks the state for it, the way
    // it asks for a state road (LobbyForWoodlandCommand, as RoadStateAsks), and the state, granting it, clears the
    // woods inside the rectangle as itself (StateClearWoodlandCommand). Whoever holds the state's say
    // (state.oversight, god mode) clears them at once (ClearWoodlandCommand), which is what the tool does for them.

    /// <summary>The rectangle of a woodland clearing, as a command carries it: two opposite corners and the turn.</summary>
    public static class WoodlandPermit
    {
        /// <summary>What a woodland permit's requests are for (<see cref="LobbySpec.Target"/>).</summary>
        public const string Target = "woodland-permit";

        /// <summary>The permit: held by the state's office (god mode); the municipality asks for it.</summary>
        public const string Permission = Permissions.StateOversight;

        /// <summary>Whether the local player may clear natural woodland without asking.</summary>
        public static bool Held => GovernanceSession.LocalMay(Permission);

        /// <summary>The rectangle from two opposite corners (corners 0 and 2 of <see cref="AreaSelection.Corners"/>) and its turn.</summary>
        public static AreaSelection Area(float x0, float z0, float x1, float z1, float angleDegrees) =>
            AreaSelection.Drag(x0, z0, x1, z1, angleDegrees);

        /// <summary>The limits the rectangle's numbers keep to (issue #500).</summary>
        public static string Check(float x0, float z0, float x1, float z1, float angleDegrees)
        {
            const float Edge = SimConstants.MapSizeMetres;
            return CommandLimits.First(
                CommandLimits.Range("X0", x0, -Edge, Edge), CommandLimits.Range("Z0", z0, -Edge, Edge),
                CommandLimits.Range("X1", x1, -Edge, Edge), CommandLimits.Range("Z1", z1, -Edge, Edge),
                CommandLimits.Range("Angle", angleDegrees, -360f, 360f));
        }
    }

    /// <summary>
    /// Clears the natural woodland inside a rectangle (<see cref="WoodlandClearing"/>). Only the state's office
    /// (<c>state.oversight</c>) may; the area bulldoze leaves the woods out for anyone else and offers to ask the state.
    /// </summary>
    public sealed class ClearWoodlandCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly float X0, Z0, X1, Z1, AngleDegrees;

        /// <summary>Stands cleared.</summary>
        public int Cleared { get; private set; }

        public string Reason { get; private set; }

        public ClearWoodlandCommand(float x0, float z0, float x1, float z1, float angleDegrees)
        {
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
            AngleDegrees = angleDegrees;
        }

        public string Permission => WoodlandPermit.Permission;

        public string Validate() => WoodlandPermit.Check(X0, Z0, X1, Z1, AngleDegrees);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Cleared = WoodlandClearing.Clear(ForestrySession.Current, WoodlandPermit.Area(X0, Z0, X1, Z1, AngleDegrees));
            if (Cleared == 0) Reason = Translations.Mark("There is no woodland to clear there.");
        }
    }

    /// <summary>The mayor asks the state for a permit to clear the natural woodland inside a rectangle (an area bulldoze's).</summary>
    public sealed class LobbyForWoodlandCommand : PoliticsCommand, IValidatedCommand
    {
        public readonly float X0, Z0, X1, Z1, AngleDegrees;
        public readonly long EstimateCents;
        public readonly int CityShareBp;

        public LobbyForWoodlandCommand(float x0, float z0, float x1, float z1, float angleDegrees, long estimateCents = 0, int cityShareBp = 0)
        {
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
            AngleDegrees = angleDegrees;
            EstimateCents = estimateCents;
            CityShareBp = cityShareBp;
        }

        public string Validate() => CommandLimits.First(WoodlandPermit.Check(X0, Z0, X1, Z1, AngleDegrees), RoadStateAsks.Share(CityShareBp));

        protected override string Act(PoliticsWorld w)
        {
            var spec = new LobbySpec
            {
                Kind = LobbyKind.Works,
                Title = new LocalText("A woodland clearing"),
                Target = WoodlandPermit.Target,
                CostCents = Math.Max(1, EstimateCents),
                CityShareBp = CityShareBp,
                HasLocation = true,
                Location = new MapPoint((int)Math.Round((X0 + X1) * 0.5f), (int)Math.Round((Z0 + Z1) * 0.5f)),
                Payload = new StateClearWoodlandCommand(X0, Z0, X1, Z1, AngleDegrees),
            };
            return w.RequestFromState(spec, out string refusal) == null ? refusal : null;
        }
    }

    /// <summary>The state clears the woodland it granted the city a permit for, as the state. Payload <c>state.woodland</c>.</summary>
    public sealed class StateClearWoodlandCommand : ISimCommand, IGovernedCommand, IProposalPayload, IStateWork, IValidatedCommand
    {
        public readonly float X0, Z0, X1, Z1, AngleDegrees;

        [Net.NotSent] public int RequestId { get; set; }

        public string Reason { get; private set; }

        public StateClearWoodlandCommand(float x0, float z0, float x1, float z1, float angleDegrees)
        {
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
            AngleDegrees = angleDegrees;
        }

        public string Validate() => WoodlandPermit.Check(X0, Z0, X1, Z1, AngleDegrees);

        /// <summary>The state's own: only the rules (a granted request) or the state's office issue it.</summary>
        public string Permission => WoodlandPermit.Permission;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            int cleared = WoodlandClearing.Clear(ForestrySession.Current, WoodlandPermit.Area(X0, Z0, X1, Z1, AngleDegrees));
            Reason = cleared > 0 ? null : Translations.Mark("There is no woodland to clear there.");
            RoadStateAsks.Finish(entityManager, RequestId, Reason, 0, -1, Translations.Mark("the woodland clearing"));
        }

        public string PayloadId => "state.woodland";

        public void WritePayload(BinaryWriter o)
        {
            o.Write(X0);
            o.Write(Z0);
            o.Write(X1);
            o.Write(Z1);
            o.Write(AngleDegrees);
        }

        [ProposalPayloadReader("state.woodland")]
        static StateClearWoodlandCommand ReadPayload(BinaryReader i) =>
            new StateClearWoodlandCommand(i.ReadSingle(), i.ReadSingle(), i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
    }
}
