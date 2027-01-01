using System;
using System.Collections.Generic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>A straight piece of a line on the ground round dangerous goods, metres on X/Z.</summary>
    public readonly struct HazardRingPiece
    {
        public readonly float2 A, B;

        /// <summary>The line nothing may cross; else the one it should not.</summary>
        public readonly bool Limit;

        public HazardRingPiece(float2 a, float2 b, bool limit)
        {
            A = a;
            B = b;
            Limit = limit;
        }
    }

    /// <summary>
    /// The lines round dangerous goods while something is built near them (#1363): one at the distance to keep, one at the
    /// limit, as <see cref="HazardZones"/> judges them, from the edge of each site's ground. Where zones meet there is one
    /// line round them all. Plain arithmetic; the same sites always give the same pieces in the same order.
    /// </summary>
    public static class HazardRings
    {
        /// <summary>The longest piece, metres: short enough to follow the ground and to end where another zone begins.</summary>
        public const float PieceLength = 2f;

        const int CornerPieces = 6;

        /// <summary>
        /// The distances to keep from a site: from a building or a public road, or with a part in hand
        /// (<paramref name="drawn"/>) from that part, which may be more (their classes keep apart) or nothing (a rack beside its
        /// own tank). 0 for none.
        /// </summary>
        public static (float preferred, float limit) MetresOf(in HazardSite site, HazardSite? drawn = null)
        {
            if (site.Classes == 0) return (0f, 0f);
            Limit zone = FreightPlaceRules.Current.DangerousZone;
            if (!(drawn is HazardSite part)) return (Math.Max(zone.Preferred, zone.Hard), zone.Hard);
            if (part.Id != 0 && part.Id == site.Id) return (0f, 0f);
            float limit = Segregation.RequiredMetres(site, part, limit: true);
            return (Math.Max(limit, Segregation.RequiredMetres(site, part, limit: false)), limit);
        }

        /// <summary>The lines round every site with dangerous goods, for the part in hand or, without one, for buildings and roads.</summary>
        public static List<HazardRingPiece> Pieces(IReadOnlyList<HazardSite> sites, HazardSite? drawn = null)
        {
            var pieces = new List<HazardRingPiece>();
            if (sites == null) return pieces;
            var zones = new List<(Rect2 ground, float metres)>();
            foreach (bool limit in new[] { false, true })
            {
                zones.Clear();
                foreach (HazardSite s in sites)
                {
                    (float preferred, float hard) = MetresOf(s, drawn);
                    // One line where both are the same: the limit's.
                    float metres = limit ? hard : preferred > hard ? preferred : 0f;
                    if (metres > 0f) zones.Add((s.Footprint, metres));
                }

                Outline(zones, limit, pieces);
            }

            return pieces;
        }

        static void Outline(List<(Rect2 ground, float metres)> zones, bool limit, List<HazardRingPiece> into)
        {
            var bounds = new float4[zones.Count];
            for (int i = 0; i < bounds.Length; i++)
            {
                float4 b = zones[i].ground.Bounds();
                float m = zones[i].metres;
                bounds[i] = new float4(b.x - m, b.y - m, b.z + m, b.w + m);
            }

            var line = new List<float2>();
            for (int i = 0; i < zones.Count; i++)
            {
                line.Clear();
                Around(zones[i].ground, zones[i].metres, line);
                for (int k = 0; k < line.Count; k++)
                {
                    float2 a = line[k], b = line[(k + 1) % line.Count];
                    if (math.distancesq(a, b) > 1e-6f && !Covered(zones, bounds, i, (a + b) / 2f)) into.Add(new HazardRingPiece(a, b, limit));
                }
            }
        }

        // Inside another's zone: that line is not on the outside. Of two that share a line, the first draws it.
        static bool Covered(List<(Rect2 ground, float metres)> zones, float4[] bounds, int own, float2 p)
        {
            // A straight piece of a round corner runs a little inside its own line.
            float off = HazardZones.Distance(zones[own].ground, p) - zones[own].metres;
            for (int j = 0; j < zones.Count; j++)
            {
                if (j == own || p.x < bounds[j].x || p.y < bounds[j].y || p.x > bounds[j].z || p.y > bounds[j].w) continue;
                float past = HazardZones.Distance(zones[j].ground, p) - zones[j].metres;
                if (past < off - 0.01f || (past < off + 0.01f && j < own)) return true;
            }

            return false;
        }

        /// <summary>Adds the points round a rectangle at a distance from its edge, its corners round, back to near the first.</summary>
        public static void Around(in Rect2 r, float metres, List<float2> into)
        {
            for (int corner = 0; corner < 4; corner++)
            {
                // Anticlockwise from the front right one.
                float2 at = r.Point(CornerOf(r, corner)), next = r.Point(CornerOf(r, corner + 1));
                for (int i = 0; i <= CornerPieces; i++)
                {
                    float turn = math.PI / 2f * (corner + i / (float)CornerPieces);
                    into.Add(at + (r.Right * math.cos(turn) + r.Forward * math.sin(turn)) * metres);
                }

                float2 from = into[into.Count - 1], along = next - at;
                int steps = math.clamp((int)math.ceil(math.length(along) / PieceLength), 1, 2_000);
                for (int i = 1; i < steps; i++) into.Add(from + along * (i / (float)steps));
            }
        }

        static float2 CornerOf(in Rect2 r, int corner) => (corner & 3) switch
        {
            0 => r.HalfSize,
            1 => new float2(-r.HalfSize.x, r.HalfSize.y),
            2 => -r.HalfSize,
            _ => new float2(r.HalfSize.x, -r.HalfSize.y),
        };

        /// <summary>A mark of what the lines are drawn from: the same for the same sites and the same part's sort, so that they are kept until one changes.</summary>
        public static ulong MarkOf(IReadOnlyList<HazardSite> sites, HazardSite? drawn = null)
        {
            ulong mark = 14695981039346656037UL;
            void Add(long value) => mark = unchecked((mark ^ (ulong)value) * 1099511628211UL);
            void Metres(float v) => Add((long)Math.Round(v * 100.0));
            void Sort(in HazardSite s)
            {
                Add(s.Id);
                Add(s.Terminal);
                Add(((long)s.Classes << 16) | ((long)s.Kind << 8) | ((long)s.Product << 1) | (s.Food ? 1L : 0L));
            }

            Limit zone = FreightPlaceRules.Current.DangerousZone;
            Metres(zone.Preferred);
            Metres(zone.Hard);
            if (drawn is HazardSite part) Sort(part);
            else Add(-1);
            foreach (HazardSite s in sites)
            {
                if (s.Classes == 0) continue;
                Sort(s);
                Metres(s.Footprint.Centre.x);
                Metres(s.Footprint.Centre.y);
                Metres(s.Footprint.Forward.x);
                Metres(s.Footprint.Forward.y);
                Metres(s.Footprint.HalfSize.x);
                Metres(s.Footprint.HalfSize.y);
            }

            return mark;
        }
    }
}
