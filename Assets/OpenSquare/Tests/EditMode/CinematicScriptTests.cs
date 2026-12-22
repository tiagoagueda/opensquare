using System.Globalization;
using NUnit.Framework;
using OpenSquare.Core.Cameras;

namespace OpenSquare.Tests
{
    public class CinematicScriptTests
    {
        const string Good = @"
# a short move
key 100 200 90 1500 -10
key 300 200 120 400 0 6     # six seconds later
key 300 500 180 150
loop
city
";

        [Test]
        public void KeysReadWithTheirSecondsAndDefaults()
        {
            CinematicScript s = CinematicScript.Parse(Good);
            Assert.That(s.Errors, Is.Empty);
            Assert.That(s.Steps.Count, Is.EqualTo(3));
            Assert.That(s.Steps[0].Key.X, Is.EqualTo(100f));
            Assert.That(s.Steps[0].Key.Z, Is.EqualTo(200f));
            Assert.That(s.Steps[0].Key.Tilt, Is.EqualTo(-10f));
            Assert.That(s.Steps[1].Gap, Is.EqualTo(6f));
            Assert.That(s.Steps[2].Gap, Is.EqualTo(CinematicPath.DefaultGap));
            Assert.That(s.Steps[2].Key.Tilt, Is.EqualTo(0f));
            Assert.That(s.Duration, Is.EqualTo(6f + CinematicPath.DefaultGap));
            Assert.That(s.Loop, Is.True);
            Assert.That(s.CityRuns, Is.True);
        }

        [Test]
        public void FillPathSpacesTheKeysAndSetsTheGroundHeight()
        {
            CinematicScript s = CinematicScript.Parse(Good);
            var path = new CinematicPath();
            path.Add(new CinematicKey { Distance = 1f });
            s.FillPath(path, (x, z) => x / 10f);
            Assert.That(path.Count, Is.EqualTo(3));
            Assert.That(path.Keys[0].Time, Is.EqualTo(0f));
            Assert.That(path.Keys[1].Time, Is.EqualTo(6f));
            Assert.That(path.Keys[0].Y, Is.EqualTo(10f));
            Assert.That(path.Keys[1].Y, Is.EqualTo(30f));
            Assert.That(path.Loop, Is.True);
        }

        [Test]
        public void FillPathMovesTheKeysByTheOffset()
        {
            CinematicScript s = CinematicScript.Parse(Good);
            var path = new CinematicPath();
            s.FillPath(path, null, 1000f, -50f);
            Assert.That(path.Keys[0].X, Is.EqualTo(1100f));
            Assert.That(path.Keys[0].Z, Is.EqualTo(150f));
        }

        [Test]
        public void ANumberIsReadTheSameInEveryCulture()
        {
            CultureInfo before = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("pt-PT");
                CinematicScript s = CinematicScript.Parse("key 1.5 2.5 0 100\nkey 3 4 0 100 0 2.5");
                Assert.That(s.Errors, Is.Empty);
                Assert.That(s.Steps[0].Key.X, Is.EqualTo(1.5f));
                Assert.That(s.Steps[1].Gap, Is.EqualTo(2.5f));
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
            }
        }

        [TestCase("key 1 2 3", "key needs")]
        [TestCase("key 1 2 3 4 5 6 7", "key needs")]
        [TestCase("key 1 2 north 100\nkey 1 2 3 4", "not a number")]
        [TestCase("key 1 2 3 NaN\nkey 1 2 3 4", "not a number")]
        [TestCase("key 1 2 3 0\nkey 1 2 3 4", "distance must be above zero")]
        [TestCase("key 1 2 3 100\nkey 1 2 3 100 0 0.1", "seconds must be")]
        [TestCase("key 1 2 3 100\nkey 1 2 3 100 0 300", "seconds must be")]
        [TestCase("fly 1 2 3 100", "unknown step")]
        [TestCase("key 1 2 3 100", "at least two")]
        [TestCase("", "at least two")]
        public void ABadFileIsRefusedWithItsReason(string text, string reason)
        {
            CinematicScript s = CinematicScript.Parse(text);
            Assert.That(s.Errors, Is.Not.Empty);
            Assert.That(string.Join("|", s.Errors), Does.Contain(reason));
        }

        [Test]
        public void AnErrorNamesItsLine()
        {
            CinematicScript s = CinematicScript.Parse("key 1 2 3 100\n\nkey oops");
            Assert.That(string.Join("|", s.Errors), Does.Contain("Line 3"));
        }

        [Test]
        public void MoreKeysThanAPathHoldsAreRefused()
        {
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < CinematicPath.MaxKeys + 1; i++)
            {
                text.Append("key ").Append(i).Append(" 0 0 100\n");
            }

            CinematicScript s = CinematicScript.Parse(text.ToString());
            Assert.That(s.Steps.Count, Is.EqualTo(CinematicPath.MaxKeys));
            Assert.That(string.Join("|", s.Errors), Does.Contain("at most"));
        }
    }
}
