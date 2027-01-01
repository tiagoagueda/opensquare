using System;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Pictures;
using UnityEngine;

namespace OpenSquare.Presentation.Thumbnails
{
    /// <summary>What a menu should do with a picture it asked for.</summary>
    public enum PictureAnswer
    {
        /// <summary>The picture is ready: show it.</summary>
        Ready,
        /// <summary>Being made: show the icon meanwhile; the callback comes when it is ready.</summary>
        Pending,
        /// <summary>None can be made (nothing shipped, nothing to render): keep the icon.</summary>
        UseIcon,
    }

    /// <summary>
    /// The thumbnail service's sources for roads, tracks, zones, categories,
    /// managers, lenses and advisors (issues #467, #468), and the one call a
    /// menu makes to get the picture or fall back to its icon. The order is
    /// always: the picture a package ships, else one the game renders (roads,
    /// tracks, zones and lenses), else the icon's glyph.
    /// </summary>
    public static class PictureSources
    {
        /// <summary>Adds the sources to <see cref="ThumbnailService"/>; done at start-up, harmless to repeat.</summary>
        public static void RegisterAll()
        {
            ThumbnailService.Register(ShippedThumbnails.Instance);
            ThumbnailService.Register(LensThumbnails.Instance);
            ThumbnailService.Register(ToolThumbnails.Instance);
            ThumbnailService.Register(BlueprintThumbnails.Instance);   // #688
            ThumbnailService.Register(AirportThumbnails.Instance);     // #1703
        }

        /// <summary>
        /// Asks for the picture with <paramref name="id"/> (see <see cref="PictureIds"/>).
        /// Returns what to do with it; <paramref name="picture"/> is the real one only when
        /// the answer is <see cref="PictureAnswer.Ready"/>. <paramref name="ready"/> is called later, once,
        /// when a pending picture is made; it is never called for <see cref="PictureAnswer.UseIcon"/>.
        /// </summary>
        public static PictureAnswer Ask(string id, Action<Texture2D> ready, out Texture2D picture, int size = ThumbnailService.DefaultSize)
        {
            picture = null;
            if (!PictureIds.TryParse(id, out _, out _) || !ThumbnailRenderer.Available) return PictureAnswer.UseIcon;
            ThumbnailService.Request(id, ready, size);
            if (ThumbnailService.TryGet(id, out picture, size)) return PictureAnswer.Ready;
            return ThumbnailService.StateOf(id, size) == PictureState.Failed ? PictureAnswer.UseIcon : PictureAnswer.Pending;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterAtStart() => RegisterAll();
    }
}
