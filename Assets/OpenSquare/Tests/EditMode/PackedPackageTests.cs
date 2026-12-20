using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Packed packages as a player reads them: opened lazily, one set shared
    /// by the whole game (#1011), the same files and catalogue as the folders
    /// the editor reads, and names that cannot reach outside a folder when a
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

        // ---- #1011: packed packages are read lazily ----

        [Test]
        public void AnEntryIsInflatedWhenItIsRead()
        {
            string dir = NewTempDir();
            try
            {
                string file = Path.Combine(dir, "lazy.osmod");
                WriteZip(file, ("manifest.toml", Manifest), ("a.txt", Text("one")), ("big/zeros.bin", new byte[3 << 20]));
                using ModPackage package = ModPackage.Open(file);
                Assert.That(package.ListFiles(), Is.EqualTo(new[] { "a.txt", "big/zeros.bin", "manifest.toml" }));
                Assert.That(package.Exists("big/zeros.bin"), Is.True);
                Assert.That(package.ReadText("a.txt"), Is.EqualTo("one"));
                Assert.That(package.ReadBytes("big/zeros.bin").Length, Is.EqualTo(3 << 20));
                Assert.That(package.ReadText("a.txt"), Is.EqualTo("one"), "read as often as asked");
                Assert.Throws<ModException>(() => package.ReadBytes("missing.txt"));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void WhatIsReadIsWhatWasOpened()
        {
            string dir = NewTempDir();
            try
            {
                string file = Path.Combine(dir, "update.osmod");
                WriteZip(file, ("manifest.toml", Manifest), ("a.txt", Text("old")));
                using ModPackage package = ModPackage.Open(file);

                // An update replaces the file while the game holds it: the open archive still reads the old one.
                File.Delete(file);
                WriteZip(file, ("manifest.toml", Manifest), ("a.txt", Text("new, and longer")));
                Assert.That(package.ReadText("a.txt"), Is.EqualTo("old"));

                // Let go of, then read again: the file changed, so it is refused rather than mixed.
                package.Dispose();
                var e = Assert.Throws<ModException>(() => package.ReadBytes("a.txt"));
                Assert.That(e.Message, Does.Contain("changed"));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void APackageLetGoOfOpensAgainWhenRead()
        {
            string dir = NewTempDir();
            try
            {
                string file = Path.Combine(dir, "again.osmod");
                WriteZip(file, ("manifest.toml", Manifest), ("a.txt", Text("still here")));
                ModPackage package = ModPackage.Open(file);
                package.Dispose();
                File.Move(file, file + ".moved"); // nothing holds it
                File.Move(file + ".moved", file);
                Assert.That(package.ReadText("a.txt"), Is.EqualTo("still here"));
                package.Dispose();
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void AnEntryNeverInflatesPastItsDeclaredSize()
        {
            // #508 counted the bytes inflated while the whole archive was read; read lazily, each entry
            // may not inflate past the size it declares, and the declared sizes add up within the limit.
            string dir = NewTempDir();
            try
            {
                string file = Path.Combine(dir, "liar.osmod");
                WriteZip(file, ("manifest.toml", Manifest), ("zeros.bin", new byte[1 << 20]));
                byte[] bytes = File.ReadAllBytes(file);
                byte[] name = Encoding.ASCII.GetBytes("zeros.bin");
                int patched = 0;
                for (int i = 0; i + 46 + name.Length <= bytes.Length; i++)
                {
                    // The central directory's record of the entry: uncompressed size at 24, name at 46.
                    if (bytes[i] == 0x50 && bytes[i + 1] == 0x4b && bytes[i + 2] == 0x01 && bytes[i + 3] == 0x02
                        && bytes.Skip(i + 46).Take(name.Length).SequenceEqual(name))
                    {
                        BitConverter.GetBytes(1000).CopyTo(bytes, i + 24);
                        patched++;
                    }
                }

                Assert.That(patched, Is.EqualTo(1));
                File.WriteAllBytes(file, bytes);
                using ModPackage package = ModPackage.Open(file, 4096, ModPackage.MaxFiles);
                try
                {
                    // .NET's own reader stops at the declared size; Unity's may not, and then the package refuses.
                    Assert.That(package.ReadBytes("zeros.bin").Length, Is.LessThanOrEqualTo(1000), "never more than it declares");
                }
                catch (ModException e)
                {
                    Assert.That(e.Message, Does.Contain("zeros.bin"));
                }
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        // ---- #1011: one set for the process ----

        [Test]
        public void TheInstalledSetIsOpenedOnceWhileTheFoldersStayTheSame()
        {
            string dir = NewTempDir();
            InstalledPackages.Forget();
            var seen = new List<ModPackage>();
            try
            {
                WriteZip(Path.Combine(dir, "one.osmod"), ("manifest.toml", Manifest), ("a.txt", Text("a")));
                File.WriteAllText(Path.Combine(dir, "garbage.osmod"), "not a zip");
                int opened = InstalledPackages.Opened;

                var errors = new List<string>();
                List<ModPackage> first = InstalledPackages.Open(errors, dir);
                seen.AddRange(first);
                Assert.That(first.Select(p => p.Id), Is.EqualTo(new[] { "test.packed" }));
                Assert.That(errors.Count, Is.EqualTo(1), "the broken file is reported");

                first.ForEach(p => p.Dispose()); // as callers do: harmless for the shared set
                first.Clear();
                var again = new List<string>();
                List<ModPackage> second = InstalledPackages.Open(again, dir);
                Assert.That(InstalledPackages.Opened, Is.EqualTo(opened + 1), "taken from the cache");
                Assert.That(second.Single(), Is.SameAs(InstalledPackages.Open(null, dir).Single()));
                Assert.That(second.Single().ReadText("a.txt"), Is.EqualTo("a"));
                Assert.That(again.Count, Is.EqualTo(1), "reported every time");

                WriteZip(Path.Combine(dir, "two.osmod"), ("manifest.toml", Text("id = \"test.two\"\nversion = \"1.0.0\"\n")));
                List<ModPackage> third = InstalledPackages.Open(null, dir);
                seen.AddRange(third);
                Assert.That(InstalledPackages.Opened, Is.EqualTo(opened + 2), "a new file: opened again");
                Assert.That(third.Select(p => p.Id), Is.EquivalentTo(new[] { "test.packed", "test.two" }));
            }
            finally
            {
                InstalledPackages.Forget();
                foreach (ModPackage p in seen)
                {
                    p.Shared = false; // so the test lets go of the files it opened
                    p.Dispose();
                }

                Directory.Delete(dir, true);
            }
        }

        // ---- #1011: the shipped set, packed, reads as the folders do ----

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(Path.Combine(candidate, "core.europe-starter"))) return candidate;
                }
            }

            Assert.Fail("Assets/StreamingAssets/Packages not found");
            return null;
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheShippedSetPackedReadsAsItsFolders()
        {
            // What a player build does (PackBasePackages): every base package packed, then opened and
            // its catalogue built. Also a benchmark: the times go to the test output.
            string source = PackagesFolder();
            string packed = NewTempDir();
            List<ModPackage> folders = null, archives = null;
            try
            {
                var watch = Stopwatch.StartNew();
                foreach (string folder in Directory.GetDirectories(source).OrderBy(d => d, StringComparer.Ordinal))
                {
                    if (!File.Exists(Path.Combine(folder, ModManifest.FileName))) continue;
                    ModPackage.Pack(folder, Path.Combine(packed, Path.GetFileName(folder) + ModPaths.Extension));
                }

                long packMs = watch.ElapsedMilliseconds;
                var folderErrors = new List<string>();
                folders = ModPackage.OpenFolder(source, folderErrors).OrderBy(p => p.Id, StringComparer.Ordinal).ToList();
                watch.Restart();
                var packedErrors = new List<string>();
                archives = ModPackage.OpenFolder(packed, packedErrors).OrderBy(p => p.Id, StringComparer.Ordinal).ToList();
                long openMs = watch.ElapsedMilliseconds;
                Assert.That(folderErrors, Is.Empty, string.Join("\n", folderErrors));
                Assert.That(packedErrors, Is.Empty, string.Join("\n", packedErrors));
                Assert.That(archives.Select(p => p.ToString()), Is.EqualTo(folders.Select(p => p.ToString())));

                for (int i = 0; i < folders.Count; i++)
                {
                    IReadOnlyList<string> files = folders[i].ListFiles();
                    Assert.That(archives[i].ListFiles(), Is.EqualTo(files), folders[i].Id);
                    foreach (string f in files.Where(f => f.EndsWith(".toml", StringComparison.Ordinal) || f.EndsWith(".lua", StringComparison.Ordinal)))
                    {
                        Assert.That(archives[i].ReadBytes(f), Is.EqualTo(folders[i].ReadBytes(f)), $"{folders[i].Id}/{f}");
                    }
                }

                watch.Restart();
                var catalogueErrors = new List<string>();
                AssetCatalog fromArchives = AssetCatalog.Build(archives, catalogueErrors);
                long catalogueMs = watch.ElapsedMilliseconds;
                var folderCatalogueErrors = new List<string>();
                AssetCatalog fromFolders = AssetCatalog.Build(folders, folderCatalogueErrors);
                Assert.That(catalogueErrors.Count, Is.EqualTo(folderCatalogueErrors.Count), string.Join("\n", catalogueErrors));
                Assert.That(fromArchives.All.Select(a => a.Key), Is.EqualTo(fromFolders.All.Select(a => a.Key)));
                Assert.That(fromArchives.All.Count, Is.GreaterThan(100));

                TestContext.WriteLine($"{archives.Count} packages: packed in {packMs} ms, opened in {openMs} ms, catalogue of {fromArchives.All.Count} assets in {catalogueMs} ms");
            }
            finally
            {
                folders?.ForEach(p => p.Dispose());
                archives?.ForEach(p => p.Dispose());
                Directory.Delete(packed, true);
            }
        }
    }
}
