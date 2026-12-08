using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Mends a canal lock a flood or an earthquake put out of use (issue
    /// #842), for a share of what it cost to build
    /// (<see cref="Waterworks.LockRepairCents"/>); the boats pass it again.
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

            long cents = Waterworks.LockRepairCents(l);
            if (!canal.StateOwned && (Reason = WaterworksCommandRules.CannotAfford(cents, Editor)) != null) return;
            works.RepairLock(CanalId, LockIndex);
            Repaired = true;
            CostCents = canal.StateOwned ? 0 : WaterworksCommandRules.Pay(cents, Editor);
        }
    }
}
