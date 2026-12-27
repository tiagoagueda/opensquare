using System.Collections.Generic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// The distance dangerous goods keep from a passenger platform (#1728): a building's. A platform on a viaduct or under
    /// the ground is clear where a road would be, <see cref="HazardZones.PassClearance"/> over or under the goods' ground.
    /// </summary>
    public static class PlatformZone
    {
        /// <summary>A short length of a platform: the ground it covers, and the height of its rails.</summary>
        public readonly struct Piece
        {
            public readonly Rect2 Ground;
            public readonly float Y;

            public Piece(in Rect2 ground, float y)
            {
                Ground = ground;
                Y = y;
            }
        }

        /// <summary>A platform in pieces short enough to follow its bends, each from its edge to its back.</summary>
        public static List<Piece> Pieces(PlatformPlan plan)
        {
            var pieces = new List<Piece>();
            if (plan == null) return pieces;
            float rise = math.max(0, plan.HeightMm) / 1000f;
            int n = math.min(plan.EdgePoints.Count, plan.BackPoints.Count);
            for (int i = 0; i + 1 < n; i++)
            {
                float2 a = plan.EdgePoints[i].xz, b = plan.EdgePoints[i + 1].xz, c = plan.BackPoints[i].xz, d = plan.BackPoints[i + 1].xz;
                float2 along = math.normalizesafe(b - a + d - c);
                if (math.lengthsq(along) < 0.5f) continue;
                // The rectangle along the track that holds all four corners.
                var across = new float2(-along.y, along.x);
                float2 In(float2 p) => new float2(math.dot(p, along), math.dot(p, across));
                float2 low = math.min(math.min(In(a), In(b)), math.min(In(c), In(d))), high = math.max(math.max(In(a), In(b)), math.max(In(c), In(d)));
                float2 middle = (low + high) * 0.5f, half = (high - low) * 0.5f;
                float y = (plan.EdgePoints[i].y + plan.EdgePoints[i + 1].y) * 0.5f - rise;
                pieces.Add(new Piece(new Rect2(along * middle.x + across * middle.y, along, new float2(half.y, half.x)), y));
            }

            return pieces;
        }

        /// <summary>Metres from a platform to a site, 0 where it lies over it; +∞ where all of it passes over or under.</summary>
        /// <param name="mayPassOverOrUnder">It stands on a viaduct or under the ground.</param>
        public static float Distance(IReadOnlyList<Piece> pieces, bool mayPassOverOrUnder, in HazardSite site)
        {
            float nearest = float.PositiveInfinity;
            foreach (Piece p in pieces)
            {
                if (mayPassOverOrUnder && math.abs(p.Y - site.GroundY) >= HazardZones.PassClearance) continue;
                nearest = math.min(nearest, HazardZones.Distance(p.Ground, site.Footprint));
            }

            return nearest;
        }

        /// <summary>A platform against one site: refused under the limit, warned about under the preferred distance.</summary>
        public static Judgement Judge(IReadOnlyList<Piece> pieces, bool mayPassOverOrUnder, in HazardSite site)
        {
            if (site.Classes == 0) return Judgement.Ok;
            float metres = Distance(pieces, mayPassOverOrUnder, site);
            return float.IsPositiveInfinity(metres) ? Judgement.Ok : HazardZones.Judge(FreightPlaceRules.Current.DangerousZone, metres);
        }
    }
}
