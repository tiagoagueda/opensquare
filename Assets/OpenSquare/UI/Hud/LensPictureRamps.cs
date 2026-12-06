using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>Gives the lens pictures (#468) the colour ramps of <see cref="LensTaxonomy"/>, so a lens's picture looks like its own map mode.</summary>
    static class LensPictureRamps
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Hook() => Presentation.Thumbnails.LensThumbnails.Ramps = LensTaxonomy.SwatchOf;
    }
}
