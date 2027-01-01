using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Assets;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>The undo of a move of something placed by hand (issue #1688), kept for the undo minute like a build's (<see cref="BuildUndo"/>).</summary>
    public static class MoveUndo
    {
        /// <summary>The undo of a move, with what moving the lines out of its way cost; null when the command is another, moved nothing, or took a real map's own landmark from its place.</summary>
        public static UndoEntry<ISimCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is MovePlacedAssetCommand move && move.Moved && !move.FromItsRealPlace
                ? new UndoEntry<ISimCommand>(UndoKind.Move, 1, now, move.LineCents,
                    new UndoMoveAssetCommand(builtTick, move.Id, move.From, move.FromYaw, move.Position, move.Yaw) { AsState = move.AsState })
                : null;
    }

    /// <summary>
    /// Takes back a move of something placed by hand (issue #1688): it goes back to where it stood, by the rules of any move
    /// (<see cref="MovePlacedAssetCommand"/>), so what was built or dug there since refuses it, until that is gone (#2006). What moving the pipes and
    /// cables cost where it went comes back (<c>refund:landmarks</c>), as each machine kept it with the undo's proof
    /// (<see cref="UndoLedger"/>); those where it stood were moved for it before and are not paid again. Ground it levelled
    /// stays as it is. One moved again or removed since stays as it is.
    /// </summary>
    public sealed class UndoMoveAssetCommand : IUndoCommand, IPlacedCommand, IValidatedCommand, IMultiGovernedCommand, IIssuedCommand
    {
        public readonly ulong BuiltTick;
        public readonly int Id;

        /// <summary>Where it stood before the move and its heading there.</summary>
        public readonly float2 From;
        public readonly float FromYaw;

        /// <summary>Where the move put it.</summary>
        public readonly float2 To;
        public readonly float ToYaw;

        [Net.RulesOnly] public readonly bool Editor = GameSession.IsScenarioEditor;

        /// <summary>The move was done as the state (<see cref="MovePlacedAssetCommand.AsState"/>), and so is its undo.</summary>
        public bool AsState { get; set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>The number of the command it takes back, for the wood that one felled (<see cref="Simulation.Zoning.WoodlandWorks.LastFelling"/>, #1823).</summary>
        public long Felling { get; set; } = Simulation.Zoning.WoodlandWorks.LastFelling;

        /// <summary>1 when it went back.</summary>
        public int Undone { get; private set; }

        /// <summary>What came back to the city, cents.</summary>
        public long RefundCents { get; private set; }

        /// <summary>Why it did not go back (English marked for translation, or translated), or null.</summary>
        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006).</summary>
        public UndoAnswer Answer { get; private set; }

        public UndoMoveAssetCommand(ulong builtTick, int id, float2 from, float fromYaw, float2 to, float toYaw)
        {
            BuiltTick = builtTick;
            Id = id;
            From = PlacedAssets.Snap(from);
            FromYaw = PlacedAssets.SnapYaw(fromYaw);
            To = PlacedAssets.Snap(to);
            ToYaw = PlacedAssets.SnapYaw(toYaw);
        }

        MovePlacedAssetCommand Back() => new MovePlacedAssetCommand(Id, From, FromYaw) { AsState = AsState, LinesMoved = true };

        /// <summary>The same offices as the move back needs.</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em) => Back().PermissionsIn(em);

        public IEnumerable<float2> PlacesIn(EntityManager em) => Back().PlacesIn(em);

        public string Validate() => CommandLimits.First(CommandLimits.Range("Id", Id, 1, int.MaxValue),
            CommandLimits.Range("FromYaw", FromYaw, 0f, 360f), CommandLimits.Range("ToYaw", ToYaw, 0f, 360f));

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Undone = 0;
            RefundCents = 0;
            Reason = null;
            Answer = UndoAnswer.Gone;
            if (tick < BuiltTick || tick - BuiltTick > UndoBuildCommand.MaxTicks)
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            if (!UndoLedger.Holds(entityManager, Issuer, tick, this, out UndoProof proof, out byte[] kept))
            {
                Reason = UndoLedger.NotYours;
                return;
            }

            bool stands = false;
            foreach (PlacedAsset a in PlacedAssets.All(entityManager))
            {
                if (a.Id == Id) stands = math.distance(a.Position, To) < 0.005f && math.abs(a.Yaw - ToYaw) < 0.005f;
            }

            if (!stands)
            {
                Reason = Translations.Mark("Nothing of it is left to undo.");
                return;
            }

            MovePlacedAssetCommand back = Back();
            RefundCents = Simulation.Zoning.WoodlandWorks.TakeBack(entityManager, Issuer, Felling, () => back.Apply(entityManager, tick), () => back.Moved); // the wood it moved into (#1823)
            if (!back.Moved)
            {
                Reason = back.Reason;
                Answer = UndoAnswer.Refused;
                return;
            }

            Undone = 1;
            Answer = UndoAnswer.Applied;
            UndoLedger.Use(entityManager, proof);
            long refund = Editor ? 0 : UndoLedger.CentsFor(kept, new[] { Id });
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget == null || refund <= 0) return;
            budget.Receive("refund:landmarks", refund);
            RefundCents += refund;
        }
    }
}
