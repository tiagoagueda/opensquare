using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Paint in the lane editor (issue #1406): the edge lines of the whole road, and for the strip selected the line
    /// to each neighbour going the same way (broken, continuous, or continuous for one side only, which is who may
    /// change lanes there). Pictures only; what each means shows on mouse-over.
    /// </summary>
    public static class LaneEditorPaint
    {
        static readonly LaneLineChoice[] s_Lines = { LaneLineChoice.Dashed, LaneLineChoice.Solid, LaneLineChoice.SolidRight, LaneLineChoice.SolidLeft };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            LaneEditorHud.RegisterSection(new LaneEditorSection { Id = "lines.lane", Order = 45, Build = LaneBlock });
            LaneEditorHud.RegisterSection(new LaneEditorSection { Id = "lines.edge", Order = 51, Build = EdgeBlock });
        }

        /// <summary>The edge lines' choices; null on a road without any.</summary>
        static VisualElement EdgeBlock(LaneEditorContext context)
        {
            CrossSection section = context.Section;
            if (!RoadPaintEdits.HasEdgeLine(section)) return null;
            var row = Ui.Box("os-row", "os-lane-row");
            row.Add(new Icon("unfold-horizontal").Classes("os-lead"));
            Ui.LocaliseTooltip(row, "The edge lines, along the outer lanes");
            foreach (EdgeLineChoice c in EdgeLineChoices.All)
            {
                EdgeLineChoice choice = c;
                row.Add(LaneEditorHud.LaneButton(EdgeLineChoices.Icon(choice), EdgeLineChoices.Name(choice), section.EdgeLine == choice, true,
                    () => context.Edit(s => s.WithEdgeLine(choice))));
            }

            return row;
        }

        /// <summary>The lines beside the strip selected; null when no lane beside it goes its way.</summary>
        static VisualElement LaneBlock(LaneEditorContext context)
        {
            if (context.Selected < 0) return null;
            VisualElement block = null;
            LineRow(context.Selected, "chevrons-up", -90f);
            LineRow(context.Selected + 1, "chevrons-up", 90f);
            return block;

            void LineRow(int boundary, string icon, float turn)
            {
                CrossSection section = context.Section;
                if (!RoadPaintEdits.HasLaneLine(section, boundary)) return;
                var row = Ui.Box("os-row", "os-lane-row");
                VisualElement lead = new Icon(icon).Classes("os-lead"); // points to the side the line is on
                lead.style.rotate = new Rotate(new Angle(turn, AngleUnit.Degree));
                row.Add(lead);
                LaneLineChoice now = RoadPaintEdits.LaneLine(section, boundary);
                foreach (LaneLineChoice l in s_Lines)
                {
                    LaneLineChoice line = l;
                    row.Add(LaneEditorHud.LaneButton(RoadPaintEdits.Icon(line), RoadPaintEdits.Name(line), now == line, true,
                        () => context.Edit(s => s.WithLaneLine(boundary, line))));
                }

                block ??= new VisualElement();
                block.Add(row);
            }
        }
    }
}
