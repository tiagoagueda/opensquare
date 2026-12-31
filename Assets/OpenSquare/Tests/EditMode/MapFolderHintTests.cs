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

        /// <summary>
        /// A real place built again on another day has the same ground and other rivers (issue #1819): one's own
        /// save opens on it, another player's game does not, and says why.
        /// </summary>
        [Test]
        public void AMapBuiltAgainOpensOnesOwnGameAndNotAnotherPlayers()
        {
            string name = "os-rebuilt-" + System.Guid.NewGuid().ToString("N"), folder = Path.Combine(MapStorage.DefaultMapsFolder, name);
            MapSession.Close();
            try
            {
                MapDefinition d = MapDefinition.Create(512f, 512f, 8f);
                d.CentreLatitude = 28.61;
                d.CentreLongitude = 77.21;
                MapStorage.WriteTiles(folder, name, d, new FlatHeightSource(12f));
                MapStorage.RecordLayers(folder, "water");
                string json = Path.Combine(folder, MapStorage.MapFileName), first = File.ReadAllText(json);
                Assert.That(first, Does.Contain("\"Data\": \"1-"));
                var errors = new List<string>();
                Assert.That(MapSaveSection.Resolve(Save("C:\\nowhere", first), errors, shared: true)?.Folder, Is.EqualTo(folder), "the same map");

                MapStorage.WriteWaterLines(folder, new[]
                {
                    new Core.Terrain.Import.WaterLine
                    {
                        Kind = "river", Width = 25f, Depth = 3f, Surface = new float[2],
                        Points = new[] { new Unity.Mathematics.float2(-200f, 0f), new Unity.Mathematics.float2(200f, 0f) },
                    },
                });
                MapStorage.RecordLayers(folder, "water");
                Assert.That(File.ReadAllText(json), Is.Not.EqualTo(first));
                Assert.That(MapSaveSection.Resolve(Save("C:\\nowhere", first), errors)?.Folder, Is.EqualTo(folder), "one's own game");
                Assert.That(errors, Is.Empty);
                Assert.That(MapSaveSection.Resolve(Save("C:\\nowhere", first), errors, shared: true), Is.Null, "a game another player sent");
                Assert.That(errors, Has.Count.EqualTo(1));
                Assert.That(errors[0], Does.Contain("other rivers"));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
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
            file.Chunks.Add(new SaveChunk("core.map", 2, stream.ToArray()));
            return file;
        }
    }
}
