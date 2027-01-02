using System;
using System.Collections.Generic;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Transport;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Draws a <see cref="NetworkDiagram"/> (issue #675): drag the ground to
    /// pan, wheel to zoom about the pointer, drag a station to move it. Lines
    /// and marks keep their width in pixels at every zoom. Each line is an
    /// element of its own and stations go in groups, for an element's drawing
    /// may have 65,535 vertices at most; panning only moves them.
    /// </summary>
    public sealed class NetworkDiagramView : VisualElement
    {
        const float MinCellPixels = 3f, MaxCellPixels = 72f, Margin = 1.5f;
        const int StationsPerElement = 200;

        /// <summary>How near the pointer must be, pixels, and how far a press moves before it is a drag.</summary>
        const float ReachPixels = 9f, DragPixels = 5f;

        readonly VisualElement m_Paper = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
        readonly VisualElement m_LineLayer = Layer(), m_StationLayer = Layer(), m_NameLayer = Layer();
        readonly VisualElement m_Ghost = Ui.Box("os-diagram-ghost");
        readonly Label m_Measure = Ui.Raw("A", "os-diagram-name"); // never seen: its size is that of the names (#1997)
        float m_TextSize = DiagramLabels.MeasuredTextSize;
        readonly Dictionary<int, VisualElement> m_LineElements = new Dictionary<int, VisualElement>();

        NetworkDiagram m_Diagram;
        IReadOnlyDictionary<int, LineLook> m_Looks;
        Dictionary<int, List<List<(float x, float y)>>> m_Strokes;
        float[] m_Bundles;   // per station, the widest bundle at it, cells
        string[] m_Names;
        float m_Cell = 24f;
        Vector2 m_Pan;
        bool m_Placed;

        int m_Pressed = -1;
        bool m_Down, m_Moved;
        Vector2 m_PressAt, m_PanAt;
        int m_HoverStation = -1, m_HoverLine = -1;

        /// <summary>A station was clicked; a line was; a station was dragged to (x, y) in cells; one put in place by hand was right-clicked.</summary>
        public event Action<DiagramStation> StationClicked;
        public event Action<int> LineClicked;
        public event Action<DiagramStation, float, float> StationMoved;
        public event Action<DiagramStation> StationReleased;

        /// <summary>What is under the pointer changed: a station's index or -1, a line's id or -1, and where the pointer is.</summary>
        public event Action<int, int, Vector2> Hovered;

        public NetworkDiagram Diagram => m_Diagram;

        /// <summary>What <see cref="ShowNames"/> was last given.</summary>
        public string[] NamesShown => m_Names;

        public NetworkDiagramView()
        {
            AddToClassList("os-diagram-map");
            m_Paper.style.position = Position.Absolute;
            m_Paper.style.left = m_Paper.style.top = 0;
            m_Paper.Add(m_LineLayer);
            m_Paper.Add(m_StationLayer);
            m_Paper.Add(m_NameLayer);
            m_Ghost.pickingMode = PickingMode.Ignore;
            m_Ghost.SetShown(false);
            m_Paper.Add(m_Ghost);
            Add(m_Paper);
            m_Measure.pickingMode = PickingMode.Ignore;
            m_Measure.style.visibility = Visibility.Hidden;
            // A text size chosen, or raised in a small window: the names are placed again.
            m_Measure.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                float size = m_Measure.resolvedStyle.fontSize;
                if (float.IsNaN(size) || size <= 0f || Mathf.Approximately(size, m_TextSize)) return;
                m_TextSize = size;
                WriteNames();
            });
            Add(m_Measure);

            RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (!m_Placed) Fit();
            });
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => EndPress());
            RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (!m_Down) SetHover(-1, -1, default);
            });
        }

        static VisualElement Layer()
        {
            var layer = new VisualElement { pickingMode = PickingMode.Ignore };
            Cover(layer);
            return layer;
        }

        static void Cover(VisualElement e)
        {
            e.style.position = Position.Absolute;
            e.style.left = e.style.top = e.style.right = e.style.bottom = 0;
        }

        // ---------------------------------------------------------------- what is shown

        /// <summary>Shows a diagram; the view stays where it was unless nothing was shown before.</summary>
        public void Show(NetworkDiagram diagram, IReadOnlyDictionary<int, LineLook> looks)
        {
            // The view keeps its place on the ground, though the drawing's edges moved.
            Vector2 middle = ToCells(new Vector2(layout.width, layout.height) * 0.5f);
            bool had = m_Diagram != null && m_Diagram.Stations.Count > 0;
            m_Diagram = diagram;
            m_Looks = looks;
            m_Names = null;
            m_Pressed = -1;
            m_Ghost.SetShown(false);
            SetHover(-1, -1, default);
            if (!had || !m_Placed)
            {
                m_Placed = false;
                Fit();
                return;
            }

            Redraw();
            Vector2 now = ToLocal(middle.x, middle.y);
            Pan(m_Pan + new Vector2(layout.width, layout.height) * 0.5f - now);
        }

        /// <summary>The looks changed (a line's colour), the drawing did not.</summary>
        public void Recolour(IReadOnlyDictionary<int, LineLook> looks)
        {
            m_Looks = looks;
            Redraw();
        }

        /// <summary>Writes the stations' names, by station; null for none. A name still null is left out.</summary>
        public void ShowNames(string[] names)
        {
            m_Names = names;
            WriteNames();
        }

        /// <summary>Zooms and pans so the whole drawing shows.</summary>
        public void Fit()
        {
            float w = layout.width, h = layout.height;
            if (m_Diagram == null || float.IsNaN(w) || float.IsNaN(h) || w < 1f || h < 1f) return;
            m_Placed = true;
            m_Cell = Mathf.Clamp(Mathf.Min(w / CellsAcross, h / CellsDown), MinCellPixels, 40f);
            Redraw();
            Pan(new Vector2(w - CellsAcross * m_Cell, h - CellsDown * m_Cell) * 0.5f);
        }

        /// <summary>Zooms by a factor about a point of the view.</summary>
        public void Zoom(float factor, Vector2 about)
        {
            if (m_Diagram == null) return;
            float cell = Mathf.Clamp(m_Cell * factor, MinCellPixels, MaxCellPixels);
            if (Mathf.Approximately(cell, m_Cell)) return;
            Vector2 under = ToCells(about);
            m_Cell = cell;
            Redraw();
            Pan(m_Pan + about - ToLocal(under.x, under.y));
        }

        float CellsAcross => m_Diagram.MaxX - m_Diagram.MinX + 2f * Margin;
        float CellsDown => m_Diagram.MaxY - m_Diagram.MinY + 2f * Margin;

        /// <summary>On the paper, pixels.</summary>
        Vector2 ToPaper(float x, float y) => m_Diagram == null ? default : new Vector2((x - m_Diagram.MinX + Margin) * m_Cell, (m_Diagram.MaxY - y + Margin) * m_Cell);

        Vector2 ToLocal(float x, float y) => ToPaper(x, y) + m_Pan;

        Vector2 ToCells(Vector2 local) => m_Diagram == null ? default
            : new Vector2((local.x - m_Pan.x) / m_Cell + m_Diagram.MinX - Margin, m_Diagram.MaxY + Margin - (local.y - m_Pan.y) / m_Cell);

        void Pan(Vector2 to)
        {
            m_Pan = to;
            m_Paper.style.translate = new Translate(to.x, to.y);
        }

        // ---------------------------------------------------------------- drawing

        float LinePixels => Mathf.Clamp(m_Cell * 0.16f, 1.6f, 6f);

        float MarkPixels(int station)
        {
            DiagramStation s = m_Diagram.Stations[station];
            float mark = s.Interchange ? Mathf.Clamp(m_Cell * 0.24f, 3f, 9f) : Mathf.Clamp(m_Cell * 0.15f, 1.8f, 5f);
            return Mathf.Max(mark, m_Bundles[station] * 0.5f * m_Cell + LinePixels * 0.5f + 1f);
        }

        void Redraw()
        {
            m_LineLayer.Clear();
            m_StationLayer.Clear();
            m_LineElements.Clear();
            if (m_Diagram == null) return;
            m_Paper.style.width = CellsAcross * m_Cell;
            m_Paper.style.height = CellsDown * m_Cell;

            float spacing = (LinePixels + 1f) / m_Cell;
            m_Strokes = m_Diagram.Strokes(spacing);
            m_Bundles = new float[m_Diagram.Stations.Count];
            foreach (DiagramChain chain in m_Diagram.Chains)
            {
                float wide = NetworkDiagram.Gap(chain.Lines.Count, spacing) * (chain.Lines.Count - 1);
                foreach (int s in chain.Stations) m_Bundles[s] = Mathf.Max(m_Bundles[s], wide);
            }

            foreach (KeyValuePair<int, List<List<(float x, float y)>>> line in m_Strokes)
            {
                List<List<(float x, float y)>> strokes = line.Value;
                Color colour = ColourOf(line.Key);
                VisualElement element = Layer();
                element.generateVisualContent += context => DrawLine(context, strokes, colour);
                m_LineLayer.Add(element);
                m_LineElements[line.Key] = element;
            }

            for (int first = 0; first < m_Diagram.Stations.Count; first += StationsPerElement)
            {
                int from = first;
                VisualElement element = Layer();
                element.generateVisualContent += context => DrawStations(context, from);
                m_StationLayer.Add(element);
            }

            Dim();
            WriteNames();
        }

        Color ColourOf(int line) => UiColours.FromRgb(m_Looks != null && m_Looks.TryGetValue(line, out LineLook look) ? look.Colour : LineColours.ByNumber(line));

        void DrawLine(MeshGenerationContext context, List<List<(float x, float y)>> strokes, Color colour)
        {
            Painter2D p = context.painter2D;
            p.strokeColor = colour;
            p.lineWidth = LinePixels;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            foreach (List<(float x, float y)> way in strokes)
            {
                p.MoveTo(ToPaper(way[0].x, way[0].y));
                for (int i = 1; i < way.Count; i++) p.LineTo(ToPaper(way[i].x, way[i].y));
            }

            p.Stroke();
        }

        void DrawStations(MeshGenerationContext context, int from)
        {
            if (m_Diagram == null) return;
            Painter2D p = context.painter2D;
            Color inside = UiColours.Tone(UiTone.OnDark), rim = UiColours.Tone(UiTone.OnLight), placed = UiColours.Tone(UiTone.Accent);
            int to = Mathf.Min(m_Diagram.Stations.Count, from + StationsPerElement);
            for (int i = from; i < to; i++)
            {
                DiagramStation s = m_Diagram.Stations[i];
                Vector2 at = ToPaper(s.X, s.Y);
                float r = MarkPixels(i);
                p.BeginPath();
                p.Arc(at, r, 0f, 360f);
                p.fillColor = inside;
                p.Fill();
                p.strokeColor = s.Interchange || s.Lines.Count != 1 ? rim : ColourOf(s.Lines[0]);
                p.lineWidth = Mathf.Clamp(r * 0.35f, 1f, 2.5f);
                p.Stroke();
                if (!s.Pinned) continue;
                // A dot in the middle: put here by hand.
                p.BeginPath();
                p.Arc(at, r * 0.4f, 0f, 360f);
                p.fillColor = placed;
                p.Fill();
            }
        }

        void WriteNames()
        {
            m_NameLayer.Clear();
            if (m_Diagram == null || m_Names == null || m_Names.Length != m_Diagram.Stations.Count) return;

            // Stations with more lines first, so their names are the ones that stay when zoomed out.
            var order = new List<int>();
            for (int i = 0; i < m_Names.Length; i++) if (!string.IsNullOrEmpty(m_Names[i])) order.Add(i);
            order.Sort((a, b) =>
            {
                int c = m_Diagram.Stations[b].Lines.Count.CompareTo(m_Diagram.Stations[a].Lines.Count);
                return c != 0 ? c : a.CompareTo(b);
            });
            var labels = new DiagramLabels.Label[order.Count];
            for (int i = 0; i < labels.Length; i++)
            {
                DiagramStation s = m_Diagram.Stations[order[i]];
                Vector2 at = ToPaper(s.X, s.Y);
                labels[i] = DiagramLabels.Named(at.x, at.y, MarkPixels(order[i]), m_Names[order[i]].Length, m_TextSize);
            }

            DiagramLabels.Place(labels);
            for (int i = 0; i < labels.Length; i++)
            {
                if (!labels[i].Shown) continue;
                Label label = Ui.Raw(m_Names[order[i]], "os-diagram-name");
                label.pickingMode = PickingMode.Ignore;
                label.style.left = labels[i].Left;
                label.style.top = labels[i].Top;
                label.style.width = labels[i].Width;
                m_NameLayer.Add(label);
            }
        }

        /// <summary>With the pointer on a line or a station, the other lines step back.</summary>
        void Dim()
        {
            DiagramStation station = m_HoverStation >= 0 ? m_Diagram.Stations[m_HoverStation] : null;
            foreach (KeyValuePair<int, VisualElement> line in m_LineElements)
            {
                bool lit = station != null ? station.Lines.Contains(line.Key) : m_HoverLine < 0 || m_HoverLine == line.Key;
                line.Value.style.opacity = lit ? 1f : 0.25f;
            }
        }

        // ---------------------------------------------------------------- the pointer

        void SetHover(int station, int line, Vector2 at)
        {
            bool changed = station != m_HoverStation || line != m_HoverLine;
            m_HoverStation = station;
            m_HoverLine = line;
            if (changed && m_Diagram != null) Dim();
            if (changed || station >= 0 || line >= 0) Hovered?.Invoke(station, line, at);
        }

        int StationAt(Vector2 local)
        {
            Vector2 cells = ToCells(local);
            return DiagramPicking.Station(m_Diagram, cells.x, cells.y, ReachPixels / m_Cell);
        }

        int LineAt(Vector2 local)
        {
            Vector2 cells = ToCells(local);
            return DiagramPicking.Line(m_Strokes, cells.x, cells.y, ReachPixels / m_Cell);
        }

        void OnWheel(WheelEvent e)
        {
            Zoom(Mathf.Pow(1.18f, -Mathf.Clamp(e.delta.y, -3f, 3f)), e.localMousePosition);
            e.StopPropagation();
        }

        void OnDown(PointerDownEvent e)
        {
            if (m_Diagram == null || m_Down) return;
            Vector2 at = e.localPosition;
            if (e.button == 1)
            {
                int station = StationAt(at);
                if (station >= 0 && m_Diagram.Stations[station].Pinned) StationReleased?.Invoke(m_Diagram.Stations[station]);
                e.StopPropagation();
                return;
            }

            if (e.button != 0) return;
            m_Down = true;
            m_Moved = false;
            m_PressAt = at;
            m_PanAt = m_Pan;
            m_Pressed = StationAt(at);
            this.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        void OnMove(PointerMoveEvent e)
        {
            if (m_Diagram == null) return;
            Vector2 at = e.localPosition;
            if (!m_Down)
            {
                int station = StationAt(at);
                SetHover(station, station >= 0 ? -1 : LineAt(at), at);
                return;
            }

            if (!m_Moved && (at - m_PressAt).sqrMagnitude < DragPixels * DragPixels) return;
            m_Moved = true;
            if (m_Pressed < 0)
            {
                Pan(m_PanAt + at - m_PressAt);
                return;
            }

            // The cell it would go to.
            Vector2 cell = CellAt(at);
            Vector2 paper = ToPaper(cell.x, cell.y);
            float r = MarkPixels(m_Pressed) + 3f;
            m_Ghost.style.left = paper.x - r;
            m_Ghost.style.top = paper.y - r;
            m_Ghost.style.width = m_Ghost.style.height = 2f * r;
            m_Ghost.SetShown(true);
        }

        Vector2 CellAt(Vector2 local)
        {
            Vector2 cells = ToCells(local);
            return new Vector2(Mathf.Round(cells.x), Mathf.Round(cells.y));
        }

        void OnUp(PointerUpEvent e)
        {
            if (!m_Down || e.button != 0) return;
            Vector2 at = e.localPosition;
            int pressed = m_Pressed;
            bool moved = m_Moved;
            m_Down = false;
            this.ReleasePointer(e.pointerId);
            EndPress();
            e.StopPropagation();
            if (m_Diagram == null || pressed >= m_Diagram.Stations.Count) return;
            if (moved)
            {
                if (pressed < 0) return;
                Vector2 cell = CellAt(at);
                StationMoved?.Invoke(m_Diagram.Stations[pressed], cell.x, cell.y);
            }
            else if (pressed >= 0)
            {
                StationClicked?.Invoke(m_Diagram.Stations[pressed]);
            }
            else
            {
                int line = LineAt(at);
                if (line >= 0) LineClicked?.Invoke(line);
            }
        }

        void EndPress()
        {
            m_Down = m_Moved = false;
            m_Pressed = -1;
            m_Ghost.SetShown(false);
        }
    }
}
