using System;
using System.IO;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;

namespace OpenSquare.Commands
{
    // Swapping natural woodland between broadleaf and conifer (issue #692), under the state's permit and replanting fee
    // that clearing it needs (WoodlandPermit.cs): whoever holds the state's say does it at once (SwapWoodlandCommand),
    // the mayor asks for it (LobbyForWoodlandSwapCommand), and the state, granting it, does it (StateSwapWoodlandCommand).

    /// <summary>What the three ways of swapping woodland share.</summary>
    public static class WoodlandSwapPermit
    {
        /// <summary>What a swap's requests are for (<see cref="LobbySpec.Target"/>).</summary>
        public const string Target = "woodland-swap";

        /// <summary>Why nothing changed when there are no such woods, marked for translation.</summary>
        public static string Nothing => Translations.Mark("There is no woodland of another kind to replace there.");

        /// <summary>The fee for the woods of an area that would change, by the hectares that still stand.</summary>
        public static long FeeCents(in AreaSelection area, TreeKind to) =>
            WoodlandSwap.FeeCents(ForestrySession.Current, area, to, RoadCostRules.Current.WoodlandReplantingCentsPerHa);

        /// <summary>The limits a swap's numbers keep to (issue #500).</summary>
        public static string Check(float x0, float z0, float x1, float z1, float angleDegrees, TreeKind to) => CommandLimits.First(
            WoodlandPermit.Check(x0, z0, x1, z1, angleDegrees),
            to <= TreeKind.Broadleaf ? null : $"{(int)to} is not a kind of woodland");
    }

    /// <summary>
    /// Swaps the natural woodland inside a rectangle for the other kind (<see cref="WoodlandSwap"/>). Only the state's
    /// office (<c>state.oversight</c>) may, for nothing, as <see cref="ClearWoodlandCommand"/>. Undone within the undo
    /// minute (<see cref="AreaReplaceUndo"/>).
    /// </summary>
    public sealed class SwapWoodlandCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly float X0, Z0, X1, Z1, AngleDegrees;

        /// <summary>The kind the woods become.</summary>
        public readonly TreeKind To;

        /// <summary>The stands swapped (<see cref="WoodlandSwap.Swap"/>), for the undo.</summary>
        [Net.NotSent] public int[] Stands { get; private set; } = Array.Empty<int>();

        public string Reason { get; private set; }

        public SwapWoodlandCommand(float x0, float z0, float x1, float z1, float angleDegrees, TreeKind to)
        {
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
            AngleDegrees = angleDegrees;
            To = to;
        }

        public string Permission => WoodlandPermit.Permission;

        public string Validate() => WoodlandSwapPermit.Check(X0, Z0, X1, Z1, AngleDegrees, To);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Stands = Array.Empty<int>();
            if (Validate() != null) return;
            if (ForestrySession.Current != null)
            {
                Stands = WoodlandSwap.Swap(ForestrySession.Current, WoodlandPermit.Area(X0, Z0, X1, Z1, AngleDegrees), To);
            }

            if (Stands.Length == 0) Reason = WoodlandSwapPermit.Nothing;
        }
    }

    /// <summary>The mayor asks the state for a permit to swap the natural woodland inside a rectangle for the other kind.</summary>
    public sealed class LobbyForWoodlandSwapCommand : PoliticsCommand, IValidatedCommand
    {
        public readonly float X0, Z0, X1, Z1, AngleDegrees;
        public readonly TreeKind To;
        public readonly int CityShareBp;

        public LobbyForWoodlandSwapCommand(float x0, float z0, float x1, float z1, float angleDegrees, TreeKind to, int cityShareBp = 0)
        {
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
            AngleDegrees = angleDegrees;
            To = to;
            CityShareBp = cityShareBp;
        }

        public string Validate() => CommandLimits.First(WoodlandSwapPermit.Check(X0, Z0, X1, Z1, AngleDegrees, To), RoadStateAsks.Share(CityShareBp));

        protected override string Act(PoliticsWorld w)
        {
            // What it costs is worked out from the woods inside, here, so every machine agrees (the replanting fee).
            int stands = ForestrySession.Current == null
                ? 0
                : WoodlandSwap.Find(ForestrySession.Current, WoodlandPermit.Area(X0, Z0, X1, Z1, AngleDegrees), To, out _).Count;
            if (stands == 0) return WoodlandSwapPermit.Nothing;
            if (WoodlandPermit.Refusal(stands) is string refusal) return refusal;
            var spec = new LobbySpec
            {
                Kind = LobbyKind.Works,
                // TRANSLATORS: What the city asked the state for: a permit to replant natural woodland with the other kind of tree (#692)
                Title = To == TreeKind.Broadleaf ? new LocalText("Broadleaf woods in place of conifers") : new LocalText("Conifer woods in place of broadleaves"),
                Target = WoodlandSwapPermit.Target,
                CostCents = Math.Max(1, WoodlandSwapPermit.FeeCents(WoodlandPermit.Area(X0, Z0, X1, Z1, AngleDegrees), To)),
                // The replanting fee is the city's: it pays all of it, whatever share it offered.
                CityPaysAll = true,
                HasLocation = true,
                Location = new MapPoint((int)Math.Round((X0 + X1) * 0.5f), (int)Math.Round((Z0 + Z1) * 0.5f)),
                Payload = new StateSwapWoodlandCommand(X0, Z0, X1, Z1, AngleDegrees, To),
            };
            return w.RequestFromState(spec, out string refused) == null ? refused : null;
        }
    }

    /// <summary>The state swaps the woodland it granted the city a permit for, as the state. Payload <c>state.woodland-swap</c>.</summary>
    public sealed class StateSwapWoodlandCommand : ISimCommand, IGovernedCommand, IProposalPayload, IStateWork, IValidatedCommand
    {
        public readonly float X0, Z0, X1, Z1, AngleDegrees;
        public readonly TreeKind To;

        [Net.NotSent] public int RequestId { get; set; }

        public string Reason { get; private set; }

        public StateSwapWoodlandCommand(float x0, float z0, float x1, float z1, float angleDegrees, TreeKind to)
        {
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
            AngleDegrees = angleDegrees;
            To = to;
        }

        public string Validate() => WoodlandSwapPermit.Check(X0, Z0, X1, Z1, AngleDegrees, To);

        /// <summary>The state's own: only the rules (a granted request) or the state's office issue it.</summary>
        public string Permission => WoodlandPermit.Permission;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            AreaSelection area = WoodlandPermit.Area(X0, Z0, X1, Z1, AngleDegrees);
            ForestStands forest = ForestrySession.Current;
            int stands = forest == null || Validate() != null ? 0 : WoodlandSwap.Find(forest, area, To, out _).Count;
            Reason = stands == 0 ? WoodlandSwapPermit.Nothing : WoodlandPermit.Refusal(stands);
            long fee = Reason == null ? WoodlandSwapPermit.FeeCents(area, To) : 0;
            if (Reason == null) WoodlandSwap.Swap(forest, area, To);

            // The city pays the replanting fee for the hectares replanted (its share of the request is all of it).
            RoadStateAsks.Finish(entityManager, RequestId, Reason, fee, -1, Translations.Mark("the replanting of the woods"));
        }

        public string PayloadId => "state.woodland-swap";

        public void WritePayload(BinaryWriter o)
        {
            o.Write(X0);
            o.Write(Z0);
            o.Write(X1);
            o.Write(Z1);
            o.Write(AngleDegrees);
            o.Write((byte)To);
        }

        [ProposalPayloadReader("state.woodland-swap")]
        static StateSwapWoodlandCommand ReadPayload(BinaryReader i) =>
            new StateSwapWoodlandCommand(i.ReadSingle(), i.ReadSingle(), i.ReadSingle(), i.ReadSingle(), i.ReadSingle(), (TreeKind)i.ReadByte());
    }

    /// <summary>
    /// Gives woodland swapped a moment ago its old kind back (issue #692), within the undo minute and only to the player
    /// who swapped it (<see cref="UndoLedger"/>). A stand felled or cleared since is left.
    /// </summary>
    public sealed class UndoWoodlandSwapCommand : IUndoCommand, IGovernedCommand, IValidatedCommand, IIssuedCommand
    {
        /// <summary>The most stands one swap can hold: a rectangle's, each side at most <see cref="AreaSelection.MaxSide"/>, with one over for the edges.</summary>
        public const int MaxStands = ((int)(AreaSelection.MaxSide / ForestStands.CellMetres) + 2) * ((int)(AreaSelection.MaxSide / ForestStands.CellMetres) + 2);

        public readonly ulong BuiltTick;
        public readonly int[] Stands;

        /// <summary>The kind they were.</summary>
        public readonly TreeKind Was;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Stands put back.</summary>
        public int Undone { get; private set; }

        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006).</summary>
        public UndoAnswer Answer { get; private set; }

        public UndoWoodlandSwapCommand(ulong builtTick, int[] stands, TreeKind was)
        {
            BuiltTick = builtTick;
            Stands = stands ?? Array.Empty<int>();
            Was = was;
        }

        public string Permission => WoodlandPermit.Permission;

        public string Validate() => CommandLimits.First(
            CommandLimits.Count("Stands", Stands, MaxStands, nullable: false),
            Was <= TreeKind.Broadleaf ? null : $"{(int)Was} is not a kind of woodland");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Undone = 0;
            Reason = null;
            Answer = UndoAnswer.Gone;
            if (tick < BuiltTick || tick - BuiltTick > UndoBuildCommand.MaxTicks)
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            if (Validate() != null) return;
            if (!UndoLedger.Holds(entityManager, Issuer, tick, this, out UndoProof proof))
            {
                Reason = UndoLedger.NotYours;
                return;
            }

            Undone = WoodlandSwap.Restore(ForestrySession.Current, Stands, Was);
            if (Undone > 0)
            {
                Answer = UndoAnswer.Applied;
                UndoLedger.Use(entityManager, proof);
            }
            else
            {
                Reason = Translations.Mark("Nothing of it is left to undo.");
            }
        }
    }
}
