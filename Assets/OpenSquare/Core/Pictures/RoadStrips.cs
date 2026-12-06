using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Pictures
{
    /// <summary>One flat or raised strip of a road's picture, across the road.</summary>
    public readonly struct RoadStrip
    {
        /// <summary>Distance from the road's left edge, metres.</summary>
        public readonly float Left;
        public readonly float Width;

        /// <summary>How far it stands above the road, metres (a kerbed sidewalk, ballast); 0 for flat.</summary>
        public readonly float Height;

        /// <summary>0xRRGGBB.</summary>
        public readonly uint Colour;

        public RoadStrip(float left, float width, float height, uint colour)
        {
            Left = left;
            Width = width;
            Height = height;
            Colour = colour;
        }
    }

    /// <summary>
    /// What a road or track preset looks like from above and aside, as strips
    /// across it (issue #467): the lanes' surfaces, kerbs, and the white lines
    /// between traffic lanes. The Unity side lays them along a short piece of
    /// road and renders it. Unity-free.
    /// </summary>
    public static class RoadStrips
    {
        public const uint LineColour = 0xF0F0EC;
        public const float LineWidth = 0.15f;
        const float LineHeight = 0.02f;

        /// <summary>The strips of a cross-section given as its lanes, left to right: lanes, then the lines on them.</summary>
        public static List<RoadStrip> Of(IReadOnlyList<(LaneType type, float width, Surface surface)> lanes)
        {
            var strips = new List<RoadStrip>();
            float x = 0f;
            for (int i = 0; i < lanes.Count; i++)
            {
                (LaneType type, float width, Surface surface) = lanes[i];
                strips.Add(new RoadStrip(x, width, HeightOf(type), ColourOf(type, surface)));
                if (i + 1 < lanes.Count && IsTraffic(type) && IsTraffic(lanes[i + 1].type))
                {
                    // A line on the edge between two lanes of traffic, just above them.
                    strips.Add(new RoadStrip(x + width - LineWidth * 0.5f, LineWidth, LineHeight, LineColour));
                }

                x += width;
            }

            return strips;
        }

        public static float TotalWidth(IReadOnlyList<(LaneType type, float width, Surface surface)> lanes)
        {
            float w = 0f;
            foreach ((LaneType _, float width, Surface _) in lanes) w += width;
            return w;
        }

        static bool IsTraffic(LaneType t) => t == LaneType.Driving || t == LaneType.Bus || t == LaneType.Biking || t == LaneType.SharedLeftTurn;

        public static float HeightOf(LaneType type) => type switch
        {
            LaneType.Sidewalk => 0.15f,
            LaneType.Median => 0.15f,
            LaneType.Planting => 0.1f,
            LaneType.Buffer => 0.05f,
            LaneType.Rail => 0.25f,
            _ => 0f,
        };

        public static uint ColourOf(LaneType type, Surface surface)
        {
            switch (type)
            {
                case LaneType.Bus: return 0x8E3B3B;
                case LaneType.Biking: return 0x3F7F5A;
                case LaneType.Construction: return 0xD98A2B;
                case LaneType.Planting: return 0x4F7F3C;
                case LaneType.Median: return surface == Surface.Grass ? 0x5E8C45 : SurfaceColour(surface);
                case LaneType.LightRail: return 0x6E6A66;
                case LaneType.Rail: return 0x85817C;
                default: return SurfaceColour(surface);
            }
        }

        public static uint SurfaceColour(Surface surface) => surface switch
        {
            Surface.Asphalt => 0x4A4D52,
            Surface.Concrete => 0x9A9A96,
            Surface.Setts => 0x7D7B78,
            Surface.Calcada => 0xB9B3A6,
            Surface.Gravel => 0x9C9488,
            Surface.Dirt => 0x7A6248,
            Surface.Pavers => 0xA68B7C,
            Surface.Grass => 0x5E8C45,
            Surface.Ballast => 0x8A8782,
            _ => 0x808080,
        };
    }
}
