using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Runtime UI Toolkit panels do not show tooltips by themselves; this shows
    /// an element's <see cref="VisualElement.tooltip"/> next to the pointer
    /// after a short hover. The dock's tiles carry their name there, and
    /// their price on a second line (<see cref="SetExtra"/>, #470).
    /// </summary>
    public static class Tooltips
    {
        const long DelayMs = 450;

        static readonly ConditionalWeakTable<VisualElement, Func<string>> s_Extra = new ConditionalWeakTable<VisualElement, Func<string>>();

        /// <summary>
        /// A second line for an element's tooltip, asked when it shows: a dock tile's price (#470), which changes with
        /// the variant in use. Null or empty adds nothing.
        /// </summary>
        public static void SetExtra(VisualElement element, Func<string> extra)
        {
            if (element == null) return;
            s_Extra.Remove(element);
            if (extra != null) s_Extra.Add(element, extra);
        }

        /// <summary>Gives <paramref name="live"/> the extra line of the row that replaces it (<see cref="UiPatch"/>): it knows the figures shown now.</summary>
        internal static void TakeExtra(VisualElement live, VisualElement fresh)
        {
            if (s_Extra.TryGetValue(fresh, out Func<string> f)) SetExtra(live, f);
            else s_Extra.Remove(live);
        }

        static string TextOf(VisualElement element)
        {
            string extra = s_Extra.TryGetValue(element, out Func<string> f) ? f() : null;
            return string.IsNullOrEmpty(extra) ? element.tooltip : element.tooltip + "\n" + extra;
        }

        public static void Enable(VisualElement root)
        {
            // Plain (#1051): a tooltip can carry a player's, a package's or a plugin's name.
            Label bubble = Ui.Raw(string.Empty);
            bubble.pickingMode = PickingMode.Ignore;
            // Its look is .os-tooltip in Panels.uss; only where it shows, and whether, is set here.
            bubble.AddToClassList("os-tooltip");
            bubble.style.display = DisplayStyle.None;
            root.Add(bubble);

            VisualElement hovered = null;
            Vector2 pointer = default;
            IVisualElementScheduledItem pending = null;

            void Hide()
            {
                pending?.Pause();
                bubble.style.display = DisplayStyle.None;
            }

            root.RegisterCallback<PointerMoveEvent>(e =>
            {
                pointer = e.position;
                VisualElement target = e.target as VisualElement;
                while (target != null && string.IsNullOrEmpty(target.tooltip))
                {
                    target = target.parent;
                }

                if (target == hovered)
                {
                    return;
                }

                hovered = target;
                Hide();
                if (hovered == null)
                {
                    return;
                }

                pending = root.schedule.Execute(() =>
                {
                    if (hovered == null || hovered.panel == null)
                    {
                        return;
                    }

                    bubble.text = TextOf(hovered);
                    bubble.style.display = DisplayStyle.Flex;
                    bubble.BringToFront();
                    Vector2 local = root.WorldToLocal(pointer);
                    float x = Mathf.Min(local.x + 14f, root.layout.width - 370f);
                    float y = local.y + 20f;
                    if (y > root.layout.height - 60f)
                    {
                        y = local.y - 40f;
                    }

                    bubble.style.left = Mathf.Max(4f, x);
                    bubble.style.top = y;
                }).StartingIn(DelayMs);
            }, TrickleDown.TrickleDown);

            root.RegisterCallback<PointerDownEvent>(_ => Hide(), TrickleDown.TrickleDown);
            root.RegisterCallback<PointerLeaveEvent>(_ => { hovered = null; Hide(); });
        }
    }
}
