using System.Collections.Generic;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>The canal tool's preview of its locks (issue #842): where each lock or weir goes, and its lift.</summary>
    public static partial class PathToolsHud
    {
        // The canal the tool would dig now (its last check), for the outline of its locks.
        static CanalPlan s_CanalPreview;

        /// <summary>The plan the canal tool checked: its locks are drawn (<see cref="CanalLockView.Preview"/>) and outlined.</summary>
        static void ShowCanalLocks(CanalPlan plan)
        {
            s_CanalPreview = plan != null && plan.Reason == null ? plan : null;
            CanalLockView.Preview = s_CanalPreview;
        }

        /// <summary>
        /// Each lock's or weir's lift in order along the line, a staircase as
        /// its chambers times their rise: "Lifts: 6 m, 12 m, 3 × 10 m". Empty
        /// when there are none.
        /// </summary>
        static string CanalLifts(CanalPlan plan)
        {
            if (plan == null || plan.Locks.Count == 0) return string.Empty;
            var sb = new StringBuilder();
            foreach (CanalLock l in plan.Locks)
            {
                if (sb.Length > 0) sb.Append(", ");
                // TRANSLATORS: A text in the path tools hud. {0} is the chambers; {1} is a height
                sb.Append(l.Staircase ? Translations.T("{0} × {1}", l.Chambers, DisplayUnits.Height(l.ChamberRiseM)) : DisplayUnits.Height(l.RiseM));
            }

            // TRANSLATORS: A text in the path tools hud. {0} is the to string
            return " " + Translations.T("Lifts: {0}.", sb.ToString());
        }

        /// <summary>Each lock of the checked plan outlined on the map: its chamber's sides and its gates across the line; a weir as a line across.</summary>
        static IReadOnlyList<(float2 a, float2 b)> CanalLockOutlines()
        {
            var lines = new List<(float2 a, float2 b)>();
            WaterCanal c = Waterworks.Unbuilt(s_CanalPreview);
            if (c == null) return lines;
            foreach (CanalLock l in c.Locks)
            {
                (float dx, float dz) = Waterworks.HeadingAt(c.Xs, c.Zs, l.Along);
                var along = new float2(dx, dz);
                var across = new float2(dz, -dx);
                var at = new float2(l.X, l.Z);
                float half = Waterworks.WidthAt(c, l.Along) * 0.5f + 2f;
                if (!l.Navigable)
                {
                    lines.Add((at - across * half, at + across * half));
                    continue;
                }

                float length = CanalLockDesign.ChamberLengthM(CanalLockDesign.ChamberWidthM(Waterworks.WidthAt(c, l.Along))) * l.Chambers;
                float2 back = at - along * (length * 0.5f), front = at + along * (length * 0.5f);
                lines.Add((back - across * half, back + across * half));
                lines.Add((front - across * half, front + across * half));
                lines.Add((back - across * half, front - across * half));
                lines.Add((back + across * half, front + across * half));
            }

            return lines;
        }
    

        // ---------- Locks and weirs placed by hand (M13 wave 6) ----------

        /// <summary>
        /// The click that places a lock on a dug navigable canal, or a weir on
        /// one boats do not use (<see cref="PlaceCanalLockCommand"/>): the lift
        /// from the ground, the price, or why not, at the cursor before the
        /// click (<see cref="Waterworks.PlanHandLock"/>).
        /// </summary>
        static PathToolSpec PlaceLock() => PickSpec("waterworks.canal.lock",
            Translations.Mark("Click a canal where a lock should go (a weir, on a canal boats do not use): the ground beyond it sets its lift."),
            (em, p) =>
            {
                Waterworks works = WaterworksSession.Current;
                TerrainMap map = MapSession.Current;
                if (works == null || map == null || !(works.CanalAt(p.x, p.z, 15f) is WaterCanal c)) return (null, null);
                LockPlacement plan = works.PlanHandLock(WaterworksSession.Ground(map), GroundModel.Current, c.Id, p.x, p.z, WaterworksSession.WaterAt(map), Editor);
                if (plan.Reason != null) return (Translations.T(plan.Reason), null);
                if (InTheWay(em, "lock" + c.Id + math.round(p.xz / 8f), c.StateOwned, () => StandingOnGround.CanalReshaped(em, map, c, plan.Plan)) is string stands) return (Translations.T(stands), null);
                string price = c.StateOwned ? Translations.T("the state pays") : Money(plan.CostCents + s_RelayCents);
                string what = plan.Lock.Navigable
                    // TRANSLATORS: A text in the path tools hud. {0} is a value; {1} is a height; {2} is the price
                    ? Translations.T("A lock on canal {0} here, lifting boats {1}: {2}.", c.Id, DisplayUnits.Height(plan.Lock.RiseM), price)
                    // TRANSLATORS: A text in the path tools hud. {0} is a value; {1} is a height; {2} is the price
                    : Translations.T("A weir on canal {0} here, dropping the water {1}: {2}.", c.Id, DisplayUnits.Height(plan.Lock.RiseM), price);
                return (what + RelayNote(), new PlaceCanalLockCommand(c.Id, p.xz));
            },
            c => c is PlaceCanalLockCommand placed && (placed.Index >= 0 || placed.Reason != null)
                ? placed.Reason != null ? Translations.T(placed.Reason)
                // TRANSLATORS: "A lock lifting {0} is built.": A text in the path tools hud. {0} is a height | "A weir dropping {0} is built.": A text in the path tools hud. {0} is a height
                : (placed.Navigable ? Translations.T("A lock lifting {0} is built.", DisplayUnits.Height(placed.LiftM)) : Translations.T("A weir dropping {0} is built.", DisplayUnits.Height(placed.LiftM))) + Cost(placed.CostCents)
                : null);

        /// <summary>The click that takes a lock or weir placed by hand out again (<see cref="RemoveCanalLockCommand"/>), where the canal stays navigable without it.</summary>
        static PathToolSpec RemoveLock() => PickSpec("waterworks.canal.lock.remove",
            Translations.Mark("Click a lock or weir placed by hand to take it out; the canal must stay navigable without it."),
            (em, p) =>
            {
                Waterworks works = WaterworksSession.Current;
                TerrainMap map = MapSession.Current;
                if (works == null || map == null) return (null, null);
                (WaterCanal c, int k) = works.LockAt(p.x, p.z, 30f);
                if (c == null) return (null, null);
                if (!c.Locks[k].ByHand) return (Translations.T("Only a lock placed by hand can be taken out."), null);
                LockPlacement plan = works.PlanRemoveHandLock(WaterworksSession.Ground(map), GroundModel.Current, c.Id, k, WaterworksSession.WaterAt(map), Editor || c.StateOwned);
                if (plan.Reason != null) return (Translations.T(plan.Reason), null);
                if (InTheWay(em, "-lock" + c.Id + "|" + k, c.StateOwned, () => StandingOnGround.CanalReshaped(em, map, c, plan.Plan)) is string stands) return (Translations.T(stands), null);
                string what = c.Locks[k].Navigable
                    // TRANSLATORS: A text in the path tools hud. {0} is a value; {1} is a value
                    ? Translations.T("Take out lock {0} of canal {1}.", k + 1, c.Id)
                    // TRANSLATORS: A text in the path tools hud. {0} is a value; {1} is a value
                    : Translations.T("Take out weir {0} of canal {1}.", k + 1, c.Id);
                return (what + Cost(plan.CostCents + s_RelayCents) + RelayNote(), new RemoveCanalLockCommand(c.Id, c.Locks[k].Along));
            },
            // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
            c => c is RemoveCanalLockCommand r && (r.Removed || r.Reason != null) ? r.Reason != null ? Translations.T(r.Reason) : Translations.T("Removed.") + Cost(r.CostCents) : null);
    }
}
