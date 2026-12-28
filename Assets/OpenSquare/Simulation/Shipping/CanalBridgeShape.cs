using System.Collections.Generic;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Simulation.Shipping
{
    /// <summary>
    /// A canal bridge as it stands or is planned (#1765): its line at the water's height, its trough, its spans, and what
    /// everything else asks of it: the room it takes, where its piers stand and how deep they go. Made from what the bridge
    /// keeps (<see cref="CanalBridge"/>); never saved.
    /// </summary>
    public sealed class CanalBridgeShape
    {
        public int Number, Boat;

        /// <summary>The whole line, from water to water, at the water's height.</summary>
        public BridgePath Path;

        /// <summary>Where the canal's own water ends, metres along the line: between them the water is the bridge's.</summary>
        public float From, To;

        public TroughSection Section;

        /// <summary>The bridge rules of its class of boats (<see cref="CanalBridges.Rules"/>).</summary>
        public BridgeRules Rules;

        public readonly List<BridgeSpan> Spans = new List<BridgeSpan>();

        public float HalfWidth => Section.HalfWidth;

        public float Level => Path.Points[0].y;

        /// <summary>How far its boats reach over the water, with the gap a canal tunnel leaves over them, metres.</summary>
        public float Over => TunnelLineProfiles.CanalBoats[Boat].AirDraught + TunnelLineProfiles.CanalAirGap;

        /// <summary>A point of the line every <see cref="CanalBridges.Step"/> metres.</summary>
        public static BridgePath Line(float2 a, float2 b, float level)
        {
            int steps = math.max(1, (int)math.ceil(math.distance(a, b) / CanalBridges.Step));
            var points = new float3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float2 p = math.lerp(a, b, i / (float)steps);
                points[i] = new float3(p.x, level, p.y);
            }

            return new BridgePath(points);
        }

        /// <summary>The room the trough, its cuttings and its boats take, in short parts, as other lines have theirs.</summary>
        public List<OtherLinePart> Parts()
        {
            var parts = new List<OtherLinePart>();
            float at = From;
            foreach (BridgeSpan s in Spans)
            {
                Cut(at, s.From, null, parts);
                Cut(s.From, s.To, s, parts);
                at = s.To;
            }

            Cut(at, To, null, parts);
            return parts;
        }

        void Cut(float from, float to, BridgeSpan? span, List<OtherLinePart> parts)
        {
            float length = to - from;
            if (length < 0.01f) return;
            int steps = math.max(1, (int)math.ceil(length / OverheadClearance.PieceLength));
            for (int k = 0; k < steps; k++)
            {
                float u = k / (float)steps, v = (k + 1) / (float)steps;
                parts.Add(new OtherLinePart
                {
                    Kind = OtherLineKind.CanalBridge, A = Path.PositionAt(from + length * u), B = Path.PositionAt(from + length * v), Half = HalfWidth, Over = Over,
                    Below = span is BridgeSpan s ? math.max(OverheadClearance.DepthUnder(s, u, Rules), OverheadClearance.DepthUnder(s, v, Rules)) : Section.Depth,
                });
            }
        }

        /// <summary>Its piers and abutments on the ground plan.</summary>
        public List<SupportBox> Supports()
        {
            var boxes = new List<SupportBox>();
            BridgeSupports.Of(Spans, Path, HalfWidth, Rules, boxes);
            return boxes;
        }

        /// <summary>
        /// The same as what of a line stands in the way as a building does. <paramref name="overGround"/>: only from the ground
        /// up, for a new bridge over a road tunnel, whose foundations the underground index checks.
        /// </summary>
        public List<OtherLineSolid> Solids(bool overGround = false)
        {
            var solids = new List<OtherLineSolid>();
            foreach (SupportBox b in Supports())
            {
                solids.Add(new OtherLineSolid
                {
                    Kind = OtherLineKind.CanalBridge, Top = b.Top,
                    Bottom = overGround && MapSession.HasMap ? MapSession.GroundHeight(b.Plan.Centre.X, b.Plan.Centre.Y) : float.MinValue,
                    Foot = new Rect2(new float2(b.Plan.Centre.X, b.Plan.Centre.Y), new float2(b.Plan.Axis.X, b.Plan.Axis.Y), new float2(b.Plan.HalfAcross, b.Plan.HalfAlong)),
                });
            }

            return solids;
        }

        /// <summary>The foundations under its piers and abutments, as a built bridge's (<see cref="BuiltBridgeFoundations"/>).</summary>
        public void AddFoundations(long id, List<UndergroundVolume> into)
        {
            var footings = new List<BridgeFooting>();
            var stands = new List<BridgeStand>();
            BridgeFoundations.Footings(Spans, footings);
            bool map = MapSession.HasMap;
            foreach (BridgeFooting f in footings)
            {
                float3 p = Path.PositionAt(f.Along);
                stands.Add(BuiltBridgeFoundations.Stand(p, map ? MapSession.GroundHeight(p.x, p.z) : 0f));
            }

            System.Func<double, double, double> ground = map ? (x, z) => MapSession.GroundHeight((float)x, (float)z) : (System.Func<double, double, double>)null;
            for (int i = 0; i < footings.Count; i++)
            {
                BridgeFoundationSize size = BridgeFoundations.Size(footings, stands, i, 2f * HalfWidth, rail: false);
                if (footings[i].Support == BridgeSupport.Pier && BridgePiers.SpansAt(Spans, footings[i].Along, out BridgeSpan span, out BridgeSpan other))
                {
                    size = BridgePiers.Foundation(BridgePiers.Between(span, other, HalfWidth, stands[i].Height, Rules, out PierBrief brief), brief, size);
                }

                float3 p = Path.PositionAt(footings[i].Along), dir = Path.DirectionAt(footings[i].Along);
                into.Add(BridgeUnderground.Volume(id, p.x, p.z, new Vector2(dir.x, dir.z), size, ground));
            }
        }
    }
}
