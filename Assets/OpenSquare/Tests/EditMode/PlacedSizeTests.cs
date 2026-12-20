using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Simulation.Assets;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Each painted tree's size (issue #698) as commands send it and saves keep it: a size beyond 15 % of the
    /// model's, from a peer or a damaged save, is refused or brought back within the spread.
    /// </summary>
    public class PlacedSizeTests
    {
        static PlaceAssetsCommand Place(params float[] sizes) =>
            new PlaceAssetsCommand("p/tree", new[] { new float2(1f, 2f), new float2(5f, 2f) }, new[] { 0f, 90f }) { Sizes = sizes };

        [Test]
        public void APeersSizesAreCheckedAgainstTheSpread()
        {
            Assert.That(Place(null).Validate(), Is.Null, "none: the model's own size");
            Assert.That(Place(0.85f, 1.15f).Validate(), Is.Null);
            Assert.That(Place(1f).Validate(), Is.Not.Null, "one size for two trees");
            Assert.That(Place(1f, 40f).Validate(), Is.Not.Null, "a giant");
            Assert.That(Place(0f, 1f).Validate(), Is.Not.Null, "a tree of no size");
            Assert.That(Place(float.NaN, 1f).Validate(), Is.Not.Null);
        }

        static float RoundTrip(float size)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) w.Write(size);
            stream.Position = 0;
            using var r = new BinaryReader(stream);
            return PlacedAssetSaveSection.ReadSize(r);
        }

        [Test]
        public void ASavedSizeIsReadBackAndAHostileOneBroughtWithinTheSpread()
        {
            Assert.That(RoundTrip(1.07f), Is.EqualTo(1.07f).Within(1e-6f));
            Assert.That(RoundTrip(1000f), Is.EqualTo(1.15f));
            Assert.That(RoundTrip(-3f), Is.EqualTo(0.85f));
            Assert.That(RoundTrip(float.NaN), Is.EqualTo(1f));
            Assert.That(new PlacedAsset().SizeFactor, Is.EqualTo(1f), "an asset from an older save is its model's size");
            Assert.That(new PlacedAsset { Size = 0.9f }.SizeFactor, Is.EqualTo(0.9f));
        }
    }
}
