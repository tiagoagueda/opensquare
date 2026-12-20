// Tram corners in junction shapes (#1258): each arm with tram track is cut back as far as the corner's curve needs.
// OpenSquare's own (MIT); not from osm2streets.

using System.Collections.Generic;
using OpenSquare.Core.Rail;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class IntersectionGeometry
    {
        /// <summary>
        /// <paramref name="arm"/> with its tram track (#1258) read from <paramref name="away"/>, its
        /// section as seen looking away from the junction: tram track in a street, or light-rail
        /// track (trams run on into it, #1111). Its gauge's tightest street curve
        /// (<see cref="TramCurves.MinRadius"/>) and where its tracks lie across it.
        /// </summary>
        public static Arm WithTram(Arm arm, CrossSection away)
        {
            if (away == null) return arm;
            bool lightRail = RailSections.RailOf(away) is RailCrossSection rail && rail.Kind == RailKind.LightRail;
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            for (int i = 0; i < away.Lanes.Count; i++)
            {
                LaneType type = away.Lanes[i].Type;
                if (type != LaneType.LightRail && !(lightRail && type == LaneType.Rail)) continue;
                float offset = away.LaneOffset(i);
                lo = math.min(lo, offset);
                hi = math.max(hi, offset);
            }

            if (lo > hi) return arm;
            arm.TramRadius = TramCurves.MinRadius(away.TrackGaugeMm);
            arm.TramTracks = new float2(lo, hi);
            return arm;
        }

        /// <summary>Below this turn, degrees, a tram corner's arms are not cut back for it: the lane network's own easing is enough (#1258).</summary>
        public const float TramCornerDegrees = 10f;

        /// <summary>
        /// How far a tram corner's curve may cut an arm back, as a share of the arm (#1258): more than
        /// <see cref="MaxTrimShare"/>, as tram track at a corner is often a short piece of its way (the
        /// curve's own stretch, its far end a joint in the same line). The Lisbon corner's track into
        /// R. dos Duques de Bragança is 15.5 m long: its 900 mm street curve (12 m) at the corner's 70°
        /// needs 8 to 9 m of it, which 45 % (7 m) does not give.
        /// </summary>
        public const float MaxTramTrimShare = 0.6f;

        /// <summary>
        /// Raises <paramref name="trims"/> so each tram corner's curve fits (#1258): for each two arms
        /// with tram track that a tram turns between (from <see cref="TramCornerDegrees"/>, at a
        /// two-arm bend from <see cref="RailBends.SwitchDegrees"/>, up to
        /// <see cref="RailBends.TramMaxTurnDegrees"/>), the curve of the inner track is as large as the
        /// kerb corners inside the turn allow (<see cref="TramCurves.CornerRadius"/>), never below the
        /// track's tightest, and each arm is cut back to where it begins (at most
        /// <see cref="MaxTramTrimShare"/> of it). Railway formations meeting
        /// with no street keep the railway rules (<see cref="TrackJunctionRoom.Raise"/>).
        /// </summary>
        static void RaiseForTrams(IReadOnlyList<Arm> arms, float[] trims, int[] order, float2[][] left, float2[][] right)
        {
            int count = arms.Count, trams = 0;
            bool street = false;
            for (int i = 0; i < count; i++)
            {
                if (arms[i].TramRadius > 0f) trams++;
                street |= arms[i].TrackRadius <= 0f;
            }

            if (trams < 2)
            {
                return;
            }

            // The kerb corners: where each road's left kerb meets the next road's right kerb, counter-clockwise, past railway formations between them.
            var kerbed = new List<int>();
            foreach (int k in order)
            {
                if (arms[k].TrackRadius <= 0f) kerbed.Add(k);
            }

            var corners = new List<float2>();
            for (int k = 0; kerbed.Count >= 2 && k < kerbed.Count; k++)
            {
                int a = kerbed[k], b = kerbed[(k + 1) % kerbed.Count];
                if (a != b && FirstIntersection(left[a], right[b], out float2 hit)) corners.Add(hit);
            }

            var inside = new List<Vector2>();
            for (int i = 0; i < count; i++)
            {
                if (arms[i].TramRadius <= 0f) continue;
                for (int j = i + 1; j < count; j++)
                {
                    if (arms[j].TramRadius <= 0f || (!street && arms[i].TrackRadius > 0f && arms[j].TrackRadius > 0f)) continue;
                    float2 di = arms[i].Direction, dj = arms[j].Direction;
                    float turn = TrackJunctionRoom.TurnDegrees(di, dj);
                    if (turn < (count == 2 ? RailBends.SwitchDegrees : TramCornerDegrees) || turn > RailBends.TramMaxTurnDegrees + RailBends.AngleTolerance)
                    {
                        continue;
                    }

                    // The inside of the turn: counter-clockwise from arm i to arm j (its left, j's right), or the other way.
                    bool ccw = di.x * dj.y - di.y * dj.x > 0f;
                    float latI = ccw ? arms[i].TramTracks.x : arms[i].TramTracks.y;
                    float latJ = ccw ? arms[j].TramTracks.y : arms[j].TramTracks.x;
                    float2 oi = arms[i].Centre[0], oj = arms[j].Centre[0];
                    float2 pi = oi + new float2(di.y, -di.x) * latI, pj = oj + new float2(dj.y, -dj.x) * latJ;

                    inside.Clear();
                    float sign = ccw ? 1f : -1f;
                    foreach (float2 c in corners)
                    {
                        float2 v = c - oi;
                        if ((di.x * v.y - di.y * v.x) * sign >= 0f && (v.x * dj.y - v.y * dj.x) * sign >= 0f) inside.Add(new Vector2(c.x, c.y));
                    }

                    float least = math.max(arms[i].TramRadius, arms[j].TramRadius);
                    float radius = TramCurves.CornerRadius(new Vector2(pi.x, pi.y), new Vector2(di.x, di.y), new Vector2(pj.x, pj.y), new Vector2(dj.x, dj.y),
                        inside, TramCurves.CornerClearance, least, math.max(least, TramCurves.MaxCornerRadius));
                    if (!TramCurves.Circle(new Vector2(pi.x, pi.y), new Vector2(di.x, di.y), new Vector2(pj.x, pj.y), new Vector2(dj.x, dj.y), radius,
                            out _, out Vector2 ta, out Vector2 tb))
                    {
                        continue;
                    }

                    // Each arm cut back to where the curve begins on it, so the curve lies in the junction (and may cross the opposite lanes).
                    float needI = math.dot(new float2(ta.X, ta.Y) - oi, di), needJ = math.dot(new float2(tb.X, tb.Y) - oj, dj);
                    float capI = arms[i].Length * MaxTramTrimShare, capJ = arms[j].Length * MaxTramTrimShare;
                    if ((needI > capI || needJ > capJ) &&
                        TramCurves.Circle(new Vector2(pi.x, pi.y), new Vector2(di.x, di.y), new Vector2(pj.x, pj.y), new Vector2(dj.x, dj.y), 0f, out _, out Vector2 meet, out _))
                    {
                        // An arm too short for the curve: the curve shrinks to what it has (never below the track's tightest), and the
                        // other arm is cut back only as far as that curve needs. The curve's two ends then stay as far from where the
                        // tracks meet, so the turn is laid as one arc, not a long straight run into a tighter bend.
                        float baseI = math.dot(new float2(meet.X, meet.Y) - oi, di), baseJ = math.dot(new float2(meet.X, meet.Y) - oj, dj);
                        float perMetre = (needI - baseI) / radius; // how far each tangent point moves up its arm per metre of radius
                        float fits = perMetre > 1e-4f ? math.min(capI - baseI, capJ - baseJ) / perMetre : radius;
                        float shrunk = math.max(least, fits);
                        if (shrunk < radius &&
                            TramCurves.Circle(new Vector2(pi.x, pi.y), new Vector2(di.x, di.y), new Vector2(pj.x, pj.y), new Vector2(dj.x, dj.y), shrunk, out _, out ta, out tb))
                        {
                            needI = math.dot(new float2(ta.X, ta.Y) - oi, di);
                            needJ = math.dot(new float2(tb.X, tb.Y) - oj, dj);
                        }
                    }

                    trims[i] = math.max(trims[i], math.min(needI, capI));
                    trims[j] = math.max(trims[j], math.min(needJ, capJ));
                }
            }
        }
    }
}
