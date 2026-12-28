using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using NVector3 = System.Numerics.Vector3;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The overhead line in tunnels (#1757, docs/TUNNELS.md "The overhead line"): a railway's wires are fixed to the
    /// bore's roof by the tunnel's design (a conductor rail, tunnel catenary, a single wire on hangers), lower than in
    /// the open and never through the roof, and come down to that height before each mouth.
    /// </summary>
    public sealed partial class OverheadWirePresenter
    {
        /// <summary>How a line's wires hang at one support.</summary>
        struct Hang
        {
            public Mount Mount;

            /// <summary>In a railway's tunnel, what fixes the wires to the roof; <see cref="TunnelOverhead.Unchosen"/> anywhere else, and for a street's wires.</summary>
            public TunnelOverhead Design;

            /// <summary>Under a design: the contact wire, the top of what holds it (the bar, the carrying wire) and the roof, metres above the rails.</summary>
            public float Contact, Upper, Roof;

            /// <summary>A railway's wires fixed to a tunnel's roof by a design.</summary>
            public readonly bool Fixed => Mount == Mount.Tunnel && Design != TunnelOverhead.Unchosen;

            public static implicit operator Hang(Mount mount) => new Hang { Mount = mount };
        }

        /// <summary>The overhead line of a tunnel segment as it is drawn: the design, the heights it asks for and how far apart its supports are.</summary>
        struct TunnelWires
        {
            /// <summary>The design drawn; <see cref="TunnelOverhead.Unchosen"/> for a street's wires, which hang as they did.</summary>
            public TunnelOverhead Design;
            public float Contact, Rise, Room, Spacing;
        }

        /// <summary>The wires and what holds them stay this far under the roof they are fixed to, metres.</summary>
        const float RoofGap = 0.04f;

        /// <summary>Where the roof is lower than the design asks for, tunnel catenary is squeezed to no less than this between its two wires, metres.</summary>
        const float LeastCatenaryRise = 0.3f;

        /// <summary>Whether the last build drew wires in a tunnel, and the bores it read their roofs from: they are drawn again when the bores change.</summary>
        bool m_InTunnels;
        uint m_BuiltBores;

        /// <summary>
        /// How a tunnel segment's wires are drawn: a railway's by the design its tunnel is fitted with (an older
        /// save's tunnel with what fits its bore), at the height and with the room the rules give; a street's as before.
        /// The contact wire hangs clear of the tallest train of its line where the bore has the room for that, else
        /// where it hung when the tunnel was dug (<see cref="UndergroundTunnels.WireHeight"/>).
        /// </summary>
        static TunnelWires TunnelWiresOf(EntityManager em, Entity segment, CrossSection section)
        {
            OverheadLine line = TunnelOverheads.Line(section);
            if (!line.Wired || line.Street)
            {
                return new TunnelWires { Spacing = TunnelOverheads.Spacing(TunnelOverhead.SingleWire, line.Kmh) };
            }

            RoadTunnel how = em.HasComponent<RoadTunnel>(segment) ? em.GetComponentData<RoadTunnel>(segment) : default;
            TunnelOverhead drawn = TunnelOverheads.Drawn(how.Overhead, line);
            return new TunnelWires
            {
                Design = drawn, Contact = UndergroundTunnels.WireHeight(section, how, out _, out _), Rise = TunnelOverheads.Rise(drawn),
                Room = TunnelOverheads.Room(drawn, line.Volts), Spacing = TunnelOverheads.Spacing(drawn, line.Kmh),
            };
        }

        /// <summary>
        /// How the wires hang at a place in a tunnel: at the design's heights, under the roof found there over each
        /// track (<see cref="TunnelBoreRegistry"/>: the bore, or the chamber or hall it runs through). Where the roof
        /// is lower than the design asks for (an older bore, a junction's edge) everything comes down under it.
        /// <paramref name="centre"/> is the line's centre at rail level, <paramref name="across"/> its right there.
        /// </summary>
        Hang TunnelHang(in TunnelWires wires, float3 centre, float3 across, List<(float offset, float height, float stagger)> lines)
        {
            m_InTunnels = true;
            var hang = new Hang { Mount = Mount.Tunnel, Design = wires.Design, Contact = wires.Contact, Upper = wires.Contact + wires.Rise, Roof = wires.Contact + wires.Room };
            if (wires.Design == TunnelOverhead.Unchosen) return hang;
            float roof = float.PositiveInfinity;
            foreach ((float offset, float height, float _) in lines)
            {
                if (height != RailContactHeight) continue;
                float3 rail = centre + across * offset;
                // A point well inside whatever bore the track runs in.
                if (!TunnelBoreRegistry.TryLocate(new NVector3(rail.x, rail.y + 1.5f, rail.z), 0.3f, out BoreSpot spot)) continue;
                roof = math.min(roof, spot.Surface.Y + spot.Bore.OutlineAt(spot.Along).TopAt(spot.Across) - rail.y);
            }

            if (float.IsInfinity(roof)) return hang;   // under a hood, or the bores are not read yet: as the rules have it
            hang.Roof = roof;
            float top = roof - RoofGap;
            if (hang.Upper <= top) return hang;
            float rise = wires.Design == TunnelOverhead.Catenary ? math.clamp(top - wires.Contact, math.min(LeastCatenaryRise, wires.Rise), wires.Rise) : wires.Rise;
            hang.Upper = top;
            hang.Contact = math.min(wires.Contact, top - rise);
            return hang;
        }

        /// <summary>A wire's height above the rails where it is fixed to a tunnel's roof: the contact wire, or what holds it.</summary>
        static float FixedHeight(float openHeight, in Hang hang)
        {
            if (openHeight != RailMessengerHeight) return hang.Contact;
            return hang.Design switch
            {
                TunnelOverhead.Catenary => hang.Upper,
                TunnelOverhead.ConductorRail => (hang.Contact + hang.Upper) * 0.5f,   // the bar's middle
                _ => hang.Contact,   // a single wire: the open line's carrying wire ends on it
            };
        }

        /// <summary>
        /// The stretches of a line that run in tunnels, metres along it, in order and apart, each with how its wires
        /// are drawn: a tunnel stretch from end to end, an older save's tunnelled segment where it is deep enough,
        /// and the hood before a mouth, under which the wires are as low as inside.
        /// </summary>
        List<(float from, float to, float spacing)> TunnelsAlong(EntityManager em, ContactWireLine path, WireLine line, NativeArray<Entity> entities,
            NativeArray<RoadSegment> segments, CrossSection[] sections, float[] tunnelFrom, List<TunnelWires> wiresOf)
        {
            var found = new List<(float from, float to, float spacing)>();
            for (int p = 0; p < line.Segments.Count; p++)
            {
                int i = line.Segments[p];
                if (!segments[i].Vertical.Tunnels() || float.IsPositiveInfinity(tunnelFrom[p]) || !path.PieceSpan(p, out float start, out float end) || end - start < 0.1f) continue;
                TunnelWires wires = TunnelWiresOf(em, entities[i], sections[i]);
                bool whole = float.IsNegativeInfinity(tunnelFrom[p]);
                int steps = whole ? 1 : math.max(1, (int)math.ceil((end - start) / 2f));
                float from = float.NaN, last = start;
                for (int s = 0; s <= steps; s++)
                {
                    float along = math.lerp(start, end, s / (float)steps);
                    bool inside = whole || MountAt(em, entities[i], segments[i], tunnelFrom[p], F(path.PositionAt(along))) == Mount.Tunnel;
                    if (inside)
                    {
                        if (float.IsNaN(from)) from = along;
                        last = along;
                        if (s < steps) continue;
                    }

                    if (float.IsNaN(from)) continue;
                    float a = from, b = last;
                    from = float.NaN;
                    if (b - a < 0.5f) continue;
                    // Under a hood the wires are as low as in the bore it leads to.
                    if (a <= start + 1e-3f) a -= Hood(em, entities[i], atEnd: line.Reversed[p]);
                    if (b >= end - 1e-3f) b += Hood(em, entities[i], atEnd: !line.Reversed[p]);
                    a = math.max(0f, a);
                    b = math.min(path.Length, b);
                    int before = found.Count - 1;
                    // One tunnel through the nodes it runs on through, and through a junction it turns in below ground.
                    if (before >= 0 && wiresOf[before].Design == wires.Design && (a - found[before].to < 1f || path.InJunction((found[before].to + a) * 0.5f)))
                    {
                        found[before] = (found[before].from, math.max(found[before].to, b), found[before].spacing);
                        continue;
                    }

                    if (before >= 0 && a < found[before].to + 0.5f) a = found[before].to + 0.5f;   // another design goes on from here
                    if (b - a < 0.5f) continue;
                    found.Add((a, b, wires.Spacing));
                    wiresOf.Add(wires);
                }
            }

            return found;
        }

        /// <summary>Metres of hood before a tunnel segment's mouth at one of its ends; 0 where it has none.</summary>
        static float Hood(EntityManager em, Entity segment, bool atEnd)
        {
            if (!em.HasComponent<RoadTunnel>(segment)) return 0f;
            RoadTunnel how = em.GetComponentData<RoadTunnel>(segment);
            TunnelPortalKind kind = atEnd ? how.PortalEnd : how.PortalStart;
            return kind == TunnelPortalKind.Hood || kind == TunnelPortalKind.VentedHood ? math.max(0f, atEnd ? how.HoodEnd : how.HoodStart) : 0f;
        }

        /// <summary>Which of a line's tunnels a place along it is in, or -1.</summary>
        static int TunnelAt(List<(float from, float to, float spacing)> tunnels, float along)
        {
            for (int t = 0; t < tunnels.Count; t++)
            {
                if (along >= tunnels[t].from - 0.3f && along <= tunnels[t].to + 0.3f) return t;
            }

            return -1;
        }

        /// <summary>
        /// What holds a railway's wires at one place in a tunnel, over each track: a conductor rail's short post with
        /// its insulator and the clamp round the bar; tunnel catenary's drop bracket, its arm under the carrying wire
        /// and a dropper to the contact wire; a single wire's hanger. All from the roof down, none through it. A
        /// street's wires hang as before, from a beam (<see cref="AddRoofBracket"/>).
        /// </summary>
        void AddRoofSupport(float3 centre, float3 across, List<(float offset, float height, float stagger)> lines, in Hang hang)
        {
            if (!hang.Fixed)
            {
                AddRoofBracket(centre, across, lines);
                return;
            }

            float yaw = math.atan2(across.z, -across.x);
            foreach ((float offset, float height, float _) in lines)
            {
                if (height != RailContactHeight) continue;
                float3 at = centre + across * offset;
                float contact = at.y + hang.Contact, upper = at.y + hang.Upper, roof = math.max(upper, at.y + hang.Roof);
                switch (hang.Design)
                {
                    case TunnelOverhead.ConductorRail:
                        Post(Mast, at, upper, roof, 0.07f, yaw);
                        Post(Mast, at, math.lerp(upper, roof, 0.3f), math.lerp(upper, roof, 0.8f), 0.14f, yaw);   // the insulator
                        m_Builder.AddBoxAt(Mast, at, upper - 0.03f, yaw, new float3(0.26f, 0.05f, 0.1f), bottom: true);   // the clamp round the bar
                        break;
                    case TunnelOverhead.Catenary:
                        Post(Mast, at, upper, roof, 0.09f, yaw);
                        Post(Mast, at, math.lerp(upper, roof, 0.35f), math.lerp(upper, roof, 0.85f), 0.16f, yaw);  // the insulator
                        m_Builder.AddBar(Mast, at + across * -0.35f + new float3(0f, hang.Upper - 0.03f, 0f), at + across * 0.35f + new float3(0f, hang.Upper - 0.03f, 0f), 0.025f, 0.025f, ends: true);
                        Post(Wire, at, contact, upper, 0.02f, yaw);   // the dropper
                        break;
                    default:
                        Post(Mast, at, contact + 0.04f, roof, 0.03f, yaw);
                        Post(Mast, at, math.lerp(contact, roof, 0.45f), math.lerp(contact, roof, 0.8f), 0.08f, yaw);  // the insulator
                        m_Builder.AddBoxAt(Mast, at, contact, yaw, new float3(0.05f, 0.05f, 0.25f), bottom: true);   // the clamp on the wire
                        break;
                }
            }
        }

        /// <summary>
        /// How far above the rails at <paramref name="at"/> a fitting hangs in the wires of a way through a junction
        /// (a section insulator, a crossing piece, a frog, a neutral section): in a tunnel whose wires are fixed to the
        /// roof by a design, at the contact wire as it is drawn there (<see cref="TrackTurn.Wire"/>, which is as low
        /// as the kind's own wire and the roof make it), so it hangs in the wire and under the roof; anywhere else at
        /// <paramref name="open"/>, the open line's height.
        /// </summary>
        static float FittingHeight(TrackTurn way, float3 at, float open)
        {
            if (way.Mount != Mount.Tunnel || way.Tunnel.Design == TunnelOverhead.Unchosen || way.Wire == null || way.Wire.Count == 0) return open;
            float wire = TunnelOverheads.HeightOnWire(N(way.Wire), N(at));
            return float.IsNaN(wire) ? open : wire - at.y;
        }

        /// <summary>An upright piece between two heights, with its underside (it hangs overhead); nothing where they are the same.</summary>
        void Post(int bucket, float3 at, float fromY, float toY, float width, float yaw)
        {
            if (toY - fromY < 0.01f) return;
            m_Builder.AddBoxAt(bucket, at, fromY, yaw, new float3(width, toY - fromY, width), bottom: true);
        }

        /// <summary>Half the thickness a wire is drawn with, metres.</summary>
        const float WireHalf = 0.02f;

        /// <summary>Half the width of a conductor rail's bar as drawn, metres: the aluminium profile is narrower than it is tall.</summary>
        const float RailBarHalfWidth = 0.045f;

        /// <summary>
        /// A piece of wire under a tunnel's roof: closed all round (<see cref="UtilityMeshBuilder.AddBar"/>), because
        /// it is looked at from below and from both sides, where the open line's two bands (one facing up, one to the
        /// right of the way it runs) show nothing.
        /// </summary>
        void RoofWire(int bucket, float3 from, float3 to, float half = WireHalf) => m_Builder.AddBar(bucket, from, to, half, half);

        /// <summary>
        /// One wire between two supports that both fix it to a tunnel's roof: the contact wire straight from one to the
        /// next; over it a conductor rail's bar, tunnel catenary's carrying wire with droppers, or nothing over a single wire.
        /// </summary>
        void DrawFixedSpan(float3 from, float3 to, float openHeight, in Hang a, in Hang b)
        {
            if (openHeight != RailMessengerHeight)
            {
                RoofWire(Wire, from, to);
                return;
            }

            switch (a.Design)
            {
                case TunnelOverhead.ConductorRail:
                    // The bar: a solid body over each track, whichever side it is seen from.
                    m_Builder.AddBar(Mast, from, to, RailBarHalfWidth, math.max(0.03f, (a.Upper - a.Contact) * 0.5f), ends: true);
                    break;
                case TunnelOverhead.Catenary:
                    RoofWire(Wire, from, to);
                    for (int d = 1; d < 4; d++)
                    {
                        float f = d / 4f;
                        float3 top = math.lerp(from, to, f);
                        float rise = math.lerp(a.Upper - a.Contact, b.Upper - b.Contact, f);
                        Post(Wire, top, top.y - rise, top.y, 0.015f, 0f);
                    }

                    break;
            }
        }
    }
}
