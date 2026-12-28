using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Rail
{
    /// <summary>One ring of a vacuum tube along its line (<see cref="TubeProfile.Stations"/>).</summary>
    public struct TubeStation
    {
        /// <summary>Metres along the tube's run.</summary>
        public float Along;

        /// <summary>The tube's outside radius here, metres: <see cref="TubeProfile.Radius"/>, more on a stiffener or an expansion joint.</summary>
        public float Radius;

        /// <summary>The faces from this ring to the next are a stiffener's or a joint's collar (steel, also over glass), not the tube's skin.</summary>
        public bool Collar;
    }

    /// <summary>
    /// The vacuum tube's cross-section and the parts along it (#1179), in one
    /// place for everything that draws or fits into the tube: the tube's mesh,
    /// the pylons' saddles under it and the vehicles inside. Heights are over
    /// the running level, where the vehicles stand (y = 0); across is to the
    /// right of the track's centre line.
    ///
    /// <para>A round steel tube 4.4 m across, 2.05 m clear inside: room for
    /// the pods and for a container (2.44 m by 2.59 m) on a flat wagon. Ring
    /// stiffeners every few metres, a seam along the top, and an expansion
    /// joint, a wider collar, every few hundred metres, as on the published
    /// hyperloop test tubes and on large steel pipelines.</para>
    /// </summary>
    public static class TubeProfile
    {
        /// <summary>The tube's outside radius, metres (4.4 m across).</summary>
        public const float Radius = 2.2f;

        /// <summary>The clear radius inside the tube, metres: vehicles are checked against it.</summary>
        public const float InnerRadius = 2.05f;

        /// <summary>The tube's centre over the running level (where the vehicles stand), metres.</summary>
        public const float CentreHeight = 1.9f;

        /// <summary>
        /// The running level over the track's line, metres: the formation every
        /// track is drawn on (the road mesh's asphalt height, <c>RoadMeshBuilder.AsphaltY</c>).
        /// </summary>
        public const float RunningLevelOverLine = Roads.RoadSurfaceLevels.Carriageway;

        /// <summary>Half the width of the flat floor (the guideway) inside the tube at the running level, metres.</summary>
        public const float FloorHalfWidth = 0.8f;

        /// <summary>Sides of the tube's round outline: a multiple of four, so the glass tube's glass ends exactly at its sides.</summary>
        public const int Sides = 16;

        /// <summary>A ring stiffener about every this many metres; each stands this far out and is this long along the tube.</summary>
        public const float StiffenerSpacing = 6f, StiffenerDepth = 0.07f, StiffenerLength = 0.24f;

        /// <summary>An expansion joint about every this many metres: a collar this far out and this long, with tapered ends.</summary>
        public const float JointSpacing = 300f, JointDepth = 0.22f, JointLength = 1.0f, JointTaper = 0.12f;

        /// <summary>Half the width of the seam along the tube's top, metres.</summary>
        public const float SeamHalfWidth = 0.05f;

        /// <summary>How far a dead end's domed cap reaches beyond the tube's end, metres, and its rings from the rim to the tip.</summary>
        public const float CapDepth = 1.6f;
        public const int CapRings = 4;

        /// <summary>A switch's widened tube stands this far out of the two tubes it holds, metres.</summary>
        public const float SwitchClearance = 0.12f;

        /// <summary>Between the twin tubes' centres, metres: the vacuum tube's track spacing in the rules in force.</summary>
        public static float Spacing => SpacingIn(RailRules.Current);

        /// <summary>Between the twin tubes' centres in <paramref name="rules"/>, metres.</summary>
        public static float SpacingIn(RailRules rules) => (rules ?? RailRules.Current).Kind(RailKind.VacuumTube).TrackSpacing;

        /// <summary>The clear gap between the twin tubes' outsides, metres (room for the pylons' saddles between them).</summary>
        public static float Gap(RailRules rules = null) => SpacingIn(rules) - 2f * Radius;

        /// <summary>
        /// Point <paramref name="k"/> of a round outline of <paramref name="sides"/>
        /// sides and <paramref name="radius"/> about the tube's centre: x across,
        /// y up. Point 0 is at the bottom; they run up the right side, over the
        /// top and down the left.
        /// </summary>
        public static Vector2 Point(int k, int sides, float radius)
        {
            Vector2 n = Normal(k, sides);
            return n * radius;
        }

        /// <summary>The outward normal at point <paramref name="k"/> (smooth: the tube is round).</summary>
        public static Vector2 Normal(int k, int sides)
        {
            double a = 2.0 * Math.PI * (((k % sides) + sides) % sides) / sides;
            return new Vector2((float)Math.Sin(a), (float)-Math.Cos(a));
        }

        /// <summary>Whether the face from point <paramref name="k"/> to the next is in the upper half: the glass tube's glass.</summary>
        public static bool UpperFace(int k, int sides)
        {
            int q = sides / 4, i = ((k % sides) + sides) % sides;
            return i >= q && i < 3 * q;
        }

        /// <summary>
        /// The rings of a run of tube <paramref name="length"/> metres long, in
        /// order: its two ends, and the rings that shape its stiffeners and
        /// expansion joints. Between the rings the tube runs straight, so on a
        /// curve the rings are never far apart (a stiffener every
        /// <see cref="StiffenerSpacing"/>).
        /// </summary>
        public static List<TubeStation> Stations(float length)
        {
            var stations = new List<TubeStation>();
            if (!(length > 0f)) return stations;
            stations.Add(new TubeStation { Along = 0f, Radius = Radius });
            List<float> joints = Joints(length);
            float halfJoint = JointLength * 0.5f + JointTaper;
            foreach (float s in Stiffeners(length))
            {
                // None on an expansion joint's collar: the joint stands there instead.
                bool onJoint = false;
                foreach (float j in joints) onJoint |= Math.Abs(s - j) < halfJoint + StiffenerLength;
                if (onJoint) continue;
                Add(stations, s - StiffenerLength * 0.5f, Radius, collar: true);
                Add(stations, s, Radius + StiffenerDepth, collar: true);
                Add(stations, s + StiffenerLength * 0.5f, Radius, collar: false);
            }

            foreach (float j in joints)
            {
                Add(stations, j - halfJoint, Radius, collar: true);
                Add(stations, j - JointLength * 0.5f, Radius + JointDepth, collar: true);
                Add(stations, j + JointLength * 0.5f, Radius + JointDepth, collar: true);
                Add(stations, j + halfJoint, Radius, collar: false);
            }

            stations.Sort((a, b) => a.Along.CompareTo(b.Along));
            if (stations[stations.Count - 1].Along < length - 1e-3f)
            {
                stations.Add(new TubeStation { Along = length, Radius = Radius });
            }

            return stations;
        }

        static void Add(List<TubeStation> stations, float along, float radius, bool collar)
        {
            stations.Add(new TubeStation { Along = along, Radius = radius, Collar = collar });
        }

        /// <summary>Where the ring stiffeners stand along a run, metres: evenly, about <see cref="StiffenerSpacing"/> apart, none on a run too short for one.</summary>
        public static List<float> Stiffeners(float length)
        {
            var at = new List<float>();
            if (!(length > StiffenerLength * 2f)) return at;
            int n = Math.Max(1, (int)Math.Round(length / StiffenerSpacing));
            for (int k = 0; k < n; k++) at.Add((k + 0.5f) * length / n);
            return at;
        }

        /// <summary>Where the expansion joints stand along a run, metres: evenly, about <see cref="JointSpacing"/> apart; none on a run shorter than that.</summary>
        public static List<float> Joints(float length)
        {
            var at = new List<float>();
            int n = (int)Math.Floor(length / JointSpacing);
            for (int k = 0; k < n; k++) at.Add((k + 0.5f) * length / n);
            return at;
        }

        /// <summary>
        /// Ring <paramref name="i"/> (0 the rim, <see cref="CapRings"/> the tip) of a
        /// dead end's domed cap, a half ellipsoid: how far beyond the tube's end
        /// it lies, its radius, and its outward normal as (along, outward).
        /// </summary>
        public static void CapRing(int i, out float along, out float radius, out Vector2 normal)
        {
            double phi = Math.PI * 0.5 * Math.Min(Math.Max(i, 0), CapRings) / CapRings;
            along = (float)(CapDepth * Math.Sin(phi));
            radius = (float)(Radius * Math.Cos(phi));
            normal = Vector2.Normalize(new Vector2((float)(Math.Sin(phi) / CapDepth), (float)(Math.Cos(phi) / Radius)));
        }

        /// <summary>
        /// A switch's widened tube across (#1179): the outline round two tubes
        /// whose centres stand <paramref name="halfSpread"/> either side of its
        /// middle, a half circle of <paramref name="radius"/> round each joined by
        /// flat top and bottom. Points (x across, y up about the middle) with
        /// their outward normals, <paramref name="sides"/> of them (even), going
        /// round the same way as <see cref="Point"/>.
        /// </summary>
        public static void Capsule(float halfSpread, float radius, int sides, List<Vector2> points, List<Vector2> normals)
        {
            points.Clear();
            normals.Clear();
            int half = sides / 2;
            for (int k = 0; k < sides; k++)
            {
                // The right half circle from the bottom to the top, then the left one from the top to the bottom.
                bool right = k < half;
                double a = Math.PI * (right ? k / (double)(half - 1) : (k - half) / (double)(half - 1));
                var n = right
                    ? new Vector2((float)Math.Sin(a), (float)-Math.Cos(a))
                    : new Vector2((float)-Math.Sin(a), (float)Math.Cos(a));
                points.Add(new Vector2(right ? halfSpread : -halfSpread, 0f) + n * radius);
                normals.Add(n);
            }
        }

        /// <summary>
        /// How long a switch's widened tube is, metres: until its two roads, spreading
        /// as x² / 2R on a curve of <paramref name="curveRadius"/>, are a tube's width
        /// apart and the two tubes part.
        /// </summary>
        public static float SwitchLength(float curveRadius) =>
            curveRadius > 0f ? (float)Math.Sqrt(2.0 * curveRadius * 2.0 * Radius) : 0f;
    }
}
