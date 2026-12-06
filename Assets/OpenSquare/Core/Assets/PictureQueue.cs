using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Assets
{
    /// <summary>Where a picture asked of the thumbnail service is.</summary>
    public enum PictureState
    {
        /// <summary>Never asked for, or forgotten.</summary>
        Unknown,
        /// <summary>Waiting its turn, or for its model to load.</summary>
        Queued,
        Ready,
        /// <summary>Cannot be made (no model, no GPU, it never loaded): the placeholder stays.</summary>
        Failed,
    }

    /// <summary>
    /// The thumbnail service's queue of pictures to make (issue #466), with
    /// no Unity in it. The newest request goes first, since it is what the
    /// player has just opened; asking again for a queued picture moves it to
    /// the front. A picture whose model is still loading is put back at the
    /// end (<see cref="Defer"/>) and given up after
    /// <see cref="GiveUpSeconds"/>. The service takes a few each frame.
    /// </summary>
    public sealed class PictureRequests
    {
        /// <summary>How long a picture may wait for its model before it is given up.</summary>
        public const double GiveUpSeconds = 120;

        sealed class Entry
        {
            public PictureState State;
            public double FirstDeferred = double.NaN;
        }

        readonly Dictionary<string, Entry> m_Entries = new Dictionary<string, Entry>(StringComparer.Ordinal);

        // Queued ids, oldest first: the next is the last.
        readonly List<string> m_Order = new List<string>();

        /// <summary>Pictures waiting.</summary>
        public int Count => m_Order.Count;

        public PictureState StateOf(string id) => id != null && m_Entries.TryGetValue(id, out Entry e) ? e.State : PictureState.Unknown;

        /// <summary>
        /// Asks for a picture. True when it was queued now; false when it is
        /// ready or failed already. A picture already waiting moves to the
        /// front.
        /// </summary>
        public bool Request(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (m_Entries.TryGetValue(id, out Entry e))
            {
                if (e.State != PictureState.Queued) return false;
                m_Order.Remove(id);
                m_Order.Add(id);
                return false;
            }

            m_Entries[id] = new Entry { State = PictureState.Queued };
            m_Order.Add(id);
            return true;
        }

        /// <summary>Takes the next picture to make, newest first. It stays queued until <see cref="Done"/>, <see cref="Fail"/> or <see cref="Defer"/>.</summary>
        public bool TryNext(out string id)
        {
            id = null;
            if (m_Order.Count == 0) return false;
            id = m_Order[m_Order.Count - 1];
            m_Order.RemoveAt(m_Order.Count - 1);
            return true;
        }

        /// <summary>The picture is made.</summary>
        public void Done(string id) => Finish(id, PictureState.Ready);

        /// <summary>The picture cannot be made.</summary>
        public void Fail(string id) => Finish(id, PictureState.Failed);

        /// <summary>
        /// Not yet (its model is loading): back to the end of the queue, so
        /// others go first. False, and failed, once it has waited
        /// <see cref="GiveUpSeconds"/> since it was first put back
        /// (<paramref name="now"/> in seconds, any clock).
        /// </summary>
        public bool Defer(string id, double now)
        {
            if (id == null || !m_Entries.TryGetValue(id, out Entry e) || e.State != PictureState.Queued) return false;
            if (double.IsNaN(e.FirstDeferred)) e.FirstDeferred = now;
            if (now - e.FirstDeferred >= GiveUpSeconds)
            {
                Fail(id);
                return false;
            }

            m_Order.Remove(id);
            m_Order.Insert(0, id);
            return true;
        }

        /// <summary>Forgets a picture, so the next request makes it again (a texture thrown away).</summary>
        public void Forget(string id)
        {
            if (id == null) return;
            m_Entries.Remove(id);
            m_Order.Remove(id);
        }

        /// <summary>Forgets everything (the packages changed).</summary>
        public void Clear()
        {
            m_Entries.Clear();
            m_Order.Clear();
        }

        void Finish(string id, PictureState state)
        {
            if (id == null) return;
            m_Order.Remove(id);
            if (!m_Entries.TryGetValue(id, out Entry e)) m_Entries[id] = e = new Entry();
            e.State = state;
        }
    }

    /// <summary>
    /// File names of the thumbnail service's disk cache (issue #466):
    /// <c>&lt;picture id&gt;@&lt;hash&gt;-&lt;size&gt;-v&lt;version&gt;.png</c>.
    /// The hash is of what the picture is made from
    /// (<see cref="AssetPictures.ContentHash"/> for an asset), so a changed
    /// model gets a new file and the old one is stale; <see cref="Version"/>
    /// changes with the camera, light or size rules, so every picture is made
    /// again.
    /// </summary>
    public static class PictureCacheNames
    {
        /// <summary>The look of rendered pictures: bump it when the camera, light or framing changes.</summary>
        public const int Version = 1;

        public const int MinSize = 16, MaxSize = 512, DefaultSize = 128;

        /// <summary>Hex digits of the hash kept in the name.</summary>
        public const int HashDigits = 16;

        public const string Extension = ".png";

        public static int ClampSize(int size) => size <= 0 ? DefaultSize : Math.Max(MinSize, Math.Min(MaxSize, size));

        /// <summary>
        /// The file of a picture: its id made safe for any file system (a
        /// full asset id's '/' becomes '+'; other characters but letters,
        /// digits, '.', '-' and '_' become '_' and a short hash of the id is
        /// added, so two ids never share a name), the hash and the size.
        /// </summary>
        public static string FileName(string id, string contentHash, int size)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("A picture needs an id", nameof(id));
            return $"{Prefix(id)}{Short(contentHash)}-{ClampSize(size)}-v{Version}{Extension}";
        }

        /// <summary>What every file of this picture's starts with, whatever its hash, size and version.</summary>
        public static string Prefix(string id)
        {
            var sb = new StringBuilder(id.Length + 12);
            bool changed = false;
            foreach (char c in id)
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_')
                {
                    sb.Append(c);
                }
                else
                {
                    sb.Append(c == '/' ? '+' : '_');
                    changed |= c != '/';
                }
            }

            if (changed)
            {
                sb.Append('~').Append(ModSigning.Hex(ModSigning.Sha256(Encoding.UTF8.GetBytes(id))).Substring(0, 8));
            }

            return sb.Append('@').ToString();
        }

        /// <summary>
        /// Whether <paramref name="fileName"/> is an old file of this picture:
        /// its prefix, but another hash or version. Other sizes of the current
        /// hash are kept.
        /// </summary>
        public static bool IsStale(string fileName, string id, string contentHash)
        {
            if (string.IsNullOrEmpty(fileName) || string.IsNullOrEmpty(id)) return false;
            string prefix = Prefix(id);
            if (!fileName.StartsWith(prefix, StringComparison.Ordinal) || !fileName.EndsWith(Extension, StringComparison.Ordinal)) return false;
            string rest = fileName.Substring(prefix.Length, fileName.Length - prefix.Length - Extension.Length);
            string[] parts = rest.Split('-');
            if (parts.Length != 3) return true;
            return parts[0] != Short(contentHash) || parts[2] != "v" + Version;
        }

        static string Short(string hash)
        {
            string h = (hash ?? string.Empty).ToLowerInvariant();
            if (h.Length == 0) h = "none";
            foreach (char c in h)
            {
                if ((c < 'a' || c > 'z') && (c < '0' || c > '9'))
                {
                    // Not a hex hash (a source's own version string): hash it.
                    h = ModSigning.Hex(ModSigning.Sha256(Encoding.UTF8.GetBytes(h)));
                    break;
                }
            }

            return h.Length > HashDigits ? h.Substring(0, HashDigits) : h;
        }
    }
}
