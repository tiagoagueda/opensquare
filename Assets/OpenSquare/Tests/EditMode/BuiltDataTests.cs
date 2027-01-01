using NUnit.Framework;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests
{
    /// <summary>What tells two players' maps of one place apart (issue #1819). Pure: runs in .NET too.</summary>
    public class BuiltDataTests
    {
        static string Hash(string climate, float width, params float[] ring)
        {
            var data = new BuiltData();
            data.Add(climate);
            data.Add(width);
            var pond = new WaterPond();
            pond.Rings.Add(ring);
            data.Add(new[] { pond });
            return data.ToString();
        }

        static readonly float[] s_Bank = { -900f, -40f, 900f, -40f, 900f, 40f, -900f, 40f, -900f, -40f };
        static readonly float[] s_Coast = { -5000f, 300f, 0f, 310f, 5000f, 300f };

        // A small map's whole data; each test changes one thing.
        static string All(float[] bank = null, float[] coast = null, byte cell = 3, string town = "Vila", double mean = 12.5, float wall = 30f,
            float corner = 20f, string layer = "cover", bool background = false, float ele = float.NaN, params float[][] more)
        {
            var data = new BuiltData();
            var rings = new System.Collections.Generic.List<float[]> { bank ?? s_Bank };
            rings.AddRange(more);
            data.Add(new[] { ((System.Collections.Generic.IReadOnlyList<float[]>)rings, true, false, ele, true) }, -1000f, -1000f, 1000f, 1000f);
            data.AddLines(new[] { coast ?? s_Coast }, -1000f, -1000f, 1000f, 1000f);
            var cells = new byte[16];
            cells[5] = cell;
            var tiles = new System.Collections.Generic.List<(int, int, byte[])> { (1, 0, cells), (0, 2, new byte[] { 1 }) };
            if (background) tiles.Insert(0, (7, 7, new byte[16]));
            else tiles.Reverse();
            data.AddLayer(layer, 4, 0, tiles);
            data.Add(town);
            data.AddRiverMean("Tejo", 1f, 2f, mean);
            data.Add(new[] { new MapDamSite { OsmId = 5, Kind = "dam", Xs = new[] { 0f, wall }, Zs = new[] { 0f, 0f }, FullLevel = 71.3f } });
            data.Add(new[] { new RealPlot { Id = 9, Ring = new[] { 0f, 0f, corner, 0f, corner, 30f, 0f, 0f } } });
            return data.ToString();
        }

        [Test]
        public void WhatIsMappedCountsPieceByPiece()
        {
            string one = All();
            Assert.That(All(), Is.EqualTo(one), "the same data");
            Assert.That(one, Is.EqualTo("2-9d7c25af070e6cc5"), "the same on every machine");
            Assert.That(All(background: true), Is.EqualTo(one), "tiles in another order, and one of nothing but the background");
            var others = new System.Collections.Generic.Dictionary<string, string>
            {
                ["a riverbank"] = All(new[] { -900f, -40f, 900f, -45f, 900f, 40f, -900f, 40f, -900f, -40f }),
                ["an island"] = All(more: new[] { new[] { 0f, 0f, 9f, 0f, 9f, 9f, 0f, 0f } }),
                ["a coastline"] = All(coast: new[] { -5000f, 300f, 0f, 320f, 5000f, 300f }),
                ["a cell"] = All(cell: 4),
                ["a layer"] = All(layer: "landuse"),
                ["a municipality"] = All(town: "Aldeia"),
                ["a mean flow"] = All(mean: 13),
                ["an untagged flow"] = All(mean: double.NaN),
                ["a dam"] = All(wall: 31f),
                ["a plot"] = All(corner: 21f),
                ["a lake's level"] = All(ele: 12f),
            };
            foreach (System.Collections.Generic.KeyValuePair<string, string> other in others) Assert.That(other.Value, Is.Not.EqualTo(one), other.Key);
            Assert.That(others.Values, Is.Unique);
        }

        [Test]
        public void OutlinesCountAsDrawnOnTheMap()
        {
            string one = All();
            Assert.That(All(new[] { 900f, 40f, -900f, 40f, -900f, -40f, 900f, -40f, 900f, 40f }), Is.EqualTo(one), "begun at another corner, the same way round");
            Assert.That(All(new[] { -900f, -40f, -900f, 40f, 900f, 40f, 900f, -40f }), Is.EqualTo(one), "the other way round, not closed");
            Assert.That(All(new[] { -900f, -40.0001f, 900f, -40f, 900f, 40f, -900f, 40f, -900f, -40.0001f }), Is.EqualTo(one), "a last digit");
            Assert.That(All(coast: new[] { 5000f, 300f, 0f, 310f, -5000f, 300f, -9000f, 700f }), Is.EqualTo(one), "a coast that goes on elsewhere");
        }

        [Test]
        public void NumbersThatAreNoneOrTooBigAreTheSameEverywhere()
        {
            string Of(float v)
            {
                var data = new BuiltData();
                data.Add(v);
                return data.ToString();
            }

            Assert.That(Of(float.NaN), Is.Not.EqualTo(Of(0f)));
            Assert.That(Of(float.PositiveInfinity), Is.EqualTo(Of(1e30f)));
        }

        [Test]
        public void AMapOfTheFirstReleaseIsTheSamePlace()
        {
            const string Old = "{\n \"Name\": \"Tokyo\",\n \"TimeZone\": \"Etc/GMT-9\",\n \"Climate\": \"\",\n \"Territory\": \"\",\n \"Layers\": \"water\"\n}";
            const string New = "{\n \"Name\": \"Tokyo\",\n \"TimeZone\": \"Asia/Tokyo\",\n \"Climate\": \"\",\n \"Hazards\": \"\",\n \"Territory\": \"\",\n \"Layers\": \"water\",\n \"Data\": \"2-a\"\n}";
            Assert.That(BuiltData.DiffersInDataOnly(New, Old), Is.True);
            Assert.That(BuiltData.DiffersInDataOnly(New.Replace("Tokyo\",\n \"T", "Osaka\",\n \"T"), Old), Is.False, "another map");
            Assert.That(BuiltData.DiffersInDataOnly(New.Replace("\"Hazards\": \"\"", "\"Hazards\": \"quiet\""), Old), Is.False, "other hazards chosen");
        }

        [Test]
        public void ClimateRiversAndLakesCount()
        {
            string one = Hash("{\n}", 25f, 1f, 2f, 3f, 4f);
            Assert.That(one, Is.EqualTo("2-698c696ad802ec8c"), "the same on every machine");
            Assert.That(Hash("{\r\n}", 25f, 1f, 2f, 3f, 4f), Is.EqualTo(one), "line endings do not count");
            Assert.That(Hash("{\n}", 25f, 1.0000001f, 2f, 3f, 4f), Is.EqualTo(one), "nor a last digit");
            Assert.That(Hash("{ }", 25f, 1f, 2f, 3f, 4f), Is.Not.EqualTo(one));
            Assert.That(Hash("{\n}", 26f, 1f, 2f, 3f, 4f), Is.Not.EqualTo(one));
            Assert.That(Hash("{\n}", 25f, 1f, 2f, 3f, 5f), Is.Not.EqualTo(one));
        }

        [Test]
        public void TwoMapsOfOnePlaceDifferInTheirDataOnly()
        {
            string Map(string name, string data) => "{\r\n    \"Name\": \"" + name + "\",\r\n    \"Layers\": \"water\"" +
                                                   (data == null ? "" : ",\r\n    \"Data\": \"" + data + "\"") + "\r\n}";
            Assert.That(BuiltData.DiffersInDataOnly(Map("Delhi", "1-a"), Map("Delhi", "1-b")), Is.True);
            Assert.That(BuiltData.DiffersInDataOnly(Map("Delhi", null), Map("Delhi", "1-b")), Is.True, "one built before");
            Assert.That(BuiltData.DiffersInDataOnly(Map("Delhi", "1-a"), Map("Delhi", "1-a")), Is.False, "the same map");
            Assert.That(BuiltData.DiffersInDataOnly(Map("Delhi", "1-a"), Map("Delhi", "1-a").Replace("\r", "")), Is.False);
            Assert.That(BuiltData.DiffersInDataOnly(Map("Delhi", "1-a"), Map("Mumbai", "1-b")), Is.False, "another place");
            Assert.That(BuiltData.DiffersInDataOnly(null, Map("Delhi", "1-a")), Is.False);
        }
    }
}
