using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The overhead line inside a bridge's trusses (#1765): no masts between them, but droppers from a pipe under the strut
    /// over the road at a joint of the truss (<see cref="BridgeWires"/>), and lower wires where that strut is low.
    /// </summary>
    public sealed partial class OverheadWirePresenter
    {
        /// <summary>Wires stay this far under the strut or beam they hang from, metres.</summary>
        const float StrutGap = 0.25f;

        /// <summary>The spans with struts over the road along a line of wires, in order, and how high over the road the underside of the strut at each joint is.</summary>
        static List<BridgeWires.Truss> TrussesAlong(EntityManager em, ContactWireLine path, WireLine line, NativeArray<Entity> entities, NativeArray<RoadSegment> segments, List<float[]> struts)
        {
            var found = new List<BridgeWires.Truss>();
            BridgeRules rules = BridgeRules.Current;
            for (int p = 0; p < line.Segments.Count; p++)
            {
                int i = line.Segments[p];
                Entity e = entities[i];
                if (!em.HasBuffer<RoadBridgeSpan>(e) || !path.PieceSpan(p, out float start, out float end)) continue;
                DynamicBuffer<RoadBridgeSpan> buffer = em.GetBuffer<RoadBridgeSpan>(e, isReadOnly: true);
                bool any = false;
                foreach (RoadBridgeSpan s in buffer) any |= s.Form != BridgeForm.Standard;

                // A road under another has that one's floor or girders over it, on a double-deck truss and on any other design.
                float carriedUnder = RoadNetworkEditor.IsCarriedDeck(em, e, out SharedStructure share) && share.Level == StructureLevel.Below ? -share.Offset : 0f;
                if (!any && carriedUnder <= 0f) continue;
                RoadSegment segment = segments[i];
                var own = new BridgePath(RoadGrading.CurveProfile(segment.Curve));
                var spans = new List<BridgeSpan>(buffer.Length);
                foreach (RoadBridgeSpan s in buffer) spans.Add(s.Along(own.AlongAt(s.T0), own.AlongAt(s.T1)));

                float first = own.AlongAt(segment.StartT), last = own.AlongAt(segment.EndT), run = math.max(0.01f, last - first);
                for (int n = 0; n < spans.Count; n++)
                {
                    int place = line.Reversed[p] ? spans.Count - 1 - n : n;
                    float[] under = RoadMeshBuilder.StrutsOver(rules, spans, place, carriedUnder);
                    bool ceiling = under == null && carriedUnder > 0f;
                    if (ceiling) under = Ceiling(spans[place], carriedUnder, rules);
                    if (under == null) continue;
                    float a = (spans[place].From - first) / run, b = (spans[place].To - first) / run;
                    if (line.Reversed[p])
                    {
                        (a, b) = (1f - b, 1f - a);
                        System.Array.Reverse(under);
                    }

                    found.Add(new BridgeWires.Truss(math.lerp(start, end, a), math.lerp(start, end, b), under.Length - 1, ceiling));
                    struts.Add(under);
                }
            }

            return found;
        }

        /// <summary>How far apart the droppers under another deck are at most, metres.</summary>
        const float CeilingBay = 25f;

        /// <summary>How high over a road the underside of the deck above it is along a span, at even places: what its wires hang from, since no mast can stand under it.</summary>
        static float[] Ceiling(in BridgeSpan span, float over, BridgeRules rules)
        {
            var under = new float[math.max(2, (int)math.ceil(span.Length / CeilingBay)) + 1];
            for (int k = 0; k < under.Length; k++) under[k] = over - OverheadClearance.DepthUnder(span, k / (float)(under.Length - 1), rules);
            return under;
        }

        /// <summary>How the wires hang at a joint of a truss: under the strut there.</summary>
        static Hang TrussHang(in BridgeWires.Truss truss, float[] struts, float along) => new Hang { Mount = Mount.Truss, Roof = struts[truss.JointAt(along)] };

        /// <summary>A wire's height inside a truss: as in the open, or lower where the strut is.</summary>
        static float TrussHeight(float openHeight, in Hang hang) =>
            openHeight == RailContactHeight ? math.min(openHeight, hang.Roof - StrutGap - 0.4f) : math.min(openHeight, hang.Roof - StrutGap);

        /// <summary>What holds the wires at a joint of a truss: a pipe under its strut, and a dropper with an insulator to each wire, or to the higher of a track's two.</summary>
        void AddTrussSupport(float3 centre, float3 across, List<(float offset, float height, float stagger)> lines, in Hang hang)
        {
            if (lines.Count == 0) return;
            float low = float.MaxValue, high = float.MinValue, yaw = math.atan2(across.z, -across.x), pipe = hang.Roof - 0.06f;
            foreach ((float offset, float height, float _) in lines)
            {
                low = math.min(low, offset);
                high = math.max(high, offset);
                float3 at = centre + across * offset;
                bool carried = height == RailContactHeight;
                if (carried)
                {
                    foreach ((float other, float over, float _) in lines) carried &= over != RailMessengerHeight || math.abs(other - offset) > 0.5f;
                    if (!carried) continue;
                }

                float wire = TrussHeight(height, hang);
                Post(Mast, at, at.y + wire, at.y + pipe, 0.04f, yaw);
                Post(Mast, at, at.y + math.lerp(wire, pipe, 0.3f), at.y + math.lerp(wire, pipe, 0.7f), 0.1f, yaw);
            }

            var up = new float3(0f, pipe, 0f);
            m_Builder.AddSpan(Mast, centre + across * (low - 0.6f) + up, centre + across * (high + 0.6f) + up, 0.05f, true);
        }
    }
}
