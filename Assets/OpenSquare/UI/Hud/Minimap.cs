using System;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Terrain;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The minimap in the lens box (issue #482): the whole map, north up, in a small picture of the terrain,
    /// the water, the roads and the lens when it is a layer on the ground, with the camera's view outlined.
    /// Click, or drag, to move the camera there. The ground is read a few rows at a time, so a big map does
    /// not stall a frame; roads and the lens are laid over it every couple of seconds while the minimap shows.
    /// </summary>
    public sealed class Minimap
    {
        const int MaxSide = 176;
        const int RowsPerStep = 12;
        const float BaseEverySeconds = 30f;
        const float ComposeEverySeconds = 2f;

        readonly VisualElement m_Frame;
        readonly Image m_Image;
        readonly VisualElement m_Outline;
        Texture2D m_Texture;
        uint[] m_Base;          // 0xRRGGBB of the ground and water, row 0 at the south edge
        Color32[] m_Pixels;
        int m_W, m_H;
        int m_NextRow;
        TerrainMap m_Map;
        float m_BaseAt = float.MinValue;
        float m_ComposeAt = float.MinValue;
        Vector2[] m_Corners = new Vector2[4];
        bool m_HasCorners;
        RtsCameraController m_Camera;
        bool m_Dragging;
        EntityQuery m_Roads;
        World m_RoadsWorld;

        /// <summary>The element to put in the lens box.</summary>
        public VisualElement Root => m_Frame;

        public Minimap()
        {
            m_Frame = Ui.Box("os-minimap");
            m_Frame.name = "minimap";
            m_Image = new Image { scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
            m_Image.AddToClassList("os-minimap-image");
            m_Frame.Add(m_Image);
            m_Outline = new VisualElement { pickingMode = PickingMode.Ignore };
            m_Outline.AddToClassList("os-minimap-outline");
            m_Outline.generateVisualContent += DrawOutline;
            m_Frame.Add(m_Outline);
            Ui.LocaliseTooltip(m_Frame, "Map of the city: click or drag to move the camera");

            m_Frame.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                m_Dragging = true;
                m_Frame.CapturePointer(e.pointerId);
                MoveTo(e.localPosition);
                e.StopPropagation();
            });
            m_Frame.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (m_Dragging) MoveTo(e.localPosition);
            });
            m_Frame.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!m_Dragging) return;
                m_Dragging = false;
                m_Frame.ReleasePointer(e.pointerId);
            });
            m_Frame.RegisterCallback<PointerCaptureOutEvent>(_ => m_Dragging = false);
            m_Frame.RegisterCallback<GeometryChangedEvent>(_ => m_Outline.MarkDirtyRepaint());
        }

        /// <summary>Whether the minimap is on screen: the lens box shows it and has room for it.</summary>
        bool Visible => m_Frame.panel != null && !m_Frame.ClassListContains("os-hidden") && m_Frame.resolvedStyle.display != DisplayStyle.None;

        /// <summary>Keeps the picture up to date; the lens box calls it a few times a second while it is shown.</summary>
        public void Tick()
        {
            if (!MapSession.HasMap)
            {
                m_Image.image = null;
                m_Map = null;
                m_HasCorners = false;
                return;
            }

            if (!Visible) return;
            float now = Time.realtimeSinceStartup;
            if (m_Map != MapSession.Current || m_Texture == null) StartBase(MapSession.Current);
            else if (m_NextRow >= m_H && now - m_BaseAt > BaseEverySeconds) StartBase(m_Map);

            if (m_NextRow < m_H)
            {
                // The first picture of a map is read at once (M13 w8 U, #829): a box opened a moment ago showed
                // an empty grey square for the three seconds the rows took. Later refreshes stay spread out.
                ReadRows(m_Image.image == null ? m_H : RowsPerStep);
                return;
            }

            if (now - m_ComposeAt > ComposeEverySeconds)
            {
                m_ComposeAt = now;
                Compose();
            }

            UpdateCorners();
            m_Outline.MarkDirtyRepaint();
        }

        void StartBase(TerrainMap map)
        {
            m_Map = map;
            MapDefinition d = map.Definition;
            float aspect = d.Length / Mathf.Max(1f, d.Width);
            m_W = aspect <= 1f ? MaxSide : Mathf.Max(24, Mathf.RoundToInt(MaxSide / aspect));
            m_H = aspect <= 1f ? Mathf.Max(24, Mathf.RoundToInt(MaxSide * aspect)) : MaxSide;
            if (m_Texture == null || m_Texture.width != m_W || m_Texture.height != m_H)
            {
                if (m_Texture != null) UnityEngine.Object.Destroy(m_Texture);
                m_Texture = new Texture2D(m_W, m_H, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "Minimap",
                };
                m_Image.image = null; // put up by Compose, once there is a picture
                m_Base = new uint[m_W * m_H];
                m_Pixels = new Color32[m_W * m_H];
                // The picture keeps the map's shape: one pixel of the box for each pixel of the picture.
                m_Frame.style.width = m_W;
                m_Frame.style.height = m_H;
            }

            m_NextRow = 0;
            m_BaseAt = Time.realtimeSinceStartup;
            m_ComposeAt = float.MinValue;
        }

        void ReadRows(int rows)
        {
            MapDefinition d = m_Map.Definition;
            float sea = d.SeaLevel;
            int end = Math.Min(m_H, m_NextRow + rows);
            for (int j = m_NextRow; j < end; j++)
            {
                for (int i = 0; i < m_W; i++)
                {
                    float2 p = WorldOf(d, i, j);
                    float h = m_Map.HeightAt(p);
                    float water = m_Map.IsWater(p) ? m_Map.WaterDepthAt(p) : -1f;
                    if (water >= 0f)
                    {
                        m_Base[j * m_W + i] = MinimapColours.Water(water);
                        continue;
                    }

                    // Shade by the slope toward the north-west, where the light comes from.
                    float step = d.Width / m_W;
                    float shade = (m_Map.HeightAt(p + new float2(-step, step)) - m_Map.HeightAt(p + new float2(step, -step))) / (step * 2f);
                    m_Base[j * m_W + i] = MinimapColours.Ground(h - sea, math.clamp(shade, -1f, 1f));
                }
            }

            m_NextRow = end;
            if (m_NextRow >= m_H) Compose();
        }

        float2 WorldOf(MapDefinition d, int i, int j) =>
            d.Min + new float2((i + 0.5f) / m_W * d.Width, (j + 0.5f) / m_H * d.Length);

        /// <summary>Lays the lens and the roads over the ground and puts the picture up.</summary>
        void Compose()
        {
            if (m_Base == null || m_Map == null) return;
            MapDefinition d = m_Map.Definition;
            CategoryLayer categories = TerrainRenderer.Overlay != null && TerrainRenderer.OverlayColours != null ? TerrainRenderer.Overlay : null;
            NumberLayer numbers = categories == null ? TerrainRenderer.NumberOverlay : null;
            for (int j = 0; j < m_H; j++)
            {
                for (int i = 0; i < m_W; i++)
                {
                    uint rgb = m_Base[j * m_W + i];
                    float2 p = WorldOf(d, i, j);
                    if (numbers != null && TerrainRenderer.NumberOverlayRamp != null)
                    {
                        uint c = TerrainRenderer.NumberOverlayRamp.Colour(numbers.Sample(p.x, p.y));
                        if ((c & 0xFFu) != 0) rgb = MinimapColours.Blend(rgb, c >> 8, 0.7f);
                    }
                    else if (categories != null && TerrainRenderer.OverlayColours != null)
                    {
                        Color32 c = TerrainRenderer.OverlayColours(categories.At(p));
                        if (c.a > 8) rgb = MinimapColours.Blend(rgb, ((uint)c.r << 16) | ((uint)c.g << 8) | c.b, 0.7f * (c.a / 255f));
                    }

                    m_Pixels[j * m_W + i] = UiColours.Pixel((int)rgb);
                }
            }

            DrawRoads(d);
            m_Texture.SetPixels32(m_Pixels);
            m_Texture.Apply(false);
            if (m_Image.image != m_Texture) m_Image.image = m_Texture;
        }

        void DrawRoads(MapDefinition d)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            if (m_RoadsWorld != world)
            {
                m_Roads = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
                m_RoadsWorld = world;
            }

            using NativeArray<RoadSegment> segments = m_Roads.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            Color32 road = UiColours.Tone(UiTone.Text);
            float pixel = d.Width / m_W;
            for (int s = 0; s < segments.Length; s++)
            {
                RoadSegment seg = segments[s];
                int steps = Math.Max(2, (int)(seg.Length / pixel) + 1);
                for (int k = 0; k <= steps; k++)
                {
                    float3 at = seg.Curve.Position(k / (float)steps);
                    int i = (int)((at.x - d.Min.x) / d.Width * m_W);
                    int j = (int)((at.z - d.Min.y) / d.Length * m_H);
                    if (i >= 0 && i < m_W && j >= 0 && j < m_H) m_Pixels[j * m_W + i] = road;
                }
            }
        }

        void UpdateCorners()
        {
            Camera camera = Camera.main;
            m_HasCorners = false;
            if (camera == null || !MapSession.HasMap) return;
            MapDefinition d = MapSession.Current.Definition;
            var viewport = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            for (int c = 0; c < 4; c++)
            {
                Ray ray = camera.ViewportPointToRay(viewport[c]);
                float3 hit;
                if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out hit))
                {
                    // Looking at the sky: the far corner is where the ray would be a long way off, kept on the map.
                    float2 far = new float2(ray.origin.x + ray.direction.x * camera.farClipPlane, ray.origin.z + ray.direction.z * camera.farClipPlane);
                    hit = new float3(far.x, 0f, far.y);
                }

                float2 p = d.Clamp(hit.xz);
                m_Corners[c] = new Vector2((p.x - d.Min.x) / d.Width, 1f - (p.y - d.Min.y) / d.Length);
            }

            m_HasCorners = true;
        }

        void DrawOutline(MeshGenerationContext context)
        {
            if (!m_HasCorners) return;
            Rect r = m_Outline.contentRect;
            if (r.width <= 0f || r.height <= 0f) return;
            Painter2D p = context.painter2D;
            p.lineWidth = 1.5f;
            p.strokeColor = UiColours.Tone(UiTone.Text);
            p.BeginPath();
            for (int c = 0; c < 4; c++)
            {
                var at = new Vector2(r.xMin + m_Corners[c].x * r.width, r.yMin + m_Corners[c].y * r.height);
                if (c == 0) p.MoveTo(at); else p.LineTo(at);
            }

            p.ClosePath();
            p.Stroke();
        }

        void MoveTo(Vector2 local)
        {
            if (!MapSession.HasMap) return;
            Rect r = m_Frame.contentRect;
            if (r.width <= 0f || r.height <= 0f) return;
            MapDefinition d = MapSession.Current.Definition;
            float u = Mathf.Clamp01(local.x / r.width);
            float v = Mathf.Clamp01(local.y / r.height);
            var focus = new float3(d.Min.x + u * d.Width, 0f, d.Min.y + (1f - v) * d.Length);
            if (m_Camera == null) m_Camera = UnityEngine.Object.FindAnyObjectByType<RtsCameraController>();
            m_Camera?.JumpTo(focus);
        }
    }
}
