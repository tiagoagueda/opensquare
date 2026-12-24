using System;
using System.Collections.Generic;
using System.Diagnostics;
using OpenSquare.Core.Assets;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace OpenSquare.Presentation.Thumbnails
{
    /// <summary>What a <see cref="IThumbnailSource"/> made of a picture this time.</summary>
    public enum ThumbnailResult
    {
        Ready,
        /// <summary>Something it needs is still loading (a model): asked again later.</summary>
        NotYet,
        /// <summary>It cannot be made: the placeholder stays.</summary>
        Failed,
    }

    /// <summary>
    /// Makes the pictures of one kind of thing for <see cref="ThumbnailService"/>:
    /// assets (<see cref="AssetThumbnails"/>, built in), and later road and
    /// track slices, zones and category pictures (#467, #468). The service
    /// asks the sources in the order they were added, newest first, and the
    /// first that <see cref="Handles"/> an id makes it.
    /// </summary>
    public interface IThumbnailSource
    {
        /// <summary>Whether this source makes the picture with this id.</summary>
        bool Handles(string id);

        /// <summary>A picture it ships (PNG or JPEG bytes), used as it is; null to make one.</summary>
        byte[] Shipped(string id);

        /// <summary>
        /// A hash of everything the picture is made from, for the disk cache
        /// (a changed hash makes it again); null to make it every time the
        /// game runs.
        /// </summary>
        string ContentHash(string id);

        /// <summary>Makes the picture, most often with <paramref name="renderer"/>.</summary>
        ThumbnailResult Make(string id, int size, ThumbnailRenderer renderer, out Texture2D picture);
    }

    /// <summary>
    /// The thumbnail service (issue #466): a small picture of anything the
    /// HUD shows (an asset, and through other <see cref="IThumbnailSource"/>s
    /// a road, a zone or a category), for the dock tiles, the selected card
    /// and lists. Ask with <see cref="Request"/>: it gives the picture now
    /// when it is made, otherwise <see cref="Placeholder"/>, and calls back
    /// once the real one is ready. Pictures are made a few a frame
    /// (<see cref="PerFrame"/>, <see cref="BudgetMilliseconds"/>), newest
    /// request first, so opening a menu never stalls the game: an asset's own
    /// <c>picture</c> is read, or one rendered earlier is loaded from the disk
    /// cache (<see cref="ThumbnailCache"/>), or its model is rendered
    /// (<see cref="ThumbnailRenderer"/>) and the result cached. Without a GPU
    /// (a dedicated server) nothing is made and the placeholder stays.
    /// <code>
    /// Texture2D now = ThumbnailService.Request(asset.FullId, picture => card.Picture(picture));
    /// card.Picture(now);
    /// </code>
    /// For UI Toolkit, <c>new StyleBackground(texture)</c> or
    /// <c>Background.FromTexture2D(texture)</c>.
    /// </summary>
    public static class ThumbnailService
    {
        /// <summary>The size asked for when none is given, pixels a side: a dock tile at twice the interface size.</summary>
        public const int DefaultSize = PictureCacheNames.DefaultSize;

        /// <summary>Pictures made at most per frame, and the time they may take.</summary>
        public const int PerFrame = 2;
        public const double BudgetMilliseconds = 4;

        static readonly PictureRequests s_Requests = new PictureRequests();
        static readonly Dictionary<string, Texture2D> s_Pictures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        static readonly Dictionary<string, List<Action<Texture2D>>> s_Waiting = new Dictionary<string, List<Action<Texture2D>>>(StringComparer.Ordinal);
        static readonly List<IThumbnailSource> s_Sources = new List<IThumbnailSource>();
        static ThumbnailRenderer s_Renderer;
        static Texture2D s_Placeholder;
        static int s_Generation = int.MinValue;

        /// <summary>Changes whenever a picture is made, for views that poll rather than take a callback.</summary>
        public static int Version { get; private set; }

        /// <summary>Pictures waiting to be made.</summary>
        public static int Waiting => s_Requests.Count;

        /// <summary>
        /// What shows until a picture is made, or when it cannot be: a faint
        /// rounded square, the same for everything, so a menu keeps its shape.
        /// </summary>
        public static Texture2D Placeholder
        {
            get
            {
                if (s_Placeholder == null) s_Placeholder = MakePlaceholder();
                return s_Placeholder;
            }
        }

        /// <summary>
        /// Adds a source of pictures (roads, zones, categories...). Sources
        /// added later are asked first, so a package can replace a built-in
        /// one for the ids it handles.
        /// </summary>
        public static void Register(IThumbnailSource source)
        {
            if (source == null || s_Sources.Contains(source)) return;
            s_Sources.Insert(0, source);
        }

        /// <summary>
        /// The picture of <paramref name="id"/> (an asset's full id such as
        /// <c>core.europe-starter/tree-plane</c>, or an id another source
        /// handles) at <paramref name="size"/> pixels a side: the real one
        /// when it is made, else <see cref="Placeholder"/>. When it is not
        /// made yet, it is queued and <paramref name="ready"/> is called with
        /// it once it is (on the main thread, in a later frame); never called
        /// when the picture cannot be made. The texture belongs to the service:
        /// do not destroy it.
        /// </summary>
        public static Texture2D Request(string id, Action<Texture2D> ready = null, int size = DefaultSize)
        {
            CheckGeneration();
            if (string.IsNullOrEmpty(id)) return Placeholder;
            string key = Key(id, size);
            if (s_Pictures.TryGetValue(key, out Texture2D picture) && picture != null) return picture;
            if (!ThumbnailRenderer.Available || s_Requests.StateOf(key) == PictureState.Failed) return Placeholder;
            if (s_Pictures.ContainsKey(key))
            {
                // Destroyed from outside: make it again.
                s_Pictures.Remove(key);
                s_Requests.Forget(key);
            }

            if (ready != null)
            {
                if (!s_Waiting.TryGetValue(key, out List<Action<Texture2D>> list)) s_Waiting[key] = list = new List<Action<Texture2D>>();
                list.Add(ready);
            }

            s_Requests.Request(key);
            ThumbnailDriver.EnsureExists();
            return Placeholder;
        }

        /// <summary>The picture when it is made; false (and nothing queued) otherwise.</summary>
        public static bool TryGet(string id, out Texture2D picture, int size = DefaultSize)
        {
            CheckGeneration();
            picture = null;
            return !string.IsNullOrEmpty(id) && s_Pictures.TryGetValue(Key(id, size), out picture) && picture != null;
        }

        /// <summary>Where the picture is: not asked for, queued, ready or failed.</summary>
        public static PictureState StateOf(string id, int size = DefaultSize) =>
            string.IsNullOrEmpty(id) ? PictureState.Unknown : s_Requests.StateOf(Key(id, size));

        /// <summary>Drops a callback given to <see cref="Request"/> (a view that closed before its picture came).</summary>
        public static void Cancel(string id, Action<Texture2D> ready, int size = DefaultSize)
        {
            if (string.IsNullOrEmpty(id) || ready == null) return;
            if (s_Waiting.TryGetValue(Key(id, size), out List<Action<Texture2D>> list)) list.Remove(ready);
        }

        /// <summary>Makes the next few pictures; called once a frame by the service's own object.</summary>
        internal static void Tick()
        {
            CheckGeneration();
            if (s_Requests.Count == 0 || !ThumbnailRenderer.Available) return;

            var clock = Stopwatch.StartNew();
            int made = 0;
            // Each queued picture is tried at most once a frame, so a queue of models still loading does not spin.
            int tries = s_Requests.Count;
            while (tries-- > 0 && made < PerFrame && clock.Elapsed.TotalMilliseconds < BudgetMilliseconds && s_Requests.TryNext(out string key))
            {
                SplitKey(key, out string id, out int size);
                switch (MakeOne(id, size, out Texture2D picture, out bool rendered))
                {
                    case ThumbnailResult.Ready:
                        s_Requests.Done(key);
                        Deliver(key, picture);
                        if (rendered) made++;
                        break;
                    case ThumbnailResult.NotYet:
                        s_Requests.Defer(key, Time.realtimeSinceStartupAsDouble);
                        break;
                    default:
                        s_Requests.Fail(key);
                        s_Waiting.Remove(key);
                        break;
                }
            }
        }

        static ThumbnailResult MakeOne(string id, int size, out Texture2D picture, out bool rendered)
        {
            picture = null;
            rendered = false;
            IThumbnailSource source = SourceFor(id);
            if (source == null) return ThumbnailResult.Failed;

            try
            {
                // A picture it ships, as it is.
                byte[] shipped = source.Shipped(id);
                if (shipped != null)
                {
                    picture = ThumbnailCache.Decode(shipped, id);
                    if (picture != null) return ThumbnailResult.Ready;
                }

                // One rendered before, from the disk.
                string hash = source.ContentHash(id);
                if (hash != null)
                {
                    picture = ThumbnailCache.Load(id, hash, size);
                    if (picture != null) return ThumbnailResult.Ready;
                }

                s_Renderer ??= new ThumbnailRenderer();
                ThumbnailResult result = source.Make(id, size, s_Renderer, out picture);
                if (result != ThumbnailResult.Ready) return result;
                if (picture == null) return ThumbnailResult.Failed;
                rendered = true;
                if (hash != null) ThumbnailCache.Save(id, hash, size, picture);
                // Kept on the GPU only, once written.
                picture.Apply(false, true);
                return ThumbnailResult.Ready;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"OpenSquare: no picture for {id} ({e.Message})");
                if (picture != null) UnityEngine.Object.Destroy(picture);
                picture = null;
                return ThumbnailResult.Failed;
            }
        }

        static IThumbnailSource SourceFor(string id)
        {
            if (!s_Sources.Contains(AssetThumbnails.Instance)) s_Sources.Add(AssetThumbnails.Instance);
            foreach (IThumbnailSource source in s_Sources)
            {
                if (source.Handles(id)) return source;
            }

            return null;
        }

        static void Deliver(string key, Texture2D picture)
        {
            if (s_Pictures.TryGetValue(key, out Texture2D old) && old != null && old != picture) UnityEngine.Object.Destroy(old);
            s_Pictures[key] = picture;
            Version++;
            if (!s_Waiting.TryGetValue(key, out List<Action<Texture2D>> list)) return;
            s_Waiting.Remove(key);
            foreach (Action<Texture2D> ready in list)
            {
                try
                {
                    ready(picture);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }

        /// <summary>When the packages change, every picture is made again (the ones still wanted are asked for again).</summary>
        static void CheckGeneration()
        {
            if (s_Generation == AssetCatalog.Generation) return;
            bool first = s_Generation == int.MinValue;
            s_Generation = AssetCatalog.Generation;
            if (first) return;

            foreach (Texture2D picture in s_Pictures.Values)
            {
                if (picture != null) UnityEngine.Object.Destroy(picture);
            }

            s_Pictures.Clear();
            s_Requests.Clear();
            AssetThumbnails.Instance.Clear();
            foreach (string key in s_Waiting.Keys) s_Requests.Request(key);
        }

        // An asset drawn in its region's look (#962) is shown, and cached, by the look's own picture.
        static string Key(string id, int size) => RegionLooks.Of(id) + "#" + PictureCacheNames.ClampSize(size);

        static void SplitKey(string key, out string id, out int size)
        {
            int hash = key.LastIndexOf('#');
            id = key.Substring(0, hash);
            size = int.Parse(key.Substring(hash + 1), System.Globalization.CultureInfo.InvariantCulture);
        }

        static Texture2D MakePlaceholder()
        {
            const int n = 32;
            var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Thumbnail placeholder", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[n * n];
            const float radius = 6f, inset = 3f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    // A rounded square, a quarter grey: it reads on light and dark themes alike.
                    float dx = Mathf.Max(Mathf.Abs(x + 0.5f - n / 2f) - (n / 2f - inset - radius), 0f);
                    float dy = Mathf.Max(Mathf.Abs(y + 0.5f - n / 2f) - (n / 2f - inset - radius), 0f);
                    float edge = Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                    pixels[y * n + x] = new Color32(128, 128, 128, (byte)(64 * edge));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Requests.Clear();
            s_Pictures.Clear();
            s_Waiting.Clear();
            s_Sources.Clear();
            s_Renderer = null;
            s_Placeholder = null;
            s_Generation = int.MinValue;
            Version = 0;
        }
    }

    /// <summary>The object whose Update makes the pictures.</summary>
    public sealed class ThumbnailDriver : MonoBehaviour
    {
        static ThumbnailDriver s_Instance;

        internal static void EnsureExists()
        {
            if (s_Instance != null) return;
            var go = new GameObject("Thumbnails");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<ThumbnailDriver>();
        }

        void Update() => ThumbnailService.Tick();

        void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
        }
    }
}
