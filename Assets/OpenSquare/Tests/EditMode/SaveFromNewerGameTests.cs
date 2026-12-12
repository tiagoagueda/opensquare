using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A save made by a newer game is refused before the running city is left (#1007): once the city
    /// is closed, a late failure has nowhere to show but the menu.
    /// </summary>
    public class SaveFromNewerGameTests
    {
        [TearDown] public void CloseMap() => MapSession.Close();

        [Test]
        public void ASectionNewerThanTheReaderIsRefused()
        {
            var sections = new SaveSection[] { new MapSaveSection() };
            var errors = new List<string>();
            Assert.That(GameFlow.SectionsReadable(Save(mapVersion: 2), sections, errors), Is.True);
            Assert.That(errors, Is.Empty);

            Assert.That(GameFlow.SectionsReadable(Save(mapVersion: 3), sections, errors), Is.False);
            Assert.That(errors, Has.Count.EqualTo(1));
            StringAssert.Contains("core.map", errors[0]);
        }

        [Test]
        public void ASaveFromANewerGameIsRefusedBeforeTheRunningGameIsTouched()
        {
            TerrainMap running = Flat();
            MapSession.Open(running, "Running city");
            SaveFile file = Save(mapVersion: 2);
            file.Chunks.Add(new SaveChunk { Id = new ClockSaveSection().Id, Version = 9999, Data = new byte[0] });

            var errors = new List<string>();
            bool opened = false;
            Assert.That(GameFlow.ReopenCity(file, errors, () => opened = true), Is.False);
            Assert.That(opened, Is.False);
            Assert.That(string.Join(" ", errors), Does.Contain("9999"));
            Assert.That(MapSession.Current, Is.SameAs(running), "the running city's map is still open");
        }

        static TerrainMap Flat() => new TerrainMap(MapDefinition.Create(512f, 512f, 8f), new FlatHeightSource(10f));

        /// <summary>A save whose map needs no folder (a flat map), with its core.map section at <paramref name="mapVersion"/>.</summary>
        static SaveFile Save(int mapVersion)
        {
            string description = MapStorage.Describe(Flat(), "Flat");
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
            {
                w.Write(true);
                w.Write("Flat");
                w.Write(false);
                w.Write(description);
                w.Write(MapSaveSection.Fingerprint(description));
            }

            var file = new SaveFile { Header = new SaveHeader { Title = "From a newer game", MapName = "Flat" } };
            file.Chunks.Add(new SaveChunk { Id = "core.map", Version = mapVersion, Data = stream.ToArray() });
            return file;
        }
    }
}
