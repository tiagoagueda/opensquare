using System;
using OpenSquare.Core.Air;
using OpenSquare.Core.Pictures;
using UnityEngine;

namespace OpenSquare.Presentation.Thumbnails
{
    /// <summary>
    /// Pictures of the ready-made airports, heliports and seaplane bases (issue #1703),
    /// asked for as <c>tool:&lt;tool id&gt;</c> (<see cref="PictureIds.Tool"/>): the preset
    /// laid out and seen from above (<see cref="AirportPresetPicture"/>), so a preset
    /// from any package has its own. A package's own <c>pictures/tool/&lt;id&gt;.png</c>
    /// comes first.
    /// </summary>
    public sealed class AirportThumbnails : IThumbnailSource
    {
        public static readonly AirportThumbnails Instance = new AirportThumbnails();

        static readonly string[] s_Prefixes = { "transport.airport.preset.", "transport.heli.port.", "transport.sea.preset." };

        public bool Handles(string id) => PresetOf(id) != null;

        public byte[] Shipped(string id) => ShippedPictures.Read(id);

        // Painted anew each run: it takes a few milliseconds, and a hash would have to cover the whole layout code.
        public string ContentHash(string id) => null;

        public ThumbnailResult Make(string id, int size, ThumbnailRenderer renderer, out Texture2D picture)
        {
            picture = null;
            AirportPreset preset = PresetOf(id);
            if (preset == null) return ThumbnailResult.Failed;
            byte[] pixels = AirportPresetPicture.Pixels(preset, size);
            picture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Airport picture", wrapMode = TextureWrapMode.Clamp };
            picture.SetPixelData(pixels, 0);
            return ThumbnailResult.Ready;
        }

        static AirportPreset PresetOf(string id)
        {
            if (!PictureIds.TryParse(id, out string kind, out string key) || kind != PictureIds.ToolKind) return null;
            foreach (string prefix in s_Prefixes)
            {
                if (key.StartsWith(prefix, StringComparison.Ordinal)) return AirportPresets.Find(key.Substring(prefix.Length));
            }

            return null;
        }
    }
}
