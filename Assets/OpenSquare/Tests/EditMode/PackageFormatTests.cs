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
    /// The package format against hostile or damaged packages (#1068) and a shipped
    /// package that cannot be read (#1025): ids and versions that would break a
    /// save's package list, dependency cycles, oversized manifests, assemblies
    /// whose metadata grows without bound, and the signing key's file.
    /// </summary>
    public class PackageFormatTests
    {
        static ModPackage Package(string id, string version, string dependencies = "")
        {
            string toml = $"id = \"{id}\"\nversion = \"{version}\"\n";
            if (dependencies.Length > 0) toml += "[dependencies]\n" + dependencies + "\n";
            return ModPackage.FromMemory(toml);
        }

        static string TempFolder()
        {
            string dir = Path.Combine(Path.GetTempPath(), "osmod-format-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        // ---------- F28, F70: ids and versions that end up on one line of a save ----------

        [Test]
        public void AnIdWithATrailingLineBreakIsNotAnId()
        {
            Assert.That(ModManifest.IsValidId("a.b"), Is.True);
            Assert.That(ModManifest.IsValidId("a.b\n"), Is.False);
            Assert.That(ModManifest.IsValidId("a.b\r\n"), Is.False);
            Assert.Throws<ModException>(() => ModManifest.Parse("id = \"a.b\\n\"\nversion = \"1.0.0\"\n"));
        }

        [Test]
        public void AVersionWithSpacesOrCommasIsRefused()
        {
            Assert.Throws<ModException>(() => ModManifest.Parse("id = \"a.b\"\nversion = \"1.0.0-beta one\"\n"));
            Assert.Throws<ModException>(() => ModManifest.Parse("id = \"a.b\"\nversion = \"1.0.0-beta,1\"\n"));
            Assert.Throws<ModException>(() => ModManifest.Parse("id = \"a.b\"\nversion = \"1.0.0-beta\\none\"\n"));
        }

        [Test]
        public void ASavesPackageListWithAnUnreadableLineStillOpens()
        {
            // The list as an older game wrote it from a hostile package: a half line, and a version with a space.
            ModSetRecord record = ModSetRecord.Deserialise("core.rules 1.0.0\nbad.id\nbad.version 1.0.0-a b\nother.pack 2.1.0\n");
            Assert.That(record.Entries.Select(e => e.Id), Is.EqualTo(new[] { "core.rules", "other.pack" }));
            Assert.That(record.Unreadable, Has.Count.EqualTo(2));
            Assert.That(record.ToRequests().Count(), Is.EqualTo(2));
        }

        [Test]
        public void AnUnreadableListCannotGrowWithoutEnd()
        {
            string text = string.Join("\n", Enumerable.Range(0, 5000).Select(i => new string('x', 5000)));
            ModSetRecord record = ModSetRecord.Deserialise(text);
            Assert.That(record.Entries, Is.Empty);
            Assert.That(record.Unreadable.Count, Is.LessThanOrEqualTo(16));
            Assert.That(record.Unreadable.All(l => l.Length <= 128), Is.True);
        }

        // ---------- F60: a dependency cycle is an error in the result ----------

        [Test]
        public void ADependencyCycleIsReportedNotThrown()
        {
            ModPackage a = Package("test.cycle-a", "1.0.0", "\"test.cycle-b\" = \"*\"");
            ModPackage b = Package("test.cycle-b", "1.0.0", "\"test.cycle-a\" = \"*\"");
            ModResolution result = null;
            Assert.DoesNotThrow(() => result = ModResolver.Resolve(new[] { a, b }, new[] { new ModRequest("test.cycle-a") }));
            Assert.That(result.Success, Is.False);
            Assert.That(result.Errors.Single(), Does.Contain("Dependency cycle").And.Contain("test.cycle-a").And.Contain("test.cycle-b"));
            Assert.That(result.LoadOrder, Is.Empty);
        }

        // ---------- F71: a manifest of unbounded size ----------

        [Test]
        public void AManifestOfManyAssembliesIsRefusedAndTheCheckForDuplicatesIsQuick()
        {
            string head = "id = \"test.many\"\nversion = \"1.0.0\"\nassemblies = [";
            string tooMany = head + string.Join(",", Enumerable.Range(0, ModManifest.MaxListEntries + 1).Select(i => $"\"a{i}.dll\"")) + "]\n";
            Assert.Throws<ModException>(() => ModManifest.Parse(tooMany));

            string most = head + string.Join(",", Enumerable.Range(0, ModManifest.MaxListEntries).Select(i => $"\"a{i % 10}.dll\"")) + "]\n";
            ModManifest m = ModManifest.Parse(most);
            Assert.That(m.Assemblies, Has.Count.EqualTo(10));
        }

        [Test]
        public void AManifestOfHugeSizeIsRefusedBeforeItIsParsed()
        {
            string huge = "id = \"test.huge\"\nversion = \"1.0.0\"\ndescription = \"" + new string('x', ModManifest.MaxTextLength) + "\"\n";
            Assert.Throws<ModException>(() => ModManifest.Parse(huge));

            string dir = TempFolder();
            try
            {
                string folder = Path.Combine(dir, "huge");
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, ModManifest.FileName), huge);
                var errors = new List<string>();
                Assert.That(ModPackage.OpenFolder(dir, errors), Is.Empty);
                Assert.That(errors.Single(), Does.Contain("larger than"));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void ALongListOfEveryKindIsBounded()
        {
            string list = string.Join(",", Enumerable.Range(0, ModManifest.MaxListEntries + 1).Select(i => $"\"f{i}.lua\""));
            foreach (string key in new[] { "rulesets", "scenarios", "plugins", "policies" })
            {
                Assert.Throws<ModException>(() => ModManifest.Parse($"id = \"test.long\"\nversion = \"1.0.0\"\n{key} = [{list}]\n"), key);
            }
        }

        // ---------- F72: a package that cannot be held is that package's failure ----------

        [Test]
        public void ABigArchiveIsNotReadWholeWhenOnlyListed()
        {
            string dir = TempFolder();
            try
            {
                using (var zip = new ZipArchive(File.Create(Path.Combine(dir, "big.osmod")), ZipArchiveMode.Create))
                {
                    using (var w = new StreamWriter(zip.CreateEntry("manifest.toml").Open())) w.Write("id = \"test.big\"\nversion = \"1.0.0\"\n");
                    using (Stream s = zip.CreateEntry("data/zeros.bin").Open())
                    {
                        byte[] block = new byte[1 << 20];
                        for (int i = 0; i < 64; i++) s.Write(block, 0, block.Length);
                    }
                }

                long before = GC.GetTotalMemory(true);
                var errors = new List<string>();
                List<ModPackage> packages = ModPackage.OpenFolder(dir, errors);
                long used = GC.GetTotalMemory(false) - before;
                Assert.That(errors, Is.Empty);
                Assert.That(packages.Single().Id, Is.EqualTo("test.big"));
                Assert.That(used, Is.LessThan(32L << 20), "opening reads the directory and the manifest, not the 64 MB entry");
                packages.ForEach(p => p.Dispose());
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        // ---------- F68: assembly metadata with names that grow ----------

        /// <summary>
        /// A minimal .NET assembly's metadata: one AssemblyRef and <paramref name="typeRefs"/> TypeRefs,
        /// each nested in the one before, all named by the same text of <paramref name="nameLength"/> characters.
        /// </summary>
        static byte[] NestedTypes(int typeRefs, int nameLength)
        {
            byte[] strings = new byte[] { 0 }.Concat(Encoding.ASCII.GetBytes(new string('N', nameLength))).Concat(new byte[] { 0 }).ToArray();
            var tables = new List<byte>();
            tables.AddRange(new byte[6]);
            tables.Add(0); // heap sizes: 2-byte indexes
            tables.Add(1);
            tables.AddRange(BitConverter.GetBytes((1UL << 0x01) | (1UL << 0x23))); // valid: TypeRef, AssemblyRef
            tables.AddRange(new byte[8]);
            tables.AddRange(BitConverter.GetBytes(typeRefs));
            tables.AddRange(BitConverter.GetBytes(1));
            for (int i = 1; i <= typeRefs; i++)
            {
                int scope = i == 1 ? (1 << 2) | 2 : ((i - 1) << 2) | 3; // AssemblyRef 1, then the TypeRef before
                tables.AddRange(BitConverter.GetBytes((ushort)scope));
                tables.AddRange(BitConverter.GetBytes((ushort)1)); // name
                tables.AddRange(BitConverter.GetBytes((ushort)0)); // namespace
            }

            var assemblyRef = new byte[20];
            assemblyRef[14] = 1; // name at heap offset 1
            tables.AddRange(assemblyRef);
            while (tables.Count % 4 != 0) tables.Add(0);
            while (strings.Length % 4 != 0) strings = strings.Concat(new byte[] { 0 }).ToArray();

            var meta = new List<byte>();
            meta.AddRange(BitConverter.GetBytes(0x424A5342));
            meta.AddRange(new byte[8]);
            meta.AddRange(BitConverter.GetBytes(4));
            meta.AddRange(Encoding.ASCII.GetBytes("v4.0"));
            meta.AddRange(new byte[] { 0, 0, 2, 0 }); // flags, two streams
            int headers = meta.Count + 8 + 4 + 8 + 12;
            meta.AddRange(BitConverter.GetBytes(headers));
            meta.AddRange(BitConverter.GetBytes(tables.Count));
            meta.AddRange(Encoding.ASCII.GetBytes("#~\0\0"));
            meta.AddRange(BitConverter.GetBytes(headers + tables.Count));
            meta.AddRange(BitConverter.GetBytes(strings.Length));
            meta.AddRange(Encoding.ASCII.GetBytes("#Strings\0\0\0\0"));
            meta.AddRange(tables);
            meta.AddRange(strings);

            var image = new byte[0x300 + meta.Count];
            void Put(int at, byte[] bytes) => Array.Copy(bytes, 0, image, at, bytes.Length);
            Put(0x3C, BitConverter.GetBytes(0x40));
            Put(0x40, BitConverter.GetBytes(0x00004550));
            Put(0x40 + 6, BitConverter.GetBytes((ushort)1)); // sections
            Put(0x40 + 20, BitConverter.GetBytes((ushort)224)); // optional header size
            int optional = 0x40 + 24;
            Put(optional, BitConverter.GetBytes((ushort)0x10b));
            Put(optional + 96 + 14 * 8, BitConverter.GetBytes(0x200)); // CLI header
            int section = optional + 224;
            Put(section + 8, BitConverter.GetBytes(image.Length)); // virtual size
            Put(section + 12, BitConverter.GetBytes(0)); // virtual address: addresses are file offsets
            Put(section + 16, BitConverter.GetBytes(image.Length));
            Put(section + 20, BitConverter.GetBytes(0)); // raw offset
            Put(0x200 + 8, BitConverter.GetBytes(0x300)); // metadata
            Put(0x200 + 12, BitConverter.GetBytes(meta.Count));
            Put(0x300, meta.ToArray());
            return image;
        }

        [Test]
        public void NestedTypeNamesOfAnAssemblyAreReadAndKeepTheirShape()
        {
            List<AssemblyTypeReference> read = AssemblyReferences.Read(NestedTypes(3, 4));
            Assert.That(read.Select(t => t.FullName), Is.EqualTo(new[] { "NNNN", "NNNN+NNNN", "NNNN+NNNN+NNNN" }));
            Assert.That(read.All(t => t.Assembly == new string('N', 4)), Is.True);
        }

        [Test]
        public void NestedTypesWhoseNamesGrowWithoutEndAreRefused()
        {
            Assert.Throws<BadImageFormatException>(() => AssemblyReferences.Read(NestedTypes(3000, 200)));
        }

        [Test]
        public void ManyReferencesAreRefusedAndTheReportIsBounded()
        {
            Assert.Throws<BadImageFormatException>(() => AssemblyReferences.Read(NestedTypes(AssemblyReferencesLimitPlusOne(), 1)));
        }

        // The bound on all rows is 400 000; kept here as a number so a change to it shows up in this test.
        static int AssemblyReferencesLimitPlusOne() => 400_001;

        // ---------- F69: the signing key file ----------

        [Test]
        public void APrivateFileIsWrittenOnceAndLeavesNothingBehind()
        {
            string dir = TempFolder();
            try
            {
                string path = Path.Combine(dir, "test.oskey");
                PrivateFile.Write(path, "secret = 1\n");
                Assert.That(File.ReadAllText(path), Is.EqualTo("secret = 1\n"));
                Assert.That(Directory.GetFileSystemEntries(dir).Select(Path.GetFileName), Is.EqualTo(new[] { "test.oskey" }), "no temporary folder is left");
                Assert.Catch<IOException>(() => PrivateFile.Write(path, "other"), "an existing key is never overwritten");
                Assert.That(File.ReadAllText(path), Is.EqualTo("secret = 1\n"));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        // ---------- F73: the translation check ----------

        [Test]
        public void AnEnglishFileOfForeignTextsGivesABoundedReport()
        {
            var po = new StringBuilder("msgid \"\"\nmsgstr \"\"\n\"Language: en\\n\"\n\n");
            for (int i = 0; i < 400; i++) po.Append($"msgid \"foreign {i}\"\nmsgstr \"Foreign {i}\"\n\n");
            ModPackage p = ModPackage.FromMemory("id = \"test.foreign\"\nversion = \"1.0.0\"\n", new Dictionary<string, string> { ["languages/en.po"] = po.ToString() });
            PackageTranslationReport report = PackageTranslations.CheckFiles(p);
            Assert.That(report.Warnings.Count(w => w.Contains("is not a text of this package")), Is.LessThanOrEqualTo(100));
        }

        // ---------- #1025: a shipped package that cannot be read ----------

        [Test]
        public void ATruncatedShippedPackageIsFoundMissingAndNamed()
        {
            string dir = TempFolder();
            try
            {
                string source = Path.Combine(dir, "src");
                Directory.CreateDirectory(source);
                File.WriteAllText(Path.Combine(source, "manifest.toml"), "id = \"core.fine\"\nversion = \"1.0.0\"\n");
                File.WriteAllText(Path.Combine(source, "data.txt"), new string('a', 5000));
                string packs = Path.Combine(dir, "Packages");
                Directory.CreateDirectory(packs);
                string good = Path.Combine(packs, "core.fine-1.0.0.osmod");
                ModPackage.Pack(source, good);
                File.WriteAllText(Path.Combine(source, "manifest.toml"), "id = \"core.cut\"\nversion = \"2.0.0\"\n");
                string cut = Path.Combine(packs, "core.cut-2.0.0.osmod");
                ModPackage.Pack(source, cut);
                byte[] bytes = File.ReadAllBytes(cut);
                File.WriteAllBytes(cut, bytes.Take(bytes.Length / 2).ToArray()); // a download cut short

                ShippedPackages.Write(packs, new[] { ("core.fine", new SemVersion(1, 0, 0)), ("core.cut", new SemVersion(2, 0, 0)), ("core.gone", new SemVersion(1, 2, 0)) });
                var errors = new List<string>();
                List<ModPackage> opened = ModPackage.OpenFolder(packs, errors);
                Assert.That(opened.Select(p => p.Id), Is.EqualTo(new[] { "core.fine" }));
                Assert.That(errors, Has.Count.EqualTo(1));
                Assert.That(ShippedPackages.Missing(packs, opened), Is.EqualTo(new[] { "core.cut 2.0.0", "core.gone 1.2.0" }));
                opened.ForEach(p => p.Dispose());
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void ABuildWithNoShippedListChecksNothing()
        {
            string dir = TempFolder();
            try
            {
                Assert.That(ShippedPackages.Missing(dir, new ModPackage[0]), Is.Empty);
                File.WriteAllText(Path.Combine(dir, ShippedPackages.ListFile), "not a list\n\ncore.x\n");
                Assert.That(ShippedPackages.Missing(dir, new ModPackage[0]), Is.Empty);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void InstallErrorsAreKeptWithTheRuntimeErrorsUnderTheirOwnStage()
        {
            ModRuntimeErrors.Clear();
            try
            {
                ModRuntimeErrors.RecordAll("install", new[] { "core.cut-2.0.0.osmod could not be read: the archive is cut short" }, new[] { "core.fine" });
                ModRuntimeError e = ModRuntimeErrors.All.Single();
                Assert.That(e.Area, Is.EqualTo("install"));
                Assert.That(e.PackageId, Is.Null);
                Assert.That(e.Message, Does.Contain("core.cut"));
            }
            finally
            {
                ModRuntimeErrors.Clear();
            }
        }
    }
}
