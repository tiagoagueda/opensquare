using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Underpasses (#1679, #1763): a path, road or railway drawn in tunnel mode dips under every road and railway it
    /// would meet on the level (<see cref="PathUnderpass"/>), its ramps as steep as its limits and the player's choice
    /// allow (<see cref="TunnelGrades"/>), and the slopes a line of a section is held to.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>
        /// Metres kept beyond the crossed road's edge before the ramp starts, so its cutting stays clear of it; more
        /// for a road or railway, whose cutting is deeper.
        /// </summary>
        const float UnderpassMargin = 2f, RoadUnderpassMargin = 4f;

        /// <summary>Extra depth, so rounding never leaves the box a hand too shallow.</summary>
        const float UnderpassSlack = 0.1f;

        /// <summary>The ends of a line drawn as a ramp (#1763): one within reach of the ground, the other at least this far under it.</summary>
        const float RampFoot = 3f;

        /// <summary>
        /// The steepest a line of this section may be anywhere, as a fraction: a railway as its kind and gauge allow
        /// (1.25 % for mixed main lines, 3.5 % high speed), stairs as steep as steps are, a road as its class.
        /// </summary>
        public static float LineGrade(CrossSection section)
        {
            if (RailSections.RailOf(section) is Core.Rail.RailCrossSection rail) return Core.Rail.RailRules.Current.MaxGradeOf(rail);   // a rack system its own (#427: Locher 48 %)
            if (RailSections.IsGaugeChanger(section)) return Core.Rail.RailRules.Current.Kind(Core.Rail.RailKind.Heavy).MaxGrade;   // it stands in a main line (#1763)
            return section.IsStairs ? StairRules.MaxGrade   // steps climb far steeper (#701)
                : RoadEngineering.MaxGrade(section.Class, section.Link);   // a slip road its own (#1244)
        }

        /// <summary>
        /// Works out <see cref="RoadPlan.Underpass"/>: the dips under what is met, or, for a line drawn from the ground
        /// down to a depth with a slope chosen, its ramp. Nothing outside tunnel mode; what stays on the level because
        /// its ramps have no room is told in <see cref="RoadPlan.Dip"/>.
        /// </summary>
        static void PlanUnderpass(EntityManager em, RoadPlan plan, in Bezier3 curve, CrossSection section, RoadVerticalMode mode,
            List<(Entity segment, float tOnSegment, float tOnRoad, float3 point)> crossings)
        {
            plan.Underpass.Clear();
            if (!mode.Tunnels() || !MapSession.HasMap) return;

            // A map's roads, a railway put back as it stood and a ramp to a deck below ground go as they are given.
            bool path = UndergroundTunnels.UseOf(section) == TunnelUse.FootCycle;
            if (!path && (ImportsAsMapped || s_AsItStood || s_AllowSystemLinks || plan.TunnelRamp)) return;

            var arc = new ArcLength(curve);
            TunnelWish wish = plan.Shape.Tunnel;
            float full = UndergroundTunnels.TunnelFrom(section, wish);
            var bends = new List<(float s, float height)>();
            if (crossings.Count > 0)
            {
                // The street right on the roof of the box where it can be, as real underpasses are built (#1763).
                float roof = !path && UndergroundTunnels.MayHaveStreetRoof(section, plan.Dig, wish.Form) ? UndergroundTunnels.StreetRoofFrom(section, wish) : full;
                plan.Dip = Dip(em, plan, curve, arc, section, crossings, path, roof, bends);
                if (roof < full && plan.Dip.Fits)
                {
                    if (RoofHolds(curve, arc, section, bends, roof))
                    {
                        plan.StreetRoof = true;
                    }
                    else
                    {
                        bends.Clear();
                        plan.Dip = Dip(em, plan, curve, arc, section, crossings, path, full, bends);
                    }
                }

                if (plan.Dip.Fits) plan.DipFrom = plan.StreetRoof ? roof : full;
            }

            if (!plan.Dip.Needed) AddRamp(plan, curve, arc.Length, bends);
            foreach ((float s, float height) in bends) plan.Underpass.Add((arc.TAt(s), height));
        }

        /// <summary>The dips under the roads and railways met, with the box starting <paramref name="from"/> below the ground.</summary>
        static PathUnderpass.Result Dip(EntityManager em, RoadPlan plan, in Bezier3 curve, ArcLength arc, CrossSection section,
            List<(Entity segment, float tOnSegment, float tOnRoad, float3 point)> crossings, bool path, float from, List<(float s, float height)> bends)
        {
            var under = new List<PathUnderpass.Under>();
            foreach ((Entity segment, float tOnSegment, float tOnRoad, float3 point) in crossings)
            {
                CrossSection other = SegmentCrossSection.Read(em, segment);
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                float ground = MapSession.Current.HeightAt(point.xz);
                float height = RoadHeight(em, segment, data, tOnSegment);
                // Two paths meet on the level; what is on a bridge or in a tunnel is not on the ground.
                if ((path && other.Class == RoadClass.Footway) || math.abs(height - ground) > RoadEngineering.JoinTolerance)
                {
                    continue;
                }

                float2 a = math.normalizesafe(curve.Direction(tOnRoad).xz), b = math.normalizesafe(data.Curve.Direction(tOnSegment).xz);
                float sin = math.max(0.35f, math.abs(a.x * b.y - a.y * b.x));
                under.Add(new PathUnderpass.Under
                {
                    S = arc.DistanceAt(tOnRoad),
                    Reach = (other.HalfWidth + section.HalfWidth * math.sqrt(math.max(0f, 1f - sin * sin))) / sin + (path ? UnderpassMargin : RoadUnderpassMargin),
                    Level = math.min(height, ground) - from - UnderpassSlack,
                });
            }

            return PathUnderpass.Fit(under, arc.Length, curve.A.y, curve.D.y, plan.Grades, plan.Shape.Tunnel.Ramps, RoadSpec.MinSegmentLength, bends);
        }

        /// <summary>
        /// Whether a box right under the street can be all of the line's tunnel: it is dug from above, so not under water
        /// nor deep in a hill, and too short to need fans under its roof.
        /// </summary>
        static bool RoofHolds(in Bezier3 curve, ArcLength arc, CrossSection section, List<(float s, float height)> bends, float roof)
        {
            const float step = 4f;
            float inside = 0f, floor = Core.Underground.DigRates.Current.CutAndCoverMaxDepth - RoadEngineering.TunnelFloor - 1f;
            float fans = TunnelRules.Current.For(UndergroundTunnels.UseOf(section)).JetFans ? TunnelRules.Current.MechanicalVentilationFrom : float.PositiveInfinity;
            int n = math.max(2, (int)math.ceil(arc.Length / step));
            for (int i = 0; i <= n; i++)
            {
                float s = arc.Length * i / n;
                float2 at = curve.Position(arc.TAt(s)).xz;
                float depth = MapSession.Current.HeightAt(at) - TunnelDive.HeightAt(bends, s, curve.A.y, curve.D.y, arc.Length);
                if (MapSession.Current.IsWater(at) || depth > floor) return false;
                inside = depth >= roof - 1e-3f ? inside + arc.Length / n : 0f;
                if (inside >= fans - 2f * step) return false;
            }

            return true;
        }

        /// <summary>A line drawn between the ground and a depth, with a slope chosen (#1763): down at that slope, then level.</summary>
        static void AddRamp(RoadPlan plan, in Bezier3 curve, float length, List<(float s, float height)> bends)
        {
            float start = MapSession.Current.HeightAt(curve.A.xz) - curve.A.y, end = MapSession.Current.HeightAt(curve.D.xz) - curve.D.y;
            bool down = start < RoadEngineering.JoinTolerance && end >= RampFoot && curve.A.y > curve.D.y;
            bool up = end < RoadEngineering.JoinTolerance && start >= RampFoot && curve.D.y > curve.A.y;
            if ((down || up) && TunnelGrades.RampBend(plan.Grades, plan.Shape.Tunnel.Ramps, length, curve.A.y, curve.D.y, RoadSpec.MinSegmentLength, out (float s, float height) bend))
            {
                bends.Add(bend);
            }
        }

        /// <summary>The ends of the even slope the path is on at <paramref name="t"/>, as <see cref="DecideCrossing"/> reads them: the drawn ones without an underpass.</summary>
        static (float start, float end) UnderpassEnds(RoadPlan plan, float t, float start, float end)
        {
            if (plan == null || plan.Underpass.Count == 0) return (start, end);
            float at = TunnelDive.HeightAt(plan.Underpass, t, start, end, 1f);
            return (at, at);
        }

        /// <summary>
        /// Whether a line is steeper than it may be: over its own limit, but in tunnel mode a short ramp to a tunnel may be
        /// steeper (#1763, <see cref="TunnelGrades.OnlyShortRampsSteeper"/>), counted with what goes on from its ends.
        /// A road's tunnels are held to their own limits besides (<see cref="TunnelSafety"/>).
        /// </summary>
        static bool TooSteep(EntityManager em, RoadPlan plan, RoadVerticalMode mode, in Bezier3 curve, CrossSection section,
            Entity startNode, Entity startSplit, Entity endNode, Entity endSplit)
        {
            if (plan.Grade <= plan.MaxGrade + ImportGores.GradeSlack) return false;
            if (!mode.Tunnels() || plan.Grades.Short <= plan.MaxGrade) return true;
            var limits = new GradeLimits(plan.MaxGrade, plan.Grades.Short, plan.Grades.ShortLength);
            return plan.Grade > limits.Short + TunnelGrades.Slack || LongRamp(em, limits, plan.Profile, plan.InTunnel, curve, section, startNode, startSplit, endNode, endSplit);
        }

        /// <summary>
        /// Why a built track in a tunnel is too steep to become track of another section (#1763), in English (translated when
        /// shown), or null: a railway's slope is checked when its line is drawn, so one drawn for a kind that climbs better is
        /// checked here. Not where the new section may climb as steeply as the old one, whatever stands there;
        /// nor for what is put back as it stood, a map's railways, and with the design rules switched off.
        /// </summary>
        internal static string RetrackRefusal(EntityManager em, Entity segment, CrossSection old, CrossSection becomes)
        {
            if (becomes.Network != TrackNetwork.Rail || !MapSession.HasMap || s_AsItStood || ImportsAsMapped || IgnoreDesignRules) return null;
            GradeLimits limits = UndergroundTunnels.GradesOf(becomes), had = UndergroundTunnels.GradesOf(old);
            if (limits.Normal >= had.Normal - TunnelGrades.Slack && limits.Short >= had.Short - TunnelGrades.Slack && limits.ShortLength >= had.ShortLength) return null;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            float grade = UndergroundTunnels.SteepestGrade(s);
            if (grade <= limits.Normal + ImportGores.GradeSlack) return null;
            if (grade > limits.Short + TunnelGrades.Slack) return TunnelSafety.TooSteep;
            float3[] profile = RoadGrading.CurveProfile(s.Curve);
            return LongRamp(em, limits, profile, UndergroundTunnels.InTunnel(em, segment, MapSession.Current, profile), s.Curve, becomes, s.Start, Entity.Null, s.End, Entity.Null)
                ? TunnelSafety.TooLongRamp : null;
        }

        /// <summary>Whether a line has a stretch steeper than it may be at any length that is no short ramp to a tunnel, counted with what goes on from its ends.</summary>
        static bool LongRamp(EntityManager em, in GradeLimits limits, IReadOnlyList<float3> profile, IReadOnlyList<bool> inTunnel, in Bezier3 curve, CrossSection section,
            Entity startNode, Entity startSplit, Entity endNode, Entity endSplit)
        {
            var line = new List<System.Numerics.Vector3>(profile.Count);
            var inside = new List<bool>(profile.Count);
            SteepOn(em, startNode, startSplit, curve.A, -curve.Direction(0f).xz, section, limits, line, inside);
            line.Reverse();
            inside.Reverse();
            int first = line.Count;
            for (int k = 0; k < profile.Count; k++)
            {
                line.Add(new System.Numerics.Vector3(profile[k].x, profile[k].y, profile[k].z));
                inside.Add(k < inTunnel.Count && inTunnel[k]);
            }

            int last = line.Count - 1;
            SteepOn(em, endNode, endSplit, curve.D, curve.Direction(1f).xz, section, limits, line, inside);
            return !TunnelGrades.OnlyShortRampsSteeper(limits, line, inside, first, last);
        }

        /// <summary>
        /// Adds the points of the line that goes on from an end of one being drawn, outward from it, as far as it stays
        /// steeper than the limit for any length and no further than a short ramp may be; whether each lies in a tunnel into
        /// <paramref name="inside"/>. Nothing where nothing joins there or no segment goes the same way on.
        /// </summary>
        static void SteepOn(EntityManager em, Entity node, Entity split, float3 at, float2 way, CrossSection section, in GradeLimits limits,
            List<System.Numerics.Vector3> points, List<bool> inside)
        {
            const float sameWay = 0.7f;
            if (!MapSession.HasMap || (node == Entity.Null && split == Entity.Null)) return;
            var walked = new HashSet<Entity>();
            var joined = new List<Entity>();
            float length = 0f;
            while (length <= limits.ShortLength)
            {
                joined.Clear();
                if (walked.Count == 0 && split != Entity.Null) joined.Add(split);
                else AddSegmentsAt(em, node, joined);
                way = math.normalizesafe(way);
                float best = sameWay;
                float3[] on = null;
                bool[] under = null;
                Entity next = Entity.Null, beyond = Entity.Null;
                foreach (Entity e in joined)
                {
                    if (walked.Contains(e) || !em.HasComponent<RoadSegment>(e) || SegmentCrossSection.Read(em, e).Network != section.Network) continue;
                    RoadSegment s = em.GetComponentData<RoadSegment>(e);
                    float3[] profile = RoadGrading.CurveProfile(s.Curve);
                    bool[] tunnel = s.Vertical.Tunnels() ? UndergroundTunnels.InTunnel(em, e, MapSession.Current, profile) : new bool[profile.Length];
                    int from = Nearest(profile, at);
                    for (int dir = -1; dir <= 1; dir += 2)
                    {
                        int to = dir > 0 ? profile.Length - 1 : 0;
                        if (from == to) continue;
                        float along = math.dot(way, math.normalizesafe(profile[from + dir].xz - profile[from].xz));
                        if (along <= best) continue;
                        (best, next, beyond) = (along, e, dir > 0 ? s.End : s.Start);
                        int n = math.abs(to - from) + 1;
                        (on, under) = (new float3[n], new bool[n]);
                        for (int k = 0; k < n; k++) (on[k], under[k]) = (profile[from + dir * k], tunnel[from + dir * k]);
                    }
                }

                if (next == Entity.Null) return;
                walked.Add(next);
                for (int k = 0; k < on.Length; k++)
                {
                    points.Add(new System.Numerics.Vector3(on[k].x, on[k].y, on[k].z));
                    inside.Add(under[k]);
                    if (k == 0) continue;
                    float run = math.distance(on[k - 1].xz, on[k].xz);
                    length += run;
                    if (math.abs(on[k].y - on[k - 1].y) <= (limits.Normal + TunnelGrades.Slack) * run) return;   // it eases here
                }

                (node, at, way) = (beyond, on[on.Length - 1], on[on.Length - 1].xz - on[on.Length - 2].xz);
            }
        }

        static int Nearest(float3[] profile, float3 at)
        {
            int nearest = 0;
            for (int k = 1; k < profile.Length; k++)
            {
                if (math.distancesq(profile[k].xz, at.xz) < math.distancesq(profile[nearest].xz, at.xz)) nearest = k;
            }

            return nearest;
        }

        /// <summary>Why the road may not run across a drawn platform or a loading place on its way, null when it may; a path with an underpass piece by piece.</summary>
        static string AcrossRefusal(EntityManager em, RoadPlan plan, in Bezier3 curve, float start, float end, bool separate, CrossSection section)
        {
            float t0 = 0f, y0 = start;
            for (int i = 0; i <= plan.Underpass.Count; i++)
            {
                (float t1, float y1) = i < plan.Underpass.Count ? plan.Underpass[i] : (1f, end);
                Bezier3 piece = plan.Underpass.Count > 0 ? curve.Sub(t0, t1) : curve;
                string refusal = Stations.PlatformGuard.CrossingRefusal(em, piece, y0, y1, separate) ??
                                 Freight.FreightGuard.CrossingRefusal(em, piece, y0, y1, separate, section) ??
                                 (section.Network == TrackNetwork.Road ? Freight.FreightZones.RoadRefusal(em, piece, y0, y1, separate, section.HalfWidth, s_AsItStood || ImportsAsMapped) : null);
                if (refusal != null) return refusal;
                (t0, y0) = (t1, y1);
            }

            return null;
        }
    }
}
