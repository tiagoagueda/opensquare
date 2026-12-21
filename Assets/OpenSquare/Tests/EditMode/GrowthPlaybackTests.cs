using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Chronicle;

namespace OpenSquare.Tests
{
    /// <summary>The timelapse's map on maps of every size, its old layout, and its playback (#712).</summary>
    public class GrowthPlaybackTests
    {
        static void Observe(CityGrowth g, int month, float width, float length, params (float x, float z)[] buildings)
        {
            g.Observe(month, buildings.Select(b => b.x).ToArray(), buildings.Select(b => b.z).ToArray(), buildings.Length, width, length);
        }

        [Test]
        public void ABigMapsOuterBuildingsKeepTheirOwnSquares()
        {
            // A 24 by 16 km map: buildings 3 and 6 km out stood on the same edge square when the map was taken as 4 km.
            var g = new CityGrowth();
            Observe(g, 10, 24000f, 16000f, (3000f, 0f), (6000f, 0f), (-11000f, -7500f));
            Assert.That(g.Months[0].Cells, Is.EqualTo(3));
            Assert.That(g.MapWidth, Is.EqualTo(24000f));
            Assert.That(g.MapLength, Is.EqualTo(16000f));
            int a = CityGrowth.CellOf(3000f, 0f, 24000f, 16000f), b = CityGrowth.CellOf(6000f, 0f, 24000f, 16000f);
            Assert.That(a, Is.Not.EqualTo(b));
            Assert.That(a % CityGrowth.Size, Is.LessThan(CityGrowth.Size - 1), "not on the edge");
            (float x, float z) centre = CityGrowth.CentreOf(b, 24000f, 16000f);
            Assert.That(centre.x, Is.EqualTo(6000f).Within(24000f / CityGrowth.Size));
            Assert.That(centre.z, Is.EqualTo(0f).Within(16000f / CityGrowth.Size));
        }

        [Test]
        public void AnotherMapStartsTheRecordAgain()
        {
            var g = new CityGrowth();
            Observe(g, 10, 8000f, 8000f, (0f, 0f));
            Observe(g, 11, 12000f, 8000f, (100f, 0f));
            Assert.That(g.Months.Count, Is.EqualTo(1));
            Assert.That(g.Months[0].Month, Is.EqualTo(11));
        }

        [Test]
        public void TheMapsSizeIsSaved()
        {
            var g = new CityGrowth();
            Observe(g, 5, 8000f, 6000f, (1000f, -2000f));
            var ms = new MemoryStream();
            g.Write(new BinaryWriter(ms));
            var back = new CityGrowth();
            back.Read(new BinaryReader(new MemoryStream(ms.ToArray())));
            Assert.That(back.MapWidth, Is.EqualTo(8000f));
            Assert.That(back.MapLength, Is.EqualTo(6000f));
            Assert.That(back.Frame(5), Is.EqualTo(g.Frame(5)));
        }

        [Test]
        public void ASaveOfTheFirstLayoutStillLoads()
        {
            // Layout 1: 64 squares on a 4 km map, no map size.
            var ms = new MemoryStream();
            var o = new BinaryWriter(ms);
            o.Write(1);
            o.Write(64);
            for (int c = 0; c < 64 * 64; c++) o.Write(c == 64 * 10 + 20 ? (ushort)(300 + 1) : (ushort)0);
            o.Write(1);
            o.Write(300);
            o.Write(1);
            o.Write(4);
            var g = new CityGrowth();
            g.Read(new BinaryReader(new MemoryStream(ms.ToArray())));
            Assert.That(g.MapWidth, Is.EqualTo(4000f));
            Assert.That(g.Months.Count, Is.EqualTo(1));
            Assert.That(g.CellsBuiltBy(300), Is.EqualTo(4), "one old square is four new ones");
            // The old square 20,10 covered x -750 to -687.5 and z -1375 to -1312.5 of the 4 km map.
            Assert.That(g.IsBuilt(CityGrowth.CellOf(-720f, -1340f, 4000f), 300), Is.True);
            Assert.That(g.IsBuilt(CityGrowth.CellOf(-600f, -1340f, 4000f), 300), Is.False);
        }

        [Test]
        public void ADamagedMapSizeIsRefused()
        {
            var g = new CityGrowth();
            Observe(g, 5, 8000f, 6000f, (0f, 0f));
            var ms = new MemoryStream();
            g.Write(new BinaryWriter(ms));
            byte[] bytes = ms.ToArray();
            // The last float is the length: make it negative.
            System.BitConverter.GetBytes(-1f).CopyTo(bytes, bytes.Length - 4);
            Assert.Throws<InvalidDataException>(() => new CityGrowth().Read(new BinaryReader(new MemoryStream(bytes))));
        }

        [Test]
        public void ThePlaybackRunsFromTheFirstMonthToTheLastAndLoops()
        {
            var g = new CityGrowth();
            for (int m = 0; m < 25; m++) Observe(g, 100 + m, 4000f, 4000f, (m * 50f - 600f, 0f));
            var p = new GrowthPlayback();
            Assert.That(p.Month(g), Is.EqualTo(124), "it opens on the city now");
            p.Play();
            Assert.That(p.Month(g), Is.EqualTo(100), "play starts from the first month");
            p.Advance(1f, g.Months.Count);
            Assert.That(p.Month(g), Is.EqualTo(106), "six months a second");
            p.Advance(10f, g.Months.Count);
            Assert.That(p.Progress, Is.EqualTo(1f));
            p.Advance(1f, g.Months.Count);
            Assert.That(p.Progress, Is.EqualTo(1f), "the last frame is held");
            p.Advance(1f, g.Months.Count);
            Assert.That(p.Progress, Is.EqualTo(0f), "then it loops");

            p.Loop = false;
            p.Seek(1f);
            Assert.That(p.Playing, Is.False);
            p.Play();
            p.Advance(5f, g.Months.Count);
            p.Advance(GrowthPlayback.HoldSeconds + 0.1f, g.Months.Count);
            Assert.That(p.Playing, Is.False, "a single playback stops at the end");
        }

        [Test]
        public void ALongRecordPlaysInTwentySeconds()
        {
            Assert.That(GrowthPlayback.MonthsPerSecond(24), Is.EqualTo(GrowthPlayback.MinMonthsPerSecond));
            Assert.That(GrowthPlayback.MonthsPerSecond(1200), Is.EqualTo(60f));
        }

        [Test]
        public void NewGrowthIsBrightAndFades()
        {
            var g = new CityGrowth();
            Observe(g, 100, 4000f, 4000f, (0f, 0f));
            Observe(g, 106, 4000f, 4000f, (0f, 0f), (500f, 500f));
            int old = CityGrowth.CellOf(0f, 0f, 4000f), young = CityGrowth.CellOf(500f, 500f, 4000f);
            Assert.That(GrowthPlayback.Freshness(g, young, 105), Is.EqualTo(0), "not built yet");
            Assert.That(GrowthPlayback.Freshness(g, young, 106), Is.EqualTo(255));
            Assert.That(GrowthPlayback.Freshness(g, old, 106), Is.LessThan(255).And.GreaterThan(1));
            Assert.That(GrowthPlayback.Freshness(g, old, 100 + GrowthPlayback.FreshMonths), Is.EqualTo(1), "long built");
            Assert.That(GrowthPlayback.Colour(0), Is.EqualTo(0u));
            Assert.That(GrowthPlayback.Colour(255), Is.EqualTo(0xFF8A1Eu));
            Assert.That(GrowthPlayback.Colour(1), Is.EqualTo(0xC8B89Au));
            var frame = new byte[CityGrowth.Size * CityGrowth.Size];
            Assert.That(GrowthPlayback.Frame(g, 106, frame), Is.EqualTo(2));
            Assert.That(GrowthPlayback.Frame(g, 100, frame), Is.EqualTo(1));
        }

        [Test]
        public void TheRecordedMonthIsFoundForAnyMonth()
        {
            var g = new CityGrowth();
            Observe(g, 100, 4000f, 4000f, (0f, 0f));
            Observe(g, 103, 4000f, 4000f, (0f, 0f), (10f, 10f));
            Assert.That(g.MonthOf(102).Month, Is.EqualTo(100));
            Assert.That(g.MonthOf(103).Buildings, Is.EqualTo(2));
            Assert.That(g.MonthOf(50).Month, Is.EqualTo(100));
        }
    }
}
