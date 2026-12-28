using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Traffic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The goods lens on the map (issues #723, #1358). The routes of the goods on their way are drawn as bands
    /// by <see cref="CargoRoutesView"/>, which this keeps going while the goods map mode is up. Here are the
    /// straight lines left: solid with a head at the end they go to for goods by plane, thin and dashed for goods whose
    /// way is not known, the heaviest of each. And the label at the pointer: the carrier and tonnes of the band or
    /// line under it. Over the city and under the panels. Reads the lens's map and changes nothing.
    /// </summary>
    public static class FlowLinesOverlay
    {
        public const int RoadColour = 0xF59E58, RailColour = 0x3B7DD8, SeaColour = 0x1F9E9E, AirColour = 0x8E5BC4, PipelineColour = 0x6B6B6B;

        const float MinWidth = 2f, MaxWidth = 9f, Height = 6f;

        /// <summary>The dashed lines' width, dash and gap, in pixels.</summary>
        const float DashedWidth = 2f, Dash = 9f, Gap = 7f;

        /// <summary>How far beside a band or line the pointer still finds it, in pixels, and the real seconds between two looks of a pointer at rest.</summary>
        const float Reach = 5f, LookSeconds = 0.25f;

        struct Segment : IEquatable<Segment>
        {
            public Vector2 From, To;
            public TransportMode Mode;
            public long MassKg;
            public float Width;
            public bool Dashed;

            public readonly bool Equals(Segment o) => From == o.From && To == o.To && Mode == o.Mode && MassKg == o.MassKg && Width == o.Width && Dashed == o.Dashed;
        }

        static VisualElement s_Layer;
        static List<Segment> s_Segments = new List<Segment>(), s_Next = new List<Segment>();
        static Label s_Tip;
        static Vector2 s_TipPointer = new Vector2(-1f, -1f);
        static float s_TipAt;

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
            s_Next.Clear();
            Camera camera = Camera.main;
            bool up = EconomyLensOverlay.CargoIsUp && camera != null && s_Layer.panel != null;
            if (up)
            {
                CargoRoutesView.Show(EconomyLensOverlay.ShownCargoMap, CarrierColour);
                AddLines(camera, CargoRoutesView.Unknown, dashed: true);
                AddLines(camera, CargoRoutesView.ByAir, dashed: false);
            }

            if (!Same(s_Next, s_Segments))
            {
                (s_Segments, s_Next) = (s_Next, s_Segments);
                s_Layer.MarkDirtyRepaint();
            }

            UpdateTip(up ? camera : null);
        }

        static void AddLines(Camera camera, IReadOnlyList<CargoLine> lines, bool dashed)
        {
            long heaviest = lines.Count > 0 ? lines[0].MassKg : 0;
            foreach (CargoLine line in lines)
            {
                if (!Project(camera, line.FromX, line.FromZ, out Vector2 a) || !Project(camera, line.ToX, line.ToZ, out Vector2 b)) continue;
                s_Next.Add(new Segment { From = a, To = b, Mode = line.Mode, MassKg = line.MassKg, Dashed = dashed, Width = dashed ? DashedWidth : WidthFor(line.MassKg, heaviest) });
            }
        }

        static bool Same(List<Segment> a, List<Segment> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (!a[i].Equals(b[i])) return false;
            }

            return true;
        }

        /// <summary>The label at the pointer: what goes along the band or line under it.</summary>
        static void UpdateTip(Camera camera)
        {
            Mouse mouse = Mouse.current;
            if (camera == null || mouse == null)
            {
                s_Tip?.SetShown(false);
                s_TipPointer = new Vector2(-1f, -1f);
                return;
            }

            Vector2 screen = mouse.position.ReadValue();
            if ((screen - s_TipPointer).sqrMagnitude < 4f && Time.unscaledTime < s_TipAt) return;
            s_TipPointer = screen;
            s_TipAt = Time.unscaledTime + LookSeconds;
            Vector2 local = s_Layer.WorldToLocal(RuntimePanelUtils.ScreenToPanel(s_Layer.panel, new Vector2(screen.x, Screen.height - screen.y)));
            if (ToolCoordinator.IsOverPanel(screen)
                || (!PickLine(local, out TransportMode carrier, out long massKg) && !CargoRoutesView.Pick(camera, screen, Reach, out carrier, out massKg)))
            {
                s_Tip?.SetShown(false);
                return;
            }

            if (s_Tip == null)
            {
                s_Tip = Ui.Raw(string.Empty, "os-panel", "os-note");
                s_Tip.pickingMode = PickingMode.Ignore;
                s_Tip.enableRichText = false;
                s_Tip.style.position = Position.Absolute;
            }

            if (s_Tip.parent != s_Layer) s_Layer.Add(s_Tip);
            s_Tip.text = EconomyLensOverlay.CarrierTonnes(carrier, massKg);
            s_Tip.style.left = local.x + 18f;
            s_Tip.style.top = local.y + 18f;
            s_Tip.SetShown(true);
        }

        /// <summary>The straight line at a place on the layer, the nearest.</summary>
        static bool PickLine(Vector2 at, out TransportMode carrier, out long massKg)
        {
            carrier = default;
            massKg = 0;
            float best = float.MaxValue;
            foreach (Segment s in s_Segments)
            {
                Vector2 d = s.To - s.From;
                float t = Mathf.Clamp01(Vector2.Dot(at - s.From, d) / Mathf.Max(1e-4f, d.sqrMagnitude));
                float off = Vector2.Distance(at, s.From + d * t) - s.Width * 0.5f;
                if (off > Reach || off >= best) continue;
                best = off;
                carrier = s.Mode;
                massKg = s.MassKg;
            }

            return best < float.MaxValue;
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
                Color c = CarrierColour(s.Mode);
                c.a = 0.85f;
                p.strokeColor = c;
                p.lineWidth = s.Width;
                Vector2 dir = s.To - s.From;
                float length = dir.magnitude;
                if (s.Dashed)
                {
                    Dashes(p, s, length);
                    continue;
                }

                p.BeginPath();
                p.MoveTo(s.From);
                p.LineTo(s.To);
                p.Stroke();

                // A head at the end the goods go to.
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

        /// <summary>A dashed line. Its dashes grow with a very long one (its ends far off the screen), so there are never many.</summary>
        static void Dashes(Painter2D p, in Segment s, float length)
        {
            if (length < 1f) return;
            float scale = Mathf.Max(1f, length / (200f * (Dash + Gap)));
            Vector2 dir = (s.To - s.From) / length;
            p.BeginPath();
            for (float at = 0f; at < length; at += (Dash + Gap) * scale)
            {
                p.MoveTo(s.From + dir * at);
                p.LineTo(s.From + dir * Mathf.Min(length, at + Dash * scale));
            }

            p.Stroke();
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Layer = null;
            s_Tip = null;
            s_TipPointer = new Vector2(-1f, -1f);
            s_TipAt = 0f;
            s_Segments.Clear();
            s_Next.Clear();
        }
    }
}
