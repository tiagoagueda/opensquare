using System;
using System.Text;
using OpenSquare.Core.Pictures;
using UnityEngine;

namespace OpenSquare.Presentation.Thumbnails
{
    /// <summary>
    /// Pictures of the map modes (issue #468), asked for as <c>lens:&lt;overlay id&gt;</c>
    /// (<see cref="PictureIds.Lens"/>): a package's own <c>pictures/lens/&lt;id&gt;.png</c>,
    /// else a small map of patches painted with the lens's colour ramp
    /// (<see cref="LensRaster"/>). The ramps are the HUD's (<c>LensTaxonomy</c>
    /// in the UI assembly, which sets <see cref="Ramps"/>); a lens with none
    /// gets the plain grey one, so every lens has a picture.
    /// </summary>
    public sealed class LensThumbnails : IThumbnailSource
    {
        public static readonly LensThumbnails Instance = new LensThumbnails();

        static readonly uint[] s_Plain = { 0x3C4650, 0x6E7C88, 0xA9B4BD };

        /// <summary>The colour ramp of a map mode, low to high, from its id; set by the HUD.</summary>
        public static Func<string, uint[]> Ramps { get; set; }

        public bool Handles(string id) => PictureIds.TryParse(id, out string kind, out _) && kind == PictureIds.LensKind;

        public byte[] Shipped(string id) => ShippedPictures.Read(id);

        public string ContentHash(string id)
        {
            var text = new StringBuilder("lens1;");
            foreach (uint colour in RampOf(id)) text.Append(colour.ToString("X6")).Append(',');
            return text.ToString();
        }

        public ThumbnailResult Make(string id, int size, ThumbnailRenderer renderer, out Texture2D picture)
        {
            picture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Lens picture", wrapMode = TextureWrapMode.Clamp };
            picture.SetPixelData(LensRaster.Pixels(RampOf(id), size), 0);
            return ThumbnailResult.Ready;
        }

        static uint[] RampOf(string id)
        {
            PictureIds.TryParse(id, out _, out string key);
            uint[] ramp = key == null ? null : Ramps?.Invoke(key);
            return ramp != null && ramp.Length > 0 ? ramp : s_Plain;
        }
    }
}
