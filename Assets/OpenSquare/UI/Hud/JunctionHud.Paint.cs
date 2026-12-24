using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Roads.Paint;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Surfaces;
using OpenSquare.Simulation.Surfaces;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Paint on the junction card (issue #1406): the box nobody waits in, and how far back each road's stop or give-way
    /// line lies.
    /// </summary>
    public sealed partial class JunctionHud
    {
        uint m_ShownPaint;

        static uint PaintVersion(EntityManager em) => SurfaceLayerState.Find(em)?.Version ?? 0u;

        /// <summary>Whether something was painted since the card was drawn (a box may have come or gone).</summary>
        bool PaintStale(EntityManager em) => PaintVersion(em) != m_ShownPaint;

        /// <summary>The box over the junction: a button that paints and removes it; nothing where two roads only join.</summary>
        void BoxRow(EntityManager em, Entity node, float3 at)
        {
            m_ShownPaint = PaintVersion(em);
            SurfaceItem box = RoadPaintSiting.BoxAt(em, PersistentIds.Of(em, node));
            PaintSurfaceCommand paint = box == null ? RoadPaintHud.BoxCommand(em, node) : null;
            if (box == null && paint == null) return;
            var row = Ui.Box("os-row", "os-junction-row");
            string refusal = paint?.Refusal(em, out long _);
            row.Add(ControlButton("grid-3x3", refusal ?? Translations.Mark("Painted box: vehicles wait before the junction until they can leave it"), box != null, refusal == null, () =>
            {
                if (box != null) SentCommands.Send(new RemoveSurfaceCommand(box.Id));
                else SentCommands.Send(paint);
            }));
            m_Body.Add(row);
        }

        /// <summary>How far back an approach's line lies from where the rules put it: nearer, the distance, further.</summary>
        static void StopBackButtons(VisualElement row, float3 at, float3 towards, ArmSettings arm)
        {
            void Set(int half) => CommandQueue.Enqueue(new SetJunctionArmCommand(at, towards, arm.WithStopBack(half)));
            row.Add(ControlButton("minus", Translations.Mark("Stop line nearer the junction"), false, arm.StopBack > 0, () => Set(arm.StopBack - 1)));
            row.Add(Ui.Raw(DisplayUnits.StripWidth(arm.StopBackMetres), "os-junction-value"));
            row.Add(ControlButton("plus", Translations.Mark("Stop line further back"), false, arm.StopBack < ArmSettings.MaxStopBack, () => Set(arm.StopBack + 1)));
            row.Add(Ui.Box("os-junction-gap"));
        }
    }
}
