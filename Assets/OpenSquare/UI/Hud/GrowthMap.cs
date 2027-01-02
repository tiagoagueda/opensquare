using System;
using OpenSquare.Core.Chronicle;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Chronicle;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The timelapse of the city (#712), played back in the statistics
    /// window's Growth tab: the whole map, north up, its ground and water as
    /// the minimap draws them, with the land built by the month shown laid
    /// over it (new growth orange, fading to sand after a year;
    /// <see cref="GrowthPlayback"/>). Play and pause, a slider to any month,
    /// and the month, the squares built and the buildings standing beside it.
    /// It reads only the saved monthly record (<see cref="CityGrowthSession"/>).
    /// </summary>
    public sealed class GrowthMap
    {
        /// <summary>Pixels along the picture's longer side.</summary>
        const int Side = 256;

        /// <summary>The picture's width in the window, and its tallest.</summary>
        const float ShownWidth = 500f, ShownMaxHeight = 380f;

        /// <summary>How often the playback moves on, milliseconds.</summary>
        const long StepMs = 50;

        readonly GrowthPlayback m_Playback = new GrowthPlayback();
        readonly VisualElement m_Root;
        readonly Image m_Image;
        readonly Button m_Play;
        readonly Icon m_PlayIcon;
        readonly Slider m_Slider;
        readonly Label m_Month, m_Built;
        readonly byte[] m_Frame = new byte[CityGrowth.Size * CityGrowth.Size];
        Texture2D m_Texture;
        uint[] m_Base;
        int[] m_CellOfPixel;
        Color32[] m_Pixels;
        int m_W, m_H;
        int m_ShownMonth = int.MinValue;
        bool m_Seeking;
        bool? m_Empty;
        float m_LastStep;

        /// <summary>The element to put in the tab.</summary>
        public VisualElement Root => m_Root;

        public GrowthMap()
        {
            m_Root = Ui.Box("os-growth");
            m_Image = new Image { scaleMode = ScaleMode.StretchToFill };
            m_Image.AddToClassList("os-growth-map");
            m_Root.Add(m_Image);

            var controls = Ui.Box("os-row", "os-growth-controls");
            m_Play = Ui.IconButton(IconKind.Play, "Play the city's growth", Toggle, "os-quiet");
            m_Play.name = "growth.play"; // for scripted runs
            m_PlayIcon = m_Play.Q<Icon>();
            controls.Add(m_Play);
            m_Slider = new Slider(0f, 1f) { value = 1f, fill = true };
            m_Slider.AddToClassList("os-grow");
            m_Slider.RegisterValueChangedCallback(e =>
            {
                if (m_Seeking) return;
                m_Playback.Seek(e.newValue);
                ShowPlayState();
                Draw();
            });
            Ui.LocaliseTooltip(m_Slider, "Drag to any month");
            controls.Add(m_Slider);
            m_Root.Add(controls);

            var figures = Ui.Box("os-row", "os-wrap-items");
            var month = Ui.Box("os-stat", "os-econ-stat");
            month.Add(new Icon(IconKind.Calendar));
            m_Month = Ui.Raw("", "os-stat-value");
            month.Add(m_Month);
            // TRANSLATORS: Mouse-over on the month slider of the city's growth timelapse (#712). Short text: keep the translation short too
            Ui.LocaliseTooltip(month, "Month shown");
            figures.Add(month);
            var built = Ui.Box("os-stat", "os-econ-stat");
            built.Add(new Icon(IconKind.Building));
            m_Built = Ui.Raw("", "os-stat-value");
            built.Add(m_Built);
            Ui.LocaliseTooltip(built, "Buildings standing that month");
            figures.Add(built);
            m_Root.Add(figures);

            m_Root.schedule.Execute(Step).Every(StepMs);
            m_Root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                m_Playback.Pause();
                if (m_Texture != null) UnityEngine.Object.Destroy(m_Texture);
                m_Texture = null;
            });
            m_LastStep = Time.realtimeSinceStartup;
            Draw();
        }

        void Toggle()
        {
            m_Playback.Toggle();
            m_LastStep = Time.realtimeSinceStartup;
            ShowPlayState();
            Draw();
        }

        void ShowPlayState()
        {
            if (m_PlayIcon != null) m_PlayIcon.Kind = m_Playback.Playing ? IconKind.Pause : IconKind.Play;
            // TRANSLATORS: Mouse-over on the button that pauses the growth timelapse (#712). Short text: keep the translation short too
            if (m_Playback.Playing) Ui.LocaliseTooltip(m_Play, "Pause");
            else Ui.LocaliseTooltip(m_Play, "Play the city's growth");
        }

        void Step()
        {
            float now = Time.realtimeSinceStartup;
            float seconds = Mathf.Min(0.5f, now - m_LastStep);
            m_LastStep = now;
            if (m_Playback.Playing)
            {
                m_Playback.Advance(seconds, CityGrowthSession.Current.Months.Count);
                if (!m_Playback.Playing) ShowPlayState();
            }

            // Paused at the end it follows the city: a new month recorded shows at once.
            Draw();
        }

        /// <summary>The ground and water of the map, once, and which square of the record each pixel falls in.</summary>
        bool EnsureBase(CityGrowth growth)
        {
            TerrainMap map = MapSession.Current;
            if (map == null) return false;
            MapDefinition d = map.Definition;
            float aspect = d.Length / Mathf.Max(1f, d.Width);
            int w = aspect <= 1f ? Side : Mathf.Max(32, Mathf.RoundToInt(Side / aspect));
            int h = aspect <= 1f ? Mathf.Max(32, Mathf.RoundToInt(Side * aspect)) : Side;
            if (m_Texture != null && m_W == w && m_H == h && m_Base != null) return true;

            m_W = w;
            m_H = h;
            if (m_Texture != null) UnityEngine.Object.Destroy(m_Texture);
            m_Texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "City growth",
            };
            m_Base = new uint[w * h];
            m_CellOfPixel = new int[w * h];
            m_Pixels = new Color32[w * h];
            float shownHeight = Mathf.Min(ShownMaxHeight, ShownWidth * h / w);
            m_Image.style.width = shownHeight * w / h;
            m_Image.style.height = shownHeight;

            float sea = d.SeaLevel, step = d.Width / w;
            for (int j = 0; j < h; j++)
            {
                for (int i = 0; i < w; i++)
                {
                    float2 p = d.Min + new float2((i + 0.5f) / w * d.Width, (j + 0.5f) / h * d.Length);
                    int k = j * w + i;
                    m_CellOfPixel[k] = CityGrowth.CellOf(p.x, p.y, growth.MapWidth, growth.MapLength);
                    if (map.IsWater(p))
                    {
                        m_Base[k] = MinimapColours.Water(map.WaterDepthAt(p));
                        continue;
                    }

                    // Shaded by the slope toward the north-west, as the minimap is.
                    float shade = (map.HeightAt(p + new float2(-step, step)) - map.HeightAt(p + new float2(step, -step))) / (step * 2f);
                    m_Base[k] = MinimapColours.Ground(map.HeightAt(p) - sea, math.clamp(shade, -1f, 1f));
                }
            }

            m_ShownMonth = int.MinValue;
            return true;
        }

        void Draw()
        {
            CityGrowth growth = CityGrowthSession.Current;
            int month = m_Playback.Month(growth);
            if (growth.Months.Count == 0 || month < 0)
            {
                m_Month.text = "–";
                m_Built.text = "–";
                if (m_Empty != true) Ui.LocaliseTooltip(m_Image, "The city's growth is recorded from the start of next month, a picture each month");
                m_Empty = true;
                if (EnsureBase(growth) && m_ShownMonth != -1)
                {
                    for (int k = 0; k < m_Base.Length; k++) m_Pixels[k] = UiColours.Pixel((int)m_Base[k]);
                    Put();
                    m_ShownMonth = -1;
                }

                return;
            }

            if (m_Empty != false) Ui.LocaliseTooltip(m_Image, "The city's growth, month by month: new building orange, older sand");
            m_Empty = false;
            m_Seeking = true;
            m_Slider.SetValueWithoutNotify(m_Playback.Progress);
            m_Seeking = false;
            GrowthMonth shown = growth.MonthOf(month);
            m_Month.text = StatisticsWindow.MonthTitle(month);
            m_Built.text = DisplayUnits.Count(shown.Buildings);
            if (!EnsureBase(growth) || month == m_ShownMonth) return;
            m_ShownMonth = month;
            GrowthPlayback.Frame(growth, month, m_Frame);
            for (int k = 0; k < m_Base.Length; k++)
            {
                byte fresh = m_Frame[m_CellOfPixel[k]];
                uint rgb = fresh == 0 ? m_Base[k] : MinimapColours.Blend(m_Base[k], GrowthPlayback.Colour(fresh), 0.85f);
                m_Pixels[k] = UiColours.Pixel((int)rgb);
            }

            Put();
        }

        void Put()
        {
            m_Texture.SetPixels32(m_Pixels);
            m_Texture.Apply(false);
            if (m_Image.image != m_Texture) m_Image.image = m_Texture;
        }
    }
}
