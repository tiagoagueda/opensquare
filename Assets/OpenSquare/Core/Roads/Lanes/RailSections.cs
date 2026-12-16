using System.Collections.Generic;
using OpenSquare.Core.Rail;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// Railway presets as cross-sections, so railways are laid, drawn, joined
    /// and saved with the same segments, junctions, bridges and tunnels as
    /// roads, as their own network (<see cref="TrackNetwork.Rail"/>): each
    /// track a <see cref="LaneType.Rail"/> lane its width wide (track centres
    /// apart), each cess or interspace a ballast strip nobody uses.
    /// </summary>
    public static class RailSections
    {
        /// <summary>Preset id of a gauge changer.</summary>
        public const string GaugeChangerId = "core.rail.gauge-changer";

        /// <summary>What a gauge changer costs to build, per metre of its length (a 100 m installation about €25 million), and its line speed.</summary>
        public const long GaugeChangerCentsPerMetre = 25_000_000;
        public const float GaugeChangerSpeed = 15f / 3.6f;

        /// <summary>
        /// A gauge changer: a short double track where variable-gauge trains
        /// (Spain's high-speed trains between standard-gauge high-speed lines
        /// and Iberian-gauge main lines) change their wheels from one gauge to
        /// the other at walking pace. Railway track of different gauges joins
        /// only through one; other trains cannot pass. Unelectrified: trains
        /// coast through. Laid like any railway, a few dozen metres long.
        /// </summary>
        public static CrossSection GaugeChanger() => new CrossSection(GaugeChangerId, Localization.Translations.Mark("Gauge changer"), RoadClass.Rural, GaugeChangerSpeed, new[]
        {
            new LaneSpec(LaneType.Buffer, LaneDirection.Both, 2f, Surface.Concrete),
            new LaneSpec(LaneType.Rail, LaneDirection.Backward, 4.5f, Surface.Concrete),
            new LaneSpec(LaneType.Rail, LaneDirection.Forward, 4.5f, Surface.Concrete),
            new LaneSpec(LaneType.Buffer, LaneDirection.Both, 2f, Surface.Concrete),
        })
        {
            TrackGaugeMm = 1435,
        };

        /// <summary>
        /// Whether two sections may not meet on the level: a high-speed line, a
        /// metro or a third-rail line crossing a road or tram track
        /// (<see cref="RailCrossSection.AllowsLevelCrossings"/>), or a motorway or
        /// expressway (<see cref="GradeSeparatedRoadForbids"/>) crossing a railway
        /// or tram track. They must pass over or under each other instead. A
        /// footpath (<see cref="IsFootway"/>) crosses third-rail track where the
        /// region's rules allow foot crossings (<see cref="RailCrossSection.AllowsFootCrossings"/>, #1150).
        /// </summary>
        public static bool LevelCrossingForbidden(CrossSection a, CrossSection b)
        {
            if (a == null || b == null) return false;
            if (GradeSeparatedRoadForbids(a, b)) return true;
            if (a.Network == b.Network) return false;
            CrossSection railSection = a.Network == TrackNetwork.Rail ? a : b.Network == TrackNetwork.Rail ? b : null;
            RailCrossSection rail = RailOf(railSection);
            if (rail == null) return false;
            return IsFootway(railSection == a ? b : a) ? !rail.AllowsFootCrossings : !rail.AllowsLevelCrossings;
        }

        /// <summary>
        /// A path for people on foot only (#1150): a road section with somewhere to walk and nothing that
        /// moves on wheels (no traffic, bus, cycle or parking lane, no track).
        /// </summary>
        public static bool IsFootway(CrossSection section)
        {
            if (section == null || section.Network != TrackNetwork.Road) return false;
            bool walk = false;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneType type = section.Lanes[i].Type;
                if (type.IsForMovingVehicles() || type == LaneType.Parking) return false;
                walk |= type.IsWalkable();
            }

            return walk;
        }

        /// <summary>
        /// Whether a grade-separated road (<see cref="IsGradeSeparatedRoad"/>) meets
        /// a railway or tram track on the level. Such a road never does, whatever
        /// the track: a motorway or an expressway is built to pass over or under.
        /// A local street, a collector or an ordinary trunk road still may.
        /// </summary>
        public static bool GradeSeparatedRoadForbids(CrossSection a, CrossSection b)
        {
            if (a == null || b == null) return false;
            CrossSection road = IsGradeSeparatedRoad(a) ? a : IsGradeSeparatedRoad(b) ? b : null;
            if (road == null) return false;
            return CarriesTrack(road == a ? b : a);
        }

        /// <summary>
        /// A motorway, or a trunk road with a median (an expressway): a road
        /// (<see cref="CrossSection.Network"/>) of its own with traffic lanes, never
        /// meeting track on the level.
        /// </summary>
        static bool IsGradeSeparatedRoad(CrossSection section)
        {
            if (section.Network != TrackNetwork.Road) return false;
            if (section.Class == RoadClass.Motorway) return true;
            if (section.Class != RoadClass.Trunk) return false;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type == LaneType.Median) return true;
            }

            return false;
        }

        /// <summary>Whether a section has railway or tram track in it, its own or in the street.</summary>
        static bool CarriesTrack(CrossSection section)
        {
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type == LaneType.Rail || section.Lanes[i].Type == LaneType.LightRail) return true;
            }

            return false;
        }

        /// <summary>The railway preset a railway section was made from, or null for anything else.</summary>
        public static RailCrossSection RailOf(CrossSection section) =>
            section == null || section.Network != TrackNetwork.Rail || string.IsNullOrEmpty(section.Id) ? null : RailPresets.Get(section.Id);

        /// <summary>A section holding only another's pipes and cables (to price them apart from a railway's track).</summary>
        public static CrossSection WithModulesOf(this CrossSection empty, CrossSection from)
        {
            empty.Modules.AddRange(from.Modules);
            empty.SpeedLimit = from.SpeedLimit;
            return empty;
        }

        /// <summary>How far a platform's edge stands from the middle of a railway, metres: 1.7 m beyond the outer track's centre.</summary>
        public static float PlatformEdge(CrossSection section)
        {
            float outer = 0f;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type != LaneType.Rail) continue;
                float2 edges = section.LaneEdges(i);
                outer = math.max(outer, math.abs((edges.x + edges.y) * 0.5f));
            }

            return outer + 1.7f;
        }

        /// <summary>
        /// The tightest radius of a curve on the ground plan, metres (sampled:
        /// the circle through each three neighbouring points); infinity for a
        /// straight line.
        /// </summary>
        public static float MinRadius(in Bezier3 curve, int samples = 32)
        {
            // Measured from the curve's start (#1123): far from the map's centre a float's rounding alone bent a straight line to a few hundred metres' radius.
            return MinRadiusFromStart(new Bezier3(float3.zero, curve.B - curve.A, curve.C - curve.A, curve.D - curve.A), samples);
        }

        static float MinRadiusFromStart(in Bezier3 curve, int samples)
        {
            float least = float.PositiveInfinity;
            float2 a = curve.Position(0f).xz, b = curve.Position(1f / samples).xz;
            for (int i = 2; i <= samples; i++)
            {
                float2 c = curve.Position((float)i / samples).xz;
                float ab = math.distance(a, b), bc = math.distance(b, c), ca = math.distance(c, a);
                float twiceArea = math.abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
                if (twiceArea > 1e-5f)
                {
                    least = math.min(least, ab * bc * ca / (2f * twiceArea));
                }

                a = b;
                b = c;
            }

            return least;
        }

        public static CrossSection FromRail(RailCrossSection rail)
        {
            var lanes = new List<LaneSpec>();
            foreach (RailStrip strip in rail.Strips)
            {
                lanes.Add(strip.IsTrack
                    ? new LaneSpec(LaneType.Rail, strip.Direction switch
                    {
                        TrackDirection.Forward => LaneDirection.Forward,
                        TrackDirection.Backward => LaneDirection.Backward,
                        // A single or reversible track: trains run it either way (one lane, a traffic lane each way).
                        _ => LaneDirection.Both,
                    }, strip.Width, Surface.Ballast)
                    : new LaneSpec(LaneType.Buffer, LaneDirection.Both, strip.Width, Surface.Ballast));
            }

            var section = new CrossSection(rail.Id, rail.Name, RoadClass.Rural, rail.SpeedLimit, lanes)
            {
                TrackGaugeMm = rail.GaugeMm,
                Overhead = rail.Electrification switch
                {
                    Electrification.Overhead => OverheadWires.RailCatenary,
                    Electrification.ThirdRail => OverheadWires.ThirdRail,
                    _ => OverheadWires.None,
                },
                ReturnRail = rail.HasReturnRail, // #1150
            };
            return section;
        }
    }
}
