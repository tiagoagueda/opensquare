using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Rail
{
    /// <summary>What a drawn part of a switch is (#1147).</summary>
    public enum SwitchPartKind : byte
    {
        /// <summary>A switch blade: the movable rail from the toe to its heel.</summary>
        Blade,

        /// <summary>The frog (crossing nose) where the two inner rails cross.</summary>
        Frog,

        /// <summary>A check rail opposite the frog, inside an outer rail, guiding the wheels past the gap.</summary>
        CheckRail,

        /// <summary>The point machine beside the toe that throws the blades.</summary>
        PointMachine,
    }

    /// <summary>One box of a switch's drawing: its centre on the ground, its heading and its size (#1147).</summary>
    public struct SwitchPart
    {
        public SwitchPartKind Kind;

        /// <summary>Where it stands: x and z on the ground, y the height of the track there (its base is above it by <see cref="Base"/>).</summary>
        public Vector3 Centre;

        /// <summary>Height of its underside above the track's line, metres.</summary>
        public float Base;

        /// <summary>Heading, radians, as <c>atan2(dx, dz)</c> of the way it runs.</summary>
        public float Yaw;

        /// <summary>Across, up and along, metres.</summary>
        public Vector3 Size;
    }

    /// <summary>
    /// The visible parts of a railway switch (#1147), laid out along its two
    /// roads from <see cref="RailSwitches.Layout"/>: the two blades from the toe
    /// to their heel, the frog where the inner rails cross, a check rail inside
    /// each outer rail opposite the frog, and the point machine beside the toe.
    /// Unity-free; the presenter only draws the boxes.
    /// </summary>
    public static class SwitchParts
    {
        /// <summary>Top of the running rails above the track's line, metres (as the track is drawn).</summary>
        public const float RailTop = 0.16f;

        /// <summary>Width of a blade, a check rail and a rail head, metres.</summary>
        public const float RailWidth = 0.07f;

        /// <summary>Length of the frog's cast nose block, metres, as a share of the switch up to this.</summary>
        public const float MaxFrogLength = 6f;

        /// <summary>A box in each this many metres along a curving blade or check rail.</summary>
        public const float Step = 1.5f;

        /// <summary>
        /// The parts of a switch of <paramref name="size"/> (index + 1) on track of
        /// <paramref name="gaugeMm"/>, its straight road along <paramref name="straight"/>
        /// and its diverging road along <paramref name="diverging"/>: centre lines
        /// as points from the toe onwards. Empty for no switch or paths too short
        /// to tell the roads apart.
        /// </summary>
        /// <param name="bothBend">
        /// The end of a passing loop (#1279), where both roads leave the single track in an S: the blades' heel and the
        /// frog then stand where the two roads really are <see cref="RailSwitches.BladeHeelSpread"/> and a gauge apart,
        /// not where the diverging road's curve off a straight one would be.
        /// </param>
        public static List<SwitchPart> Of(byte size, int gaugeMm, IReadOnlyList<Vector3> straight, IReadOnlyList<Vector3> diverging, bool bothBend = false)
        {
            if (CentralRail.Is(gaugeMm))
            {
                return CentralRailParts(size, straight, diverging, false); // #1261: one movable rail, no frog
            }

            var parts = new List<SwitchPart>();
            SwitchLayout layout = RailSwitches.Layout(size, gaugeMm);
            if (layout.End <= 0f || straight == null || diverging == null || straight.Count < 2 || diverging.Count < 2)
            {
                return parts;
            }

            float gauge = (gaugeMm > 0 ? gaugeMm : RailRules.StandardGaugeMm) / 1000f;
            float half = gauge * 0.5f;
            if (bothBend && !FitToRoads(ref layout, gauge, straight, diverging))
            {
                return parts;
            }

            // Which side the diverging road leaves to, seen along the straight one: +1 right, -1 left.
            float reach = Math.Min(layout.FrogNose, Math.Min(Length(straight), Length(diverging)));
            Vector3 sAt = At(straight, reach, 0f, out float sYaw);
            Vector3 dAt = At(diverging, reach, 0f, out _);
            float side = Lateral(sYaw, dAt - sAt);
            if (Math.Abs(side) < 1e-3f)
            {
                return parts;
            }

            float s = side > 0f ? 1f : -1f;

            // The straight blade lies against the outer rail on the diverging side; the curved blade against the other.
            AddRun(parts, SwitchPartKind.Blade, straight, layout.Toe, layout.BladeHeel, s * (half - RailWidth));
            AddRun(parts, SwitchPartKind.Blade, diverging, layout.Toe, layout.BladeHeel, -s * (half - RailWidth));

            // Check rails inside each outer rail, opposite the frog.
            AddRun(parts, SwitchPartKind.CheckRail, straight, layout.CheckRailFrom, layout.CheckRailTo, -s * (half - 2f * RailWidth));
            AddRun(parts, SwitchPartKind.CheckRail, diverging, layout.CheckRailFrom, layout.CheckRailTo, s * (half - 2f * RailWidth));

            // The frog: a block where the straight road's rail on the diverging side meets the diverging road's other rail.
            float frogLength = Math.Min(MaxFrogLength, Math.Max(1.5f, layout.End * 0.08f));
            Vector3 a = At(straight, layout.FrogNose, s * half, out float yawA);
            Vector3 b = At(diverging, layout.FrogNose, -s * half, out float yawB);
            parts.Add(new SwitchPart
            {
                Kind = SwitchPartKind.Frog,
                Centre = (a + b) * 0.5f,
                Base = 0f,
                Yaw = MeanYaw(yawA, yawB),
                Size = new Vector3(Math.Max(0.25f, Vector2.Distance(new Vector2(a.X, a.Z), new Vector2(b.X, b.Z)) + RailWidth * 2f), RailTop + 0.01f, frogLength),
            });

            // The point machine on the sleepers beside the toe, outside the track on the straight blade's side.
            Vector3 machine = At(straight, layout.Toe + 1.2f, s * (half + 0.9f), out float machineYaw);
            parts.Add(new SwitchPart
            {
                Kind = SwitchPartKind.PointMachine,
                Centre = machine,
                Base = 0f,
                Yaw = machineYaw,
                Size = new Vector3(0.45f, 0.35f, 1.1f),
            });

            return parts;
        }

        /// <summary>Moves a layout's heel, frog and check rails to where the roads are that far apart; false when they never part by a gauge.</summary>
        static bool FitToRoads(ref SwitchLayout layout, float gauge, IReadOnlyList<Vector3> straight, IReadOnlyList<Vector3> diverging)
        {
            float length = Math.Min(Length(straight), Length(diverging)), heel = 0f, frog = 0f;
            for (float at = 0f; at <= length && frog <= 0f; at += 0.1f)
            {
                float apart = Flat(At(diverging, at, 0f, out _) - At(straight, at, 0f, out _));
                if (heel <= 0f && apart >= RailSwitches.BladeHeelSpread) heel = at;
                if (apart >= gauge) frog = at;
            }

            if (frog <= 0f) return false;
            float check = Math.Max(1f, frog * 0.12f);
            layout.BladeHeel = Math.Min(heel, frog * 0.6f);
            layout.FrogNose = frog;
            layout.CheckRailFrom = Math.Max(layout.BladeHeel, frog - check);
            layout.CheckRailTo = Math.Min(length, frog + check);
            layout.End = Math.Max(layout.CheckRailTo, Math.Min(layout.End, length));
            return true;
        }

        /// <summary>
        /// The movable blade of a central-rail switch as it lies now (#1284): on the way from the road
        /// <paramref name="from"/> (0) to <paramref name="to"/> (1), <paramref name="length"/> metres from the toe.
        /// It is one flexible rail, so partly thrown it lies between the two roads all along.
        /// </summary>
        public static List<SwitchPart> CentralRailBlade(IReadOnlyList<Vector3> from, IReadOnlyList<Vector3> to, float thrown, float length)
        {
            var parts = new List<SwitchPart>();
            if (from == null || to == null || from.Count < 2 || to.Count < 2) return parts;
            length = Math.Min(length, Math.Min(Length(from), Length(to)));
            if (length <= 0.1f) return parts;
            int steps = Math.Max(2, (int)Math.Ceiling(length / Step));
            var line = new List<Vector3>(steps + 1);
            for (int i = 0; i <= steps; i++)
            {
                float at = length * i / steps;
                line.Add(Vector3.Lerp(At(from, at, 0f, out _), At(to, at, 0f, out _), Math.Max(0f, Math.Min(1f, thrown))));
            }

            AddRun(parts, SwitchPartKind.Blade, line, 0f, Length(line), 0f);
            return parts;
        }

        /// <summary>
        /// The parts of a switch on tram track with a central guide rail (#1261): one flexible blade
        /// on the track's middle line from the toe for <see cref="CentralRail.BladeLength"/>, bent along
        /// the road it is set for (the straight road, or the diverging one when <paramref name="thrown"/>),
        /// and the point machine beside the toe, outside the tyre path on the straight road's far side.
        /// No frog and no check rails: nothing crosses, and the tyres run on the road.
        /// Beyond the blade each road has a fixed rail of its own (<see cref="CentralRail.FixedRail"/>).
        /// </summary>
        public static List<SwitchPart> CentralRailParts(byte size, IReadOnlyList<Vector3> straight, IReadOnlyList<Vector3> diverging, bool thrown)
        {
            var parts = new List<SwitchPart>();
            if (straight == null || diverging == null || straight.Count < 2 || diverging.Count < 2)
            {
                return parts;
            }

            float radius = RailSwitches.Of(size)?.Radius ?? CentralRail.TightestCurveMetres;
            float blade = Math.Min(CentralRail.BladeLength(radius), Math.Min(Length(straight), Length(diverging)));
            if (blade <= 0.1f)
            {
                return parts;
            }

            Vector3 sAt = At(straight, blade, 0f, out float sYaw);
            Vector3 dAt = At(diverging, blade, 0f, out _);
            float side = Lateral(sYaw, dAt - sAt);
            if (Math.Abs(side) < 1e-3f)
            {
                return parts;
            }

            float s = side > 0f ? 1f : -1f;
            AddRun(parts, SwitchPartKind.Blade, thrown ? diverging : straight, 0f, blade, 0f);
            Vector3 machine = At(straight, Math.Min(1.2f, blade * 0.5f), -s * (CentralRail.BandHalfWidth + 0.3f), out float machineYaw);
            parts.Add(new SwitchPart
            {
                Kind = SwitchPartKind.PointMachine,
                Centre = machine,
                Base = 0f,
                Yaw = machineYaw,
                Size = new Vector3(0.45f, 0.35f, 1.1f),
            });
            return parts;
        }

        /// <summary>A run of boxes along a path from <paramref name="from"/> to <paramref name="to"/> metres, <paramref name="across"/> metres to its right.</summary>
        static void AddRun(List<SwitchPart> parts, SwitchPartKind kind, IReadOnlyList<Vector3> path, float from, float to, float across)
        {
            to = Math.Min(to, Length(path));
            for (float at = from; at < to - 1e-3f; at += Step)
            {
                float next = Math.Min(at + Step, to);
                Vector3 p0 = At(path, at, across, out _), p1 = At(path, next, across, out _);
                Vector3 d = p1 - p0;
                float run = (float)Math.Sqrt(d.X * d.X + d.Z * d.Z);
                if (run < 1e-3f) continue;
                parts.Add(new SwitchPart
                {
                    Kind = kind,
                    Centre = (p0 + p1) * 0.5f,
                    Base = kind == SwitchPartKind.Blade ? 0.02f : 0f,
                    Yaw = (float)Math.Atan2(d.X, d.Z),
                    Size = new Vector3(RailWidth, RailTop + (kind == SwitchPartKind.CheckRail ? 0.02f : 0f) - (kind == SwitchPartKind.Blade ? 0.015f : 0f), run + 0.02f),
                });
            }
        }

        /// <summary>The length of a path, metres along the ground.</summary>
        public static float Length(IReadOnlyList<Vector3> path)
        {
            float length = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                length += Flat(path[i] - path[i - 1]);
            }

            return length;
        }

        /// <summary>
        /// The point <paramref name="distance"/> metres along a path, <paramref name="across"/>
        /// metres to the right of its way, and the way's heading there (radians,
        /// <c>atan2(dx, dz)</c>). Past the end it runs on straight.
        /// </summary>
        public static Vector3 At(IReadOnlyList<Vector3> path, float distance, float across, out float yaw)
        {
            int i = 1;
            float before = 0f;
            for (; i < path.Count - 1; i++)
            {
                float piece = Flat(path[i] - path[i - 1]);
                if (before + piece >= distance) break;
                before += piece;
            }

            Vector3 a = path[i - 1], b = path[i];
            float length = Flat(b - a);
            float t = length > 1e-5f ? (distance - before) / length : 0f;
            Vector3 p = a + (b - a) * t;
            Vector3 dir = length > 1e-5f ? (b - a) / length : new Vector3(0f, 0f, 1f);
            yaw = (float)Math.Atan2(dir.X, dir.Z);
            // Right of the way (x, z) is (z, -x).
            return new Vector3(p.X + dir.Z * across, p.Y, p.Z - dir.X * across);
        }

        /// <summary>How far to the right (positive) or left of a way heading <paramref name="yaw"/> an offset lies.</summary>
        static float Lateral(float yaw, Vector3 offset)
        {
            float dx = (float)Math.Sin(yaw), dz = (float)Math.Cos(yaw);
            return offset.X * dz - offset.Z * dx;
        }

        static float MeanYaw(float a, float b) => (float)Math.Atan2(Math.Sin(a) + Math.Sin(b), Math.Cos(a) + Math.Cos(b));

        static float Flat(Vector3 d) => (float)Math.Sqrt(d.X * d.X + d.Z * d.Z);
    }
}
