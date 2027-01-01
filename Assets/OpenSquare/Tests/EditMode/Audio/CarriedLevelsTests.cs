using NUnit.Framework;
using OpenSquare.Presentation.Audio;

namespace OpenSquare.Tests
{
    public class CarriedLevelsTests
    {
        [Test]
        public void MoreThanOneLookReadsKeepTheirLevelWhenTheListIsMadeAgain()
        {
            var carried = new CarriedLevels<int>();
            carried.Begin();
            for (int works = 0; works < 500; works++) carried.Keep(works, works % 2 == 0 ? 0.5f : 0f);

            for (int works = 0; works < 500; works++) Assert.That(carried.Of(works), Is.EqualTo(works % 2 == 0 ? 0.5f : 0f));
            Assert.That(carried.Of(500), Is.EqualTo(0f), "a new works");

            carried.Begin();
            carried.Keep(2, 0.25f);
            Assert.That(carried.Of(2), Is.EqualTo(0.25f));
            Assert.That(carried.Of(4), Is.EqualTo(0f), "gone from the last list");
        }
    }
}
