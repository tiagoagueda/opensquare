using OpenSquare.Core.Pictures;
using UnityEngine;

namespace OpenSquare.Presentation.Thumbnails
{
    /// <summary>
    /// The pictures packages ship for the dock, the managers and the advisors
    /// (issue #468): <c>dock:&lt;category&gt;[/&lt;tab&gt;[/&lt;section&gt;]]</c>,
    /// <c>manager:&lt;panel id&gt;</c> <c>advisor:&lt;area&gt;</c> and <c>glyph:&lt;name&gt;</c>, read
    /// from <c>pictures/&lt;kind&gt;/&lt;key&gt;.png</c> (<see cref="ShippedPictures"/>).
    /// There is no model to render for them, so it handles an id only when a
    /// picture is shipped; without one the request fails at once and the menu
    /// shows its Lucide icon.
    /// </summary>
    public sealed class ShippedThumbnails : IThumbnailSource
    {
        public static readonly ShippedThumbnails Instance = new ShippedThumbnails();

        public bool Handles(string id)
        {
            if (!PictureIds.TryParse(id, out string kind, out _)) return false;
            return (kind == PictureIds.DockKind || kind == PictureIds.ManagerKind || kind == PictureIds.AdvisorKind || kind == PictureIds.GlyphKind) && ShippedPictures.Has(id);
        }

        public byte[] Shipped(string id) => ShippedPictures.Read(id);

        public string ContentHash(string id) => null;

        public ThumbnailResult Make(string id, int size, ThumbnailRenderer renderer, out Texture2D picture)
        {
            picture = null;
            return ThumbnailResult.Failed; // Shipped() gave the picture, or it could not be decoded.
        }
    }
}
