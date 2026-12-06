using System.Collections.Generic;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Economy;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Tools;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The small card by the cursor while a tool draws (issues #463, #598; docs/UI.md "Price tag by the cursor"):
    /// the length and angle of the line being drawn, and what it costs or gives back, with "can't afford it"
    /// said plainly. Tools fill <see cref="DrawAids"/> and <see cref="CostPreview"/> each frame; this only reads
    /// them, so a tool put down leaves nothing on the screen. It sits above and to the right of the pointer,
    /// where <see cref="CursorRefusalHud"/>'s message (below it) does not cover it, and never takes a click.
    /// </summary>
    public sealed class CursorPriceTag : MonoBehaviour
    {
        const float OffsetX = 18f, OffsetY = 14f;

        VisualElement m_Root;
        VisualElement m_Card;
        VisualElement m_Readout;
        VisualElement m_Cost;
        string m_ReadoutSeen, m_CostSeen;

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
            m_Readout.pickingMode = PickingMode.Ignore;
            m_Cost.pickingMode = PickingMode.Ignore;
            m_Card.Add(m_Readout);
            m_Card.Add(m_Cost);
            m_Root.Add(m_Card);
        }

        void LateUpdate()
        {
            if (m_Card == null) return;
            Mouse mouse = Mouse.current;
            int frame = Time.frameCount;
            bool overPanel = mouse != null && ToolCoordinator.IsOverPanel(mouse.position.ReadValue());
            // A gravity line that runs uphill or too steep says so in the warning colour (#413).
            bool hasReadout = !overPanel && DrawAids.TryGet(frame, out DrawAids.Readout readout) &&
                              Fill(m_Readout, DrawAids.Lines(readout), ref m_ReadoutSeen, readout.HasFall && readout.Fall.Warns ? WarnClass : null);
            bool hasCost = false;
            if (!overPanel && CostPreview.TryGet(frame, out CostQuote quote) && CostPreview.HasSomethingToShow(quote))
            {
                MunicipalBudget budget = EconomySession.Current?.Budget;
                bool affordable = budget == null || CostPreview.CanPay(quote.CostCents, budget.BalanceCents, budget.UnlimitedMoney, budget.CanAfford(quote.CostCents));
                hasCost = Fill(m_Cost, CostPreview.Lines(quote, affordable), ref m_CostSeen, !affordable && string.IsNullOrEmpty(quote.Refusal) ? UnaffordableClass : null);
            }

            m_Readout.SetShown(hasReadout);
            m_Cost.SetShown(hasCost);
            m_Card.SetShown(hasReadout || hasCost);
            if (!(hasReadout || hasCost) || mouse == null || m_Root.panel == null) return;
            if (!hasReadout) m_ReadoutSeen = null;
            if (!hasCost) m_CostSeen = null;

            Vector2 screen = mouse.position.ReadValue();
            Vector2 at = RuntimePanelUtils.ScreenToPanel(m_Root.panel, new Vector2(screen.x, Screen.height - screen.y));
            float width = Measured(m_Card.resolvedStyle.width, 90f), height = Measured(m_Card.resolvedStyle.height, 40f);
            float screenWidth = Measured(m_Root.resolvedStyle.width, Ui.ReferenceResolution.x);
            float x = at.x + OffsetX + width > screenWidth ? at.x - OffsetX - width : at.x + OffsetX;
            float y = at.y - OffsetY - height < 0f ? at.y + OffsetY + 8f : at.y - OffsetY - height;
            m_Card.style.left = Mathf.Max(0f, x);
            m_Card.style.top = Mathf.Max(0f, y);
        }

        const string UnaffordableClass = "os-cursor-unaffordable", WarnClass = "os-cursor-warn";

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

        // Before the first layout a size is NaN.
        static float Measured(float size, float otherwise) => float.IsNaN(size) || size <= 0f ? otherwise : size;
    }
}
