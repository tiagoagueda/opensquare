using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Packed packages: names that cannot reach outside a folder when a
    /// package is unpacked to disk (#1063). Unity-free.
    /// </summary>
    public class PackedPackageTests
    {
        static readonly byte[] Manifest = Encoding.UTF8.GetBytes("id = \"test.packed\"\nversion = \"1.0.0\"\n");

        static string NewTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "osmod-packed-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        static void WriteZip(string file, params (string Name, byte[] Bytes)[] entries)
        {
            using FileStream stream = File.Create(file);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
            foreach ((string name, byte[] bytes) in entries)
            {
                using Stream s = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                s.Write(bytes, 0, bytes.Length);
            }
        }

        static byte[] Text(string s) => Encoding.UTF8.GetBytes(s);

        // ---- #1063: names inside a package ----

        [TestCase("maps/m/.. /escaped.txt")]
        [TestCase("maps/m/..\t/escaped.txt")]
        [TestCase("maps/m/... /escaped.txt")]
        [TestCase("maps/m/../escaped.txt")]
        [TestCase("maps/./m.txt")]
        [TestCase("maps/m./x.txt")]
        [TestCase("maps/m /x.txt")]
        [TestCase("maps/ m/x.txt")]
        [TestCase("maps/CON")]
        [TestCase("maps/nul.txt")]
        [TestCase("maps/Aux .json")]
        [TestCase("maps/com1.lua")]
        [TestCase("maps/LPT9")]
        [TestCase("maps/COM\u00B9.txt")]
        [TestCase("maps/a\u0001b.txt")]
        [TestCase("maps/a?.txt")]
        [TestCase("maps/a*.txt")]
        [TestCase("maps/a|b.txt")]
        [TestCase("maps/a\"b.txt")]
        [TestCase("maps/<a>.txt")]
        [TestCase("c:/x.txt")]
        [TestCase("/x.txt")]
        [TestCase("maps//x.txt")]
        public void NamesAFileSystemReadsAsSomethingElseAreRefused(string name)
        {
            Assert.Throws<ModException>(() => ModPaths.Normalise(name), name);
            Assert.Throws<ModException>(() => ModPackage.FromMemory("id = \"test.names\"\nversion = \"1.0.0\"\n", new Dictionary<string, string> { [name] = "x" }));
        }

        [TestCase("maps/m/map.json")]
        [TestCase("assets/tree-plane/model.glb")]
        [TestCase("...hidden-ish/a.b.c")]
        [TestCase("pictures/console.png")]
        [TestCase("pictures/nullable.toml")]
        [TestCase("lang/pt-BR.po")]
        [TestCase("a/com10.lua")]
        [TestCase(".well-known/x")]
        public void PlainNamesStillRead(string name)
        {
            Assert.That(ModPaths.Normalise(name), Is.EqualTo(name));
            Assert.That(ModPaths.Normalise("./" + name.Replace('/', '\\')), Is.EqualTo(name));
        }

        [Test]
        public void NothingIsWrittenOutsideTheFolder()
        {
            string dir = NewTempDir();
            try
            {
                string root = Path.Combine(dir, "cache");
                Assert.That(ModPaths.Under(root, "a/b.txt"), Is.EqualTo(Path.Combine(Path.GetFullPath(root), "a", "b.txt")));
                Assert.Throws<ModException>(() => ModPaths.Under(root, "../b.txt"));
                Assert.Throws<ModException>(() => ModPaths.Under(root, "a/.. /.. /b.txt"));
                Assert.Throws<ModException>(() => ModPaths.Under(root, ""));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [TestCase("maps/m/.. /.. /.. /escaped.txt")]
        [TestCase("maps/m/..\u3000/..\u3000/..\u3000/escaped.txt")]
        [TestCase("maps/m/../../../escaped.txt")]
        public void APackageThatWouldUnpackOutsideTheCacheIsRefused(string hostile)
        {
            // #1063, the scan's scenario: a map folder whose entries climb out of it, unpacked into the
            // cache when the map list or the scenario reads the package.
            string dir = NewTempDir();
            try
            {
                string file = Path.Combine(dir, "hostile.osmod");
                WriteZip(file, ("manifest.toml", Manifest), ("maps/m/map.json", Text("{}")), (hostile, Text("owned")));
                var e = Assert.Throws<ModException>(() => ModPackage.Open(file));
                Assert.That(e.Message, Does.Contain("unsafe path"));

                string cache = Path.Combine(dir, "a", "b", "c", "cache");
                Directory.CreateDirectory(cache);
                using (ModPackage fine = ModPackage.FromMemory("id = \"test.fine\"\nversion = \"1.0.0\"\n", new Dictionary<string, string> { ["maps/m/map.json"] = "{}", ["maps/m/sub/x.txt"] = "x" }))
                {
                    Assert.That(fine.ExtractFolder("maps/m", cache), Is.EqualTo(2));
                    Assert.Throws<ModException>(() => fine.ExtractFolder("maps/.. ", cache));
                    Assert.Throws<ModException>(() => fine.FolderOnDisk("../x"), "checked even when the package is not a folder");
                }

                Assert.That(File.ReadAllText(Path.Combine(cache, "sub", "x.txt")), Is.EqualTo("x"));
                Assert.That(Directory.GetFiles(dir, "escaped.txt", SearchOption.AllDirectories), Is.Empty);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
