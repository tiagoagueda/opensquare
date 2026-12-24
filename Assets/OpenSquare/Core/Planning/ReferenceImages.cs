using System;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Core.Planning
{
    /// <summary>
    /// The reference pictures of the city being played (issue #700). Each computer keeps its
    /// own: they are a drawing aid, changed directly (no command) and left out of the
    /// multiplayer hash (<c>DesyncHashPlan.LocalOnly</c>). They travel inside the save, so a
    /// joiner starts with the host's. A newly opened map starts with none.
    /// </summary>
    public static class ReferenceImages
    {
        static ReferenceImageSet s_Set = new ReferenceImageSet();
        static TerrainMap s_Map;

        /// <summary>Counts up with every change, for the views.</summary>
        public static int Revision { get; private set; }

        public static ReferenceImageSet Current
        {
            get
            {
                if (!ReferenceEquals(s_Map, MapSession.Current)) Replace(null);
                return s_Set;
            }
        }

        /// <summary>Takes <paramref name="set"/> as the city's (a load), or starts with none.</summary>
        public static void Replace(ReferenceImageSet set)
        {
            s_Set = set ?? new ReferenceImageSet();
            s_Map = MapSession.Current;
            Changed();
        }

        /// <summary>Call after changing a picture of <see cref="Current"/>.</summary>
        public static void Changed() => Revision++;
    }

    /// <summary>
    /// Saves the reference pictures (issue #700), their bytes and all
    /// (<see cref="ReferenceImageSet.Write"/>). A save without it has none. Version 1.
    /// </summary>
    [SaveSection]
    public sealed class ReferenceImageSaveSection : SaveSection
    {
        public override string Id => "planning.reference";
        public override int Version => 1;
        public override int Order => 961; // after the map

        public override void Write(SaveWriter w) => ReferenceImages.Current.Write(w.Out);

        public override void Read(SaveReader r) => ReferenceImages.Replace(ReferenceImageSet.Read(r.In, r.Warnings));

        public override void ReadMissing(SaveReader reader) => ReferenceImages.Replace(null);
    }
}
