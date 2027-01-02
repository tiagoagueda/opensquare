using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Assets;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What a package's model may ask the game to decode (#1091): image pixel
    /// sizes read from PNG and JPEG headers, and accessors against the bytes
    /// the model holds, checked before glTFast reads anything. Crafted models
    /// and images; and every model the game ships passes.
    /// </summary>
    public class GltfLimitsTests
    {
        static byte[] Glb(string json, byte[] bin)
        {
            byte[] j = Encoding.UTF8.GetBytes(json);
            int jl = (j.Length + 3) / 4 * 4;
            int bl = (bin.Length + 3) / 4 * 4;
            var o = new List<byte>();
            o.AddRange(Encoding.ASCII.GetBytes("glTF"));
            o.AddRange(BitConverter.GetBytes(2u));
            o.AddRange(BitConverter.GetBytes((uint)(12 + 8 + jl + 8 + bl)));
            o.AddRange(BitConverter.GetBytes((uint)jl));
            o.AddRange(BitConverter.GetBytes(0x4E4F534Au));
            o.AddRange(j);
            for (int i = j.Length; i < jl; i++) o.Add((byte)' ');
            o.AddRange(BitConverter.GetBytes((uint)bl));
            o.AddRange(BitConverter.GetBytes(0x004E4942u));
            o.AddRange(bin);
            for (int i = bin.Length; i < bl; i++) o.Add(0);
            return o.ToArray();
        }

        /// <summary>The first bytes of a PNG: its signature and IHDR, claiming <paramref name="width"/> by <paramref name="height"/> pixels.</summary>
        static byte[] PngHeader(uint width, uint height)
        {
            var b = new List<byte> { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 };
            b.AddRange(Encoding.ASCII.GetBytes("IHDR"));
            b.AddRange(BigEndian(width));
            b.AddRange(BigEndian(height));
            b.AddRange(new byte[] { 8, 6, 0, 0, 0, 0, 0, 0, 0 });
            return b.ToArray();
        }

        /// <summary>The first bytes of a JPEG: SOI, an APP0 segment, then a baseline frame of <paramref name="width"/> by <paramref name="height"/>.</summary>
        static byte[] JpegHeader(int width, int height)
        {
            var b = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
            b.AddRange(Encoding.ASCII.GetBytes("JFIF\0"));
            b.AddRange(new byte[] { 1, 1, 0, 0, 1, 0, 1, 0, 0 });
            b.AddRange(new byte[] { 0xFF, 0xC0, 0x00, 0x11, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 3 });
            b.AddRange(new byte[9]);
            return b.ToArray();
        }

        static IEnumerable<byte> BigEndian(uint v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };

        /// <summary>A model whose only buffer view holds <paramref name="image"/>, used as its one image.</summary>
        static byte[] ModelWithImage(byte[] image) => Glb(
            "{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"byteLength\":" + image.Length + "}]," +
            "\"bufferViews\":[{\"buffer\":0,\"byteLength\":" + image.Length + "}]," +
            "\"images\":[{\"bufferView\":0,\"mimeType\":\"image/png\"}]}", image);

        /// <summary>A model of one triangle (three positions in a 36-byte buffer), with <paramref name="accessors"/> as its accessors.</summary>
        static byte[] ModelWithAccessors(string accessors, int bufferLength = 36, string views = "[{\"buffer\":0,\"byteLength\":36}]") => Glb(
            "{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"byteLength\":" + bufferLength + "}],\"bufferViews\":" + views + ",\"accessors\":" + accessors + "}",
            new byte[36]);

        [Test]
        public void ReadsThePixelSizeOfPngAndJpegHeaders()
        {
            Assert.That(GltfLimits.TryImageSize(PngHeader(640, 480), 0, out int w, out int h), Is.True);
            Assert.That((w, h), Is.EqualTo((640, 480)));
            Assert.That(GltfLimits.TryImageSize(JpegHeader(1024, 768), 0, out w, out h), Is.True);
            Assert.That((w, h), Is.EqualTo((1024, 768)));
            Assert.That(GltfLimits.TryImageSize(Encoding.ASCII.GetBytes("GIF89a......"), 0, out _, out _), Is.False);
            Assert.That(GltfLimits.TryImageSize(PngHeader(1, 1).Take(20).ToArray(), 0, out _, out _), Is.False, "cut short");
            Assert.That(GltfLimits.TryImageSize(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0xFF, 0xFF }, 0, out _, out _), Is.False, "a segment longer than the file");
        }

        [Test]
        public void AnEmbeddedImageClaimingTooManyPixelsIsRefusedBeforeDecoding()
        {
            Assert.That(GltfLimits.Check(ModelWithImage(PngHeader(2048, 2048))), Is.Null);
            string png = GltfLimits.Check(ModelWithImage(PngHeader(100_000, 100_000)));
            Assert.That(png, Does.Contain("100000 x 100000"));
            Assert.That(GltfLimits.Check(ModelWithImage(JpegHeader(60_000, 16))), Does.Contain("pixels"));
            Assert.That(GltfLimits.Check(ModelWithImage(PngHeader(uint.MaxValue, 1))), Is.Not.Null, "a size past int is refused, not wrapped");
        }

        [Test]
        public void AllTheModelsImagesTogetherAreCapped()
        {
            byte[] a = PngHeader(8192, 8192), b = PngHeader(4096, 4096);
            byte[] bin = a.Concat(b).ToArray();
            byte[] model = Glb(
                "{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"byteLength\":" + bin.Length + "}]," +
                "\"bufferViews\":[{\"buffer\":0,\"byteLength\":" + a.Length + "},{\"buffer\":0,\"byteOffset\":" + a.Length + ",\"byteLength\":" + b.Length + "}]," +
                "\"images\":[{\"bufferView\":0},{\"bufferView\":1}]}", bin);
            Assert.That(GltfLimits.Check(model), Does.Contain("million pixels"));
        }

        [Test]
        public void ImagesInDataAddressesAndOtherFilesAreReadToo()
        {
            string data = "data:image/png;base64," + Convert.ToBase64String(PngHeader(30_000, 30_000));
            byte[] inline = Encoding.UTF8.GetBytes("{\"asset\":{\"version\":\"2.0\"},\"images\":[{\"uri\":\"" + data + "\"}]}");
            Assert.That(GltfLimits.Check(inline), Is.Not.Null);

            byte[] external = Encoding.UTF8.GetBytes("{\"asset\":{\"version\":\"2.0\"},\"images\":[{\"uri\":\"textures/wall.png\"}]}");
            Assert.That(GltfLimits.Check(external, uri => uri == "textures/wall.png" ? PngHeader(20_000, 20) : null), Is.Not.Null);
            Assert.That(GltfLimits.Check(external, uri => PngHeader(512, 512)), Is.Null);
            Assert.That(GltfLimits.Check(external), Is.Null, "a file it cannot read is left to the loader");
            Assert.That(GltfLimits.CheckImage(JpegHeader(9000, 10)), Is.Not.Null, "an image file served on its own");
        }

        [Test]
        public void AnAccessorWithNoDataBehindItCannotAskForMillionsOfElements()
        {
            // glTF fills an accessor without a buffer view with zeros: 30 million VEC4 floats is 480 MB from a file of a few hundred bytes.
            string zeros = GltfLimits.Check(ModelWithAccessors("[{\"componentType\":5126,\"type\":\"VEC4\",\"count\":30000000}]"));
            Assert.That(zeros, Does.Contain("far more data"));
            Assert.That(GltfLimits.Check(ModelWithAccessors("[{\"componentType\":5126,\"type\":\"SCALAR\",\"count\":1e12}]")), Does.Contain("elements"));
            Assert.That(GltfLimits.Check(ModelWithAccessors("[{\"componentType\":5126,\"type\":\"VEC3\",\"count\":1000}]")), Is.Null, "a small one is fine");

            // Many accessors each within the limit, together past it.
            string many = "[" + string.Join(",", Enumerable.Repeat("{\"componentType\":5126,\"type\":\"MAT4\",\"count\":100000}", 20)) + "]";
            Assert.That(GltfLimits.Check(ModelWithAccessors(many)), Does.Contain("far more data"));
        }

        [Test]
        public void AccessorsViewsAndBuffersMustHoldWhatTheySay()
        {
            Assert.That(GltfLimits.Check(ModelWithAccessors("[{\"bufferView\":0,\"componentType\":5126,\"type\":\"VEC3\",\"count\":3}]")), Is.Null, "the sound triangle");
            Assert.That(GltfLimits.Check(ModelWithAccessors("[{\"bufferView\":0,\"componentType\":5126,\"type\":\"VEC3\",\"count\":4}]")), Does.Contain("outside"));
            Assert.That(GltfLimits.Check(ModelWithAccessors("[{\"bufferView\":0,\"byteOffset\":4,\"componentType\":5126,\"type\":\"VEC3\",\"count\":3}]")), Does.Contain("outside"));
            Assert.That(GltfLimits.Check(ModelWithAccessors("[{\"bufferView\":0,\"componentType\":5126,\"type\":\"VEC3\",\"count\":2}]",
                views: "[{\"buffer\":0,\"byteLength\":36,\"byteStride\":24}]")), Is.Null, "a stride that fits");
            Assert.That(GltfLimits.Check(ModelWithAccessors("[{\"bufferView\":0,\"componentType\":5126,\"type\":\"VEC3\",\"count\":3}]",
                views: "[{\"buffer\":0,\"byteLength\":36,\"byteStride\":24}]")), Does.Contain("outside"), "a stride that does not");
            Assert.That(GltfLimits.Check(ModelWithAccessors("[]", views: "[{\"buffer\":0,\"byteOffset\":30,\"byteLength\":36}]")), Does.Contain("outside"));
            Assert.That(GltfLimits.Check(ModelWithAccessors("[]", bufferLength: 1_000_000)), Does.Contain("shorter"), "a buffer claiming more than the file holds");
            Assert.That(GltfLimits.Check(ModelWithAccessors("[{\"bufferView\":0,\"componentType\":5126,\"type\":\"VEC3\",\"count\":3,\"sparse\":{\"count\":5000," +
                "\"indices\":{\"bufferView\":0,\"componentType\":5123},\"values\":{\"bufferView\":0}}}]")), Is.Not.Null, "a sparse part larger than its accessor");
            Assert.That(GltfLimits.Check(ModelWithAccessors("[{\"componentType\":5126,\"type\":\"VEC3\",\"count\":-1}]")), Is.Not.Null);
            Assert.That(GltfLimits.Check(ModelWithAccessors("[{\"componentType\":9999,\"type\":\"VEC3\",\"count\":3}]")), Is.Not.Null);
        }

        [Test]
        public void AnythingElseIsLeftToTheLoaderAndNeverThrows()
        {
            var random = new Random(1091);
            for (int i = 0; i < 200; i++)
            {
                var bytes = new byte[random.Next(0, 200)];
                random.NextBytes(bytes);
                if (bytes.Length >= 4 && i % 2 == 0) Encoding.ASCII.GetBytes("glTF").CopyTo(bytes, 0);
                Assert.DoesNotThrow(() => GltfLimits.Check(bytes));
            }

            Assert.That(GltfLimits.Check(Encoding.UTF8.GetBytes("{not json")), Is.Null);
            Assert.That(GltfLimits.Check(null), Is.Null);
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void EveryShippedModelPasses()
        {
            string packages = null;
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null && packages == null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate)) packages = candidate;
                }
            }

            Assert.That(packages, Is.Not.Null, "the shipped packages");
            var refused = new List<string>();
            int checkedModels = 0;
            foreach (string file in Directory.EnumerateFiles(packages, "*.gl*", SearchOption.AllDirectories).Where(GltfInfo.IsModelFile))
            {
                byte[] bytes = File.ReadAllBytes(file);
                if (bytes.Length < 4 || bytes[0] != 'g' && bytes[0] != '{') continue; // a Git LFS pointer in a checkout without LFS
                string folder = Path.GetDirectoryName(file);
                string why = GltfLimits.Check(bytes, uri => File.ReadAllBytes(Path.Combine(folder, Uri.UnescapeDataString(uri))));
                checkedModels++;
                if (why != null) refused.Add(file + ": " + why);
            }

            Assert.That(refused, Is.Empty, string.Join("\n", refused));
            TestContext.WriteLine($"{checkedModels} shipped models checked");
        }
    }
}
