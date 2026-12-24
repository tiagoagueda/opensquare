using System;
using Unity.Mathematics;

namespace OpenSquare.Core.Surfaces
{
    /// <summary>What an item of the surface layer is (docs/SURFACES.md). Part of the save format: append only.</summary>
    public enum SurfaceKind : byte
    {
        /// <summary>A painted area: a polygon of gravel, grass, paving. Decoration.</summary>
        Area = 0,

        /// <summary>A paved square people walk across (#701): a polygon that joins the walking network.</summary>
        Plaza = 1,

        /// <summary>A painted band of a set width along a line.</summary>
        Strip = 2,

        /// <summary>A ground stamp: a manhole cover, a crack, fallen leaves.</summary>
        Stamp = 3,

        // Road markings (#1406, Core/Roads/Paint/RoadPaint): on roads and junctions only.

        /// <summary>A hatched island: a polygon vehicles keep off.</summary>
        Hatching = 4,

        /// <summary>A box over a junction: a polygon nobody waits in.</summary>
        BoxJunction = 5,

        /// <summary>A stretch of a lane kept clear, along a line.</summary>
        KeepClear = 6,

        /// <summary>The colour of a stretch of a lane's surface, along a line.</summary>
        LaneTint = 7,

        /// <summary>A word painted on a lane.</summary>
        RoadText = 8,

        /// <summary>A picture painted on a lane: <see cref="SurfaceItem.Text"/> is its key.</summary>
        RoadSymbol = 9,
    }

    /// <summary>What an item's points are measured from. Part of the save format: append only.</summary>
    public enum SurfaceAnchorKind : byte
    {
        /// <summary>The map: points are world x and z, metres.</summary>
        Ground = 0,

        /// <summary>A road segment: points are (metres along its centre line from Start, metres to the right of it).</summary>
        Segment = 1,

        /// <summary>A junction: points are x and z from the road node.</summary>
        Node = 2,
    }

    /// <summary>What an item lies on: the ground, or a road segment or node by its persistent id.</summary>
    public readonly struct SurfaceAnchor : IEquatable<SurfaceAnchor>
    {
        public readonly SurfaceAnchorKind Kind;

        /// <summary>Persistent id of the segment or node; 0 for the ground.</summary>
        public readonly ulong Target;

        public SurfaceAnchor(SurfaceAnchorKind kind, ulong target)
        {
            Kind = kind;
            Target = kind == SurfaceAnchorKind.Ground ? 0UL : target;
        }

        public static SurfaceAnchor Ground => default;
        public static SurfaceAnchor Segment(ulong id) => new SurfaceAnchor(SurfaceAnchorKind.Segment, id);
        public static SurfaceAnchor Node(ulong id) => new SurfaceAnchor(SurfaceAnchorKind.Node, id);

        public bool Equals(SurfaceAnchor other) => Kind == other.Kind && Target == other.Target;
        public override bool Equals(object obj) => obj is SurfaceAnchor other && Equals(other);
        public override int GetHashCode() => HashCode.Combine((int)Kind, Target);
        public override string ToString() => Kind == SurfaceAnchorKind.Ground ? "ground" : $"{Kind} {Target}";
    }

    /// <summary>
    /// One thing painted or laid on a surface. The layer (<see cref="SurfaceLayer"/>)
    /// owns it: change one by <see cref="SurfaceLayer.Replace"/> with a copy
    /// (<see cref="Copy"/>), never in place. What each field means for a kind is
    /// up to the kind (<see cref="SurfaceKinds"/>); the fields a kind does not
    /// use keep their defaults.
    /// </summary>
    public sealed class SurfaceItem
    {
        /// <summary>From 1, never used again; given by <see cref="SurfaceLayer.Add"/>.</summary>
        public uint Id;

        public SurfaceKind Kind;

        /// <summary>What it is made of: a key of <see cref="SurfaceMaterials"/> ("surface.setts"), or of <see cref="SurfaceStamps"/> for a stamp.</summary>
        public string Material;

        /// <summary>Draw order: a higher layer lies on a lower one; within a layer the newest is on top.</summary>
        public byte Layer;

        public SurfaceAnchor Anchor;

        /// <summary>Its corners, line or place, in its anchor's terms (<see cref="SurfaceAnchorKind"/>).</summary>
        public float2[] Points;

        /// <summary>The same points on the map (x, z), as last known: how it finds its place again when its road is split (<see cref="SurfaceAnchoring"/>). On the ground, <see cref="Points"/> themselves.</summary>
        public float2[] World;

        /// <summary>Width of a strip, metres.</summary>
        public float Width;

        /// <summary>Heading, degrees clockwise from north (from the road's direction when anchored to a segment).</summary>
        public float Yaw;

        /// <summary>Heading on the map, degrees clockwise from north, kept with <see cref="World"/>.</summary>
        public float WorldYaw;

        /// <summary>Size of a stamp against its usual size.</summary>
        public float Scale = 1f;

        /// <summary>Text painted, for the kinds that carry any.</summary>
        public string Text = string.Empty;

        /// <summary>Four numbers for the kinds that need more, and bits.</summary>
        public float4 Params;
        public ushort Flags;

        /// <summary>When it was laid (calendar milliseconds) and what was paid for it.</summary>
        public long BuiltMs;
        public long CostCents;

        /// <summary>
        /// How many items lie under it where they overlap: each step lifts it a little, so
        /// overlapping surfaces do not flicker. Worked out by the layer, not saved.
        /// </summary>
        public int Level { get; internal set; }

        public SurfaceItem Copy()
        {
            var copy = (SurfaceItem)MemberwiseClone();
            copy.Points = Points == null ? null : (float2[])Points.Clone();
            copy.World = ReferenceEquals(World, Points) ? copy.Points : World == null ? null : (float2[])World.Clone();
            return copy;
        }

        /// <summary>Smallest box round it on the map (min x, min z, max x, max z), a strip's width and a stamp's size included.</summary>
        public float4 Bounds()
        {
            float2 lo = new float2(float.MaxValue, float.MaxValue), hi = new float2(float.MinValue, float.MinValue);
            foreach (float2 p in World ?? Points ?? Array.Empty<float2>())
            {
                lo = math.min(lo, p);
                hi = math.max(hi, p);
            }

            if (lo.x > hi.x) return default;
            float pad = SurfaceKinds.Reach(this);
            return new float4(lo.x - pad, lo.y - pad, hi.x + pad, hi.y + pad);
        }

        /// <summary>Whether it draws over <paramref name="other"/>: by layer, then the newest.</summary>
        public bool Over(SurfaceItem other) => Layer != other.Layer ? Layer > other.Layer : Id > other.Id;
    }
}
