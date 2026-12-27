using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>What a site with goods is, for the distances between them.</summary>
    public enum HazardSiteKind : byte
    {
        Place = 0,
        Rack = 1,
        Tank = 2,
        /// <summary>A store, a port's tank farm or jetty, an airport's fuel farm.</summary>
        Other = 3,
    }

    /// <summary>A place or store with goods, as its neighbours see it (#1363).</summary>
    public struct HazardSite
    {
        public HazardSiteKind Kind;

        /// <summary>Its own id (0 for one not built yet) and its terminal's (0 for none).</summary>
        public long Id;
        public long Terminal;
        public Rect2 Footprint;

        /// <summary>The height of its ground, metres: a road well over or under it passes.</summary>
        public float GroundY;

        /// <summary>The UN classes it can hold (<see cref="UnClassSet"/>); 0: not dangerous, no zone.</summary>
        public uint Classes;

        /// <summary>It handles food or medicines.</summary>
        public bool Food;
        public TankProduct Product;
    }

    /// <summary>
    /// The danger zones of freight terminals (#1363): what a place or store of dangerous goods keeps clear of, both ways:
    /// other places and stores, buildings, and roads the public drives on.
    /// </summary>
    public static class HazardZones
    {
        /// <summary>Metres a road passes over or under a site to be clear of it.</summary>
        public const float PassClearance = 4.5f;

        /// <summary>A new site against those there: the worst of its distances to each.</summary>
        public static Judgement Site(in HazardSite site, IReadOnlyList<HazardSite> others)
        {
            Judgement worst = Judgement.Ok;
            if (others == null) return worst;
            foreach (HazardSite other in others)
            {
                if (site.Id != 0 && other.Id == site.Id) continue;
                float hard = Segregation.RequiredMetres(site, other, limit: true);
                float preferred = Segregation.RequiredMetres(site, other, limit: false);
                if (hard <= 0f && preferred <= 0f) continue;
                worst = Judgement.Worst(worst, Judge(Limit.AtLeast(Math.Max(preferred, hard), hard), Distance(site.Footprint, other.Footprint)));
            }

            return worst;
        }

        /// <summary>A building (or zoned growth) against the dangerous sites there.</summary>
        public static Judgement Building(in Rect2 footprint, IReadOnlyList<HazardSite> sites)
        {
            Judgement worst = Judgement.Ok;
            if (sites == null) return worst;
            Limit zone = FreightPlaceRules.Current.DangerousZone;
            foreach (HazardSite s in sites)
            {
                if (s.Classes != 0) worst = Judgement.Worst(worst, Judge(zone, Distance(footprint, s.Footprint)));
            }

            return worst;
        }

        /// <summary>
        /// A public road of <paramref name="halfWidth"/> against the dangerous sites there. One on a bridge or in a tunnel
        /// (<paramref name="mayPassOverOrUnder"/>, from <paramref name="startY"/> to <paramref name="endY"/> high) is clear
        /// where it keeps <see cref="PassClearance"/> of height from a site's ground.
        /// </summary>
        public static Judgement Road(in Bezier3 curve, float startY, float endY, bool mayPassOverOrUnder, float halfWidth, IReadOnlyList<HazardSite> sites)
        {
            Judgement worst = Judgement.Ok;
            if (sites == null || sites.Count == 0) return worst;
            Limit zone = FreightPlaceRules.Current.DangerousZone;
            float reach = zone.Preferred + halfWidth;
            float4 bounds = curve.BoundsXZ();
            int steps = 0;
            foreach (HazardSite s in sites)
            {
                if (s.Classes == 0) continue;
                float4 b = s.Footprint.Bounds();
                if (b.x > bounds.z + reach || b.z < bounds.x - reach || b.y > bounds.w + reach || b.w < bounds.y - reach) continue;
                if (steps == 0) steps = math.clamp((int)math.ceil(curve.Length() / 2f), 1, 512);
                float nearest = float.PositiveInfinity;
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    if (mayPassOverOrUnder && math.abs(math.lerp(startY, endY, t) - s.GroundY) >= PassClearance) continue;
                    nearest = math.min(nearest, Distance(s.Footprint, curve.Position(t).xz) - halfWidth);
                }

                if (!float.IsPositiveInfinity(nearest)) worst = Judgement.Worst(worst, Judge(zone, math.max(0f, nearest)));
            }

            return worst;
        }

        // A centimetre of grace: sites snapped at exactly the distance pass.
        internal static Judgement Judge(Limit limit, float metres) => limit.Judge(metres + 0.01f, FreightPlaceRules.NearDanger, FreightPlaceRules.TooNearDanger);

        /// <summary>Metres from a rectangle to a point, 0 inside it.</summary>
        public static float Distance(in Rect2 a, float2 p)
        {
            float2 d = p - a.Centre;
            float x = math.max(0f, math.abs(math.dot(d, a.Right)) - a.HalfSize.x), y = math.max(0f, math.abs(math.dot(d, a.Forward)) - a.HalfSize.y);
            return math.sqrt(x * x + y * y);
        }

        /// <summary>Metres between two rectangles, 0 where they touch or overlap.</summary>
        public static float Distance(in Rect2 a, in Rect2 b)
        {
            if (Rect2.Overlap(a, b, 0f)) return 0f;
            // Apart, the nearest points include a corner of one of them.
            Span<float2> corners = stackalloc float2[4];
            float nearest = float.PositiveInfinity;
            a.Corners(corners);
            for (int i = 0; i < 4; i++) nearest = math.min(nearest, Distance(b, corners[i]));
            b.Corners(corners);
            for (int i = 0; i < 4; i++) nearest = math.min(nearest, Distance(a, corners[i]));
            return nearest;
        }
    }
}
