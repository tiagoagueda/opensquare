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

        [Test]
        public void ClimateRiversAndLakesCount()
        {
            string one = Hash("{\n}", 25f, 1f, 2f, 3f, 4f);
            Assert.That(one, Is.EqualTo("1-698c696ad802ec8c"), "the same on every machine");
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
