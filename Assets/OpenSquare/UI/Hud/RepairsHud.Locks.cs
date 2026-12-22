using OpenSquare.Commands;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The canal locks in the repairs panel (issue #842, M13 wave 6): each
    /// lock out of use, with the other damage of the disaster that struck it
    /// (the shared damage model, <see cref="LockDamage"/>), as a picture: the
    /// lock, what struck it, and a Repair button priced on mouse-over
    /// (<see cref="RepairCanalLockCommand"/>, as on the lock's card). A click
    /// on the lock opens its card.
    /// </summary>
    public static partial class RepairsHud
    {
        // What the lock rows last showed: each lock out of use and why, so the panel fills again when one changes.
        static long s_LockStamp;

        /// <summary>Whether the locks out of use changed since the rows were last filled (read each refresh).</summary>
        static bool LocksChanged()
        {
            long stamp = 17;
            Waterworks works = WaterworksSession.Current;
            if (works != null)
            {
                foreach (WaterCanal c in works.Canals)
                {
                    for (int k = 0; k < c.Locks.Count; k++)
                    {
                        if (c.Locks[k].Damaged) stamp = stamp * 31 + Waterworks.LockKey(c.Id, k) * 7 + (long)c.Locks[k].Damage;
                    }
                }
            }

            bool changed = stamp != s_LockStamp;
            s_LockStamp = stamp;
            return changed;
        }

        /// <summary>A row for each canal lock out of use: the lock (its card on a click), what struck it, and its repair.</summary>
        static void LockRows(VisualElement list)
        {
            Waterworks works = WaterworksSession.Current;
            if (works == null) return;
            World world = World.DefaultGameObjectInjectionWorld;
            EntityManager? em = world != null && world.IsCreated ? world.EntityManager : (EntityManager?)null;
            VisualElement rows = null;
            foreach (WaterCanal c in works.Canals)
            {
                for (int k = 0; k < c.Locks.Count; k++)
                {
                    CanalLock l = c.Locks[k];
                    if (!l.Navigable || !l.Damaged) continue;
                    if (rows == null)
                    {
                        rows = Ui.Box("os-col", "os-problem");
                        // TRANSLATORS: A text in the repairs hud (element os-problem-title). {0} is a number
                        rows.Add(Ui.Raw(Translations.T("Canal locks: {0}", DisplayUnits.Count(CountDamaged(works))), "os-problem-title", "os-wrap"));
                        list.Add(rows);
                    }

                    rows.Add(LockRow(em, c, k, l));
                }
            }
        }

        static int CountDamaged(Waterworks works)
        {
            int n = 0;
            foreach (WaterCanal c in works.Canals)
            {
                foreach (CanalLock l in c.Locks)
                {
                    if (l.Navigable && l.Damaged) n++;
                }
            }

            return n;
        }

        static VisualElement LockRow(EntityManager? em, WaterCanal c, int index, CanalLock l)
        {
            int canalId = c.Id;
            long key = Waterworks.LockKey(canalId, index);
            var row = Ui.Box("os-row");

            // The lock: its card on a click.
            var lockIcon = new Icon(IconKind.Ferry);
            // TRANSLATORS: "Lock {0} of canal {1}": A tooltip in the repairs hud. {0} is the index; {1} is the canal id | "Lifts boats {0}": A tooltip in the repairs hud. {0} is a height
            lockIcon.tooltip = Translations.T("Lock {0} of canal {1}", index + 1, canalId) + "\n" + Translations.T("Lifts boats {0}", DisplayUnits.Height(l.RiseM));
            lockIcon.RegisterCallback<ClickEvent>(_ =>
            {
                InspectPanel panel = UnityEngine.Object.FindAnyObjectByType<InspectPanel>();
                if (panel != null) panel.Show(CanalLockInspector.Instance, new InspectTarget(Entity.Null, key));
            });
            row.Add(lockIcon);

            // What struck it, and the disaster whose toll it is in.
            string why = l.Damage == CanalLockDamage.Flood ? Translations.T("Out of use: flood water drowned its gear")
                : l.Damage == CanalLockDamage.Shaking ? Translations.T("Out of use: cracked by an earthquake")
                : Translations.T("Out of use: wrecked by a disaster");
            string disaster = em.HasValue ? DisasterName(em.Value, canalId, index) : null;
            var cause = new Icon(l.Damage == CanalLockDamage.Flood ? IconKind.Water : IconKind.Critical);
            cause.tooltip = string.IsNullOrEmpty(disaster) ? why : why + "\n" + disaster;
            row.Add(cause);
            row.Add(Ui.Box("os-grow"));

            // Its repair, priced as the lock's card prices it.
            long cents = c.StateOwned || !em.HasValue ? 0 : LockDamage.RepairCents(em.Value, canalId, index);
            var repair = new Button(() => SentCommands.Send(new RepairCanalLockCommand(canalId, index)));
            repair.AddToClassList("os-icon-button");
            repair.Add(new Icon(IconKind.Construction));
            repair.tooltip = c.StateOwned
                ? Translations.T("Repair: the state pays")
                // TRANSLATORS: A tooltip in the repairs hud. {0} is an amount of money
                : Translations.T("Repair: {0}", DisplayUnits.Money(cents / 100.0));
            row.Add(repair);
            return row;
        }

        /// <summary>The name of the disaster whose toll a lock's damage is in, or null (none recorded).</summary>
        static string DisasterName(EntityManager em, int canalId, int index)
        {
            Entity site = CanalLockSession.EntityOf(em, canalId, index);
            DamageRecord r = site != Entity.Null ? DisasterDamage.RecordOf(em, site) : null;
            DamageEvent ev = r != null ? DisasterDamage.City.Event(r.EventId) : null;
            if (ev == null || ev.DisasterId <= 0) return null;
            return DisasterSession.Scheduler?.Get(ev.DisasterId)?.Name;
        }
    }
}
