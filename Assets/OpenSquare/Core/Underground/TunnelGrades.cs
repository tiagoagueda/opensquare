using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>How steep the ramps down to a tunnel are made (#1763). Part of the save format: append only.</summary>
    public enum RampSlope : byte
    {
        /// <summary>As gentle as the drawn length allows, down to the gentle slope, and steeper where it is short.</summary>
        Auto,
        /// <summary>The gentle slope of what runs on it, for bicycles, wheelchairs, lorries and heavy trains.</summary>
        Gentle,
        /// <summary>The steepest slope allowed at any length.</summary>
        Normal,
        /// <summary>The steepest a short ramp may have, where it stays short enough for it.</summary>
        Steep,
    }

    /// <summary>
    /// How steep a road or track may run in a tunnel and on its ramps (#1763): one limit at any length, and a
    /// steeper one for a ramp no longer than <see cref="ShortLength"/>. Grades as fractions, metres. The
    /// default value limits nothing.
    /// </summary>
    public readonly struct GradeLimits
    {
        public readonly float Normal, Short, ShortLength, Gentle;

        public GradeLimits(float normal, float shortRamp = 0f, float shortLength = 0f, float gentle = 0f)
        {
            Normal = normal;
            bool ramps = shortRamp > normal && shortLength > 0f;
            Short = ramps ? shortRamp : normal;
            ShortLength = ramps ? shortLength : 0f;
            Gentle = gentle > 0f ? Math.Min(gentle, normal) : normal * 0.5f;
        }

        /// <summary>No limit at all: what stands is built again as it was, or the design rules are switched off.</summary>
        public static readonly GradeLimits None = new GradeLimits(float.PositiveInfinity);

        public bool Known => Normal > 0f;

        /// <summary>Whether a short ramp may be steeper than the rest.</summary>
        public bool HasShort => ShortLength > 0f;

        public override string ToString() => HasShort ? $"{Normal:P1}, {Short:P1} up to {ShortLength:0} m" : $"{Normal:P1}";
    }

    /// <summary>
    /// The slopes of tunnels and their ramps (#1763): the limits by what runs in them, whether a line keeps
    /// to them, and the slopes to try for a ramp. Unity-free and deterministic.
    /// </summary>
    public static class TunnelGrades
    {
        /// <summary>Allowed over a limit, for rounding along curves.</summary>
        public const float Slack = 0.0005f;

        /// <summary>Allowed over the length of a short ramp, metres.</summary>
        const float LengthSlack = 1f;

        /// <summary>Planned ramps keep this share of a slope, so that rounding along curves never takes them over it.</summary>
        public const float Share = 0.95f;

        const int AutoSteps = 5, ShortSteps = 3;

        /// <summary>
        /// The limits for one use. <paramref name="line"/> is the steepest the road's class or the track's kind may be
        /// anywhere (0 when not known). A road, tram, bus or path is held to both; a railway's ramp may be steeper
        /// than its line, as real ones are, but no more than <see cref="TunnelRules.RailShortRampTimes"/> times.
        /// </summary>
        public static GradeLimits For(TunnelUse use, float line, TunnelRules rules = null, bool rubberTyred = false)
        {
            rules ??= TunnelRules.Current;
            TunnelUseRules r = rules.For(use);
            float inside = use == TunnelUse.Road ? rules.RoadMaxGrade : r.MaxGrade;
            float normal = inside > 0f && line > 0f ? Math.Min(inside, line) : Math.Max(inside, line);
            float steep = r.ShortMaxGrade;
            if (line > 0f)
            {
                steep = OnRails(use) ? Math.Min(steep, line * Math.Max(1f, rules.RailShortRampTimes)) : Math.Min(steep, line);
            }

            if (rubberTyred && OnRails(use) && r.ShortMaxGrade > 0f) steep = Math.Max(steep, rules.RubberShortMaxGrade);   // tyres grip where wheels slip
            return new GradeLimits(normal, steep, r.ShortRampLength, r.GentleGrade);
        }

        /// <summary>A line whose own rules say how steep it may be; trams, buses and paths go by their road's class.</summary>
        static bool OnRails(TunnelUse use) =>
            !TunnelUses.IsRoad(use) && use != TunnelUse.Tram && use != TunnelUse.FootCycle && use != TunnelUse.Canal;

        /// <summary>
        /// The longest stretch steeper than <paramref name="above"/> without a break, metres in plan. Going down and then
        /// up again are two ramps.
        /// </summary>
        public static float LongestSteeper(IReadOnlyList<Vector3> route, float above)
        {
            float longest = 0f, now = 0f;
            int way = 0;
            for (int i = 1; i < route.Count; i++)
            {
                float run = new Vector2(route[i].X - route[i - 1].X, route[i].Z - route[i - 1].Z).Length();
                if (run <= 1e-3f) continue;
                float grade = (route[i].Y - route[i - 1].Y) / run;
                if (Math.Abs(grade) <= above + Slack)
                {
                    now = 0f;
                    way = 0;
                    continue;
                }

                if (Math.Sign(grade) != way) now = 0f;
                way = Math.Sign(grade);
                now += run;
                longest = Math.Max(longest, now);
            }

            return longest;
        }

        /// <summary>Whether a line keeps to the limits whose steepest slope is <paramref name="grade"/> and which is over the normal one for <paramref name="steeper"/> metres.</summary>
        public static bool Allows(in GradeLimits limits, float grade, float steeper) =>
            grade <= limits.Normal + Slack || (grade <= limits.Short + Slack && steeper <= limits.ShortLength + LengthSlack);

        /// <summary>
        /// The same for a line through <paramref name="bends"/> (distance along, height) from <paramref name="start"/>
        /// to <paramref name="end"/> high.
        /// </summary>
        public static bool Allows(in GradeLimits limits, IReadOnlyList<(float s, float height)> bends, float length, float start, float end)
        {
            var route = new List<Vector3>(bends.Count + 2) { new Vector3(0f, start, 0f) };
            foreach ((float s, float height) in bends) route.Add(new Vector3(s, height, 0f));
            route.Add(new Vector3(length, end, 0f));
            return Allows(limits, TunnelDesigner.SteepestGrade(route), LongestSteeper(route, limits.Normal));
        }

        /// <summary>
        /// Whether every stretch of a line steeper than <paramref name="line"/> allows at any length is a short ramp to
        /// a tunnel: no steeper than one may be, some of it in a tunnel (<paramref name="inTunnel"/>, by point), and no
        /// longer than one may be. The points from <paramref name="first"/> to <paramref name="last"/> are drawn now;
        /// those before and after stand already. A stretch that goes on into them is as long as it is with them, so a
        /// ramp does not get a new length with each piece drawn; one that is all theirs stays as it is.
        /// </summary>
        public static bool OnlyShortRampsSteeper(in GradeLimits line, IReadOnlyList<Vector3> route, IReadOnlyList<bool> inTunnel, int first, int last)
        {
            float normal = line.Normal, steepest = line.Short, longest = line.ShortLength;
            int way = 0;
            float length = 0f;
            bool drawn = false, reaches = false, tooSteep = false;
            bool Keeps() => !drawn || (!tooSteep && reaches && length <= longest + LengthSlack);
            for (int i = 1; i < route.Count; i++)
            {
                float run = new Vector2(route[i].X - route[i - 1].X, route[i].Z - route[i - 1].Z).Length();
                if (run <= 1e-3f) continue;
                float grade = (route[i].Y - route[i - 1].Y) / run;
                int now = Math.Abs(grade) <= normal + Slack ? 0 : Math.Sign(grade);
                if (now != way)
                {
                    if (!Keeps()) return false;
                    (way, length, drawn, reaches, tooSteep) = (now, 0f, false, false, false);
                }

                if (now == 0) continue;
                length += run;
                reaches |= inTunnel[i - 1] || inTunnel[i];
                if (i <= first || i > last) continue;
                drawn = true;
                tooSteep |= Math.Abs(grade) > steepest + Slack;
            }

            return Keeps();
        }

        /// <summary>The slopes to try for a ramp, in order: the first that fits is built.</summary>
        public static List<float> Slopes(in GradeLimits limits, RampSlope slope)
        {
            var tries = new List<float>();
            switch (slope)
            {
                case RampSlope.Gentle:
                    tries.Add(limits.Gentle * Share);
                    break;
                case RampSlope.Normal:
                    tries.Add(limits.Normal * Share);
                    break;
                case RampSlope.Steep:
                    if (limits.HasShort) tries.Add(limits.Short * Share);
                    tries.Add(limits.Normal * Share);
                    break;
                default:
                    for (int i = 0; i < AutoSteps; i++) tries.Add((limits.Gentle + (limits.Normal - limits.Gentle) * i / (AutoSteps - 1)) * Share);
                    for (int i = 1; i <= ShortSteps && limits.HasShort; i++) tries.Add((limits.Normal + (limits.Short - limits.Normal) * i / ShortSteps) * Share);
                    break;
            }

            return tries;
        }

        /// <summary>
        /// Where a ramp of the slope chosen ends, for a line drawn between the ground and a depth: the line drops at that
        /// slope from its higher end and runs level at the lower end's height. False, for the even slope as drawn, when
        /// the slope is left to the game or the line is no gentler than it.
        /// </summary>
        public static bool RampBend(in GradeLimits limits, RampSlope slope, float length, float start, float end, float minPiece, out (float s, float height) bend)
        {
            bend = default;
            if (slope == RampSlope.Auto || !limits.Known || float.IsInfinity(limits.Normal)) return false;
            float drop = Math.Abs(start - end);
            foreach (float grade in Slopes(limits, slope))
            {
                float run = drop / grade;
                if (run < minPiece || length - run < minPiece) continue;
                if (grade > limits.Normal + Slack && run > limits.ShortLength) continue;
                bend = start > end ? (run, end) : (length - run, start);
                return true;
            }

            return false;
        }

        /// <summary>
        /// The limits of a ramp up to a bridge (#1765): <paramref name="most"/> at any length, for a short ramp too, and the
        /// gentle slope of <paramref name="limits"/>. Steep is as normal there.
        /// </summary>
        public static GradeLimits OnBridge(in GradeLimits limits, float most) => new GradeLimits(most, gentle: limits.Gentle);

        /// <summary>
        /// Where a ramp up to a bridge ends (#1765), for a line drawn between the ground and a height: it climbs at the slope
        /// chosen from its lower end and runs level at the higher end's height. It stays <paramref name="minPiece"/> clear of the
        /// ends and of the <paramref name="joints"/> on the way (distances along), with a longer and gentler ramp where one is in
        /// the way. False, for the even slope as drawn, as <see cref="RampBend"/> is.
        /// </summary>
        public static bool RiseBend(in GradeLimits limits, RampSlope slope, float length, float start, float end, float minPiece, IReadOnlyList<float> joints, out (float s, float height) bend)
        {
            bend = default;
            float rise = Math.Abs(start - end);
            if (slope == RampSlope.Auto || rise <= 0f || !limits.Known || float.IsInfinity(limits.Normal)) return false;
            float run = Math.Max(minPiece, rise / ((slope == RampSlope.Gentle ? limits.Gentle : limits.Normal) * Share));
            for (bool moved = true; moved;)
            {
                moved = false;
                for (int i = 0; i < joints.Count; i++)
                {
                    float at = start < end ? joints[i] : length - joints[i]; // from the lower end
                    if (Math.Abs(run - at) >= minPiece - 1e-3f) continue;
                    run = at + minPiece;
                    moved = true;
                }
            }

            if (length - run < minPiece) return false;
            bend = start < end ? (run, end) : (length - run, start);
            return true;
        }
    }
}
