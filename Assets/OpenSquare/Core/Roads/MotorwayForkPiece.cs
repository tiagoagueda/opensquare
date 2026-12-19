using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// A motorway or trunk road's diverge or merge drawn as a piece of its own (#1250, #1200, #1204): where three one-way
    /// carriageways meet and one of them is a slip road (<c>CrossSection.Link</c>), the carriageway runs through the
    /// node untrimmed with its lane lines, and the slip road grows from its edge. Read from the node out along the
    /// carriageway that goes on beside the slip road (the main): the extra lane tapers in from the node (or starts at
    /// full width where the carriageway on the other side of the node already carries it), runs beside the main as an
    /// auxiliary lane, then parts from it with a painted gore and chevrons between them, until the nose, where the gore
    /// is <see cref="NoseWidth"/> wide and the slip road goes on as its own road. A merge reads the same way, with
    /// the traffic the other way. No plate is drawn at the node. Lengths come from the design speeds, capped by the
    /// roads' lengths. Nothing here depends on the side of the road traffic keeps to: the slip road's side is read from
    /// where it lies, so left-hand traffic is the mirror image. Plain maths on the ground plane (x east, y north).
    /// <para>
    /// Only the drawing changes: the lanes and the trims the simulation keeps are those of the junction as built. Until
    /// the motorway fork classifier is merged (#1250), <see cref="Classify"/> is the small check that picks the nodes.
    /// </para>
    /// </summary>
    public static class MotorwayForkPiece
    {
        /// <summary>One road leaving the node, seen from the node.</summary>
        public struct Arm
        {
            /// <summary>Unit direction away from the node.</summary>
            public Vector2 Direction;

            /// <summary>The outer edges of its driving lanes, as offsets to the right of its centre line looking away from the node, metres (left &lt; right).</summary>
            public float DrivingLeft, DrivingRight;

            /// <summary>The segment's length, metres.</summary>
            public float Length;

            /// <summary>A road one way only (not track, not a roundabout's ring, not a loop).</summary>
            public bool OneWay;

            /// <summary>For a one-way road: its traffic runs towards the node.</summary>
            public bool Arriving;

            /// <summary>A slip road (<c>CrossSection.Link</c>: only imported roads are).</summary>
            public bool Link;

            /// <summary>A motorway or a trunk road (or a slip road of one).</summary>
            public bool MotorwayOrTrunk;

            /// <summary>In a tunnel: the piece is not drawn there.</summary>
            public bool Tunnel;

            /// <summary>Its design speed, km/h.</summary>
            public float DesignKmh;

            /// <summary>
            /// Its cross-section seen from the node (Forward leads away), for the shared fork classifier
            /// (<see cref="MotorwayForks.Classify"/>); null makes one from the fields above (lanes of 3.5 m).
            /// </summary>
            public Lanes.CrossSection Section;

            /// <summary>The middle of its lanes about <see cref="MotorwayForks.AheadMetres"/> out (<see cref="MotorwayForks.Arm.Ahead"/>); zero for none.</summary>
            public Vector2 Ahead;
        }

        /// <summary>The carriageway beyond the node lies within this many degrees of straight on from the main.</summary>
        public const float StraightDegrees = 30f;

        /// <summary>The slip road leaves the main at less than this many degrees.</summary>
        public const float MaxLinkDegrees = 45f;

        /// <summary>The gore's width at the nose, metres: as wide as a fork's gore is painted (RoadMeshBuilder.GoreIslandWidth).</summary>
        public const float NoseWidth = 2f;

        /// <summary>The piece reaches no further than this share of the shorter of the main and the slip road (as a junction's trim, IntersectionGeometry.MaxTrimShare).</summary>
        public const float MaxShare = 0.45f;

        /// <summary>A piece shorter than this is not drawn, metres: the node is drawn as before.</summary>
        public const float MinLength = 10f;

        /// <summary>The slip road's push and the main's shift fade out by this share of their segment, before its far end's own fade.</summary>
        public const float FadeShare = 0.75f;

        /// <summary>How hard a car slows down (or speeds up) along the auxiliary lane, m/s²: it sets the lane's length.</summary>
        public const float SpeedChange = 2.5f;

        /// <summary>The taper's length for each metre the lane widens, at least (<see cref="JunctionPlate.TaperPerOffset"/>), and at a design speed: km/h divided by this.</summary>
        public const float TaperPerKmh = 6f;

        /// <summary>The gore opens this many times slower than the taper widens.</summary>
        public const float GoreSlower = 1.5f;

        /// <summary>The piece at one node; <see cref="Valid"/> false for a node drawn as before.</summary>
        public struct Plan
        {
            public bool Valid;

            /// <summary>The arms: the carriageway on the other side of the node, the one going on beside the slip road, and the slip road.</summary>
            public int Stem, Main, Link;

            /// <summary>+1 when the slip road lies to the right of the main looking away from the node, -1 to its left.</summary>
            public int Side;

            /// <summary>A diverge (traffic comes in along the stem), else a merge.</summary>
            public bool Diverge;

            /// <summary>The main's near edge (the slip road's side), metres from its centre line towards the slip road, before its shift.</summary>
            public float Near;

            /// <summary>
            /// How far the main is moved sideways at the node, metres, positive towards the slip road, so its far edge
            /// goes on from the stem's: the lanes run through in line. Fades to nothing <see cref="ShiftZero"/> metres out.
            /// </summary>
            public float MainShift;

            /// <summary>Where the main's shift has faded out, metres from the node along it.</summary>
            public float ShiftZero;

            /// <summary>The auxiliary lane's width at the node (the stem's lane that goes on into it, else 0) and in full, metres.</summary>
            public float StartWidth, LaneWidth;

            /// <summary>Metres from the node along the main: where the taper reaches full width, where the gore starts, the nose.</summary>
            public float TaperEnd, GoreStart, Nose;

            /// <summary>Where the slip road's own mesh starts, metres from the node along it.</summary>
            public float LinkTrim;

            /// <summary>How far the slip road is pushed away from the main at its trim, metres (negative: towards it), so its inner edge is at the nose.</summary>
            public float LinkPush;

            /// <summary>Where the slip road's push has faded out, metres from the node along it.</summary>
            public float PushZero;

            /// <summary>The slip road's inner edge (towards the main), metres from its centre line.</summary>
            public float LinkInner;

            /// <summary>The sine and cosine of the angle between the main and the slip road.</summary>
            public float Sin, Cos;
        }

        static float Clamp(float v, float low, float high) => v < low ? low : v > high ? high : v;

        /// <summary>
        /// Whether a node is a motorway or trunk road's diverge or merge drawn as a piece. The fork itself, and which arm is
        /// the stem, the main and the slip road, is the shared classifier's (<see cref="MotorwayForks.Classify"/>), the same
        /// that maps the lanes through it, with the slip road told by its link flag (exactly one slip road: players' roads
        /// never are, so their junctions keep their plates). The drawing adds its own limits: every arm a one-way road on
        /// the ground or a deck, none in a tunnel, the carriageway beyond the node within <see cref="StraightDegrees"/> of
        /// the main, the slip road under <see cref="MaxLinkDegrees"/> from it.
        /// </summary>
        public static bool Classify(IReadOnlyList<Arm> arms, out int stem, out int main, out int link)
        {
            stem = main = link = -1;
            if (arms == null || arms.Count != 3) return false;
            var shared = new MotorwayForks.Arm[3];
            for (int i = 0; i < 3; i++)
            {
                Arm a = arms[i];
                if (!a.OneWay || !a.MotorwayOrTrunk || a.Tunnel || !(a.Length > 0f) || a.DrivingRight - a.DrivingLeft <= 0.1f) return false;
                Vector2 d = Vector2.Normalize(a.Direction);
                shared[i] = new MotorwayForks.Arm
                {
                    Direction = new Unity.Mathematics.float2(d.X, d.Y),
                    Section = a.Section ?? SectionOf(a),
                    Ahead = new Unity.Mathematics.float2(a.Ahead.X, a.Ahead.Y),
                };
            }

            // The traffic side only breaks a tie for the slip road's side, which the drawing reads for itself.
            MotorwayForks.Fork fork = MotorwayForks.Classify(shared, Setup.TrafficSide.Right);
            if (!fork.IsFork || !fork.LinkTagged) return false;
            stem = fork.Stem;
            main = fork.Main;
            link = fork.Link;
            Vector2 dl = Vector2.Normalize(arms[link].Direction), dm = Vector2.Normalize(arms[main].Direction);
            if (Vector2.Dot(dm, dl) < (float)Math.Cos(MaxLinkDegrees * Math.PI / 180.0)) return false;
            return -Vector2.Dot(Vector2.Normalize(arms[stem].Direction), dm) >= (float)Math.Cos(StraightDegrees * Math.PI / 180.0);
        }

        /// <summary>A one-way cross-section for an arm given without one: its driving width in lanes of 3.5 m, its way, link flag and speed.</summary>
        static Lanes.CrossSection SectionOf(in Arm a)
        {
            int count = Math.Max(1, (int)Math.Round((a.DrivingRight - a.DrivingLeft) / 3.5f));
            var direction = a.Arriving ? Lanes.LaneDirection.Backward : Lanes.LaneDirection.Forward;
            var lanes = new List<Lanes.LaneSpec>();
            for (int k = 0; k < count; k++) lanes.Add(new Lanes.LaneSpec(Lanes.LaneType.Driving, direction, 3.5f));
            return new Lanes.CrossSection("fork.arm", "fork arm", a.MotorwayOrTrunk ? Lanes.RoadClass.Motorway : Lanes.RoadClass.Local, a.DesignKmh / 3.6f, lanes)
            {
                Link = a.Link,
            };
        }

        /// <summary>The piece at a node of these arms (<see cref="Classify"/>), its lengths from the main's and the slip road's design speeds.</summary>
        public static Plan Layout(IReadOnlyList<Arm> arms)
        {
            var plan = new Plan();
            if (!Classify(arms, out int stem, out int main, out int link)) return plan;
            plan.Stem = stem;
            plan.Main = main;
            plan.Link = link;
            Arm s = arms[stem], m = arms[main], l = arms[link];
            plan.Diverge = s.Arriving;
            Vector2 dm = Vector2.Normalize(m.Direction), dl = Vector2.Normalize(l.Direction);
            Vector2 right = StripJoints.RightOf(dm);
            float across = Vector2.Dot(dl, right);
            if (Math.Abs(across) < 1e-4f) return plan;
            int side = across > 0f ? 1 : -1;
            plan.Side = side;
            plan.Cos = Clamp(Vector2.Dot(dm, dl), 0f, 1f);
            plan.Sin = Math.Abs(across);

            // Across the main, positive towards the slip road: each arm's edges (the stem looks the other way).
            float near = Math.Max(side * m.DrivingLeft, side * m.DrivingRight), far = Math.Min(side * m.DrivingLeft, side * m.DrivingRight);
            float stemNear = Math.Max(-side * s.DrivingLeft, -side * s.DrivingRight), stemFar = Math.Min(-side * s.DrivingLeft, -side * s.DrivingRight);
            float lane = l.DrivingRight - l.DrivingLeft;
            plan.Near = near;
            plan.LaneWidth = lane;
            plan.LinkInner = -Math.Min(side * l.DrivingLeft, side * l.DrivingRight);
            // The main goes on from the stem's far edge: its lanes run through in line (at most a lane's width).
            plan.MainShift = Clamp(stemFar - far, -lane, lane);
            plan.StartWidth = Clamp(stemNear - (near + plan.MainShift), 0f, lane);

            float mainKmh = Math.Max(m.DesignKmh, s.DesignKmh), linkKmh = Math.Min(l.DesignKmh, mainKmh);
            float perOffset = Math.Max(JunctionPlate.TaperPerOffset, mainKmh / TaperPerKmh);
            float vm = mainKmh / 3.6f, vl = linkKmh / 3.6f;
            float taper = (lane - plan.StartWidth) * perOffset;
            float aux = Math.Max(0f, (vm * vm - vl * vl) / (2f * SpeedChange) - taper);
            float gore = NoseWidth * perOffset * GoreSlower;
            float total = taper + aux + gore;
            float cap = MaxShare * Math.Min(m.Length, l.Length * plan.Cos);
            if (cap < MinLength) return plan;
            float scale = total > cap ? cap / total : 1f;

            plan.ShiftZero = Math.Min(Math.Max(MinLength, Math.Abs(plan.MainShift) * perOffset), FadeShare * m.Length);
            // Where the slip road, straight on its way, is already NoseWidth clear of the main: no need to go further.
            float natural = NaturalNose(plan, total * scale);
            if (natural < total * scale) scale *= natural / (total * scale);
            if (total * scale < MinLength) return plan;

            plan.TaperEnd = taper * scale;
            plan.GoreStart = (taper + aux) * scale;
            plan.Nose = total * scale;
            plan.LinkTrim = plan.Nose / Math.Max(0.05f, plan.Cos);
            if (plan.LinkTrim > MaxShare * l.Length + 1e-3f) return plan;
            // At the nose the slip road's inner edge is NoseWidth off the main's edge.
            plan.LinkPush = RequiredLateral(plan, plan.Nose) - plan.Nose * Tan(plan);
            plan.PushZero = Math.Min(plan.LinkTrim + Math.Max(MinLength, Math.Abs(plan.LinkPush) * perOffset), FadeShare * l.Length);
            plan.Valid = plan.PushZero > plan.LinkTrim + 1f;
            return plan;
        }

        static float Tan(in Plan plan) => plan.Sin / Math.Max(0.05f, plan.Cos);

        /// <summary>Where the slip road's centre must be across the main at <paramref name="x"/> metres along it, for its inner edge to be the gore's width off the main's edge.</summary>
        static float RequiredLateral(in Plan plan, float x) =>
            plan.Near + MainShiftAt(plan, x) + Gap(plan, x) + plan.LinkInner / Math.Max(0.05f, plan.Cos);

        /// <summary>The first point, metres along the main and no further than <paramref name="until"/>, where the slip road on its own straight line is the nose's width clear of the main.</summary>
        static float NaturalNose(in Plan plan, float until)
        {
            if (Clear(plan, until) <= 0f) return until;
            float low = 0f, high = until;
            for (int i = 0; i < 40; i++)
            {
                float mid = (low + high) * 0.5f;
                if (Clear(plan, mid) >= 0f) high = mid;
                else low = mid;
            }

            return high;
        }

        /// <summary>How far clear of the nose's width the slip road is on its own straight line, <paramref name="x"/> metres along the main.</summary>
        static float Clear(in Plan plan, float x) =>
            x * Tan(plan) - plan.LinkInner / Math.Max(0.05f, plan.Cos) - (plan.Near + MainShiftAt(plan, x)) - NoseWidth;

        /// <summary>The auxiliary lane's width at <paramref name="x"/> metres along the main from the node.</summary>
        public static float Width(in Plan plan, float x)
        {
            if (x <= 0f) return plan.StartWidth;
            if (plan.TaperEnd <= 0f || x >= plan.TaperEnd) return plan.LaneWidth;
            float k = x / plan.TaperEnd;
            return plan.StartWidth + (plan.LaneWidth - plan.StartWidth) * k;
        }

        /// <summary>The gore's width between the main's edge and the auxiliary lane at <paramref name="x"/> metres along the main: 0 until the gore starts, the nose's width at the nose.</summary>
        public static float Gap(in Plan plan, float x)
        {
            if (x <= plan.GoreStart) return 0f;
            float span = plan.Nose - plan.GoreStart;
            return span <= 0f ? NoseWidth : NoseWidth * Clamp((x - plan.GoreStart) / span, 0f, 1f);
        }

        /// <summary>
        /// A push that fades out in a straight line from <paramref name="amount"/> metres at the node to nothing
        /// <paramref name="zero"/> metres out, as a fork's push (<see cref="RoadForks.Shift"/>) so the mesh builder can
        /// apply it: along <paramref name="push"/>, on a segment <paramref name="length"/> long.
        /// </summary>
        public static RoadForks.Side Fade(Vector2 push, float amount, float zero, float length)
        {
            amount = Math.Abs(amount);
            if (amount < 1e-4f || zero <= 0f) return default;
            // Split mode: the push is the smooth excess of amount - distance * Sin over its blend (amount / 2, at least 0.25).
            float blend = Math.Max(0.25f, amount * 0.5f);
            return new RoadForks.Side
            {
                InFork = true,
                Split = true,
                AtNode = amount,
                Sin = (amount + blend) / zero,
                Cos = 1f,
                Push = push,
                Bisector = Vector2.Zero,
                Length = length,
            };
        }

        /// <summary>
        /// The slip road's push (<see cref="Fade"/> shaped): exactly <paramref name="amount"/> metres at
        /// <paramref name="at"/> (its trim), nothing from <paramref name="zero"/> on.
        /// </summary>
        public static RoadForks.Side FadeThrough(Vector2 push, float amount, float at, float zero, float length)
        {
            amount = Math.Abs(amount);
            if (amount < 1e-4f || zero <= at) return default;
            float low = amount, high = amount;
            while (RoadForks.Shift(Fade(push, high, zero, length), at) < amount && high < 1e4f) high *= 2f;
            for (int i = 0; i < 40; i++)
            {
                float mid = (low + high) * 0.5f;
                if (RoadForks.Shift(Fade(push, mid, zero, length), at) >= amount) high = mid;
                else low = mid;
            }

            return Fade(push, high, zero, length);
        }

        /// <summary>The main's shift towards the slip road (negative: away), <paramref name="x"/> metres along it from the node.</summary>
        public static float MainShiftAt(in Plan plan, float x) =>
            Math.Sign(plan.MainShift) * RoadForks.Shift(Fade(Vector2.UnitX, plan.MainShift, plan.ShiftZero, float.MaxValue), x);

        /// <summary>The main's shift as a push for its mesh: <paramref name="right"/> is the right of the main looking away from the node.</summary>
        public static RoadForks.Side MainFade(in Plan plan, Vector2 right, float mainLength) =>
            Fade(right * (plan.Side * Math.Sign(plan.MainShift)), plan.MainShift, plan.ShiftZero, mainLength);

        /// <summary>
        /// The slip road's push for its mesh, given how far its centre must move away from the main at its trim
        /// (<paramref name="push"/>, metres; <see cref="Plan.LinkPush"/> on straight lines): <paramref name="right"/> is the
        /// right of the main looking away from the node.
        /// </summary>
        public static RoadForks.Side LinkFade(in Plan plan, Vector2 right, float push, float linkLength) =>
            FadeThrough(right * (plan.Side * Math.Sign(push)), push, plan.LinkTrim, plan.PushZero, linkLength);
    }
}
