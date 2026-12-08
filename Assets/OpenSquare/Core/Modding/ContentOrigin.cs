using System;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// Which package a piece of content in the HUD came from (M13: custom
    /// content lives in the HUD's normal categories). A road preset, a prop,
    /// a transport type or a service building from a package that is not one
    /// of the game's own (<c>core.*</c>) sits in the same menu, tab and row
    /// as the game's, with only a small mark that says it is custom and, on
    /// mouse-over, which package it is from. The HUD asks
    /// <see cref="PackageOfTile"/> for a tile's package when its entry does
    /// not name one itself.
    /// </summary>
    public static class ContentOrigin
    {
        /// <summary>Whether content from <paramref name="packageId"/> is custom: from a package, and not one of the game's own. Empty: the game's code.</summary>
        public static bool IsCustom(string packageId) =>
            !string.IsNullOrEmpty(packageId) && !packageId.StartsWith(ModManifest.CorePrefix, StringComparison.Ordinal);

        /// <summary>The package part of an asset's full id ("someone.trees/oak" is "someone.trees"); null for a bare id.</summary>
        public static string PackageOfAsset(string fullId)
        {
            int slash = fullId?.IndexOf('/') ?? -1;
            return slash > 0 ? fullId.Substring(0, slash) : null;
        }

        /// <summary>
        /// The package of the content a HUD entry picks, read from its id:
        /// <c>road.preset.</c>, <c>track.preset.</c> and <c>track.package.</c>
        /// (road and railway presets, asked of <paramref name="presetPackage"/>:
        /// <c>RoadPresets.PackageOf</c> in the game), <c>props.asset.</c> (an
        /// asset's full id) and <c>transport.</c> (a transport type, asked of
        /// <paramref name="typePackage"/>: <see cref="Transport.TransportContent.PackageOf"/>).
        /// Null when the id is none of these, or the content is the game's code.
        /// </summary>
        public static string PackageOfTile(string tileId, Func<string, string> presetPackage, Func<string, string> typePackage)
        {
            if (string.IsNullOrEmpty(tileId)) return null;
            foreach (string prefix in PresetPrefixes)
            {
                if (tileId.StartsWith(prefix, StringComparison.Ordinal)) return presetPackage?.Invoke(tileId.Substring(prefix.Length));
            }

            if (tileId.StartsWith(AssetPrefix, StringComparison.Ordinal)) return PackageOfAsset(tileId.Substring(AssetPrefix.Length));
            if (tileId.StartsWith(TransportPrefix, StringComparison.Ordinal)) return typePackage?.Invoke(tileId.Substring(TransportPrefix.Length));
            return null;
        }

        static readonly string[] PresetPrefixes = { "road.preset.", "track.preset.", "track.package." };
        const string AssetPrefix = "props.asset.";
        const string TransportPrefix = "transport.";
    }
}
