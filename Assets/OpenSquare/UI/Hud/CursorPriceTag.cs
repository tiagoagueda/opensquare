using System.Collections.Generic;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Keys;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Tools;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The small card by the cursor while a tool is in hand (issues #463, #598; docs/UI.md "The card by the cursor"):
    /// the length and angle of the line being drawn, what it costs or gives back, with "can't afford it" said
    /// plainly, and under them, quieter, what to do and the keys (the tool's hint, which had a line above the
    /// toolbar) while the help key is held; otherwise a small "?" keycap says there is help. Tools fill <see cref="DrawAids"/> and <see cref="CostPreview"/>, and the HUD <see cref="ToolHint"/>,
    /// each frame; this only reads them, so a tool put down leaves nothing on the screen. It sits above and to the right of the pointer,
    /// where <see cref="CursorRefusalHud"/>'s message (below it) does not cover it, and never takes a click.
    /// </summary>
    public sealed class CursorPriceTag : MonoBehaviour
    {
        const float OffsetX = 18f, OffsetY = 14f;

        VisualElement m_Root;
        VisualElement m_Card;
        VisualElement m_Readout;
        VisualElement m_Cost;
        VisualElement m_Ways;
        WayOut m_WaysSeen;
        VisualElement m_How;
        Label m_HelpMark;
        string m_HelpKeySeen;
        string m_ReadoutSeen, m_CostSeen, m_HowSeen;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            InstallInActiveScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => InstallInActiveScene();

        static void InstallInActiveScene()
        {
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<CursorPriceTag>() != null)
            {
                return;
            }

            new GameObject("Price tag by the cursor").AddComponent<CursorPriceTag>();
        }

        void Start()
        {
            m_Root = Ui.CreateDocument(gameObject, sortingOrder: 99);
            m_Card = Ui.Box("os-cursor-card", "os-hidden");
            m_Card.pickingMode = PickingMode.Ignore;
            m_Readout = Ui.Box("os-cursor-readout");
            m_Cost = Ui.Box("os-cursor-cost");
            m_Ways = Ui.Box("os-cursor-ways", "os-hidden"); // what to do about "can't afford it": the pictures of the ways out (#882)
            m_Ways.pickingMode = PickingMode.Ignore;
            m_How = Ui.Box("os-cursor-how");
            m_Readout.pickingMode = PickingMode.Ignore;
            m_Cost.pickingMode = PickingMode.Ignore;
            m_How.pickingMode = PickingMode.Ignore;
            m_Card.Add(m_Readout);
            m_Card.Add(m_Cost);
            m_Card.Add(m_Ways);
            m_Card.Add(m_How);
            m_HelpMark = Ui.Raw(string.Empty, "os-cursor-help");
            m_HelpMark.pickingMode = PickingMode.Ignore;
            m_Card.Add(m_HelpMark);
            m_Root.Add(m_Card);
        }

        void LateUpdate()
        {
            if (m_Card == null) return;
            Mouse mouse = Mouse.current;
            int frame = Time.frameCount;
            // A pointer outside the window (or parked on its edge, as in scripted runs) has no card: the "? F7" keycap
            // floated half off the screen's left edge (M13 w8 U, #829).
            bool overPanel = mouse != null && (ToolCoordinator.IsOverPanel(mouse.position.ReadValue()) || OutsideWindow(mouse.position.ReadValue()));
            // A gravity line that runs uphill or too steep says so in the warning colour (#413).
            bool hasReadout = !overPanel && DrawAids.TryGet(frame, out DrawAids.Readout readout) &&
                              Fill(m_Readout, DrawAids.Lines(readout), ref m_ReadoutSeen, readout.HasFall && readout.Fall.Warns ? WarnClass : null);
            bool hasCost = false;
            WayOut ways = WayOut.None;
            if (!overPanel && CostPreview.TryGet(frame, out CostQuote quote) && CostPreview.HasSomethingToShow(quote))
            {
                MunicipalBudget budget = EconomySession.Current?.Budget;
                bool affordable = budget == null || CostPreview.CanPay(quote.CostCents, budget.BalanceCents, budget.UnlimitedMoney, budget.CanAfford(quote.CostCents));
                hasCost = Fill(m_Cost, CostPreview.Lines(quote, affordable), ref m_CostSeen, !affordable && string.IsNullOrEmpty(quote.Refusal) ? UnaffordableClass : null);
                // Short of money: the ways out a click will offer, as pictures (#882).
                if (hasCost && (string.IsNullOrEmpty(quote.Refusal) ? !affordable : WaysOut.IsMoneyRefusal(quote.Refusal))) ways = WaysOutHud.For(quote.CostCents);
            }

            ShowWays(ways);

            // What to do and the keys, last and quieter, while the help key is held (#463: the hint line above the toolbar is gone);
            // without it, a small keycap says help is there.
            string how = null;
            bool helpThere = !overPanel && ToolHint.TryGet(frame, out how);
            bool helpHeld = helpThere && !ToolCoordinator.TextInputActive && KeyInput.Held(KeyIds.ToolHelp);
            bool hasHow = helpHeld && Fill(m_How, ToolHint.Lines(how), ref m_HowSeen, null);
            bool hasMark = helpThere && !helpHeld;
            if (hasMark)
            {
                string key = KeyInput.Display(KeyIds.ToolHelp);
                if (key != m_HelpKeySeen)
                {
                    m_HelpKeySeen = key;
                    m_HelpMark.text = string.IsNullOrEmpty(key) ? "?" : "? " + key;
                }
            }

            m_Readout.SetShown(hasReadout);
            m_Cost.SetShown(hasCost);
            m_How.SetShown(hasHow);
            m_How.EnableInClassList(HowAloneClass, hasHow && !hasReadout && !hasCost);
            m_HelpMark.SetShown(hasMark);
            m_HelpMark.EnableInClassList(HowAloneClass, hasMark && !hasReadout && !hasCost);
            bool any = hasReadout || hasCost || hasHow || hasMark;
            m_Card.SetShown(any);
            if (!any || mouse == null || m_Root.panel == null) return;
            if (!hasReadout) m_ReadoutSeen = null;
            if (!hasCost) m_CostSeen = null;
            if (!hasHow) m_HowSeen = null;

            Vector2 screen = mouse.position.ReadValue();
            Vector2 at = RuntimePanelUtils.ScreenToPanel(m_Root.panel, new Vector2(screen.x, Screen.height - screen.y));
            float width = Measured(m_Card.resolvedStyle.width, 90f), height = Measured(m_Card.resolvedStyle.height, 40f);
            float screenWidth = Measured(m_Root.resolvedStyle.width, Ui.ReferenceResolution.x);
            float x = at.x + OffsetX + width > screenWidth ? at.x - OffsetX - width : at.x + OffsetX;
            float y = at.y - OffsetY - height < 0f ? at.y + OffsetY + 8f : at.y - OffsetY - height;
            m_Card.style.left = Mathf.Max(0f, x);
            m_Card.style.top = Mathf.Max(0f, y);
        }

        /// <summary>The pictures of the ways out, redrawn only when they change.</summary>
        void ShowWays(WayOut ways)
        {
            m_Ways.SetShown(ways != WayOut.None);
            if (ways == m_WaysSeen) return;
            m_WaysSeen = ways;
            m_Ways.Clear();
            foreach (WayOut way in WaysOutHud.Order)
            {
                if ((ways & way) == 0) continue;
                var icon = new Icon(WaysOutHud.IconOf(way));
                icon.pickingMode = PickingMode.Ignore;
                m_Ways.Add(icon);
            }
        }

        const string UnaffordableClass = "os-cursor-unaffordable", WarnClass = "os-cursor-warn", HowAloneClass = "os-cursor-how--alone";

        /// <summary>Puts the lines in the box, only when they changed, marked with <paramref name="mark"/> (a class, or null). Returns whether there are any.</summary>
        static bool Fill(VisualElement box, List<string> lines, ref string seen, string mark)
        {
            string joined = string.Join("\n", lines) + (mark ?? string.Empty);
            if (joined != seen)
            {
                seen = joined;
                box.Clear();
                foreach (string line in lines)
                {
                    Label label = Ui.Raw(line, "os-cursor-line");
                    label.pickingMode = PickingMode.Ignore;
                    box.Add(label);
                }

                box.EnableInClassList(UnaffordableClass, mark == UnaffordableClass);
                box.EnableInClassList(WarnClass, mark == WarnClass);
            }

            return lines.Count > 0;
        }

        /// <summary>Whether a screen position lies outside the game's window, or on its outermost pixels.</summary>
        static bool OutsideWindow(Vector2 screen) => screen.x < 1f || screen.y < 1f || screen.x > Screen.width - 1f || screen.y > Screen.height - 1f;

        // Before the first layout a size is NaN.
        static float Measured(float size, float otherwise) => float.IsNaN(size) || size <= 0f ? otherwise : size;
    }
}
