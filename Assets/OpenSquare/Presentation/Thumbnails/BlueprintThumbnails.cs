using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Pictures;
using UnityEngine;

namespace OpenSquare.Presentation.Thumbnails
{
    /// <summary>
    /// Pictures of the blueprints on the props menu's tiles (issue #688), asked for as
    /// <c>tool:props.blueprint.&lt;hash&gt;</c> (<see cref="IdOf"/>): the picture saved beside the
    /// blueprint's file, as it is. A blueprint with none keeps the copy glyph. The hash covers
    /// the blueprint's key and its picture, so a blueprint saved again under the same name
    /// shows its new picture.
    /// </summary>
    public sealed class BlueprintThumbnails : IThumbnailSource
    {
        public static readonly BlueprintThumbnails Instance = new BlueprintThumbnails();

        /// <summary>The tool id a blueprint's tile and picture go by.</summary>
        public static string IdOf(BlueprintEntry entry) => Prefix + Hash(entry).ToString("x16");

        const string Prefix = "props.blueprint.";

        /// <summary>The tool id of a real landmark's one tile on the dock (#1665): its key after the prefix, for scripts to name it.</summary>
        public const string LandmarkPrefix = "props.landmark.";

        /// <summary>The tool id of a landmark's one tile.</summary>
        public static string LandmarkIdOf(BlueprintEntry entry) => LandmarkPrefix + entry?.Key;

        public bool Handles(string id) => Find(id) != null;

        public byte[] Shipped(string id) => Find(id)?.Picture;

        public string ContentHash(string id) => null;

        public ThumbnailResult Make(string id, int size, ThumbnailRenderer renderer, out Texture2D picture)
        {
            picture = null;
            return ThumbnailResult.Failed;
        }

        // The entries by tool id, made again when the catalogue changes: hashing every picture on each ask would be slow.
        static readonly System.Collections.Generic.Dictionary<string, BlueprintEntry> s_ById = new System.Collections.Generic.Dictionary<string, BlueprintEntry>();
        static int s_ByIdFor = -1;

        static BlueprintEntry Find(string id)
        {
            if (!PictureIds.TryParse(id, out string kind, out string key) || kind != PictureIds.ToolKind) return null;
            if (key.StartsWith(LandmarkPrefix, System.StringComparison.Ordinal))
            {
                // A landmark's tile goes by its key; one without a picture of its own shows its lead unit's (HudMenuOption.PictureAsset).
                BlueprintEntry landmark = BlueprintCatalog.Current.Find(key.Substring(LandmarkPrefix.Length));
                return landmark?.Picture != null ? landmark : null;
            }

            if (!key.StartsWith(Prefix, System.StringComparison.Ordinal)) return null;
            if (s_ByIdFor != BlueprintCatalog.Generation)
            {
                s_ById.Clear();
                foreach (BlueprintEntry entry in BlueprintCatalog.Current.Entries)
                {
                    if (entry.Picture != null) s_ById[IdOf(entry)] = entry;
                }

                s_ByIdFor = BlueprintCatalog.Generation;
            }

            return s_ById.TryGetValue(key, out BlueprintEntry found) ? found : null;
        }

        /// <summary>FNV-1a over the key and the picture's bytes.</summary>
        static ulong Hash(BlueprintEntry entry)
        {
            ulong h = 14695981039346656037UL;
            foreach (char c in entry?.Key ?? string.Empty) h = (h ^ c) * 1099511628211UL;
            if (entry?.Picture != null)
            {
                foreach (byte b in entry.Picture) h = (h ^ b) * 1099511628211UL;
            }

            return h;
        }
    }
}
