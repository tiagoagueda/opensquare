using System;
using System.Threading.Tasks;
using GLTFast.Loading;
using OpenSquare.Core.Assets;
using UnityEngine;

namespace OpenSquare.Presentation.Assets
{
    /// <summary>
    /// glTFast's download provider for a model that is not trusted (#1074). The default one
    /// fetches whatever URI a model names, https hosts and local files alike. This one serves
    /// only files under a root (<see cref="GltfUriPolicy"/>), read by the caller's own function
    /// (the package's files, or the asset's folder), and fails every other request.
    /// A model it serves, and each image, is refused when it asks for more pixels or
    /// accessor data than <see cref="GltfLimits"/> allows, before glTFast decodes it (#1091).
    /// </summary>
    public sealed class ConfinedDownloadProvider : IDownloadProvider
    {
        readonly Uri m_Root;
        readonly Func<string, byte[]> m_Read;

        /// <param name="root">The folder URI every request must be under, such as osmod://pkg/.</param>
        /// <param name="read">Reads the file at a path from the root; may throw for one it does not have.</param>
        public ConfinedDownloadProvider(Uri root, Func<string, byte[]> read)
        {
            m_Root = root;
            m_Read = read;
        }

        public Task<IDownload> Request(Uri url) => Task.FromResult<IDownload>(Fetch(url));

        public Task<ITextureDownload> RequestTexture(Uri url, bool nonReadable) =>
            Task.FromResult<ITextureDownload>(Fetch(url, nonReadable));

        Served Fetch(Uri url, bool nonReadable = false)
        {
            if (!GltfUriPolicy.TryInside(url, m_Root, out string relative))
            {
                return new Served(null, "the model asks for a file outside its own folder, which is not allowed", nonReadable);
            }

            byte[] data;
            try
            {
                data = m_Read(relative);
            }
            catch (Exception e)
            {
                return new Served(null, e.Message, nonReadable);
            }

            bool model = data != null && ((data.Length >= 4 && data[0] == 'g' && data[1] == 'l' && data[2] == 'T' && data[3] == 'F')
                                          || relative.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase));
            string tooLarge = model ? CheckModel(data, url, m_Root, m_Read) : GltfLimits.CheckImage(data);
            return tooLarge != null ? new Served(null, tooLarge, nonReadable) : new Served(data, null, nonReadable);
        }

        /// <summary>
        /// <see cref="GltfLimits.Check"/> for the model at <paramref name="modelUri"/>, reading
        /// the files it names only from under <paramref name="root"/>: null when it is within
        /// the limits, else why not.
        /// </summary>
        public static string CheckModel(byte[] model, Uri modelUri, Uri root, Func<string, byte[]> read) =>
            GltfLimits.Check(model, uri => GltfUriPolicy.TryInside(new Uri(modelUri, uri), root, out string relative) ? read(relative) : null);

        sealed class Served : ITextureDownload
        {
            readonly bool m_NonReadable;
            Texture2D m_Texture;

            public Served(byte[] data, string error, bool nonReadable)
            {
                Data = data;
                Error = error;
                m_NonReadable = nonReadable;
            }

            public bool Success => Data != null;
            public string Error { get; }
            public byte[] Data { get; }
            public string Text => Data == null ? null : System.Text.Encoding.UTF8.GetString(Data);
            public bool? IsBinary => null;

            public Texture2D Texture
            {
                get
                {
                    if (m_Texture == null && Data != null)
                    {
                        m_Texture = new Texture2D(2, 2);
                        if (!m_Texture.LoadImage(Data, m_NonReadable))
                        {
                            UnityEngine.Object.Destroy(m_Texture);
                            m_Texture = null;
                        }
                    }

                    return m_Texture;
                }
            }

            public void Dispose()
            {
            }
        }
    }
}
