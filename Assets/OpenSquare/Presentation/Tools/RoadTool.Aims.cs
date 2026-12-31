using OpenSquare.Core;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The drawing aids of the road tool (issues #598, #463): Shift snaps the line being drawn to the angle step,
    /// Alt keeps it straight on from the line before, and the length, the angle and the price follow the cursor
    /// (<see cref="DrawAids"/>, <see cref="CostPreview"/>; the label is <c>CursorPriceTag</c>). The end point is
    /// moved before the preview is made, so what is drawn is what is built. Part of <see cref="RoadTool"/>.
    /// </summary>
    public sealed partial class RoadTool
    {
        /// <summary>The direction of the line before the one being drawn, on the ground plane.</summary>
        float3 m_PrevDir;

        bool m_HasPrevDir;

        /// <summary>The line before is a road the new one starts on the side of: either way along it will do, whichever turns least.</summary>
        bool m_PrevDirEither;

        Aim m_Aim;

        // What the aim was measured from, for the guide lines (M12 w4 T, #598).
        float3 m_AimAnchor, m_AimReference;
        bool m_AimHasReference;

        /// <summary>A line starts at <see cref="m_Start"/>: on a road, the angles are measured to it; else there is no line before.</summary>
        void BeginDirection()
        {
            m_HasPrevDir = false;
            m_PrevDirEither = false;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            Entity segment = RoadNetworkEditor.FindSegment(em, m_Start, RoadSpec.SnapRadius, out float t);
            if (segment == Entity.Null) return;
            Bezier3 curve = em.GetComponentData<RoadSegment>(segment).Curve;
            float3 direction = curve.Direction(t);
            if (t < 0.02f)
            {
                direction = -direction;   // the end of a road: carry on away from it
            }
            else if (t <= 0.98f)
            {
                m_PrevDirEither = true;   // the side of a road: a junction, measured to whichever way it runs
            }

            m_PrevDir = direction;
            m_HasPrevDir = true;
        }

        /// <summary>The road just drawn is the line before the next one.</summary>
        void ChainDirection()
        {
            m_PrevDir = m_PreviewCurve.Direction(1f);
            m_HasPrevDir = true;
            m_PrevDirEither = false;
        }

        /// <summary>Moves the cursor's point to the angle step or straight on, when Shift or Alt is held (called after the point is snapped to the roads).</summary>
        void ApplyDrawAids(Keyboard keyboard)
        {
            m_Aim = default;
            if (m_PointCount == 0 || (m_Mode != Mode.StraightRoad && m_Mode != Mode.CurvedRoad)) return;
            float3 anchor = m_PointCount == 2 ? m_Control : m_Start;
            float3 reference = m_PointCount == 2 ? m_Control - m_Start : m_PrevDir;
            bool hasReference = m_PointCount == 2 || m_HasPrevDir;
            if (hasReference && m_PrevDirEither && m_PointCount == 1 && (m_Hover.x - anchor.x) * reference.x + (m_Hover.z - anchor.z) * reference.z < 0f)
            {
                reference = -reference;
            }

            // A point joined to a road stays where it joins; the aids only measure it then.
            bool snap = !m_HoverSnapped && keyboard != null && keyboard.shiftKey.isPressed;
            bool straight = !m_HoverSnapped && keyboard != null && keyboard.altKey.isPressed;
            m_Aim = DrawAids.Resolve(anchor.x, anchor.z, m_Hover.x, m_Hover.z, hasReference, reference.x, reference.z, snap, straight, DrawAids.StepDegrees,
                DrawAids.LengthStepMetres);
            m_AimAnchor = anchor;
            m_AimReference = reference;
            m_AimHasReference = hasReference;
            if (!m_Aim.Snapped) return;
            m_Hover.x = (float)m_Aim.X;
            m_Hover.z = (float)m_Aim.Z;
            if (MapSession.HasMap) m_Hover.y = MapSession.GroundHeight(m_Hover.x, m_Hover.z);
        }

        /// <summary>Gives the label by the cursor this frame's length, angle and price (called after the preview is planned).</summary>
        void ShowPreviewAids()
        {
            if (m_PointCount == 0 || (m_Mode != Mode.StraightRoad && m_Mode != Mode.CurvedRoad)) return;
            double length = m_PointCount == 2 ? m_PreviewCurve.Length() : m_Aim.Length;
            // The slope of the road as planned, end heights and bridges included (M12 w4 T, #598).
            double run = m_HasPreviewCurve ? math.distance(m_PreviewCurve.A.xz, m_PreviewCurve.D.xz) : 0.0;
            if (length > 0.01 && run > 0.01) DrawAids.Show(m_Aim, length, (m_PreviewCurve.D.y - m_PreviewCurve.A.y) / run, Time.frameCount);
            else if (length > 0.01) DrawAids.Show(m_Aim, length, Time.frameCount);
            LineAids.DrawGuides(m_Aim, m_AimAnchor, m_AimHasReference, m_AimReference);
            RoadPlan plan = m_Plan;
            if (plan == null || !m_HasPreviewCurve) return;
            var quote = new CostQuote();
            if (!plan.Valid)
            {
                quote.Refusal = Problem(plan);
            }
            else if (m_WoodLocked != null)
            {
                quote.Refusal = Translations.T(m_WoodLocked); // the state has to permit it first (#1823)
            }
            else if (GameSession.TerraformContext != TerraformContext.ScenarioEditor)
            {
                quote.Note = Simulation.Zoning.WoodlandWorks.Note(plan.Wood); // the wood it fells: its fee is in the price
                quote.CostCents = (long)math.round(plan.TotalCost * 100.0);
                quote.UpkeepPerYearCents = plan.UpkeepPerYearCents;
            }

            CostPreview.Show(quote, Time.frameCount);
        }
    }
}
