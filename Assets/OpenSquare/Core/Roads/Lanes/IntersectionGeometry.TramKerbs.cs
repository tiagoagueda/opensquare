// The inside of tram corners in junction shapes (#1325): the pavement rounded off where a tram's curve would cross it.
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
        /// The inner track of every way trams turn between two arms, cut back by <paramref name="trims"/>, as points
        /// along its centre line (<see cref="TramKerbs.Track"/>): what the kerbs inside those turns keep clear of.
        /// </summary>
        public static List<List<Vector2>> TramCurvesThrough(IReadOnlyList<Arm> arms, IReadOnlyList<float> trims)
        {
            var tracks = new List<List<Vector2>>();
            bool street = MeetsStreet(arms);
            for (int i = 0; i < arms.Count; i++)
            {
                if (arms[i].TramRadius <= 0f) continue;
                for (int j = i + 1; j < arms.Count; j++)
                {
                    if (!IsTramCorner(arms, i, j, street)) continue;
                    float2 pi = PointAt(arms[i].Centre, trims[i], out float2 di), pj = PointAt(arms[j].Centre, trims[j], out float2 dj);
                    bool ccw = di.x * dj.y - di.y * dj.x > 0f;
                    pi += new float2(di.y, -di.x) * (ccw ? arms[i].TramTracks.x : arms[i].TramTracks.y);
                    pj += new float2(dj.y, -dj.x) * (ccw ? arms[j].TramTracks.y : arms[j].TramTracks.x);
                    var points = new List<Vector2>();
                    if (TramKerbs.Track(V(pi), V(di), V(pj), V(dj), points, out _)) tracks.Add(points);
                }
            }

            return tracks;
        }

        /// <summary>
        /// The back of the pavement inside the corner from arm <paramref name="a"/> counter-clockwise to arm
        /// <paramref name="b"/>, rounded off with its kerb; null where no tram's curve comes too near, so the corner
        /// where the pavements' far edges meet, <paramref name="corner"/>, stands.
        /// </summary>
        static List<float2> RoundedCorner(IReadOnlyList<Arm> arms, float[] trims, int a, int b, float2 corner, List<List<Vector2>> tracks)
        {
            Arm armA = arms[a], armB = arms[b];
            if (tracks.Count == 0 || armA.Carriageway.y <= armA.Carriageway.x || armB.Carriageway.y <= armB.Carriageway.x) return null;
            float2 pa = PointAt(armA.Centre, trims[a], out float2 da), pb = PointAt(armB.Centre, trims[b], out float2 db);
            if (da.x * db.y - da.y * db.x <= 1e-3f) return null; // only the inside of a turn
            float2 ra = new float2(da.y, -da.x), rb = new float2(db.y, -db.x);
            float2 ka = pa + ra * armA.Carriageway.x, kb = pb + rb * armB.Carriageway.y;
            float2 ba = pa - ra * armA.LeftHalfWidth, bb = pb + rb * armB.RightHalfWidth;
            if (!JunctionCorners.Meet(V(ka), V(da), V(kb), V(db), float.MaxValue, out Vector2 tip) ||
                !JunctionCorners.Meet(V(ba), V(da), V(bb), V(db), float.MaxValue, out Vector2 behind) ||
                math.distance(new float2(behind.X, behind.Y), corner) > 1f)
            {
                return null;
            }

            float clearance = TramCurves.CornerClearance;
            if (arms.Count == 2 && armA.TramRadius > 0f)
            {
                clearance = TramKerbs.BendClearance(armA.TramBedDrivable, armA.TramTracks.x - armA.Carriageway.x, clearance);
            }

            var kerb = new List<Vector2> { V(ka), tip, V(kb) };
            var back = new List<Vector2> { V(ba), behind, V(bb) };
            if (!TramKerbs.Round(kerb, back, V(da), V(db), tracks, clearance)) return null;
            var points = new List<float2>();
            for (int i = 1; i < back.Count - 1; i++) points.Add(new float2(back[i].X, back[i].Y));
            return points;
        }

        static Vector2 V(float2 p) => new Vector2(p.x, p.y);
    }
}
