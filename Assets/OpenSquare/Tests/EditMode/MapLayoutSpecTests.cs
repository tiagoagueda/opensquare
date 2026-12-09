using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The layout of an invented map as remembered and as given to <c>-osnewmap</c> (issue #892), Unity-free.</summary>
    public class MapLayoutSpecTests
    {
        [Test]
        public void FourLettersSetTheSidesInTheOrderNorthEastSouthWest()
        {
            ProceduralSettings s = ProceduralSettings.Default(5);
            Assert.That(MapLayoutSpec.TryParse(new[] { "srlm", "lake", "0.4", "120", "800" }, 0, ref s, out string error), Is.True, error);
            Assert.That(s.Layout, Is.EqualTo(MapLayout.Sides));
            Assert.That((s.North, s.East, s.South, s.West), Is.EqualTo((SideKind.Sea, SideKind.River, SideKind.Land, SideKind.Mountains)));
            Assert.That(s.Middle, Is.EqualTo(MiddleKind.Lake));
            Assert.That(s.SeaShare, Is.EqualTo(0.4f));
            Assert.That(s.HillHeight, Is.EqualTo(120f));
            Assert.That(s.MountainHeight, Is.EqualTo(800f));
            Assert.That(s.Seed, Is.EqualTo(5u));
        }

        [Test]
        public void AnyKeepsTheNoiseLayoutAndMissingPartsKeepTheirDefaults()
        {
            ProceduralSettings s = ProceduralSettings.Default(1);
            Assert.That(MapLayoutSpec.TryParse(new[] { "any" }, 0, ref s, out _), Is.True);
            Assert.That(s.Layout, Is.EqualTo(MapLayout.Any));
            Assert.That(s.HillHeight, Is.EqualTo(ProceduralSettings.Default(1).HillHeight));
            Assert.That(MapLayoutSpec.TryParse(new string[0], 0, ref s, out _), Is.True);
        }

        [Test]
        public void ABadPartIsRefusedWithItsReasonAndChangesNothing()
        {
            ProceduralSettings s = ProceduralSettings.Default(1);
            Assert.That(MapLayoutSpec.TryParse(new[] { "sxl" }, 0, ref s, out string error), Is.False);
            Assert.That(error, Does.Contain("sides"));
            Assert.That(MapLayoutSpec.TryParse(new[] { "ssss", "pond" }, 0, ref s, out error), Is.False);
            Assert.That(MapLayoutSpec.TryParse(new[] { "ssss", "lake", "wet" }, 0, ref s, out error), Is.False);
            Assert.That(s.Layout, Is.EqualTo(MapLayout.Any));
        }

        [Test]
        public void RememberedGroundIsBroughtWithinTheRanges()
        {
            ProceduralSettings s = ProceduralSettings.Default(9);
            s.Layout = (MapLayout)7;
            s.North = (SideKind)9;
            s.Middle = (MiddleKind)3;
            s.SeaShare = 4f;
            s.HillHeight = -5f;
            s.MountainHeight = float.NaN;
            ProceduralSettings c = MapLayoutSpec.Clean(s);
            Assert.That(c.Layout, Is.EqualTo(MapLayout.Any));
            Assert.That(c.North, Is.EqualTo(SideKind.Land));
            Assert.That(c.Middle, Is.EqualTo(MiddleKind.Land));
            Assert.That(c.SeaShare, Is.EqualTo(1f));
            Assert.That(c.HillHeight, Is.EqualTo(0f));
            Assert.That(c.MountainHeight, Is.EqualTo(ProceduralSettings.Default(9).MountainHeight));
        }
    }
}
