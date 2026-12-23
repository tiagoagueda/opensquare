using System.Collections.Generic;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// The models a loading place or store is drawn with (#1363), in its own axes: across +X, along +Z. Nothing yet: the
    /// models lane fills it with the <c>core.freight-parts</c> package.
    /// </summary>
    public static class FreightPartModels
    {
        /// <summary>Adds the pieces of a place; <paramref name="fill"/>, 0 to 1, is how full its buffer is.</summary>
        public static void Pieces(LoadingPlaceKind kind, float length, float width, int positions, PlaceFlags flags, float fill, List<PartPiece> into)
        {
        }

        /// <summary>Adds the pieces of a store; <paramref name="size"/> is a silo's or tank's (<see cref="StorageRule.Steps"/>).</summary>
        public static void Pieces(FreightStorageKind kind, float length, float width, int size, TankProduct product, float fill, List<PartPiece> into)
        {
        }
    }
}
