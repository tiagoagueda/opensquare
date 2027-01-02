using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Stations of the network diagram put in place by hand, and what is under the pointer (issue #675).</summary>
    public class DiagramPlacesTests
    {
        static NetworkDiagram Cross(DiagramPlaces places = null)
        {
            var stops = new[]
            {
                new DiagramStop(1, -2000, 0), new DiagramStop(2, 0, 0), new DiagramStop(3, 2000, 0),
                new DiagramStop(4, 0, 2000), new DiagramStop(5, 0, -2000),
            };
            var lines = new[] { new DiagramLine(7, new long[] { 1, 2, 3, 2 }), new DiagramLine(8, new long[] { 4, 2, 5, 2 }) };
            return NetworkDiagram.Build(stops, lines, places?.Places);
        }

        static DiagramStation At(NetworkDiagram d, long key) => d.Stations.First(s => s.Keys.Contains(key));

        [Test]
        public void ADraggedStationStaysWhereItWasPut()
        {
            NetworkDiagram before = Cross();
            DiagramStation end = At(before, 3);
            Assert.That(end.Pinned, Is.False);
            var places = new DiagramPlaces();
            float x = (float)System.Math.Round(end.X) + 3f, y = (float)System.Math.Round(end.Y) + 2f;
            (float px, float pz) = before.PlaceOf(x + 0.3f, y - 0.2f);
            Assert.That(places.Set(places.KeyOf(end), px, pz), Is.True);
            DiagramStation after = At(Cross(places), 3);
            Assert.That(after.Pinned, Is.True);
            Assert.That((after.X, after.Y), Is.EqualTo((x, y)), "in the cell nearest where it was let go");
            Assert.That(places.Release(3), Is.True);
            DiagramStation back = At(Cross(places), 3);
            Assert.That((back.X, back.Y, back.Pinned), Is.EqualTo((end.X, end.Y, false)), "let go, the layout is as before");
        }

        [Test]
        public void AStationKeepsTheKeyItsPlaceIsUnder()
        {
            var places = new DiagramPlaces();
            var station = new DiagramStation();
            station.Keys.AddRange(new long[] { 10, 20, 30 });
            Assert.That(places.KeyOf(station), Is.EqualTo(10));
            places.Set(20, 100f, 100f);
            Assert.That(places.KeyOf(station), Is.EqualTo(20), "a stop with a place joined it");
        }

        [Test]
        public void PlacesSurviveWritingAndReading()
        {
            var places = new DiagramPlaces();
            places.Set(long.MaxValue - 5, -1234.5f, 99f);
            places.Set(3, 10f, 20f);
            var ms = new MemoryStream();
            places.Write(new BinaryWriter(ms));
            ms.Position = 0;
            var back = new DiagramPlaces();
            back.Set(77, 1f, 1f);
            uint version = back.Version;
            back.Read(new BinaryReader(ms), DiagramPlaces.SaveVersion);
            Assert.That(back.Places, Is.EqualTo(places.Places));
            Assert.That(back.Version, Is.Not.EqualTo(version), "the panel draws again");
        }

        [Test]
        public void OnlyRealPlacesAndNotTooManyAreTaken()
        {
            var places = new DiagramPlaces();
            Assert.That(places.Set(1, float.NaN, 0f), Is.False);
            Assert.That(places.Set(1, 0f, float.PositiveInfinity), Is.False);
            Assert.That(places.Set(1, DiagramPlaces.MaxMetres * 2f, 0f), Is.False);
            for (int i = 0; i < DiagramPlaces.MaxPlaces; i++) Assert.That(places.Set(i, i, 0f), Is.True);
            Assert.That(places.Set(-1, 0f, 0f), Is.False, "full");
            Assert.That(places.Set(5, 1f, 1f), Is.True, "one that is there may still move");
            uint version = places.Version;
            Assert.That(places.Set(5, 1f, 1f) && places.Version == version, Is.True, "nothing changed");
            var ms = new MemoryStream();
            new BinaryWriter(ms).Write(DiagramPlaces.MaxPlaces + 1);
            ms.Position = 0;
            Assert.Throws<InvalidDataException>(() => places.Read(new BinaryReader(ms), 1));
        }

        [Test]
        public void ThePointerFindsStationsAndLines()
        {
            NetworkDiagram d = Cross();
            DiagramStation hub = At(d, 2), end = At(d, 3);
            Assert.That(d.Stations[DiagramPicking.Station(d, hub.X + 0.2f, hub.Y, 0.4f)], Is.SameAs(hub));
            float mx = (hub.X + end.X) / 2f, my = (hub.Y + end.Y) / 2f;
            Assert.That(DiagramPicking.Station(d, mx, my, 0.4f), Is.EqualTo(-1));
            var strokes = d.Strokes(0.2f);
            Assert.That(DiagramPicking.Line(strokes, mx, my + 0.1f, 0.3f), Is.EqualTo(7));
            Assert.That(DiagramPicking.Line(strokes, mx, my + 5f, 0.3f), Is.EqualTo(-1));
            Assert.That(DiagramPicking.Station(null, 0f, 0f, 1f), Is.EqualTo(-1));
            Assert.That(DiagramPicking.Line(null, 0f, 0f, 1f), Is.EqualTo(-1));
        }

        [Test]
        public void ManyLinesOnOneWayKeepToTheirWay()
        {
            Assert.That(NetworkDiagram.Gap(1, 0.2f), Is.Zero);
            Assert.That(NetworkDiagram.Gap(3, 0.2f), Is.EqualTo(0.2f));
            Assert.That(NetworkDiagram.Gap(41, 0.2f) * 40, Is.EqualTo(NetworkDiagram.WidestBundle).Within(1e-4f));
        }

        [Test]
        public void NamesCoverNeitherEachOtherNorAStation()
        {
            DiagramLabels.Label At(float x, float y) => new DiagramLabels.Label { X = x, Y = y, Reach = 5f, Width = 80f, Height = 14f };
            var labels = new[] { At(100, 100), At(130, 100), At(100, 118), At(100, 82), At(400, 100) };
            DiagramLabels.Place(labels);
            Assert.That(labels[0].Shown && labels[0].Left < 100f, Is.True, "a station stands on its right, so left");
            Assert.That(labels[4].Shown && labels[4].Left > 400f, Is.True, "right where there is room");
            for (int i = 0; i < labels.Length; i++)
            {
                if (!labels[i].Shown) continue;
                for (int k = 0; k < labels.Length; k++)
                {
                    if (k == i) continue;
                    Assert.That(Overlap(labels[i], labels[k].X - 5f, labels[k].Y - 5f, 10f, 10f), Is.False, $"{i} covers station {k}");
                    if (labels[k].Shown) Assert.That(Overlap(labels[i], labels[k].Left, labels[k].Top, labels[k].Width, labels[k].Height), Is.False, $"{i} covers name {k}");
                }
            }
        }

        [Test]
        public void ANamesRoomGrowsWithTheTextSize()
        {
            DiagramLabels.Label small = DiagramLabels.Named(0f, 0f, 5f, 10, 11f);
            Assert.That(small.Width, Is.EqualTo(66f).Within(1e-3f));
            Assert.That(small.Height, Is.EqualTo(14f).Within(1e-3f));
            DiagramLabels.Label large = DiagramLabels.Named(0f, 0f, 5f, 10, 22f);
            Assert.That(large.Width, Is.EqualTo(128f).Within(1e-3f));
            Assert.That(large.Height, Is.EqualTo(28f).Within(1e-3f));
        }

        static bool Overlap(in DiagramLabels.Label a, float left, float top, float width, float height) =>
            a.Left < left + width && a.Left + a.Width > left && a.Top < top + height && a.Top + a.Height > top;
    }
}
