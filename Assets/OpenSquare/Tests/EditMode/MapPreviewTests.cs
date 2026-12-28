using System.Linq;
using System.Threading;
using NUnit.Framework;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.UI;
using UnityEngine.UIElements;

namespace OpenSquare.Tests
{
    /// <summary>The New game page's look at a generated map before it is played (issue #1822).</summary>
    public class MapPreviewTests
    {
        static MapPreview Make(ProceduralSettings s, string climate = null, float side = 8000f) =>
            MapPreview.Make(side, side, s, climate, null, 128, CancellationToken.None);

        static int Differences(MapCreation.PreviewImage a, MapCreation.PreviewImage b)
        {
            int n = 0;
            for (int c = 0; c < a.Pixels.Length; c++) if (!a.Pixels[c].Equals(b.Pixels[c])) n++;
            return n;
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ThePictureShowsWoodsReservesAndTheRoad()
        {
            ProceduralSettings bare = ProceduralSettings.Fresh(2026), some = bare, many = bare;
            bare.Woods = WoodsAmount.Bare;
            some.Reserves = ReserveAmount.None;
            many.Reserves = ReserveAmount.Many;
            MapPreview a = Make(bare), b = Make(some), c = Make(many);
            Assert.That(Differences(a.Image, b.Image), Is.GreaterThan(0), "woods");
            Assert.That(Differences(b.Image, c.Image), Is.GreaterThan(0), "nature reserves");
            Assert.That(Differences(Make(some).Image, b.Image), Is.EqualTo(0), "the same choices, the same picture");
            Assert.That(b.Survey.DryShare, Is.InRange(0.25, 1.0));
            Assert.That(b.Survey.Problems, Is.EqualTo(MapProblem.None), "the quick start's map");
            OutsideRoadPlan road = b.FindRoad(CancellationToken.None);
            Assert.That(road, Is.Not.Null);
            Assert.That(Differences(b.WithRoad(road), b.Image), Is.GreaterThan(60), "the road out");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ThePlanOfThePictureIsThePlanOfTheMap()
        {
            ProceduralSettings s = ProceduralSettings.Fresh(11);
            using TerrainMap map = MapCreation.Generate(8000f, 8000f, 8f, s, "desert");
            var pictured = new Core.Terrain.Layers.GeneratedLandUseSource(MapDefinition.Create(8000f, 8000f), new ProceduralHeightSource(s, LandformSet.ForNewMap(s, "desert")), "desert");
            int same = 0, all = 0;
            for (float z = -3950f; z < 4000f; z += 130f)
            for (float x = -3950f; x < 4000f; x += 130f)
            {
                all++;
                if (pictured.CoverAt(x, z) == map.GeneratedCover.CoverAt(x, z)) same++;
            }

            Assert.That(same / (float)all, Is.GreaterThan(0.97f), "but for the rock at its edges, reckoned from coarser ground");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheDiceGiveMapsWithRoomForATownAndARoad()
        {
            // 85638 is nearly all sea.
            Assert.That(Make(ProceduralSettings.Fresh(85638)).Survey.Problems, Is.Not.EqualTo(MapProblem.None));
            uint seed = MapPreview.RollSeed(85638, 8000f, 8000f, ProceduralSettings.Fresh(0), null, CancellationToken.None);
            Assert.That(seed, Is.Not.EqualTo(85638u));
            MapPreview rolled = Make(ProceduralSettings.Fresh(seed));
            Assert.That(rolled.Survey.Problems, Is.EqualTo(MapProblem.None));
            Assert.That(rolled.FindRoad(CancellationToken.None), Is.Not.Null);
        }

        [Test]
        public void ACopiedMapIsPastedWhole()
        {
            var page = new NewGamePage(() => new VisualElement(), NewGamePage.Source.Generated);
            page.ChooseSide(MapSides.North, SideKind.River);
            string code = page.GeneratedCode.ToString();
            page.UsualMap();
            Assert.That(page.GeneratedGround.Layout, Is.EqualTo(MapLayout.Any));
            Assert.That(page.GeneratedCode.ToString(), Is.Not.EqualTo(code));
            page.PasteMap("nothing");
            Assert.That(page.GeneratedGround.Layout, Is.EqualTo(MapLayout.Any), "no code, no change");
            MapCode other = MapCode.Read(code);
            other.Ground.Seed = 4711;
            other.Width = 15_000f;
            page.PasteMap(other.ToString());
            Assert.That(page.GeneratedCode.ToString(), Is.EqualTo(other.ToString()));
            Assert.That(page.Root.Q<IntegerField>("newgame.seed").value, Is.EqualTo(4711));
            Assert.That(page.Root.Q("newgame.seed-before").enabledSelf, Is.True, "the seed before can be had again");
            foreach (string name in new[] { "newgame.seed-roll", "newgame.map-copy", "newgame.map-reset" }) Assert.That(page.Root.Q(name)?.tooltip, Is.Not.Empty, name);
        }
    }
}
