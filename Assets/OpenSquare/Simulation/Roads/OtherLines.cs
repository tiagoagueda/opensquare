using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>What runs on a line that is not a road or railway.</summary>
    public enum OtherLineKind : byte
    {
        Monorail,
        Funicular,
        CableCar,

        /// <summary>A canal's trough and the boats in it (<c>CanalBridgeShape</c>).</summary>
        CanalBridge,

        /// <summary>A pier or tower of a bridge that a monorail or funicular runs on (#1765).</summary>
        BridgePier,
    }

    /// <summary>A short stretch of a monorail's beam, a funicular's track, a cable car's rope or a canal bridge's trough in the open, and the room it takes.</summary>
    public struct OtherLinePart
    {
        public OtherLineKind Kind;

        /// <summary>Its ends, at the running surface: the beam's top, the rails, the rope, a canal's water.</summary>
        public float3 A, B;

        /// <summary>Half its width on the map; what runs on it reaches so far over, and it and what hangs from it so far under, its running surface.</summary>
        public float Half, Over, Below;

        /// <summary>A pier or tower stands at its start.</summary>
        public bool PierAtA;

        /// <summary>A bridge carries it here (#1765).</summary>
        public bool OnBridge;

        public readonly float Low => math.min(A.y, B.y) - Below;
        public readonly float Top => math.max(A.y, B.y) + Over;
    }

    /// <summary>
    /// Monorails, funiculars and cable cars against roads, railways and their bridges, both ways (#1765): a new road passes
    /// clear over or under them, its bridge puts no pier into them, and a new line passes clear over or under what is built.
    /// A funicular and a road may cross on the level, as they do in a street. A cable car minds only roads raised off the
    /// ground: over the ground its own type's clearance holds.
    /// </summary>
    public static partial class OtherLines
    {
        /// <summary>The longest stretch given one height, metres.</summary>
        const float Longest = 10f;

        /// <summary>The depth of a straddled beam, metres, as <c>MonorailView</c> draws it.</summary>
        const float BeamDepth = 1.5f;

        /// <summary>The track bed under a funicular's rails, metres (<see cref="FunicularLines"/>).</summary>
        const float TrackBed = 0.3f;

        // TRANSLATORS: why a road or railway cannot be built; shown by the cursor in the road tool
        public static readonly string RoadMeetsMonorail = Translations.Mark("Runs into a monorail: pass under its beam, or over its trains.");

        // TRANSLATORS: why a road or railway cannot be built; shown by the cursor in the road tool
        public static readonly string RoadMeetsFunicular = Translations.Mark("Runs into a funicular: cross it on the level, or pass clear over or under it.");

        // TRANSLATORS: why a road or railway cannot be built; shown by the cursor in the road tool
        public static readonly string RoadMeetsCableCar = Translations.Mark("Runs into a cable car: pass under its cabins, or over its rope.");

        // TRANSLATORS: why a monorail, funicular or cable car cannot be built; shown by the cursor in its tool
        public static readonly string LineMeetsRoad = Translations.Mark("A road, railway or bridge is in the way: pass clear over or under it.");

        // TRANSLATORS: why a monorail, funicular or cable car cannot be built; shown by the cursor in its tool
        public static readonly string LineMeetsPier = Translations.Mark("A bridge's pier or tower is in the way.");

        /// <summary>What a new road is told that runs into a line of this kind.</summary>
        public static string RoadMeets(OtherLineKind kind) => kind switch
        {
            OtherLineKind.Monorail => RoadMeetsMonorail,
            OtherLineKind.Funicular => RoadMeetsFunicular,
            OtherLineKind.CanalBridge => RoadMeetsCanalBridge,
            _ => RoadMeetsCableCar,
        };

        // ------------------------------------------------------------------ the lines there are

        /// <summary>
        /// The parts of every line in the open that come into a box on the map (min x, min z, max x, max z), in the lines' own order. A tunnel
        /// that stands out of a hillside behind a straight mouth (#1763) counts as in the open: a road on the ground there would run into it.
        /// </summary>
        public static List<OtherLinePart> Near(EntityManager em, float4 box)
        {
            var parts = new List<OtherLinePart>();
            foreach ((Entity e, MonorailLine line) in MonorailEditor.Lines(em))
            {
                MonorailType type = MonorailCatalog.Type(line.TypeId);
                if (type == null) continue;
                List<(float from, float to)> tunnels = LineTunnels.BuriedParts(em, e);
                AddMonorail(type, MonorailEditor.Supports(em, e), at => LineTunnels.Within(tunnels, at), LineBridges.Of(em, e), box, parts);
            }

            AddDepotBeams(em, box, parts);
            foreach ((Entity e, Funicular line) in FunicularLines.All(em))
            {
                FunicularType type = line.TypeInfo;
                if (type == null) continue;
                List<(float from, float to)> tunnels = LineTunnels.BuriedParts(em, e);
                AddFunicular(type, FunicularLines.Track(em, e, line), line.Bottom, line.Top, at => LineTunnels.Within(tunnels, at), LineBridges.Of(em, e), box, parts);
            }

            foreach ((Entity e, CableCarLine line) in RopewayEditor.Lines(em))
            {
                RopewayType type = RopewayCatalog.Type(line.TypeId);
                if (type != null) AddCableCar(type, RopewayEditor.Supports(em, e), box, parts);
            }

            AddCanalBridges(em, box, parts);
            return parts;
        }

        static readonly float4 s_Everywhere = new float4(float.MinValue, float.MinValue, float.MaxValue, float.MaxValue);

        /// <summary>A planned monorail's parts, all of them in the open.</summary>
        public static List<OtherLinePart> Of(MonorailType type, List<MonorailSupport> supports, LineTunnelPlan tunnels, LineBridgePlan bridges = null)
        {
            var parts = new List<OtherLinePart>();
            AddMonorail(type, supports, at => tunnels != null && tunnels.Buried(at), LineBridges.Of(bridges), s_Everywhere, parts);
            return parts;
        }

        /// <summary>A planned funicular's parts, all of them in the open.</summary>
        public static List<OtherLinePart> Of(FunicularType type, FunicularTrack track, float3 bottom, float3 top, LineTunnelPlan tunnels, LineBridgePlan bridges = null)
        {
            var parts = new List<OtherLinePart>();
            AddFunicular(type, track, bottom, top, at => tunnels != null && tunnels.Buried(at), LineBridges.Of(bridges), s_Everywhere, parts);
            return parts;
        }

        /// <summary>A planned cable car's parts.</summary>
        public static List<OtherLinePart> Of(RopewayType type, List<RopewaySupport> supports)
        {
            var parts = new List<OtherLinePart>();
            AddCableCar(type, supports, s_Everywhere, parts);
            return parts;
        }

        static void AddMonorail(MonorailType type, List<MonorailSupport> s, System.Func<float, bool> inTunnel, List<LineBridgeSpan> bridges, float4 box, List<OtherLinePart> parts)
        {
            float half = type.BeamGaugeM * 0.5f + 1f; // as MonorailEditor's own footprint of the beam
            var part = new OtherLinePart
            {
                Kind = OtherLineKind.Monorail,
                Half = half,
                Over = type.Suspended ? MonorailEditor.SuspendedBeamTop : MonorailEditor.StraddleTrainTop,
                Below = type.Suspended ? MonorailTunnels.CuttingUnder(type) : BeamDepth,
            };
            float along = 0f;
            for (int i = 1; i < s.Count; i++)
            {
                part.A = new float3(s[i - 1].X, s[i - 1].Y, s[i - 1].Z);
                part.B = new float3(s[i].X, s[i].Y, s[i].Z);
                part.PierAtA = s[i - 1].Pier;
                Cut(part, along, inTunnel, 0f, box, parts, bridges, BeamDepth);
                along += math.distance(part.A.xz, part.B.xz);
            }
        }

        static void AddFunicular(FunicularType type, FunicularTrack track, float3 bottom, float3 top, System.Func<float, bool> inTunnel, List<LineBridgeSpan> bridges, float4 box, List<OtherLinePart> parts)
        {
            float length = track.HorizontalM;
            if (length <= 0f) return;
            float3 At(float s)
            {
                track.At(s, out float x, out float z);
                float y = track.Graded ? track.HeightAt(s)
                    : type.Street && MapSession.HasMap ? MapSession.GroundHeight(x, z)
                    : math.lerp(bottom.y, top.y, s / length);
                return new float3(x, y, z);
            }

            var part = new OtherLinePart
            {
                Kind = OtherLineKind.Funicular,
                Half = Funiculars.CarWidth(type) * 0.5f,
                Over = TunnelLineProfiles.FunicularCarHeight,
                Below = TrackBed,
            };
            int steps = math.max(1, (int)math.ceil(length / Longest));
            part.B = At(0f);
            for (int i = 1; i <= steps; i++)
            {
                part.A = part.B;
                part.B = At(length * i / steps);
                Cut(part, length * (i - 1) / steps, inTunnel, 0f, box, parts, bridges, 0f);
            }
        }

        static void AddCableCar(RopewayType type, List<RopewaySupport> s, float4 box, List<OtherLinePart> parts)
        {
            // A cabin's floor hangs as far under the rope as the rope runs over a station's floor.
            var part = new OtherLinePart
            {
                Kind = OtherLineKind.CableCar,
                Half = type.RopeGauge * 0.5f + 1.5f, // as its height limit is checked
                Over = RopewayEditor.TowerHeadAboveRope,
                Below = type.StationRopeHeight,
            };
            for (int i = 1; i < s.Count; i++)
            {
                part.A = new float3(s[i - 1].X, s[i - 1].Y, s[i - 1].Z);
                part.B = new float3(s[i].X, s[i].Y, s[i].Z);
                part.PierAtA = true;
                Cut(part, 0f, null, type.SagRatio, box, parts);
            }
        }

        /// <summary>Adds a span in short parts, each with its own height, those in a tunnel or outside the box left out; a rope hangs down between its ends.</summary>
        static void Cut(in OtherLinePart span, float along, System.Func<float, bool> inTunnel, float sagRatio, float4 box, List<OtherLinePart> parts,
            List<LineBridgeSpan> bridges = null, float beam = 0f)
        {
            float reach = span.Half;
            if (math.max(span.A.x, span.B.x) + reach < box.x || math.min(span.A.x, span.B.x) - reach > box.z ||
                math.max(span.A.z, span.B.z) + reach < box.y || math.min(span.A.z, span.B.z) - reach > box.w) return;
            float length = math.distance(span.A.xz, span.B.xz), sag = sagRatio * length;
            int steps = math.max(1, (int)math.ceil(length / Longest));
            float3 a = span.A, b = span.B;
            float3 At(float f)
            {
                float3 p = math.lerp(a, b, f);
                p.y -= 4f * sag * f * (1f - f);
                return p;
            }

            for (int k = 0; k < steps; k++)
            {
                float from = k / (float)steps, to = (k + 1) / (float)steps;
                if (inTunnel != null && inTunnel(along + length * (from + to) * 0.5f)) continue;
                OtherLinePart part = span;
                part.A = At(from);
                part.B = At(to);
                part.PierAtA = span.PierAtA && k == 0;
                for (int j = 0; bridges != null && bridges.Count > 0 && j <= 2; j++)
                {
                    // On a bridge its deck, and what stands over it, take room too (#1765).
                    if (!LineBridges.RoomAt(bridges, along + length * math.lerp(from, to, j * 0.5f), beam, out float under, out float over)) continue;
                    part.OnBridge = true;
                    part.Below = math.max(part.Below, under);
                    part.Over = math.max(part.Over, over);
                }

                parts.Add(part);
            }
        }

        // ------------------------------------------------------------------ a new road

        static float Ground(float2 p) => MapSession.HasMap ? MapSession.GroundHeight(p.x, p.y) : 0f;

        /// <summary>Whether a road here stands on more than its own bank: raised enough to pass over something.</summary>
        static bool Raised(float3 p) => p.y > Ground(p.xz) + RoadEngineering.JoinTolerance;

        /// <summary>
        /// The line a road <paramref name="half"/> metres wide each side runs into at a point, needing <paramref name="needs"/>
        /// metres clear above it, or null. A road above a line's running surface on a bridge is the bridge's to clear
        /// (<paramref name="bridged"/>: it is an obstacle to it there).
        /// </summary>
        public static OtherLineKind? RoadMeets(List<OtherLinePart> parts, float3 p, float half, float needs, bool bridged)
        {
            foreach (OtherLinePart part in parts)
            {
                float reach = half + part.Half;
                if (FunicularLines.DistanceToSegment(p.xz, part.A.xz, part.B.xz) >= reach) continue;
                float at = HeightAt(part, p.xz);
                bool raised = Raised(p);
                if (part.PierAtA && raised && p.y < part.Top && math.distance(p.xz, part.A.xz) < half + MonorailEditor.PierFootprint * 0.5f) return part.Kind;
                if (part.Kind == OtherLineKind.Funicular && math.abs(p.y - at) <= RoadEngineering.JoinTolerance) continue;
                if (part.Kind == OtherLineKind.CableCar && !raised) continue;
                if (p.y < at ? p.y + needs > at - part.Below + OverheadClearance.Tolerance : !bridged && p.y - RoadEngineering.DeckDepth < at + part.Over) return part.Kind;
            }

            return null;
        }

        static float HeightAt(in OtherLinePart part, float2 p)
        {
            float2 ab = part.B.xz - part.A.xz;
            float square = math.lengthsq(ab);
            return math.lerp(part.A.y, part.B.y, square > 0f ? math.saturate(math.dot(p - part.A.xz, ab) / square) : 0f);
        }

        // ------------------------------------------------------------------ a new line

        /// <summary>Why a new line cannot run where it is planned for the roads, railways and bridges there (English, marked for translation), or null.</summary>
        public static string RoadRefusal(EntityManager em, List<OtherLinePart> parts)
        {
            if (parts.Count == 0) return null;
            float4 box = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            float widest = 0f;
            foreach (OtherLinePart part in parts)
            {
                box = new float4(math.min(box.x, math.min(part.A.x, part.B.x)), math.min(box.y, math.min(part.A.z, part.B.z)),
                    math.max(box.z, math.max(part.A.x, part.B.x)), math.max(box.w, math.max(part.A.z, part.B.z)));
                widest = math.max(widest, part.Half);
            }

            var supports = new List<SupportBox>();
            foreach ((Entity road, RoadSegment data) in RoadNetworkEditor.RoadsNear(em, box, widest))
            {
                float half = KeptBridges.DeckHalf(em, road, SegmentCrossSection.HalfWidth(em, road)), needs = SectionClearance.Over(SegmentCrossSection.Read(em, road));
                float4 bounds = data.Curve.BoundsXZ();
                supports.Clear();
                BridgeSupports.Of(em, road, data, half, supports);
                foreach (OtherLinePart part in parts)
                {
                    float reach = half + part.Half + Longest;
                    float3 middle = (part.A + part.B) * 0.5f;
                    if (middle.x < bounds.x - reach || middle.x > bounds.z + reach || middle.z < bounds.y - reach || middle.z > bounds.w + reach) continue;
                    foreach (SupportBox s in supports)
                    {
                        if (part.Low < s.Top && Meets(part, s.Plan)) return LineMeetsPier;
                    }

                    for (int k = 0; k <= 2; k++)
                    {
                        float3 p = math.lerp(part.A, part.B, k * 0.5f);
                        float t = data.Curve.ClosestT(p);
                        float3 c = data.Curve.Position(t);
                        if (math.distance(c.xz, p.xz) >= half + part.Half) continue;
                        if (part.Kind == OtherLineKind.Funicular && math.abs(c.y - p.y) <= RoadEngineering.JoinTolerance) continue;
                        if (part.Kind == OtherLineKind.CableCar && !Raised(c)) continue;
                        if (p.y >= c.y)
                        {
                            if (p.y - part.Below < c.y + needs - OverheadClearance.Tolerance) return LineMeetsRoad;
                        }
                        else
                        {
                            // Under it: on a bridge from its real underside; a road on its bank or a deck with no spans is in the way.
                            float underside = KeptBridges.Covers(KeptBridges.Of(em, road), t) ? KeptBridges.LowestUnderside(em, road, data, t, part.Half)
                                : c.y - RoadEngineering.DeckDepth;
                            if (underside < p.y + part.Over - OverheadClearance.Tolerance) return LineMeetsRoad;
                        }
                    }
                }
            }

            return CanalBridgeRefusal(em, parts, null);
        }

        /// <summary>Whether a part of a line runs through a support's plan.</summary>
        static bool Meets(in OtherLinePart part, in PlanBox plan)
        {
            var axis = new float2(plan.Axis.X, plan.Axis.Y);
            var across = new float2(axis.y, -axis.x);
            var centre = new float2(plan.Centre.X, plan.Centre.Y);
            int steps = math.max(1, (int)math.ceil(math.distance(part.A.xz, part.B.xz)));
            for (int i = 0; i <= steps; i++)
            {
                float2 d = math.lerp(part.A.xz, part.B.xz, i / (float)steps) - centre;
                if (math.abs(math.dot(d, axis)) < plan.HalfAlong + part.Half && math.abs(math.dot(d, across)) < plan.HalfAcross + part.Half) return true;
            }

            return false;
        }
    }
}
