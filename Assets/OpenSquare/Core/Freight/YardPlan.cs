using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>What the yard brush lays (#1363): parallel tracks beside the first, each with its own role.</summary>
    public struct YardRequest
    {
        /// <summary>The first track, as dragged.</summary>
        public Bezier3 First;
        public RailKind Kind;

        /// <summary>Metres between the centre lines of neighbouring tracks.</summary>
        public float Spacing;

        /// <summary>One role a track, from the first outwards; its length is the number of tracks.</summary>
        public FreightTrackRole[] Roles;

        /// <summary>The side the other tracks lie on, along the first: 1 right, -1 left.</summary>
        public sbyte Side;

        /// <summary>A timetabled line uses track these works touch: the dearer markup (S6).</summary>
        public bool LiveLine;
    }

    public struct YardTrackPlan
    {
        public Bezier3 Curve;
        public FreightTrackRole Role;
        /// <summary>Its curve, its grade for its role, and its distance from the track before it.</summary>
        public Judgement Radius, Grade, Spacing;

        public readonly Judgement Worst => Judgement.Worst(Judgement.Worst(Radius, Grade), Spacing);
    }

    /// <summary>A yard as it would be laid: every track with what is said of it, and the price. The tool and the command both make it.</summary>
    public sealed class YardPlan
    {
        public readonly List<YardTrackPlan> Tracks = new List<YardTrackPlan>();
        public Judgement Worst = Judgement.Ok;
        public bool Allowed = true;

        /// <summary>Why it is refused, or warned about; English, translated when shown; empty when nothing is said.</summary>
        public string Reason = string.Empty;
        public long CostCents;

        /// <summary>Upkeep a year, without any markup.</summary>
        public long UpkeepCentsPerYear;

        internal void Say(in Judgement j)
        {
            Judgement worst = Judgement.Worst(Worst, j);
            if (worst.Verdict != Worst.Verdict) Reason = j.Reason;
            Worst = worst;
            Allowed = !worst.IsRefused;
        }

        internal YardPlan Refuse(string reason)
        {
            Say(new Judgement(LimitVerdict.Refuse, reason, 0f, 0f));
            return this;
        }
    }

    public static class YardPlanner
    {
        public const int MaxTracks = 12;

        /// <summary>
        /// The tracks of a request: parallels of the first at the spacing asked for. The first and the last gap are at
        /// least the preferred ladder spacing where a track beside them is for arrivals, departures or sorting. No points
        /// or signals: the throat is the player's [X4].
        /// </summary>
        public static YardPlan Plan(in YardRequest request, FreightTrackRules rules, FreightPartCosts costs)
        {
            rules ??= FreightTrackRules.Current;
            costs ??= FreightPartCosts.Current;
            var plan = new YardPlan();
            int n = request.Roles?.Length ?? 0;
            if (n < 1 || n > MaxTracks) return plan.Refuse(BadCount);
            foreach (FreightTrackRole role in request.Roles)
            {
                if (!FreightTrackRoles.IsValid(role)) return plan.Refuse(BadCount);
            }

            if (!(request.Spacing > 0f) || float.IsInfinity(request.Spacing)) return plan.Refuse(FreightTrackRules.TooClose);
            float length = request.First.Length();
            if (!(length >= MinLength)) return plan.Refuse(TooShort);

            int side = request.Side < 0 ? -1 : 1;
            float offset = 0f;
            long cents = 0;
            for (int i = 0; i < n; i++)
            {
                FreightTrackRole role = request.Roles[i];
                Judgement spacing = Judgement.Ok;
                if (i > 0)
                {
                    bool ladder = (i == 1 || i == n - 1) && (FreightTrackRoles.WantsLadder(role) || FreightTrackRoles.WantsLadder(request.Roles[i - 1]));
                    float gap = ladder ? Math.Max(request.Spacing, rules.LadderSpacing.Preferred) : request.Spacing;
                    offset += gap;
                    // A gap asked for too narrow is refused also where the ladder makes it wider.
                    spacing = rules.Spacing.Judge(request.Spacing, FreightTrackRules.CloserThanPreferred, FreightTrackRules.TooClose);
                }

                Bezier3 curve = i == 0 ? request.First : Parallel(request.First, side * offset);
                bool hump = role == FreightTrackRole.Hump;
                var track = new YardTrackPlan
                {
                    Curve = curve,
                    Role = role,
                    Radius = rules.Radius(role, request.Kind).Judge(RailSections.MinRadius(curve, 32), FreightTrackRules.TighterThanPreferred, FreightTrackRules.TooTight),
                    Grade = rules.Grade(role, request.Kind).Judge(PlatformPlan.GradeBetween(curve, 0f, 1f), FreightTrackRules.SteeperThanPreferred,
                        hump ? FreightTrackRules.HumpTooSteep : FreightTrackRules.TooSteep),
                    Spacing = spacing,
                };
                // An inner parallel folds when the bend is tighter than its offset: it would run backwards somewhere.
                if (i > 0 && Folds(request.First, curve)) track.Radius = new Judgement(LimitVerdict.Refuse, FreightTrackRules.TooTight, 0f, rules.Radius(role, request.Kind).Hard);
                plan.Tracks.Add(track);
                plan.Say(track.Worst);
                float metres = curve.Length();
                cents += costs.TrackCents(role, metres);
                plan.UpkeepCentsPerYear += costs.TrackUpkeepCents(role, metres);
            }

            plan.CostCents = FreightPartCosts.Marked(cents, request.LiveLine);
            return plan;
        }

        /// <summary>
        /// The track beside another, <paramref name="offset"/> metres to its right. Its handles are as much longer or shorter
        /// as its bend is at each end, so a wide bend stays one: <see cref="Bezier3.Offset"/> keeps them, which is for lanes.
        /// </summary>
        static Bezier3 Parallel(in Bezier3 c, float offset)
        {
            // How long the parallel is beside a piece of the track with these derivatives: less inside a bend, more outside.
            float Beside(Unity.Mathematics.float3 v, Unity.Mathematics.float3 a)
            {
                double speed = Math.Sqrt((double)v.x * v.x + (double)v.z * v.z);
                if (speed < 1e-3) return 1f;
                double toRight = ((double)v.z * a.x - (double)v.x * a.z) / (speed * speed * speed);
                return (float)(1.0 - toRight * offset);
            }

            Unity.Mathematics.float3 start = c.B - c.A, end = c.D - c.C, atStart = 6f * (c.A - 2f * c.B + c.C), atEnd = 6f * (c.B - 2f * c.C + c.D);
            Unity.Mathematics.float3 a0 = c.A + c.Right(0f) * offset, d0 = c.D + c.Right(1f) * offset;
            return new Bezier3(a0, a0 + start * Beside(3f * start, atStart), d0 - end * Beside(3f * end, atEnd), d0);
        }

        static bool Folds(in Bezier3 first, in Bezier3 parallel)
        {
            for (int i = 0; i <= 16; i++)
            {
                float t = i / 16f;
                Unity.Mathematics.float3 a = first.Derivative(t), b = parallel.Derivative(t);
                if (a.x * b.x + a.z * b.z < 0f) return true;
            }

            return false;
        }

        /// <summary>The shortest yard track, metres.</summary>
        public const float MinLength = 20f;

        /// <summary>
        /// The roles the brush offers first for a number of tracks: all for loading; from four, one for arrivals and one
        /// for departures at the sides.
        /// </summary>
        public static FreightTrackRole[] DefaultRoles(int tracks)
        {
            var roles = new FreightTrackRole[Math.Max(1, Math.Min(MaxTracks, tracks))];
            for (int i = 0; i < roles.Length; i++) roles[i] = FreightTrackRole.Loading;
            if (roles.Length >= 4)
            {
                roles[0] = FreightTrackRole.Arrival;
                roles[roles.Length - 1] = FreightTrackRole.Departure;
            }

            return roles;
        }

        // TRANSLATORS: why the tracks of a freight yard cannot be laid: the number of tracks is wrong.
        static readonly string BadCount = Translations.Mark("A yard has 1 to 12 tracks at a time");
        // TRANSLATORS: why the tracks of a freight yard cannot be laid: the line drawn is too short.
        static readonly string TooShort = Translations.Mark("Too short for a yard track");
    }
}
