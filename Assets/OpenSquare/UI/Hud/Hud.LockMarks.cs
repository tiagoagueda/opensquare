using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>A lock on a greyed dock tile, alone; the reason is in its tooltip (#828, #648). Part of <see cref="Hud"/>.</summary>
    public sealed partial class Hud
    {
        const string LockMarkClass = "os-dock-lock";

        /// <summary>
        /// Puts a lock on a dock tile that something locks, or takes it off. The lock stands alone: the reason that unlocks
        /// it is in the tile's tooltip, on mouse-over only. Other buttons (the toolbar's) are left alone.
        /// </summary>
        static void ShowLockMark(VisualElement tile, bool locked)
        {
            if (!tile.ClassListContains("os-dock-tile"))
            {
                return;
            }

            VisualElement mark = tile.Q(className: LockMarkClass);
            if (!locked)
            {
                mark?.RemoveFromHierarchy();
                return;
            }

            if (mark != null)
            {
                return;
            }

            mark = Ui.Box(LockMarkClass);
            mark.pickingMode = PickingMode.Ignore;
            var icon = new Icon("lock");
            icon.pickingMode = PickingMode.Ignore;
            mark.Add(icon);
            tile.Add(mark);
        }
    }
}
