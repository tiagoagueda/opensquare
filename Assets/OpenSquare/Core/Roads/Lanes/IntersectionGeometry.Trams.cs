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
        /// (<see cref="TramCurves.MinRadius"/>) and where its tracks lie across it; and, of any road, its kerbs
        /// (<see cref="Arm.Carriageway"/>), which the curve keeps clear of. Of a railway it reads where the tracks lie
        /// and the curve they open into double track on (#1324).
        /// </summary>
        public static Arm WithTram(Arm arm, CrossSection away)
        {
            if (away == null) return arm;
            arm.Carriageway = away.CarriagewayEdges();
            RailCrossSection rail = RailSections.RailOf(away);
            bool lightRail = rail != null && rail.Kind == RailKind.LightRail;
            bool railway = rail != null && LaneNetworkBuilder.HasLoopSwitches(rail.Kind);
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            bool drivable = true;
            for (int i = 0; i < away.Lanes.Count; i++)
            {
                LaneType type = away.Lanes[i].Type;
                if (type != LaneType.LightRail && !(railway && type == LaneType.Rail)) continue;
                float offset = away.LaneOffset(i);
                lo = math.min(lo, offset);
                hi = math.max(hi, offset);
                drivable &= SurfaceInfo.Of(away.Lanes[i].Surface).Drivable;
            }

            if (lo > hi) return arm;
            arm.TramTracks = new float2(lo, hi);
            if (railway && !lightRail)
            {
                arm.LoopRadius = TrackJunctionRoom.SwitchRadiusOf(away);   // the line's switch for its speed, as a branch's (#1324)
                return arm;
            }

            arm.TramRadius = TramCurves.MinRadius(away.TrackGaugeMm);
            arm.TramBedDrivable = drivable;
            arm.LoopRadius = math.max(TramLoopRadius, arm.TramRadius);
            return arm;
        }

        /// <summary>Below this turn, degrees, a tram corner's arms are not cut back for it: the lane network's own easing is enough (#1258).</summary>
        public const float TramCornerDegrees = 10f;

        /// <summary>
        /// How far a tram corner's curve may cut an arm back, as a share of the arm (#1258): more than
        /// <see cref="MaxTrimShare"/>, as tram track at a corner is often a short piece of its way (the
        /// curve's own stretch, its far end a joint in the same line). The Lisbon corner's track into
        /// R. dos Duques de Bragança is 15.5 m long: its 900 mm street curve (10.5 m) at the corner's 70°
        /// needs 7 to 8 m of it, which 45 % (7 m) does not safely give.
        /// </summary>
        public const float MaxTramTrimShare = 0.6f;

        /// <summary>The most the cuts at an arm's two ends take of it together, as a share of it, when a tram corner asks for more than <see cref="MaxTrimShare"/> (#1290).</summary>
        public const float MaxBothTrimShare = 0.95f;

        /// <summary>Arms longer than this, metres, need no <see cref="FarRoom"/>: the furthest a corner's curve starts up an arm (25 m round 120°, its tracks off the centre lines) is well under <see cref="MaxTrimShare"/> of them.</summary>
        public const float FarRoomBelow = 150f;

        /// <summary>The most a tram corner may cut an arm back, metres (#1258, #1290): <see cref="MaxTramTrimShare"/> of it, less where its far end is cut back too.</summary>
        static float TramCap(in Arm arm)
        {
            float length = arm.Length;
            return math.max(length * MaxTrimShare, math.min(length * MaxTramTrimShare, length * MaxBothTrimShare - arm.FarRoom));
        }

        /// <summary>
        /// The room a short piece of street keeps at one end for the junction at the other
        /// (#1290, <see cref="Arm.FarRoom"/>), so the two cuts never meet: <paramref name="far"/>
        /// are the arms at the other junction, the piece among them at <paramref name="index"/>.
        /// Where a tram corner turns into it there too, half the piece: each end then keeps to
        /// <see cref="MaxTrimShare"/>. Otherwise what that junction cuts off it, which no tram corner
        /// changes. It depends on the roads that meet there, not on which end is worked out first.
        /// </summary>
        public static float FarRoom(IReadOnlyList<Arm> far, int index)
        {
            float length = far[index].Length;
            if (far[index].TramRadius <= 0f || length > FarRoomBelow) return 0f;
            bool street = MeetsStreet(far);
            for (int j = 0; j < far.Count; j++)
            {
                if (j != index && IsTramCorner(far, index, j, street)) return length * 0.5f;
            }

            return Compute(far, trams: false).Trims[index];
        }

        /// <summary>
        /// How far the tram corners alone cut each arm back, metres (#1290): what a junction drawn otherwise than
        /// it is built (a fork, RoadForkLayout) must still leave clear for the trams' curves. 0 for arms no tram turns into.
        /// </summary>
        public static float[] TramTrims(IReadOnlyList<Arm> arms)
        {
            var trims = new float[arms.Count];
            if (arms.Count >= 2)
            {
                Kerbs(arms, out int[] order, out float2[][] left, out float2[][] right);
                RaiseForTrams(arms, trims, order, left, right);
            }

            return trims;
        }

        /// <summary>Whether a street, not only railway formations, meets here.</summary>
        static bool MeetsStreet(IReadOnlyList<Arm> arms)
        {
            for (int i = 0; i < arms.Count; i++)
            {
                if (arms[i].TrackRadius <= 0f) return true;
            }

            return false;
        }

        /// <summary>Whether trams turn a corner between two arms that is sized by radius (<see cref="RaiseForTrams"/>).</summary>
        static bool IsTramCorner(IReadOnlyList<Arm> arms, int i, int j, bool street)
        {
            if (arms[i].TramRadius <= 0f || arms[j].TramRadius <= 0f || (!street && arms[i].TrackRadius > 0f && arms[j].TrackRadius > 0f)) return false;
            float turn = TrackJunctionRoom.TurnDegrees(arms[i].Direction, arms[j].Direction);
            return turn >= (arms.Count == 2 ? RailBends.SwitchDegrees : TramCornerDegrees) && turn <= RailBends.TramMaxTurnDegrees + RailBends.AngleTolerance;
        }

        /// <summary>An arm's left or right kerb (<see cref="Arm.Carriageway"/>); its <paramref name="edge"/> where the kerbs are not known.</summary>
        static float2[] KerbLine(in Arm arm, float2[] edge, bool left)
        {
            return arm.Carriageway.y > arm.Carriageway.x ? OffsetPolyline(arm.Centre, left ? arm.Carriageway.x : arm.Carriageway.y) : edge;
        }

        /// <summary>
        /// Raises <paramref name="trims"/> so each tram corner's curve fits (#1258): for each two arms
        /// with tram track that a tram turns between (from <see cref="TramCornerDegrees"/>, at a
        /// two-arm bend from <see cref="RailBends.SwitchDegrees"/>, up to
        /// <see cref="RailBends.TramMaxTurnDegrees"/>), the curve of the inner track is as large as the
        /// kerb corners inside the turn allow (<see cref="TramCurves.CornerRadius"/>), never below the
        /// track's tightest, and each arm is cut back to where it begins (at most
        /// <see cref="MaxTramTrimShare"/> of it, <see cref="TramCap"/>). Railway formations meeting
        /// with no street keep the railway rules (<see cref="TrackJunctionRoom.Raise"/>).
        /// </summary>
        static void RaiseForTrams(IReadOnlyList<Arm> arms, float[] trims, int[] order, float2[][] left, float2[][] right)
        {
            int count = arms.Count, trams = 0;
            bool street = MeetsStreet(arms);
            for (int i = 0; i < count; i++)
            {
                if (arms[i].TramRadius > 0f) trams++;
            }

            if (trams < 2)
            {
                return;
            }

            // The kerb corners: where each road's left kerb meets the next road's right kerb, counter-clockwise, past railway formations
            // between them. The kerbs, not the pavements' far edges (left, right): a tram's curve may not cross the pavement.
            var kerbed = new List<int>();
            foreach (int k in order)
            {
                if (arms[k].TrackRadius <= 0f) kerbed.Add(k);
            }

            var corners = new List<float2>();
            for (int k = 0; kerbed.Count >= 2 && k < kerbed.Count; k++)
            {
                int a = kerbed[k], b = kerbed[(k + 1) % kerbed.Count];
                if (a != b && FirstIntersection(KerbLine(arms[a], left[a], true), KerbLine(arms[b], right[b], false), out float2 hit)) corners.Add(hit);
            }

            var inside = new List<Vector2>();
            for (int i = 0; i < count; i++)
            {
                if (arms[i].TramRadius <= 0f) continue;
                for (int j = i + 1; j < count; j++)
                {
                    if (!IsTramCorner(arms, i, j, street)) continue;
                    float2 di = arms[i].Direction, dj = arms[j].Direction;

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
                    float capI = TramCap(arms[i]), capJ = TramCap(arms[j]);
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
