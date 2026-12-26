using System;
using System.Numerics;
using OpenSquare.Core.Roads.Bridges;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// What a bridge or viaduct built with the road and rail tools keeps below ground (issue #1686): the box of each
    /// foundation, for the underground index. The owner is the road or railway segment the bridge carries; a segment has
    /// as many boxes as its bridge has supports, all with the same owner.
    /// </summary>
    public static class BridgeUnderground
    {
        /// <summary><see cref="UndergroundOwner.Detail"/> of a built bridge's foundation (kind <see cref="UndergroundKind.Foundation"/>; <see cref="AssetUnderground"/> has 1 to 3).</summary>
        public const int BuiltDetail = 4;

        /// <summary>How near a foundation a road, a railway or a line has to end to meet the bridge there (<see cref="MeetsAt"/>), metres.</summary>
        public const float EndMargin = 5f;

        /// <summary>Whether a volume is a foundation of a bridge built with the road and rail tools.</summary>
        public static bool IsBuilt(UndergroundOwner owner) => owner.Kind == UndergroundKind.Foundation && owner.Detail == BuiltDetail;

        /// <summary>
        /// The box of a foundation centred on (<paramref name="x"/>, <paramref name="z"/>), its length along
        /// <paramref name="forward"/> (the road's direction): from the highest ground under its corners and middle
        /// (<paramref name="ground"/>, the river or sea bed in water; null: 0) down to the lowest less its depth.
        /// </summary>
        public static UndergroundVolume Volume(long id, float x, float z, Vector2 forward, in BridgeFoundationSize size,
            Func<double, double, double> ground)
        {
            (double top, double low) = AssetUnderground.GroundUnder(x, z, forward.X, forward.Y, size.Across * 0.5f, size.Along * 0.5f, ground);
            return UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Foundation, id, BuiltDetail), x, z, forward, size.Along, size.Across,
                (float)top, (float)(low - size.Depth));
        }

        /// <summary>
        /// Whether something that ends at a place on the map ends at this foundation of a bridge: on its plan or within
        /// <see cref="EndMargin"/> of it. A portal, a street's line or a gallery at the end of a bridge goes round or
        /// through its abutment, so the works leave that foundation out.
        /// </summary>
        public static bool MeetsAt(in UndergroundVolume v, float x, float z)
        {
            if (!AssetUnderground.IsBridge(v.Owner)) return false;
            var a = new Vector2(v.A.X, v.A.Z);
            Vector2 axis = new Vector2(v.B.X, v.B.Z) - a, d = new Vector2(x, z) - a;
            float length = axis.Length();
            axis = length > 1e-4f ? axis / length : Vector2.UnitY;
            float along = Vector2.Dot(d, axis), across = Math.Abs(axis.X * d.Y - axis.Y * d.X);
            return along >= -EndMargin && along <= length + EndMargin && across <= v.HalfWidth + EndMargin;
        }
    }
}
