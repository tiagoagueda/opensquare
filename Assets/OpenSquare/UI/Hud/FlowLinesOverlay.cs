using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The goods lens's flow lines (issue #723): the heaviest flows of goods on their way drawn as straight
    /// lines from one square of the map to the next, coloured by carrier and as wide as their tonnes, with a
    /// head at the end they go to. Drawn only while the goods map mode is up, over the city and under the
    /// panels. Reads the lens's map and changes nothing.
    /// </summary>
    public static class FlowLinesOverlay
    {
        public const int RoadColour = 0xF59E58, RailColour = 0x3B7DD8, SeaColour = 0x1F9E9E, AirColour = 0x8E5BC4, PipelineColour = 0x6B6B6B;

        const float MinWidth = 2f, MaxWidth = 9f, Height = 6f;

        struct Segment
        {
            public Vector2 From, To;
            public Color Colour;
            public float Width;
        }

        static VisualElement s_Layer;
        static readonly List<Segment> s_Segments = new List<Segment>();

        public static Color ToColor(int rgb) => UiColours.FromRgb(rgb);

        public static Color CarrierColour(TransportMode mode) => ToColor(mode switch
        {
            TransportMode.Road => RoadColour,
            TransportMode.Rail => RailColour,
            TransportMode.Sea => SeaColour,
            TransportMode.Air => AirColour,
            _ => PipelineColour,
        });

        /// <summary>The line's width in pixels: from <see cref="MinWidth"/> for the lightest to <see cref="MaxWidth"/> for the heaviest, by the square root of the tonnes so a flow ten times heavier is three times as wide.</summary>
        public static float WidthFor(long massKg, long heaviestKg)
        {
            if (heaviestKg <= 0) return MinWidth;
            double share = Math.Sqrt(Math.Max(0, massKg) / (double)heaviestKg);
            return (float)(MinWidth + (MaxWidth - MinWidth) * Math.Min(1.0, share));
        }

        public static void Register()
        {
            if (s_Layer == null)
            {
                s_Layer = Ui.Box("os-flow-lines");
                s_Layer.pickingMode = PickingMode.Ignore;
                s_Layer.style.position = Position.Absolute;
                s_Layer.style.left = s_Layer.style.top = s_Layer.style.right = s_Layer.style.bottom = 0;
                s_Layer.generateVisualContent += Draw;
                // Under the toolbar and the panels.
                s_Layer.RegisterCallback<AttachToPanelEvent>(_ => s_Layer.schedule.Execute(() => s_Layer.SendToBack()));
                s_Layer.schedule.Execute(Place).Every(0);
            }

            HudRegistry.Register(new HudPanel { Id = "cargo.flowlines", Root = s_Layer });
        }

        static void Place()
        {
            s_Segments.Clear();
            Camera camera = Camera.main;
            CargoLensMap map = EconomyLensOverlay.ShownCargoMap;
            if (map != null && camera != null && s_Layer.panel != null)
            {
                List<CargoLine> lines = map.Lines;
                long heaviest = lines.Count > 0 ? lines[0].MassKg : 0;
                foreach (CargoLine line in lines)
                {
                    if (!Project(camera, line.FromX, line.FromZ, out Vector2 a) || !Project(camera, line.ToX, line.ToZ, out Vector2 b)) continue;
                    s_Segments.Add(new Segment { From = a, To = b, Colour = CarrierColour(line.Mode), Width = WidthFor(line.MassKg, heaviest) });
                }
            }

            s_Layer.MarkDirtyRepaint();
        }

        static bool Project(Camera camera, float x, float z, out Vector2 local)
        {
            var world = new Vector3(x, MapSession.GroundHeight(x, z) + Height, z);
            Vector3 viewport = camera.WorldToViewportPoint(world);
            local = default;
            if (viewport.z <= 0f) return false;
            local = s_Layer.WorldToLocal(RuntimePanelUtils.CameraTransformWorldToPanel(s_Layer.panel, world, camera));
            return true;
        }

        static void Draw(MeshGenerationContext context)
        {
            Painter2D p = context.painter2D;
            p.lineCap = LineCap.Round;
            foreach (Segment s in s_Segments)
            {
                Color c = s.Colour;
                c.a = 0.85f;
                p.strokeColor = c;
                p.lineWidth = s.Width;
                p.BeginPath();
                p.MoveTo(s.From);
                p.LineTo(s.To);
                p.Stroke();

                // A head at the end the goods go to.
                Vector2 dir = s.To - s.From;
                float length = dir.magnitude;
                if (length < 24f) continue;
                dir /= length;
                var side = new Vector2(-dir.y, dir.x);
                float size = 8f + s.Width;
                Vector2 tip = s.To - dir * (s.Width * 0.5f);
                p.lineWidth = Mathf.Max(2f, s.Width * 0.6f);
                p.BeginPath();
                p.MoveTo(tip - dir * size + side * size * 0.5f);
                p.LineTo(tip);
                p.LineTo(tip - dir * size - side * size * 0.5f);
                p.Stroke();
            }
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Layer = null;
            s_Segments.Clear();
        }
    }
}
