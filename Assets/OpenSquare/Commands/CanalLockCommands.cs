using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;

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
}
