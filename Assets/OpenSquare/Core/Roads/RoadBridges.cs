using OpenSquare.Core.Roads.Bridges;
using Unity.Entities;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// One span of a bridge carrying a segment, between two supports, as
    /// parameters on the segment's curve (so a split maps it exactly). Spans of
    /// one bridge follow each other; a gap between spans is road on the ground.
    /// Piers stand where one span ends and the next begins. Part of the save format.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct RoadBridgeSpan : IBufferElementData
    {
        public float T0;
        public float T1;
        public BridgeType Type;

        /// <summary>1 for an arch over the deck (a tied arch); 0 otherwise.</summary>
        public byte Above;
    }

    /// <summary>
    /// A pier of a segment's bridge placed for the street or track below it (#1765), where its curve is at
    /// <see cref="T"/> (the end of one span and the start of the next, or an end in the air): one column off the deck's
    /// middle, or a portal. The piers not listed are the bridge's ordinary ones. Saved by roads.bridge-supports.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct RoadBridgePier : IBufferElementData
    {
        public float T;
        public PierForm Form;

        /// <summary>Where its legs stand, metres right of the deck's centre line; the same for a column.</summary>
        public float Left;
        public float Right;
    }

    /// <summary>
    /// A deck carried by another segment's bridge or tunnel (issue #34): a
    /// railway beside a road on one wider deck or in a second cell of its
    /// tunnel, or a second level under or over it. The segment is a road or
    /// railway of its own, with its own ends and approaches; this says whose
    /// structure carries it. A host that no longer exists (demolished) leaves
    /// the deck standing as a structure of its own. Saved by roads.shared-structures.
    /// </summary>
    public struct SharedStructure : IComponentData
    {
        /// <summary>The segment whose bridge or tunnel carries this deck.</summary>
        public Entity Host;

        public StructureLevel Level;

        /// <summary>Beside: metres from the host's centre line to this deck's, positive to the host's right. Above or below: the rise between the decks' running surfaces.</summary>
        public float Offset;
    }

    /// <summary>
    /// How a new road is shaped beyond its curve and slope mode: the bridge type
    /// the player chose, and how high above the ground its ends stand where they
    /// do not join an existing road (constant-slope roads only).
    /// </summary>
    public struct RoadShape
    {
        public BridgeStyle Bridge;

        /// <summary>
        /// Metres above the ground of a new node at the start, and at the end;
        /// negative (below the ground) only for modes that tunnel.
        /// </summary>
        public float StartElevation;
        public float EndElevation;

        /// <summary>
        /// The levels its ends take where roads lie over each other, world Y (#1765): an end joins only what lies there,
        /// else it stands on its own. The road tool sets them; null, an end joins the nearest road in plan.
        /// </summary>
        public float? StartLevel;
        public float? EndLevel;

        /// <summary>
        /// Cuttings and embankments held by retaining walls instead of slopes
        /// (issue #571): the road takes only its own width, at the walls' price.
        /// </summary>
        public bool Walls;

        /// <summary>
        /// Where the straight line between its ends is too low over a shipping channel, a road, a railway or a building, it climbs over it and comes down again
        /// (#1765, <see cref="BridgeCrest"/>). The road tool asks for it; without, such a road is refused.
        /// </summary>
        public bool Crest;

        /// <summary>What its tunnels are asked for besides their dig method and bores (#1679): form, mooring, equipment, entrances.</summary>
        public Underground.TunnelWish Tunnel;

        /// <summary>Highest end the road tool offers, metres above the ground.</summary>
        public const float MaxElevation = 120f;

        /// <summary>Deepest a new end may start below the ground, metres (tunnelling modes only).</summary>
        public const float MaxDepth = 120f;

        /// <summary>
        /// The heights of a drawn road's two ends over the ground (#1748): the end takes the tool's setting as it is now, the
        /// start the setting as it was when the start was clicked (<paramref name="atStart"/>; null before a start is
        /// clicked: both ends take the setting). Below the ground only in a mode that tunnels.
        /// </summary>
        public static (float Start, float End) EndHeights(float? atStart, float now, bool tunnels)
        {
            float Held(float height) => tunnels ? height : System.Math.Max(0f, height);
            return (Held(atStart ?? now), Held(now));
        }

        public RoadShape(BridgeStyle bridge, float startElevation = 0f, float endElevation = 0f, bool walls = false)
        {
            Bridge = bridge;
            StartElevation = startElevation;
            EndElevation = endElevation;
            Walls = walls;
            StartLevel = EndLevel = null;
            Crest = false;
            Tunnel = default;
        }
    }
}
