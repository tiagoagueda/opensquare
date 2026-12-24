using System.Collections.Generic;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Zoning
{
    /// <summary>The homes of one building: where, how many and how well looked after.</summary>
    public readonly struct HomeStandardSpot
    {
        public readonly float X, Z;
        public readonly int Homes;
        public readonly HomeLevel Level;

        public HomeStandardSpot(float x, float z, int homes, HomeLevel level)
        {
            X = x;
            Z = z;
            Homes = homes;
            Level = level;
        }
    }

    /// <summary>Homes of an area by level.</summary>
    public struct HomeStandardArea
    {
        public int Homes;
        public long Levels;

        /// <summary>The average level of the homes, 0 to <see cref="HomeStandards.Top"/>; <see cref="double.NaN"/> with none.</summary>
        public readonly double Mean => Homes > 0 ? Levels / (double)Homes : double.NaN;

        public void Add(in HomeStandardSpot spot)
        {
            if (spot.Homes <= 0) return;
            Homes += spot.Homes;
            Levels += (long)spot.Homes * (int)spot.Level;
        }
    }

    /// <summary>
    /// The home standard of a city by place (issue #660), for its map mode: each
    /// home counts the same, whatever the size of its building. Only reads what
    /// it is given.
    /// </summary>
    public sealed class HomeStandardMap
    {
        public const string LayerName = "home-standard";

        /// <summary>How far round a place homes count, metres.</summary>
        public const float Radius = 40f;

        /// <summary>How far from a building the map is coloured, metres.</summary>
        public const float PaintRadius = 20f;

        /// <summary>Cell size of the layer, metres.</summary>
        public const float CellMetres = 8f;

        readonly SpotGrid<HomeStandardSpot> m_Grid = new SpotGrid<HomeStandardSpot>(Radius);
        readonly List<HomeStandardSpot> m_Spots = new List<HomeStandardSpot>();
        HomeStandardArea m_City;

        public HomeStandardMap(IEnumerable<HomeStandardSpot> spots)
        {
            if (spots == null) return;
            foreach (HomeStandardSpot s in spots)
            {
                if (s.Homes <= 0) continue;
                m_Spots.Add(s);
                m_Grid.Add(s.X, s.Z, s);
                m_City.Add(s);
            }
        }

        public IReadOnlyList<HomeStandardSpot> Spots => m_Spots;

        /// <summary>The whole city.</summary>
        public HomeStandardArea City => m_City;

        /// <summary>The homes within <see cref="Radius"/> metres of a place.</summary>
        public HomeStandardArea At(float x, float z)
        {
            var area = new HomeStandardArea();
            m_Grid.Within(x, z, Radius, s => area.Add(s));
            return area;
        }

        /// <summary>What the layer holds for an average level: one more than it, since 0 is "nobody lives here".</summary>
        public static float Painted(double level) => (float)level + 1f;

        /// <summary>Red for bare homes, yellow half way, green at the top.</summary>
        public static NumberRamp Ramp() =>
            NumberRamp.Of(0.5f, (Painted(0), 0xC94F4F), (Painted(HomeStandards.Top / 2.0), 0xE8D44D), (Painted(HomeStandards.Top), 0x3E9E5A)).Means(NumberRamp.Meaning.GoodHigh);

        /// <summary>Colours the places where people live by the average level of the homes round them. Returns the cells coloured.</summary>
        public int Paint(NumberLayer layer) =>
            m_Grid.PaintNear(layer, PaintRadius, (x, z) =>
            {
                HomeStandardArea area = At(x, z);
                return area.Homes > 0 ? Painted(area.Mean) : 0f;
            });
    }
}
