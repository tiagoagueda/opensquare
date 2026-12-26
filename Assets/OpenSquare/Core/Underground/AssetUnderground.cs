using System;
using System.Numerics;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// What a placed asset keeps below ground, as the underground index lists it (issue #1684): the box under its
    /// <c>[underground]</c> footprint, from the ground down to its depth. A landmark that lies below ground (catacombs,
    /// a crypt, a cave fitted out for visitors) and a building put down by hand take their room so, and tunnels,
    /// station boxes, galleries, car parks and buried lines are refused there as under a grown building's basement.
    /// </summary>
    public static class AssetUnderground
    {
        /// <summary><see cref="UndergroundOwner.Detail"/> of a placed landmark's volume (its kind is <see cref="UndergroundKind.Foundation"/>).</summary>
        public const int LandmarkDetail = 1;

        /// <summary><see cref="UndergroundOwner.Detail"/> of any other placed building's volume.</summary>
        public const int BuildingDetail = 2;

        /// <summary>Whether a volume is a placed asset's (<see cref="Volume"/>), not a grown building's basement.</summary>
        public static bool IsPlaced(UndergroundOwner owner) =>
            owner.Kind == UndergroundKind.Foundation && (owner.Detail == LandmarkDetail || owner.Detail == BuildingDetail);

        /// <summary>Whether a volume is a placed landmark's.</summary>
        public static bool IsLandmark(UndergroundOwner owner) => owner.Kind == UndergroundKind.Foundation && owner.Detail == LandmarkDetail;

        /// <summary>
        /// Whether a placed asset of this definition takes room below ground: a landmark or a building of any type with
        /// a depth and an outline. Props (trees, lamps, benches) and vehicles do not. Nor does a structure that carries
        /// a road or a railway (a bridge, a viaduct): its outline is its whole deck, and only its piers reach the
        /// ground, which the file does not say yet. Nor does a transport building (a station, a depot, a terminal):
        /// it stands over its own tracks and its own station below ground, which must not be refused by it.
        /// </summary>
        public static bool TakesRoom(AssetDefinition d) =>
            d != null && d.Type != BuildingType.Prop && d.Type != BuildingType.Vehicle && d.Type != BuildingType.Transport
            && (d.Decks == null || d.Decks.Count == 0)
            && d.UndergroundDepthMetres > 0 && Rectangle(d, out _, out _, out _, out _);

        /// <summary>
        /// The rectangle around the asset's underground outline, in the game's model axes (the file's x mirrored, as
        /// the model is): its centre and its half sizes across (x) and along (z). False without an outline of any size.
        /// </summary>
        public static bool Rectangle(AssetDefinition d, out double centreX, out double centreZ, out double halfWidth, out double halfDepth)
        {
            centreX = centreZ = halfWidth = halfDepth = 0;
            if (d?.UndergroundFootprint == null || d.UndergroundFootprint.Count < 3)
            {
                return false;
            }

            double minX = double.MaxValue, maxX = double.MinValue, minZ = double.MaxValue, maxZ = double.MinValue;
            foreach ((double x, double z) in d.UndergroundFootprint)
            {
                minX = Math.Min(minX, -x);
                maxX = Math.Max(maxX, -x);
                minZ = Math.Min(minZ, z);
                maxZ = Math.Max(maxZ, z);
            }

            centreX = (minX + maxX) * 0.5;
            centreZ = (minZ + maxZ) * 0.5;
            halfWidth = (maxX - minX) * 0.5;
            halfDepth = (maxZ - minZ) * 0.5;
            return halfWidth > 0.005 && halfDepth > 0.005;
        }

        /// <summary>
        /// The volume of an asset placed at (<paramref name="px"/>, <paramref name="pz"/>), turned
        /// <paramref name="yawDegrees"/> clockwise from north, through <paramref name="frame"/> and at
        /// <paramref name="size"/> against its model's. Its top is the highest ground under its corners and centre
        /// (<paramref name="ground"/>, map x and z to elevation; null: 0), its bottom the lowest less its depth, so on
        /// a slope nothing of it is left out. <paramref name="id"/> names it (the placed asset's own id).
        /// False when it takes no room (<see cref="TakesRoom"/>).
        /// </summary>
        public static bool Volume(AssetDefinition d, long id, double px, double pz, double yawDegrees, PlacementFrame frame, double size,
            Func<double, double, double> ground, out UndergroundVolume volume)
        {
            volume = default;
            if (!TakesRoom(d) || !Rectangle(d, out double cx, out double cz, out double halfWidth, out double halfDepth))
            {
                return false;
            }

            double s = size > 0 ? size : 1.0;
            cx *= s;
            cz *= s;
            (double fx, double fz, double hw, double hd) = frame.Footprint(yawDegrees, halfWidth * 2.0 * s, halfDepth * 2.0 * s);
            (double x, _, double z) = frame.ToWorld(px, pz, yawDegrees, 0.0, cx, 0.0, cz);
            double rx = fz, rz = -fx; // across, a quarter turn from along

            double top = double.MinValue, low = double.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                double a = i == 0 ? 0 : (i == 1 || i == 2 ? 1 : -1), b = i == 0 ? 0 : (i == 1 || i == 3 ? 1 : -1);
                double h = ground != null ? ground(x + fx * hd * a + rx * hw * b, z + fz * hd * a + rz * hw * b) : 0.0;
                top = Math.Max(top, h);
                low = Math.Min(low, h);
            }

            var owner = new UndergroundOwner(UndergroundKind.Foundation, id, d.Type == BuildingType.Landmark ? LandmarkDetail : BuildingDetail);
            volume = UndergroundVolume.Box(owner, (float)x, (float)z, new Vector2((float)fx, (float)fz), (float)(hd * 2.0), (float)(hw * 2.0),
                (float)top, (float)(low - d.UndergroundDepthMetres * s));
            return true;
        }
    }
}
