using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>A lock on a greyed dock tile, with the short reason beside it (#828, #648). Part of <see cref="Hud"/>.</summary>
    public sealed partial class Hud
    {
        const string LockMarkClass = "os-dock-lock";

        /// <summary>
        /// Puts a lock mark and the short reason (the condition that unlocks it, clipped to the tile; the whole text stays on
        /// mouse-over) on a dock tile that something locks, or takes it off. Other buttons (the toolbar's) are left alone.
        /// </summary>
        static void ShowLockMark(VisualElement tile, bool locked, string why)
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

            Label text;
            if (mark == null)
            {
                mark = Ui.Box(LockMarkClass);
                mark.pickingMode = PickingMode.Ignore;
                var icon = new Icon("lock");
                icon.pickingMode = PickingMode.Ignore;
                mark.Add(icon);
                text = Ui.Raw(string.Empty, "os-dock-lock-why");
                text.pickingMode = PickingMode.Ignore;
                mark.Add(text);
                tile.Add(mark);
            }
            else
            {
                text = mark.Q<Label>(className: "os-dock-lock-why");
            }

            text.text = why ?? string.Empty;
            text.style.display = string.IsNullOrEmpty(why) ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
