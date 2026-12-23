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

        [Test]
        public void TheTerrainChoicesFollowTheLayout()
        {
            // Issue #960: scale, base elevation, coast and river width after the mountains.
            ProceduralSettings s = ProceduralSettings.Fresh(3);
            Assert.That(MapLayoutSpec.TryParse(new[] { "any", "", "", "", "", "2500", "400", "cliffs", "wide" }, 0, ref s, out string error), Is.True, error);
            Assert.That(s.FeatureSize, Is.EqualTo(2500f));
            Assert.That(s.BaseElevation, Is.EqualTo(400f));
            Assert.That(s.Coast, Is.EqualTo(CoastKind.Cliffs));
            Assert.That(s.Rivers, Is.EqualTo(RiverSize.Wide));
            Assert.That(s.Shape, Is.EqualTo(ProceduralSettings.CurrentShape), "the generator is kept");
            Assert.That(MapLayoutSpec.TryParse(new[] { "any", "", "", "", "", "", "", "inlets", "water" }, 0, ref s, out error), Is.True, error);
            Assert.That((s.Coast, s.Rivers, s.FeatureSize), Is.EqualTo((CoastKind.Inlets, RiverSize.WithWater, 2500f)));

            ProceduralSettings before = s;
            Assert.That(MapLayoutSpec.TryParse(new[] { "any", "", "", "", "", "", "", "fjord" }, 0, ref s, out error), Is.False);
            Assert.That(error, Does.Contain("coast").And.Contain("cliffs"));
            Assert.That(MapLayoutSpec.TryParse(new[] { "any", "", "", "", "", "", "", "", "huge" }, 0, ref s, out error), Is.False);
            Assert.That(error, Does.Contain("rivers"));
            Assert.That(MapLayoutSpec.TryParse(new[] { "any", "", "", "", "", "big" }, 0, ref s, out error), Is.False);
            Assert.That(error, Does.Contain("scale"));
            Assert.That(s.Coast, Is.EqualTo(before.Coast), "a refused part changes nothing");
        }

        [Test]
        public void HowWoodedComesAfterTheRiverWidth()
        {
            // Issue #956: bare, some or much, after the rivers.
            ProceduralSettings s = ProceduralSettings.Fresh(3);
            Assert.That(s.Woods, Is.EqualTo(WoodsAmount.Some), "a new map has some woods");
            Assert.That(ProceduralSettings.Default(3).Woods, Is.EqualTo(WoodsAmount.Bare), "maps made before stay bare");
            Assert.That(MapLayoutSpec.TryParse(new[] { "any", "", "", "", "", "", "", "", "", "much" }, 0, ref s, out string error), Is.True, error);
            Assert.That(s.Woods, Is.EqualTo(WoodsAmount.Much));
            Assert.That(MapLayoutSpec.TryParse(new[] { "any", "", "", "", "", "", "", "", "", "bare" }, 0, ref s, out error), Is.True, error);
            Assert.That(s.Woods, Is.EqualTo(WoodsAmount.Bare));
            Assert.That(MapLayoutSpec.TryParse(new[] { "any", "", "", "", "", "", "", "", "", "jungle" }, 0, ref s, out error), Is.False);
            Assert.That(error, Does.Contain("woods").And.Contain("some"));
            s.Woods = (WoodsAmount)9;
            Assert.That(MapLayoutSpec.Clean(s).Woods, Is.EqualTo(WoodsAmount.Some), "a remembered choice not known goes back to some");
        }

        [Test]
        public void HowManyReservesComesAfterTheWoods()
        {
            // Issue #956: none, a few or many, after the woods; a few on a new map and on the page, none on maps made before.
            ProceduralSettings s = ProceduralSettings.Fresh(3);
            Assert.That(s.Reserves, Is.EqualTo(ReserveAmount.AFew), "a new map has a few reserves");
            Assert.That(ProceduralSettings.PageDefault(3).Reserves, Is.EqualTo(ReserveAmount.AFew));
            Assert.That(ProceduralSettings.PageDefault(3).Woods, Is.EqualTo(WoodsAmount.Some));
            Assert.That(ProceduralSettings.Default(3).Reserves, Is.EqualTo(ReserveAmount.None), "maps made before have none");
            Assert.That(MapLayoutSpec.TryParse(new[] { "any", "", "", "", "", "", "", "", "", "", "many" }, 0, ref s, out string error), Is.True, error);
            Assert.That(s.Reserves, Is.EqualTo(ReserveAmount.Many));
            Assert.That(MapLayoutSpec.TryParse(new[] { "any", "", "", "", "", "", "", "", "", "", "none" }, 0, ref s, out error), Is.True, error);
            Assert.That(s.Reserves, Is.EqualTo(ReserveAmount.None));
            Assert.That(MapLayoutSpec.TryParse(new[] { "any", "", "", "", "", "", "", "", "", "", "few" }, 0, ref s, out error), Is.True, error);
            Assert.That(s.Reserves, Is.EqualTo(ReserveAmount.AFew));
            Assert.That(MapLayoutSpec.TryParse(new[] { "any", "", "", "", "", "", "", "", "", "", "all" }, 0, ref s, out error), Is.False);
            Assert.That(error, Does.Contain("reserves").And.Contain("few"));
            s.Reserves = (ReserveAmount)9;
            Assert.That(MapLayoutSpec.Clean(s).Reserves, Is.EqualTo(ReserveAmount.AFew), "a remembered choice not known goes back to a few");
        }

        [Test]
        public void RememberedTerrainChoicesAreBroughtWithinTheRanges()
        {
            ProceduralSettings s = ProceduralSettings.Default(9);
            s.FeatureSize = 50000f;
            s.BaseElevation = -20f;
            s.Coast = (CoastKind)9;
            s.Rivers = (RiverSize)9;
            s.Shape = 99;
            ProceduralSettings c = MapLayoutSpec.Clean(s);
            Assert.That(c.FeatureSize, Is.EqualTo(ProceduralSettings.MaxFeatureSize));
            Assert.That(c.BaseElevation, Is.EqualTo(0f));
            Assert.That(c.Coast, Is.EqualTo(CoastKind.Beach));
            Assert.That(c.Rivers, Is.EqualTo(RiverSize.WithWater));
            Assert.That(c.Shape, Is.EqualTo(ProceduralSettings.CurrentShape));
            s.BaseElevation = float.PositiveInfinity;
            Assert.That(MapLayoutSpec.Clean(s).BaseElevation, Is.EqualTo(0f));
        }

        [Test]
        public void LandformsAndTheClimateComeLast()
        {
            // Issue #961: after the woods and the reserves.
            string[] Parts(string landforms, string climate) => new[] { "8000", "8000", "7", "any", "", "", "", "", "", "", "", "", "", "", landforms, climate };
            ProceduralSettings s = ProceduralSettings.Default(1);
            Assert.That(MapLayoutSpec.TryParse(Parts("on", "desert"), 3, ref s, out string error), Is.True, error);
            Assert.That(s.Landforms, Is.EqualTo(LandformsChoice.On));
            Assert.That(MapLayoutSpec.TryParseClimate(Parts("on", "desert"), 3, out string climate, out error), Is.True, error);
            Assert.That(climate, Is.EqualTo("desert"));
            Assert.That(MapLayoutSpec.TryParse(Parts("off", ""), 3, ref s, out error), Is.True, error);
            Assert.That(s.Landforms, Is.EqualTo(LandformsChoice.Off));
            Assert.That(MapLayoutSpec.TryParseClimate(new[] { "8000", "8000", "7", "any" }, 3, out climate, out _), Is.True);
            Assert.That(climate, Is.Null, "left out: the map's default");
            Assert.That(MapLayoutSpec.TryParse(Parts("some", ""), 3, ref s, out error), Is.False);
            Assert.That(error, Does.Contain("landforms"));
            Assert.That(MapLayoutSpec.TryParse(Parts("on", "lunar"), 3, ref s, out error), Is.False);
            Assert.That(error, Does.Contain("climate").And.Contain("desert"));
            Assert.That(s.Landforms, Is.EqualTo(LandformsChoice.Off), "a refused layout changes nothing");
        }

        [Test]
        public void OldSettingsKeepTheOldGeneratorAndNewOnesTheCurrent()
        {
            Assert.That(ProceduralSettings.Default(4).Shape, Is.EqualTo(0), "maps made before keep their ground");
            Assert.That(ProceduralSettings.Fresh(4).Shape, Is.EqualTo(ProceduralSettings.CurrentShape));
            Assert.That(MapLayoutSpec.Clean(ProceduralSettings.Default(4)).Shape, Is.EqualTo(0));
            ProceduralSettings fresh = ProceduralSettings.Fresh(4);
            Assert.That((fresh.Coast, fresh.Rivers, fresh.BaseElevation), Is.EqualTo((CoastKind.Beach, RiverSize.WithWater, 0f)), "every new choice starts at its old meaning");
        }

        [Test]
        public void TheRiverWidthChoiceSetsTheRiversWidths()
        {
            ProceduralSettings s = ProceduralSettings.Fresh(1);
            s.SeaShare = 0.5f;
            Assert.That(MapLayouts.RiverWidth(s), Is.EqualTo(MapLayouts.RiverWidth(0.5f)), "from the water level, as before");
            s.Rivers = RiverSize.Narrow;
            float narrow = MapLayouts.RiverWidth(s), narrowSource = MapLayouts.DrainageSourceWidth(s);
            s.Rivers = RiverSize.Medium;
            float medium = MapLayouts.RiverWidth(s), mediumSource = MapLayouts.DrainageSourceWidth(s);
            s.Rivers = RiverSize.Wide;
            Assert.That(narrow, Is.LessThan(medium));
            Assert.That(medium, Is.LessThan(MapLayouts.RiverWidth(s)));
            Assert.That(narrowSource, Is.LessThan(mediumSource));
            Assert.That(mediumSource, Is.LessThan(MapLayouts.DrainageSourceWidth(s)));
            s.SeaShare = 1f;
            Assert.That(MapLayouts.RiverWidth(s), Is.EqualTo(160f), "the choice, whatever the water level");
            Assert.That(MapLayouts.JoinedRiverWidth(s, 4), Is.EqualTo(320f));
            Assert.That(MapLayouts.DrainageRiverWidth(s, 1e6f, 1e6f), Is.EqualTo(MapLayouts.DrainageSourceWidth(s)));
            Assert.That(MapLayouts.DrainageRiverWidth(s, 4e6f, 1e6f), Is.EqualTo(2f * MapLayouts.DrainageSourceWidth(s)));
            Assert.That(MapLayouts.DrainageRiverWidth(s, 1e9f, 1e6f), Is.EqualTo(4f * MapLayouts.DrainageSourceWidth(s)), "at most four times");
        }
    }
}
