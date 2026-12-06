using System;
using System.IO;
using OpenSquare.Core.Assets;
using UnityEngine;

namespace OpenSquare.Presentation.Thumbnails
{
    /// <summary>
    /// Rendered pictures on disk (issue #466), in
    /// <c>&lt;persistent data&gt;/Cache/Thumbnails</c>, one PNG per picture,
    /// size and content hash (<see cref="PictureCacheNames"/>): a picture is
    /// rendered once, and again only when what it is made from changes. Older
    /// files of a picture are deleted when a new one is written. Deleting the
    /// folder is always safe.
    /// </summary>
    public static class ThumbnailCache
    {
        public static string Folder => Path.Combine(Application.persistentDataPath, "Cache", "Thumbnails");

        /// <summary>The cached picture, or null when there is none (or it does not read).</summary>
        public static Texture2D Load(string id, string contentHash, int size)
        {
            string path = Path.Combine(Folder, PictureCacheNames.FileName(id, contentHash, size));
            if (!File.Exists(path)) return null;
            try
            {
                return Decode(File.ReadAllBytes(path), id);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>Writes a picture as PNG and deletes the picture's older files. A cache that cannot be written only costs a render next time.</summary>
        public static void Save(string id, string contentHash, int size, Texture2D picture)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string name = PictureCacheNames.FileName(id, contentHash, size);
                File.WriteAllBytes(Path.Combine(Folder, name), picture.EncodeToPNG());
                foreach (string old in Directory.GetFiles(Folder, PictureCacheNames.Prefix(id) + "*" + PictureCacheNames.Extension))
                {
                    if (PictureCacheNames.IsStale(Path.GetFileName(old), id, contentHash)) File.Delete(old);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"OpenSquare: the picture of {id} was not cached ({e.Message})");
            }
        }

        /// <summary>A PNG or JPEG as a texture the GPU keeps (not readable from C#), or null when it does not decode.</summary>
        public static Texture2D Decode(byte[] bytes, string id)
        {
            if (bytes == null || bytes.Length == 0) return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Thumbnail " + id, wrapMode = TextureWrapMode.Clamp };
            if (texture.LoadImage(bytes, true)) return texture;
            UnityEngine.Object.Destroy(texture);
            return null;
        }
    }
}
