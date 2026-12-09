using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Utilities;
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
                sb.Append(l.Staircase ? Translations.T("{0} × {1}", l.Chambers, DisplayUnits.Height(l.ChamberRiseM)) : DisplayUnits.Height(l.RiseM));
            }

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
    }
}
