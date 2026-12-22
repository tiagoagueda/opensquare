using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// What a package's model may ask the game to decode (#1091), checked
    /// before glTFast reads it. A model's file size is capped, but a small
    /// file could still name a huge texture (a PNG or JPEG header says how
    /// many pixels to allocate, whatever the file holds) or accessors of
    /// millions of elements with no data behind them (glTF fills an accessor
    /// without a buffer view with zeros). So: each embedded image's pixel
    /// size is read from its header and capped, as are all of a model's
    /// pixels; every buffer must hold the bytes it claims, every buffer view
    /// and accessor must lie inside what holds it, and all accessors
    /// together may hold only a few times the model's own bytes.
    /// Unity-free; never throws for any bytes.
    /// </summary>
    public static class GltfLimits
    {
        /// <summary>Most pixels on one side of an image.</summary>
        public const int MaxImageSide = 8192;

        /// <summary>Most pixels of all of a model's images together (one 8192 x 8192 image, 256 MB once decoded).</summary>
        public const long MaxModelPixels = (long)MaxImageSide * MaxImageSide;

        /// <summary>Most elements one accessor may hold.</summary>
        public const long MaxAccessorCount = 1L << 25;

        /// <summary>How many times the model's own bytes all its accessors may hold together (views shared by several accessors, morph targets).</summary>
        public const long AccessorBytesPerModelByte = 4;

        /// <summary>Accessor bytes always allowed, however small the model (zero-filled accessors of small models).</summary>
        public const long AccessorBytesAllowance = 16L * 1024 * 1024;

        /// <summary>Most bytes of a model's buffers together.</summary>
        public const long MaxBufferBytes = GltfInfo.MaxFileBytes;

        /// <summary>
        /// Null when the model at <paramref name="model"/> stays within the limits, else why not.
        /// <paramref name="readUri"/> reads a file the model names by URI (its own buffers and
        /// images, already confined to its package), or returns null when it cannot; it may be
        /// null itself, and those files are then left to the loader.
        /// </summary>
        public static string Check(byte[] model, Func<string, byte[]> readUri = null)
        {
            if (model == null) return null;
            try
            {
                return CheckOrThrow(model, readUri);
            }
            catch (Exception e) when (e is FormatException || e is ArgumentException || e is InvalidCastException || e is OverflowException
                                      || e is IndexOutOfRangeException || e is NullReferenceException)
            {
                // Not glTF the checker can read: the loader refuses it in its own words.
                return null;
            }
        }

        static string CheckOrThrow(byte[] model, Func<string, byte[]> readUri)
        {
            string json;
            int binStart = -1;
            long binLength = 0;
            if (model.Length >= 20 && model[0] == 'g' && model[1] == 'l' && model[2] == 'T' && model[3] == 'F')
            {
                uint jsonLength = BitConverter.ToUInt32(model, 12);
                if (BitConverter.ToUInt32(model, 16) != 0x4E4F534A || jsonLength > (uint)(model.Length - 20) || jsonLength > GltfInfo.MaxJsonBytes) return null;
                json = Encoding.UTF8.GetString(model, 20, (int)jsonLength);
                long next = 20L + ((jsonLength + 3) & ~3u);
                if (next + 8 <= model.Length && BitConverter.ToUInt32(model, (int)next + 4) == 0x004E4942)
                {
                    binLength = BitConverter.ToUInt32(model, (int)next);
                    binStart = (int)next + 8;
                    if (binStart + binLength > model.Length) return Translations.T("The model's binary part is shorter than it says.");
                }
            }
            else
            {
                if (model.Length > GltfInfo.MaxJsonBytes) return null;
                int start = model.Length >= 3 && model[0] == 0xEF && model[1] == 0xBB && model[2] == 0xBF ? 3 : 0;
                json = Encoding.UTF8.GetString(model, start, model.Length - start);
            }

            object root;
            try
            {
                root = JsonLite.Parse(json);
            }
            catch (JsonLite.ParseException)
            {
                return null;
            }

            // Buffers: each must hold what it claims.
            List<object> buffers = JsonLite.Arr(root, "buffers") ?? new List<object>();
            var bufferBytes = new byte[buffers.Count][];
            var bufferStart = new long[buffers.Count];
            var bufferLength = new long[buffers.Count];
            long modelBytes = model.Length;
            for (int i = 0; i < buffers.Count; i++)
            {
                long? declared = Whole(buffers[i], "byteLength");
                if (declared == null) return Translations.T("A buffer of the model has no valid size.");
                bufferLength[i] = declared.Value;
                string uri = JsonLite.Str(buffers[i], "uri");
                long available;
                if (uri == null)
                {
                    if (i != 0 || binStart < 0) return Translations.T("A buffer of the model has no data.");
                    available = binLength;
                    bufferBytes[i] = model;
                    bufferStart[i] = binStart;
                }
                else if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    byte[] data = DataUri(uri);
                    if (data == null) return null;
                    available = data.LongLength;
                    bufferBytes[i] = data;
                }
                else
                {
                    byte[] data = Read(readUri, uri);
                    if (data == null)
                    {
                        // Not ours to read here: the loader fails on it, or reads the size it says.
                        available = declared.Value;
                        modelBytes += declared.Value;
                    }
                    else
                    {
                        available = data.LongLength;
                        bufferBytes[i] = data;
                        modelBytes += data.LongLength;
                    }
                }

                if (declared.Value > available) return Translations.T("A buffer of the model is shorter than it says.");
            }

            long allBuffers = 0;
            foreach (long length in bufferLength) allBuffers += length;
            // TRANSLATORS: why a package's model is not shown; {0} is a size in megabytes (256).
            if (allBuffers > MaxBufferBytes) return Translations.T("The model's buffers hold more than {0} MB.", MaxBufferBytes / (1024 * 1024));

            // Buffer views: inside their buffer.
            List<object> views = JsonLite.Arr(root, "bufferViews") ?? new List<object>();
            var viewLength = new long[views.Count];
            for (int i = 0; i < views.Count; i++)
            {
                int buffer = JsonLite.Int(views[i], "buffer");
                long? offset = Whole(views[i], "byteOffset", 0);
                long? length = Whole(views[i], "byteLength");
                if (buffer < 0 || buffer >= buffers.Count || offset == null || length == null || offset.Value + length.Value > bufferLength[buffer])
                {
                    return Translations.T("A part of the model points outside its data.");
                }

                viewLength[i] = length.Value;
            }

            // Accessors: inside their view, and all together a few times the model's bytes.
            List<object> accessors = JsonLite.Arr(root, "accessors") ?? new List<object>();
            long allowed = AccessorBytesAllowance + AccessorBytesPerModelByte * modelBytes;
            long total = 0;
            foreach (object accessor in accessors)
            {
                long? count = Whole(accessor, "count");
                int elementSize = ElementSize(JsonLite.Int(accessor, "componentType"), JsonLite.Str(accessor, "type"));
                if (count == null || count.Value < 1 || elementSize <= 0) return Translations.T("A part of the model has no valid size.");
                // TRANSLATORS: why a package's model is not shown; {0} is a number of elements (vertices, indices), about 33 million.
                if (count.Value > MaxAccessorCount) return Translations.T("A part of the model has more than {0} elements.", MaxAccessorCount);
                total += count.Value * elementSize;
                if (total > allowed)
                {
                    // TRANSLATORS: why a package's model is not shown: its geometry asks for far more memory than its files hold; {0} is their size in megabytes.
                    return Translations.T("The model's parts hold far more data than its {0} MB of files.", Math.Max(1, modelBytes / (1024 * 1024)));
                }

                int view = JsonLite.Int(accessor, "bufferView");
                if (view >= 0 && !Fits(views, viewLength, view, Whole(accessor, "byteOffset", 0), count.Value, elementSize))
                {
                    return Translations.T("A part of the model points outside its data.");
                }

                Dictionary<string, object> sparse = JsonLite.Obj(accessor, "sparse");
                if (sparse != null)
                {
                    long? sparseCount = Whole(sparse, "count");
                    if (sparseCount == null || sparseCount.Value < 1 || sparseCount.Value > count.Value) return Translations.T("A part of the model has no valid size.");
                    Dictionary<string, object> indices = JsonLite.Obj(sparse, "indices");
                    Dictionary<string, object> values = JsonLite.Obj(sparse, "values");
                    int indexSize = ElementSize(JsonLite.Int(indices, "componentType"), "SCALAR");
                    if (indexSize <= 0
                        || !Fits(views, viewLength, JsonLite.Int(indices, "bufferView"), Whole(indices, "byteOffset", 0), sparseCount.Value, indexSize, packed: true)
                        || !Fits(views, viewLength, JsonLite.Int(values, "bufferView"), Whole(values, "byteOffset", 0), sparseCount.Value, elementSize, packed: true))
                    {
                        return Translations.T("A part of the model points outside its data.");
                    }
                }
            }

            // Images: the pixel size their headers give, before anything is decoded.
            long pixels = 0;
            foreach (object image in JsonLite.Arr(root, "images") ?? new List<object>())
            {
                byte[] head = null;
                int at = 0;
                int view = JsonLite.Int(image, "bufferView");
                string uri = JsonLite.Str(image, "uri");
                if (view >= 0)
                {
                    if (view >= views.Count) return Translations.T("A part of the model points outside its data.");
                    int buffer = JsonLite.Int(views[view], "buffer");
                    head = bufferBytes[buffer];
                    at = (int)Math.Min(int.MaxValue, bufferStart[buffer] + (Whole(views[view], "byteOffset", 0) ?? 0));
                }
                else if (uri != null && uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    head = DataUri(uri);
                }
                else if (uri != null)
                {
                    head = Read(readUri, uri);
                }

                if (head == null) continue;
                string tooLarge = CheckImage(head, at, ref pixels);
                if (tooLarge != null) return tooLarge;
            }

            return null;
        }

        /// <summary>
        /// Null when the PNG or JPEG starting at <paramref name="offset"/> is within the
        /// limits (and its pixels, added to <paramref name="pixels"/>, keep the model's total
        /// within them), else why not. Other formats are left to the loader, which reads only PNG and JPEG.
        /// </summary>
        public static string CheckImage(byte[] data, int offset, ref long pixels)
        {
            if (!TryImageSize(data, offset, out int width, out int height)) return null;
            if (width > MaxImageSide || height > MaxImageSide)
            {
                // TRANSLATORS: why a package's model is not shown; {0} and {1} are the width and height of one of its images in pixels, {2} the most allowed on a side (8192).
                return Translations.T("An image of the model is {0} x {1} pixels; at most {2} on a side are allowed.", width, height, MaxImageSide);
            }

            pixels += (long)width * height;
            return pixels > MaxModelPixels
                // TRANSLATORS: why a package's model is not shown; {0} is a number of millions of pixels (67).
                ? Translations.T("The model's images hold more than {0} million pixels.", MaxModelPixels / 1_000_000)
                : null;
        }

        /// <summary>Null when one image file is within the limits, else why not.</summary>
        public static string CheckImage(byte[] data)
        {
            long pixels = 0;
            return data == null ? null : CheckImage(data, 0, ref pixels);
        }

        /// <summary>The pixel size a PNG's or a JPEG's header gives; false for anything else, or a header cut short.</summary>
        public static bool TryImageSize(byte[] data, int offset, out int width, out int height)
        {
            width = height = 0;
            if (data == null || offset < 0 || offset >= data.Length) return false;
            int left = data.Length - offset;

            // PNG: the signature, then IHDR: length, "IHDR", width and height (big-endian).
            if (left >= 24 && data[offset] == 0x89 && data[offset + 1] == 'P' && data[offset + 2] == 'N' && data[offset + 3] == 'G'
                && data[offset + 12] == 'I' && data[offset + 13] == 'H' && data[offset + 14] == 'D' && data[offset + 15] == 'R')
            {
                uint w = BigEndian32(data, offset + 16);
                uint h = BigEndian32(data, offset + 20);
                width = (int)Math.Min(int.MaxValue, w);
                height = (int)Math.Min(int.MaxValue, h);
                return true;
            }

            // JPEG: segments up to the first start-of-frame, which holds height then width.
            if (left >= 4 && data[offset] == 0xFF && data[offset + 1] == 0xD8)
            {
                int i = offset + 2;
                while (i + 4 <= data.Length)
                {
                    if (data[i] != 0xFF) return false;
                    byte marker = data[i + 1];
                    if (marker == 0xFF)
                    {
                        i++; // fill byte
                        continue;
                    }

                    if (marker == 0xD8 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
                    {
                        i += 2; // no length
                        continue;
                    }

                    if (marker == 0xD9 || marker == 0xDA) return false; // end, or the scan before any frame
                    int length = (data[i + 2] << 8) | data[i + 3];
                    if (length < 2) return false;
                    bool frame = marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
                    if (frame)
                    {
                        if (i + 9 > data.Length) return false;
                        height = (data[i + 5] << 8) | data[i + 6];
                        width = (data[i + 7] << 8) | data[i + 8];
                        return true;
                    }

                    i += 2 + length;
                }
            }

            return false;
        }

        static uint BigEndian32(byte[] d, int i) => ((uint)d[i] << 24) | ((uint)d[i + 1] << 16) | ((uint)d[i + 2] << 8) | d[i + 3];

        /// <summary>Whether <paramref name="count"/> elements from <paramref name="offset"/> fit in buffer view <paramref name="view"/>, with its stride.</summary>
        static bool Fits(List<object> views, long[] viewLength, int view, long? offset, long count, int elementSize, bool packed = false)
        {
            if (view < 0 || view >= views.Count || offset == null) return false;
            long stride = packed ? elementSize : Whole(views[view], "byteStride", 0) ?? -1;
            if (stride < 0) return false;
            if (stride == 0) stride = elementSize;
            if (stride < elementSize) return false;
            long end = offset.Value + (count - 1) * stride + elementSize;
            return end <= viewLength[view];
        }

        /// <summary>Bytes of one element: its component's size times its components; 0 when either is unknown.</summary>
        public static int ElementSize(int componentType, string type)
        {
            int component = componentType switch
            {
                5120 or 5121 => 1,
                5122 or 5123 => 2,
                5125 or 5126 => 4,
                _ => 0,
            };
            int components = type switch
            {
                "SCALAR" => 1,
                "VEC2" => 2,
                "VEC3" => 3,
                "VEC4" => 4,
                "MAT2" => 4,
                "MAT3" => 9,
                "MAT4" => 16,
                _ => 0,
            };
            return component * components;
        }

        /// <summary>A whole number from 0 to 2^53; <paramref name="fallback"/> when missing; null when it is anything else.</summary>
        static long? Whole(object o, string key, long? fallback = null)
        {
            if (!(o is Dictionary<string, object> d) || !d.TryGetValue(key, out object v)) return fallback;
            if (!(v is double n) || n < 0 || n > 9007199254740992.0 || Math.Floor(n) != n) return null;
            return (long)n;
        }

        static byte[] Read(Func<string, byte[]> readUri, string uri)
        {
            if (readUri == null) return null;
            try
            {
                return readUri(uri);
            }
            catch (Exception e) when (!(e is OutOfMemoryException))
            {
                return null;
            }
        }

        /// <summary>The bytes of a base64 <c>data:</c> URI; null when it is not one.</summary>
        static byte[] DataUri(string uri)
        {
            int comma = uri.IndexOf(',');
            if (comma < 0 || uri.LastIndexOf(";base64", comma, StringComparison.OrdinalIgnoreCase) < 0) return null;
            try
            {
                return Convert.FromBase64String(uri.Substring(comma + 1));
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }
}
