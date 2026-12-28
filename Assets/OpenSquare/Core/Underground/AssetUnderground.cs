using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// What a placed asset keeps below ground, as the underground index lists it (issue #1684): the box under its
    /// <c>[underground]</c> footprint, from the ground down to its depth. A landmark that lies below ground (catacombs,
    /// a crypt, a cave fitted out for visitors) and a building put down by hand take their room so, and tunnels,
    /// station boxes, galleries, car parks and buried lines are refused there as under a grown building's basement.
    /// An asset that lists its foundations (<see cref="AssetFoundation"/>, issue #1686: a bridge's piers, towers and
    /// anchorages) takes the box under each instead, and a tunnel may pass between them.
    /// </summary>
    public static class AssetUnderground
    {
        /// <summary><see cref="UndergroundOwner.Detail"/> of a placed landmark's volume (its kind is <see cref="UndergroundKind.Foundation"/>).</summary>
        public const int LandmarkDetail = 1;

        /// <summary><see cref="UndergroundOwner.Detail"/> of any other placed building's volume.</summary>
        public const int BuildingDetail = 2;

        /// <summary><see cref="UndergroundOwner.Detail"/> of a foundation of a placed structure with decks (#1686). A bridge built with the road tool has its own (<see cref="BridgeUnderground"/>).</summary>
        public const int BridgeDetail = 3;

        /// <summary>
        /// <see cref="UndergroundOwner.Detail"/> of a public service building's volume (#1688), whose id is the building's own.
        /// 4 and 5 are <see cref="BridgeUnderground"/>'s.
        /// </summary>
        public const int ServiceDetail = 6;

        /// <summary>Whether a volume is the basement of a public service building (#1688).</summary>
        public static bool IsService(UndergroundOwner owner) => owner.Kind == UndergroundKind.Foundation && owner.Detail == ServiceDetail;

        /// <summary>Whether a volume is a placed asset's (<see cref="Volumes"/>), not a grown building's basement nor a built bridge's.</summary>
        public static bool IsPlaced(UndergroundOwner owner) =>
            owner.Kind == UndergroundKind.Foundation && owner.Detail >= LandmarkDetail && owner.Detail <= BridgeDetail;

        /// <summary>Whether a volume is a foundation of a bridge or viaduct, placed or built with the road and rail tools (#1686), or of a monorail (#1716).</summary>
        public static bool IsBridge(UndergroundOwner owner) =>
            (owner.Kind == UndergroundKind.Foundation && owner.Detail == BridgeDetail) || BridgeUnderground.IsBuilt(owner);

        /// <summary>Whether a refusal names the owner itself (a landmark, a bridge, a public building), not only its kind (<c>UndergroundIndex.BlockedText</c>).</summary>
        public static bool IsNamed(UndergroundOwner owner) => IsLandmark(owner) || IsBridge(owner) || IsService(owner);

        /// <summary>Whether a volume is a placed landmark's.</summary>
        public static bool IsLandmark(UndergroundOwner owner) => owner.Kind == UndergroundKind.Foundation && owner.Detail == LandmarkDetail;

        /// <summary>
        /// Whether a placed asset of this definition takes room below ground: one that lists foundations takes them, and
        /// nothing with an empty list (#1686). Without a list, a landmark or a building of any type with a depth and an
        /// outline. Props (trees, lamps, benches) and vehicles do not. Nor does a structure that carries a road or a
        /// railway (a bridge, a viaduct) and does not say its foundations: its outline is its whole deck, and only its
        /// piers reach the ground. Nor does a transport building (a station, a depot, a terminal): it stands over its
        /// own tracks and its own station below ground, which must not be refused by it.
        /// </summary>
        public static bool TakesRoom(AssetDefinition d)
        {
            if (d == null || d.Type == BuildingType.Prop || d.Type == BuildingType.Vehicle) return false;
            if (d.Foundations != null) return d.Foundations.Count > 0;
            return d.Type != BuildingType.Transport && (d.Decks == null || d.Decks.Count == 0)
                && d.UndergroundDepthMetres > 0 && Rectangle(d, out _, out _, out _, out _);
        }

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
        /// Adds everything an asset placed so keeps below ground to <paramref name="into"/>: the box under each of its
        /// foundations, in the file's order and all of the same owner (#1686), else the one under its outline
        /// (<see cref="Volume"/>, whose parameters these are). Nothing when it takes no room (<see cref="TakesRoom"/>).
        /// A foundation may lie past the asset's own outline (an anchorage) and may overlap the next.
        /// </summary>
        public static void Volumes(AssetDefinition d, long id, double px, double pz, double yawDegrees, PlacementFrame frame, double size,
            Func<double, double, double> ground, List<UndergroundVolume> into)
        {
            if (!TakesRoom(d)) return;
            if (d.Foundations == null)
            {
                if (Volume(d, id, px, pz, yawDegrees, frame, size, ground, out UndergroundVolume one)) into.Add(one);
                return;
            }

            var owner = new UndergroundOwner(UndergroundKind.Foundation, id, d.Decks != null && d.Decks.Count > 0 ? BridgeDetail
                : d.Type == BuildingType.Landmark ? LandmarkDetail : BuildingDetail);
            double s = size > 0 ? size : 1.0;
            foreach (AssetFoundation f in d.Foundations)
            {
                // The game mirrors the model's x, and with it which way a turned one turns.
                into.Add(Box(owner, -f.X * s, f.Z * s, f.HalfX * s, f.HalfZ * s, -f.Heading, f.Depth * s, px, pz, yawDegrees, frame, ground));
            }
        }

        /// <summary>
        /// The volume of an asset without a list of foundations placed at (<paramref name="px"/>, <paramref name="pz"/>), turned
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
            if (d?.Foundations != null || !TakesRoom(d) || !Rectangle(d, out double cx, out double cz, out double halfWidth, out double halfDepth))
            {
                return false;
            }

            double s = size > 0 ? size : 1.0;
            var owner = new UndergroundOwner(UndergroundKind.Foundation, id, d.Type == BuildingType.Landmark ? LandmarkDetail : BuildingDetail);
            volume = Box(owner, cx * s, cz * s, halfWidth * s, halfDepth * s, 0.0, d.UndergroundDepthMetres * s, px, pz, yawDegrees, frame, ground);
            return true;
        }

        /// <summary>A box of a placed asset: its middle, half sizes and heading (clockwise) in the game's model axes, and how deep it goes.</summary>
        static UndergroundVolume Box(UndergroundOwner owner, double cx, double cz, double halfWidth, double halfDepth, double heading, double depth,
            double px, double pz, double yawDegrees, PlacementFrame frame, Func<double, double, double> ground)
        {
            (double fx, double fz, double hw, double hd) = frame.Footprint(yawDegrees + heading, halfWidth * 2.0, halfDepth * 2.0);
            (double x, _, double z) = frame.ToWorld(px, pz, yawDegrees, 0.0, cx, 0.0, cz);
            (double top, double low) = GroundUnder(x, z, fx, fz, hw, hd, ground);
            return UndergroundVolume.Box(owner, (float)x, (float)z, new Vector2((float)fx, (float)fz), (float)(hd * 2.0), (float)(hw * 2.0),
                (float)top, (float)(low - depth));
        }

        /// <summary>The highest and the lowest ground under a rectangle's corners and middle (<paramref name="fx"/>, <paramref name="fz"/>: the direction of its depth), 0 without <paramref name="ground"/>.</summary>
        internal static (double top, double low) GroundUnder(double x, double z, double fx, double fz, double halfWidth, double halfDepth, Func<double, double, double> ground)
        {
            if (ground == null) return (0.0, 0.0);
            double rx = fz, rz = -fx; // across, a quarter turn from along
            double top = double.MinValue, low = double.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                double a = i == 0 ? 0 : (i == 1 || i == 2 ? 1 : -1), b = i == 0 ? 0 : (i == 1 || i == 3 ? 1 : -1);
                double h = ground(x + fx * halfDepth * a + rx * halfWidth * b, z + fz * halfDepth * a + rz * halfWidth * b);
                top = Math.Max(top, h);
                low = Math.Min(low, h);
            }

            return (top, low);
        }
    }
}
