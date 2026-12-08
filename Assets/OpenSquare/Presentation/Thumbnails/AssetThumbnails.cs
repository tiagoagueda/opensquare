using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Presentation.Assets;
using UnityEngine;

namespace OpenSquare.Presentation.Thumbnails
{
    /// <summary>
    /// Pictures of package assets (issue #466), by full id: the asset's own
    /// <c>picture</c> when it ships a usable one (<see cref="AssetPictures"/>),
    /// otherwise its model rendered by day, at rest (wheels and doors as
    /// modelled, no window glow, no snow), cached under the hash of the
    /// asset's folder so a changed model is rendered again.
    /// </summary>
    public sealed class AssetThumbnails : IThumbnailSource
    {
        public static readonly AssetThumbnails Instance = new AssetThumbnails();

        // Each package's file list, listed once for all its assets' hashes.
        readonly Dictionary<ModPackage, IReadOnlyList<string>> m_Files = new Dictionary<ModPackage, IReadOnlyList<string>>();
        readonly Dictionary<string, string> m_Hashes = new Dictionary<string, string>(System.StringComparer.Ordinal);
        readonly List<ThumbnailPart> m_Parts = new List<ThumbnailPart>();

        public bool Handles(string id) => AssetCatalog.Current.Find(id) != null;

        public byte[] Shipped(string id)
        {
            CatalogAsset asset = AssetCatalog.Current.Find(id);
            return asset == null ? null : AssetPictures.Read(asset.Package, asset.Definition);
        }

        public string ContentHash(string id)
        {
            if (m_Hashes.TryGetValue(id, out string hash)) return hash;
            CatalogAsset asset = AssetCatalog.Current.Find(id);
            if (asset?.Package == null) return null;
            if (!m_Files.TryGetValue(asset.Package, out IReadOnlyList<string> files))
            {
                m_Files[asset.Package] = files = asset.Package.ListFiles();
            }

            hash = AssetPictures.ContentHash(asset.Package, asset.Definition.Id, files);
            m_Hashes[id] = hash;
            return hash;
        }

        public ThumbnailResult Make(string id, int size, ThumbnailRenderer renderer, out Texture2D picture)
        {
            picture = null;
            CatalogAsset asset = AssetCatalog.Current.Find(id);
            if (asset == null) return ThumbnailResult.Failed;
            if (!AssetModels.TryGet(asset.Key, out AssetModel model))
            {
                foreach (var (fullId, _) in AssetModels.Failures())
                {
                    if (fullId == asset.FullId) return ThumbnailResult.Failed;
                }

                return ThumbnailResult.NotYet;
            }

            m_Parts.Clear();
            foreach (AssetModel.Part part in model.Parts)
            {
                // By day and in summer: no window glow, no snow on the roof. Every part as modelled, so doors are shut
                // and pantographs raised, as they are modelled (#919): electric stock shows its pantographs up.
                if (AssetModels.IsNightOnly(part.Material) || SeasonalModels.IsSnow(part.Material)) continue;
                m_Parts.Add(new ThumbnailPart(part.Mesh, part.SubMesh, part.Material, part.Local));
            }

            picture = renderer.Render(m_Parts, size);
            m_Parts.Clear();
            return picture != null ? ThumbnailResult.Ready : ThumbnailResult.Failed;
        }

        /// <summary>Forgets file lists and hashes (the packages changed).</summary>
        public void Clear()
        {
            m_Files.Clear();
            m_Hashes.Clear();
        }
    }
}
