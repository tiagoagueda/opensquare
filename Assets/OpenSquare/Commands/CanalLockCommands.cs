using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Mends a canal lock a flood or an earthquake put out of use (issue
    /// #842), for a share of what it cost to build
    /// (<see cref="LockDamage.RepairCents"/>: 35 %, or what the city's repair
    /// under way still costs when less), at once; the boats pass it again,
    /// and its record in the shared damage model is settled.
    /// </summary>
    public sealed class RepairCanalLockCommand : ISimCommand, IWorldGovernedCommand
    {
        public readonly int CanalId;
        public readonly int LockIndex;
        [Net.RulesOnly] public readonly bool Editor;
        public long CostCents { get; private set; }
        public bool Repaired { get; private set; }
        public string Reason { get; private set; }

        public RepairCanalLockCommand(int canalId, int lockIndex)
        {
            CanalId = canalId;
            LockIndex = lockIndex;
            Editor = GameSession.IsScenarioEditor;
        }

        public string PermissionIn(EntityManager em)
        {
            WaterCanal c = WaterworksSession.Current?.Canal(CanalId);
            return WaterworksCommandRules.BuildPermission(null, c != null && c.StateOwned);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Waterworks works = WaterworksSession.Current;
            WaterCanal canal = works?.Canal(CanalId);
            CanalLock l = works?.Lock(CanalId, LockIndex);
            if (canal == null || l == null || !l.Damaged)
            {
                Reason = Translations.Mark("Nothing to repair.");
                return;
            }

            long cents = LockDamage.RepairCents(entityManager, CanalId, LockIndex);
            if (!canal.StateOwned && (Reason = WaterworksCommandRules.CannotAfford(cents, Editor)) != null) return;
            works.RepairLock(CanalId, LockIndex);
            Entity site = CanalLockSession.EntityOf(entityManager, CanalId, LockIndex);
            if (site != Entity.Null) DisasterDamage.Going(entityManager, site);
            Repaired = true;
            CostCents = canal.StateOwned ? 0 : WaterworksCommandRules.Pay(cents, Editor);
        }
    }

    /// <summary>
    /// Places a lock by hand where a dug navigable canal's line passes
    /// nearest <see cref="At"/>, or a weir on a canal that is not navigable
    /// (M13 wave 6, <see cref="Waterworks.PlanHandLock"/>): its lift comes
    /// from the ground, its checks and price are a planned lock's. Paid at
    /// once (free in the scenario editor; the state's canals cost the city
    /// nothing); undone within the minute (<see cref="CanalLockUndo"/>). As
    /// digging the canal: <c>utilities.build</c>, or <c>state.grid</c> for
    /// the state's.
    /// </summary>
    public sealed class PlaceCanalLockCommand : ISimCommand, IValidatedCommand, IWorldGovernedCommand, IPlacedCommand
    {
        public readonly int CanalId;
        public readonly float2 At;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The lock's index on its canal once placed, else -1.</summary>
        public int Index { get; private set; } = -1;

        /// <summary>How far along its canal it stands, metres (what its undo finds it by).</summary>
        public float Along { get; private set; }

        /// <summary>Its lift, metres; whether it is a lock (else a weir).</summary>
        public float LiftM { get; private set; }
        public bool Navigable { get; private set; }

        public long CostCents { get; private set; }

        /// <summary>The part of <see cref="CostCents"/> that relays the roads and poles going along (issue #1808): no part of what the canal itself cost.</summary>
        public long RelayCents { get; private set; }
        public string Reason { get; private set; }

        public PlaceCanalLockCommand(int canalId, float2 at)
        {
            CanalId = canalId;
            At = at;
            Editor = GameSession.IsScenarioEditor;
        }

        /// <summary>The limits a peer's copy is checked against (issue #500): a point on the map.</summary>
        public string Validate() => CommandLimits.First(
            CommandLimits.Range("At.x", At.x, -SimConstants.MapHalfSize, SimConstants.MapHalfSize),
            CommandLimits.Range("At.y", At.y, -SimConstants.MapHalfSize, SimConstants.MapHalfSize));

        public string PermissionIn(EntityManager em)
        {
            WaterCanal c = WaterworksSession.Current?.Canal(CanalId);
            return WaterworksCommandRules.BuildPermission(null, c != null && c.StateOwned);
        }

        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            yield return At;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Waterworks works = WaterworksSession.Current;
            TerrainMap map = MapSession.Current;
            WaterCanal canal = works?.Canal(CanalId);
            if (works == null || map == null || canal == null)
            {
                Reason = Translations.Mark("No such canal.");
                return;
            }

            if (Validate() != null) return;
            TerrainPitGround ground = WaterworksSession.Ground(map);
            LockPlacement plan = works.PlanHandLock(ground, GroundModel.Current, CanalId, At.x, At.y, WaterworksSession.WaterAt(map), Editor);
            if ((Reason = plan.Reason) != null) return;
            bool free = canal.StateOwned || Editor;
            StandingOnGround.Asked asked = StandingOnGround.CanalReshaped(entityManager, map, canal, plan.Plan); // issue #1808: its pounds' banks may rise
            if ((Reason = asked.Verdict.Reason) != null) return;
            long relay = free ? 0 : asked.RelayCents(entityManager), cents = plan.CostCents + relay;
            if (!free && (Reason = WaterworksCommandRules.CannotAfford(cents, Editor)) != null) return;
            plan.Lock.PaidCents = free ? 0 : cents;
            works.ApplyLockPlacement(plan, ground);
            asked.Follow(entityManager, slopes: false);
            CanalLockSession.Renumber(entityManager, CanalId, plan.Index, true);
            CostCents = free ? 0 : WaterworksCommandRules.Pay(cents, Editor);
            RelayCents = relay;
            Index = plan.Index;
            Along = plan.Lock.Along;
            LiftM = plan.Lock.RiseM;
            Navigable = plan.Lock.Navigable;

            // Boats meet it as a node of its own on the water network.
            if (canal.Navigable) Waterworks.LinkToShipping(ShippingSession.Network, canal);
        }
    }

    /// <summary>
    /// Takes a lock placed by hand out of its canal again (M13 wave 6,
    /// <see cref="Waterworks.PlanRemoveHandLock"/>): only where the canal
    /// stays navigable without it, and never a lock the plan placed. Found by
    /// where along its canal it stands. As the undo of placing it (within the
    /// minute, <see cref="BuiltTick"/> set), what was paid for it comes back;
    /// otherwise the earth moved is paid for. The undo is proved from the
    /// undo proofs every machine noted as the lock was placed
    /// (<see cref="UndoLedger"/>, issue #1094), never from the tick its sender
    /// says: only its own player's, once.
    /// </summary>
    public sealed class RemoveCanalLockCommand : IUndoCommand, IValidatedCommand, IWorldGovernedCommand, IPlacedCommand, IIssuedCommand
    {
        public readonly int CanalId;
        public readonly float Along;

        /// <summary>The tick the lock was placed at, for an undo (<see cref="UndoBuildCommand.MaxTicks"/>); 0 when the player takes it out.</summary>
        public readonly ulong BuiltTick;

        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Who sent it (set by <see cref="ApplyCommandsSystem"/>): an undo takes back only its sender's own lock (issue #1094).</summary>
        [Net.NotSent] public int Issuer { get; set; } = Core.Politics.GovernanceActors.LocalPlayer;

        public bool Removed { get; private set; }
        public long CostCents { get; private set; }
        public long RefundCents { get; private set; }
        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006), when it is an undo.</summary>
        public UndoAnswer Answer { get; private set; }

        public RemoveCanalLockCommand(int canalId, float along) : this(canalId, along, 0)
        {
        }

        RemoveCanalLockCommand(int canalId, float along, ulong builtTick)
        {
            CanalId = canalId;
            Along = along;
            BuiltTick = builtTick;
            Editor = GameSession.IsScenarioEditor;
        }

        /// <summary>The undo of placing a lock at <paramref name="along"/> of a canal, at tick <paramref name="builtTick"/>.</summary>
        public static RemoveCanalLockCommand ForUndo(int canalId, float along, ulong builtTick) => new RemoveCanalLockCommand(canalId, along, System.Math.Max(1UL, builtTick));

        public string Validate() => CommandLimits.Range("Along", Along, 0f, WaterworksDesign.MaxCanalLengthM);

        public string PermissionIn(EntityManager em)
        {
            WaterCanal c = WaterworksSession.Current?.Canal(CanalId);
            return WaterworksCommandRules.RemovePermission(null, c != null && c.StateOwned);
        }

        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            WaterCanal c = WaterworksSession.Current?.Canal(CanalId);
            int k = Waterworks.HandLockAt(c, Along);
            if (k >= 0) yield return new float2(c.Locks[k].X, c.Locks[k].Z);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            bool undo = BuiltTick > 0;
            Removed = false;
            CostCents = RefundCents = 0;
            Reason = null;
            Answer = UndoAnswer.Gone;
            if (undo && (tick < BuiltTick || tick - BuiltTick > UndoBuildCommand.MaxTicks))
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            // The tick it names is the sender's word: the undo applies only with the proof its placing left (issue #1094).
            UndoProof proof = default;
            byte[] kept = null;
            if (undo && !UndoLedger.Holds(entityManager, Issuer, tick, this, out proof, out kept))
            {
                Reason = UndoLedger.NotYours;
                return;
            }

            Waterworks works = WaterworksSession.Current;
            TerrainMap map = MapSession.Current;
            WaterCanal canal = works?.Canal(CanalId);
            int k = Waterworks.HandLockAt(canal, Along);
            if (map == null || k < 0 || Validate() != null)
            {
                Reason = undo ? Translations.Mark("Nothing of it is left to undo.") : Translations.Mark("No such lock.");
                return;
            }

            TerrainPitGround ground = WaterworksSession.Ground(map);
            bool free = canal.StateOwned || Editor || undo;
            LockPlacement plan = works.PlanRemoveHandLock(ground, GroundModel.Current, CanalId, k, WaterworksSession.WaterAt(map), free);
            StandingOnGround.Asked asked = plan.Reason == null ? StandingOnGround.CanalReshaped(entityManager, map, canal, plan.Plan) : null; // issue #1808
            if ((Reason = plan.Reason ?? asked?.Verdict.Reason) != null)
            {
                Answer = UndoAnswer.Refused;
                return;
            }

            long cents = plan.CostCents + (free ? 0 : asked.RelayCents(entityManager));
            if (!free && (Reason = WaterworksCommandRules.CannotAfford(cents, Editor)) != null) return;
            long paid = canal.Locks[k].PaidCents;
            works.ApplyLockPlacement(plan, ground);
            asked.Follow(entityManager, slopes: false);
            CanalLockSession.Renumber(entityManager, CanalId, k, false);
            Removed = true;
            Answer = UndoAnswer.Applied;
            if (undo) UndoLedger.Use(entityManager, proof);
            CostCents = free ? 0 : WaterworksCommandRules.Pay(cents, Editor);
            if (undo && paid > 0)
            {
                // Within the minute it is as if it was never placed: what was paid comes back, never more.
                Waterworks.TakeOffCost(canal, paid, UndoLedger.LockRelay(kept));
                EconomySession.Current?.Budget?.Receive("refund:waterworks", paid);
                RefundCents = paid;
            }

            if (canal.Navigable) Waterworks.LinkToShipping(ShippingSession.Network, canal);
        }
    }

    /// <summary>The undo of a lock placed by hand (M13 wave 6): kept by <see cref="BuildUndo"/> for the minute; it takes the lock out and gives back what was paid.</summary>
    public static class CanalLockUndo
    {
        public static UndoEntry<ISimCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is PlaceCanalLockCommand placed && placed.Index >= 0
                ? new UndoEntry<ISimCommand>(UndoKind.CanalLock, 1, now, placed.CostCents, RemoveCanalLockCommand.ForUndo(placed.CanalId, placed.Along, builtTick))
                : null;
    }
}
