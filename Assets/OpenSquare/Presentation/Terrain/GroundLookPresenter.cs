using System.Diagnostics;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Terrain
{
    /// <summary>
    /// Gives the terrain the look of its climate and rock (issue #961, <see cref="GroundLook"/>): the sand, salt,
    /// stony desert, lava and red earth that show through the grass, as one texture over the map
    /// (Terrain.shader's <c>_OsGroundTex</c>), where low ground is a beach (<c>_OsShoreTex</c>, <see cref="SeaShore"/>,
    /// issue #1820), and the height over which snow lies all year. On every map, invented
    /// or real, by its climate and its geology layer; filled a few rows a frame, and again when the scenario
    /// editor paints the geology. Reads the map, never writes it.
    /// </summary>
    public sealed class GroundLookPresenter : MonoBehaviour
    {
        /// <summary>How long filling the texture may take a frame, milliseconds.</summary>
        const double BudgetMs = 1.5;

        TerrainMap m_Map;
        CoverClimate m_Climate;
        uint m_Seed;
        uint m_Geology;
        Texture2D m_Texture;
        Texture2D m_Shore;
        Color32[] m_Pixels;
        bool[] m_Sea;
        byte[] m_Beach;
        float m_Cell;
        int m_Row = -1;
        readonly Stopwatch m_Watch = new Stopwatch();

        static readonly int s_Active = Shader.PropertyToID("_OsGroundActive");
        static readonly int s_Rect = Shader.PropertyToID("_OsGroundRect");
        static readonly int s_Tex = Shader.PropertyToID("_OsGroundTex");
        static readonly int s_ShoreTex = Shader.PropertyToID("_OsShoreTex");
        static readonly int s_Snow = Shader.PropertyToID("_OsPerennialSnow");

        void OnDisable() => Forget();

        void OnDestroy()
        {
            Forget();
            if (m_Texture != null) Destroy(m_Texture);
            if (m_Shore != null) Destroy(m_Shore);
        }

        void Forget()
        {
            m_Map = null;
            m_Pixels = null;
            m_Sea = null;
            m_Beach = null;
            m_Row = -1;
            Shader.SetGlobalFloat(s_Active, 0f);
            Shader.SetGlobalFloat(s_Snow, 0f);
        }

        void LateUpdate()
        {
            TerrainMap map = MapSession.Current;
            if (map == null)
            {
                if (m_Map != null) Forget();
                return;
            }

            if (map != m_Map) Begin(map);
            else if (map.Geology.Revision != m_Geology)
            {
                m_Geology = map.Geology.Revision;
                m_Row = 0; // the texture up stays until the new one is whole
            }

            Fill();
        }

        void Begin(TerrainMap map)
        {
            Forget();
            m_Map = map;
            m_Climate = CoverClimate.From(ClimateOf(map));
            m_Seed = map.Source is ProceduralHeightSource invented ? invented.Settings.Seed : 0x961u;
            m_Geology = map.Geology.Revision;
            MapDefinition d = map.Definition;
            m_Cell = math.max(32f, math.max(d.Width, d.Length) / 1024f);
            int w = math.max(1, (int)math.ceil(d.Width / m_Cell)), h = math.max(1, (int)math.ceil(d.Length / m_Cell));
            if (m_Texture == null || m_Texture.width != w || m_Texture.height != h)
            {
                if (m_Texture != null) Destroy(m_Texture);
                if (m_Shore != null) Destroy(m_Shore);
                m_Shore = new Texture2D(w, h, TextureFormat.R8, false, true) { name = "Sea shore", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                m_Texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Ground look", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            }

            m_Pixels = new Color32[w * h];
            m_Sea = new bool[w * h];
            m_Beach = new byte[w * h];
            m_Row = 0;
            Shader.SetGlobalFloat(s_Snow, GroundLook.PerennialSnow(m_Climate));
        }

        static Climate ClimateOf(TerrainMap map)
        {
            MapDefinition d = map.Definition;
            bool geographic = d.IsGeographic;
            return ClimateCatalog.ForMap(map.Climate, map.ClimateName,
                geographic ? d.CentreLatitude : ClimateCatalog.DefaultLatitude, geographic ? d.CentreLongitude : ClimateCatalog.DefaultLongitude);
        }

        /// <summary>Fills rows within the frame's budget; uploads the texture when whole.</summary>
        void Fill()
        {
            if (m_Row < 0 || m_Pixels == null) return;
            m_Watch.Restart();
            MapDefinition d = m_Map.Definition;
            int w = m_Texture.width, h = m_Texture.height;
            CategoryLayer geology = m_Map.Geology;
            LandformField landforms = m_Map.Landforms;
            // An invented map's rock is worked out point by point rather than tile by tile, until it is painted.
            bool generated = m_Map.Source is ProceduralHeightSource && geology.OverrideTileCount == 0;
            // No land above this is flooded by the sea.
            float highWater = d.SeaLevel + math.max(0f, d.Tide.MaxRise) + 1f;
            while (m_Row < h && m_Watch.Elapsed.TotalMilliseconds < BudgetMs)
            {
                float z = d.Min.y + (m_Row + 0.5f) * m_Cell;
                for (int i = 0; i < w; i++)
                {
                    float x = d.Min.x + (i + 0.5f) * m_Cell;
                    byte cell = generated ? (byte)0 : geology.At(new float2(x, z));
                    GeologyUnit unit = GeologyUnits.IsKnown(cell) ? (GeologyUnit)cell : m_Map.GeologyGenerator.UnitAt(x, z);
                    float ground = m_Map.BaseHeightAt(new float2(x, z));
                    float water = ground < highWater ? m_Map.WaterSurfaceRound(new float2(x, z)) : float.NaN;
                    bool dry = ground >= d.SeaLevel || DryLand.IsDry(ground, water);
                    m_Sea[m_Row * w + i] = d.IsTidal(water);
                    GroundLook.Tone t = GroundLook.At(x, z, m_Seed, m_Climate, unit, ground - d.SeaLevel,
                        landforms == null ? 0f : landforms.LavaAt(x, z), dry);
                    m_Pixels[m_Row * w + i] = new Color32(t.R, t.G, t.B, t.A);
                }

                m_Row++;
            }

            if (m_Row < h) return;
            m_Row = -1;
            m_Texture.SetPixels32(m_Pixels);
            m_Texture.Apply(false);
            SeaShore.Fill(m_Sea, w, h, m_Cell, m_Beach);
            m_Shore.SetPixelData(m_Beach, 0);
            m_Shore.Apply(false);
            Shader.SetGlobalTexture(s_ShoreTex, m_Shore);
            Shader.SetGlobalTexture(s_Tex, m_Texture);
            Shader.SetGlobalVector(s_Rect, new Vector4(d.Min.x, d.Min.y, 1f / (w * m_Cell), 1f / (h * m_Cell)));
            Shader.SetGlobalFloat(s_Active, 1f);
        }
    }
}
