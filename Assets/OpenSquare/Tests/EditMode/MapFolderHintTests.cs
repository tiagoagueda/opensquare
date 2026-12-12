using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The map folder stored in a save is a hint (#1043): a save from someone else cannot make the
    /// game open files on a network share or anywhere outside its own folders.
    /// </summary>
    public class MapFolderHintTests
    {
        static readonly bool Windows = Path.DirectorySeparatorChar == '\\';

        static string Root => Windows ? @"C:\Game\Data" : "/game/data";

        [Test]
        public void SharesDevicesAndRelativePathsAreRefused()
        {
            string[] roots = { Root };
            foreach (string hostile in new[]
                     {
                         @"\\203.0.113.5\share\Alpine valley", "//203.0.113.5/share/Alpine valley", @"\\?\C:\Game\Data\Maps\x",
                         @"\\.\pipe\x", @"\\203.0.113.5@SSL\DavWWWRoot\map", "Maps/Alpine valley", @"..\..\elsewhere", "", "  ", null,
                         Path.Combine(Root, "..", "Elsewhere"), Root + "Other", Windows ? @"D:\Game\Data\Maps" : "/other/Maps",
                     })
            {
                Assert.That(MapSaveSection.IsTrustedFolder(hostile, roots), Is.False, hostile ?? "null");
            }
        }

        [Test]
        public void FoldersInsideTheGamesOwnAreKept()
        {
            string[] roots = { Root };
            Assert.That(MapSaveSection.IsTrustedFolder(Path.Combine(Root, "Maps", "Lisboa"), roots), Is.True);
            Assert.That(MapSaveSection.IsTrustedFolder(Root, roots), Is.True);
            Assert.That(MapSaveSection.IsTrustedFolder(Path.Combine(Root, "Maps", "..", "Cache", "x"), roots), Is.True, "\"..\" that stays inside");
            if (Windows) Assert.That(MapSaveSection.IsTrustedFolder(@"c:/game/data/maps/x", roots), Is.True, "case and slashes as Windows takes them");
        }

        /// <summary>
        /// The exploit: a shared save names a folder outside the game's own (a share the attacker serves,
        /// here a local folder standing in for it) holding a map.json whose fingerprint matches.
        /// The game must not take the map from there.
        /// </summary>
        [Test]
        public void ASaveCannotPointTheMapAtAFolderOfItsChoosing()
        {
            string elsewhere = Path.Combine(Path.GetTempPath(), "os-hostile-map-" + System.Guid.NewGuid().ToString("N"));
            MapSession.Close();
            try
            {
                MapStorage.WriteTiles(elsewhere, "Alpine valley", MapDefinition.Create(512f, 512f, 8f), new FlatHeightSource(12f));
                string description = File.ReadAllText(Path.Combine(elsewhere, MapStorage.MapFileName));
                var errors = new List<string>();
                MapSaveSection.Reference found = MapSaveSection.Resolve(Save(elsewhere, description), errors);
                Assert.That(found?.Folder, Is.Not.EqualTo(elsewhere), "the folder the save chose is not opened");

                errors.Clear();
                Assert.That(MapSaveSection.Resolve(Save(@"\\203.0.113.5\share\Alpine valley", description), errors)?.Folder,
                    Is.Not.EqualTo(@"\\203.0.113.5\share\Alpine valley"));
            }
            finally
            {
                MapSession.Close();
                if (Directory.Exists(elsewhere)) Directory.Delete(elsewhere, true);
            }
        }

        /// <summary>A save whose core.map chunk names <paramref name="folder"/>, as MapSaveSection writes it.</summary>
        static SaveFile Save(string folder, string description)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
            {
                w.Write(true);
                w.Write("Alpine valley");
                w.Write(true);
                w.Write(folder);
                w.Write(description);
                w.Write(MapSaveSection.Fingerprint(description));
            }

            var file = new SaveFile();
            file.Chunks.Add(new SaveChunk { Id = "core.map", Version = 2, Data = stream.ToArray() });
            return file;
        }
    }
}
