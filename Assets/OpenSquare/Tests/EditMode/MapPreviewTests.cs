using System.Linq;
using System.Threading;
using NUnit.Framework;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.UI;
using UnityEngine.UIElements;

namespace OpenSquare.Tests
{
    /// <summary>The New game page's look at a generated map before it is played (issue #1822).</summary>
    public class MapPreviewTests
    {
        static MapPreview Make(ProceduralSettings s, string climate = null, float side = 8000f) =>
            MapPreview.Make(side, side, 8f, s, climate, null, 128, CancellationToken.None);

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
            Assert.That(b.Survey.Problems, Is.EqualTo(MapProblem.None), "the map the page opens on");
            OutsideRoadPlan road = b.FindRoad(CancellationToken.None);
            Assert.That(road, Is.Not.Null);
            Assert.That(Differences(b.WithRoad(road), b.Image), Is.GreaterThan(60), "the road out");
        }

        /// <summary>Fails when the generator, the landforms or the seed change the first map a new player sees: look at it again.</summary>
        [Test]
        [Category(TestCategories.Slow)]
        public void TheQuickStartsMapHasRoomForATown()
        {
            ProceduralSettings s = ProceduralSettings.Fresh(GameSetup.QuickStart(null).Seed);
            string climate = Core.Sky.ClimateCatalog.DefaultTypeId;
            MapPreview map = MapPreview.Make(NewGamePage.DefaultGeneratedSide, NewGamePage.DefaultGeneratedSide, 8f, s, climate, LandformSet.ForNewMap(s, climate), 128, CancellationToken.None);
            Assert.That(map.FindRoad(CancellationToken.None), Is.Not.Null);
            Assert.That(map.Survey.Problems, Is.EqualTo(MapProblem.None));
            Assert.That(map.Survey.DryShare, Is.GreaterThan(0.5));
            Assert.That(map.Survey.LevelShare, Is.GreaterThan(0.5), "ground to build on");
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
        public void ThePictureHasTheMapsRockOnHighLandAndRedEarth()
        {
            // The rock decides bogs, heath and woods: its uplands are reckoned from the base elevation, and red earth is a landform.
            // Without the two, 95, 82 and 74 % of these points agreed.
            var redEarth = new LandformSet
            {
                Forms = new[] { new Landform { Id = "red-earth", Form = LandformForm.Weathering, Share = 0.6f, Size = 5000f } },
                Annual = 26f, Warmest = 28f, Rain = 1500f,
            };
            foreach ((uint seed, float based, LandformSet set, string climate) in new[]
            {
                (7u, 600f, (LandformSet)null, "temperate"), (7u, 1000f, null, "temperate"), (7u, 0f, redEarth, "tropical"),
            })
            {
                ProceduralSettings s = ProceduralSettings.Fresh(seed);
                s.BaseElevation = based;
                MapDefinition d = MapDefinition.Create(8000f, 8000f);
                using TerrainMap map = ProceduralHeightSource.NewMap(d, s, set, climate);
                var pictured = new GeneratedLandUseSource(d, new ProceduralHeightSource(s, set), climate);
                int same = 0, all = 0;
                for (float z = -3950f; z < 4000f; z += 130f)
                for (float x = -3950f; x < 4000f; x += 130f)
                {
                    all++;
                    if (pictured.CoverAt(x, z) == map.GeneratedCover.CoverAt(x, z)) same++;
                }

                Assert.That(same / (float)all, Is.GreaterThan(0.98f), $"seed {seed}, base {based} m, {climate}");
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheDiceGiveMapsWithRoomForATownAndARoad()
        {
            // 85638 is nearly all sea.
            Assert.That(Make(ProceduralSettings.Fresh(85638)).Survey.Problems, Is.Not.EqualTo(MapProblem.None));
            uint seed = MapPreview.RollSeed(85638, 8000f, 8000f, 8f, ProceduralSettings.Fresh(0), null, CancellationToken.None);
            Assert.That(seed, Is.Not.EqualTo(85638u));
            MapPreview rolled = Make(ProceduralSettings.Fresh(seed));
            Assert.That(rolled.Survey.Problems, Is.EqualTo(MapProblem.None));
            Assert.That(rolled.FindRoad(CancellationToken.None), Is.Not.Null);
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ThePictureIsOfTheMapOnItsOwnGrid()
        {
            // On a 32 m grid a map of 1 000 m is made 992 m wide: other ground than on the 8 m grid.
            MapPreview On(float side, float cell) => MapPreview.Make(side, side, cell, ProceduralSettings.Fresh(2026), null, null, 128, CancellationToken.None);
            MapPreview coarse = On(1000f, 32f);
            Assert.That(Differences(coarse.Image, On(992f, 32f).Image), Is.EqualTo(0));
            Assert.That(Differences(coarse.Image, On(1000f, 8f).Image), Is.GreaterThan(0));
        }

        [Test]
        [Category(TestCategories.Slow)]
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

        [Test]
        [Category(TestCategories.Slow)]
        public void AChoiceChangedDuringARollStartsItAgainOnTheNewGround()
        {
            var page = new NewGamePage(() => new VisualElement(), NewGamePage.Source.Generated);
            uint before = page.GeneratedCode.Ground.Seed;
            page.RollSeed();
            Assert.That(page.Rolling, Is.True);
            page.ChooseSide(MapSides.North, SideKind.Sea);
            Assert.That(page.Rolling, Is.False, "the seed was looked for on the ground as it was");
            Assert.That(page.Root.Q("newgame.seed-roll").enabledSelf, Is.False, "still rolling, for the player");
            page.UpdatePreview(); // a quarter of a second later, on the page
            Assert.That(page.Rolling, Is.True, "again, on the new ground");
            for (int k = 0; page.Rolling && k < 6000; k++)
            {
                page.TakePreview();
                Thread.Sleep(10);
            }

            Assert.That(page.GeneratedCode.Ground.Seed, Is.Not.EqualTo(before));
            Assert.That(page.Root.Q("newgame.seed-roll").enabledSelf, Is.True);

            // A pasted code ends the roll: its own seed is the one wanted.
            page.RollSeed();
            page.PasteMap(new MapCode { Width = 8000f, Length = 8000f, CellSize = 8f, Ground = ProceduralSettings.Fresh(4711), Climate = "temperate" }.ToString());
            page.UpdatePreview();
            Assert.That(page.Rolling, Is.False);
            Assert.That(page.GeneratedCode.Ground.Seed, Is.EqualTo(4711u));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void APastedMapIsTheCopiedOneWithTheIslandRuleOnToo()
        {
            var page = new NewGamePage(() => new VisualElement(), NewGamePage.Source.Generated);
            page.ChooseSide(MapSides.North, SideKind.River);
            page.ChooseSide(MapSides.East, SideKind.Mountains);
            string code = page.GeneratedCode.ToString();
            page.ToggleModifier(GoalModifiers.Island);
            string island = page.GeneratedCode.ToString();
            Assert.That(island, Is.Not.EqualTo(code));
            page.PasteMap(island);
            Assert.That(page.GeneratedCode.ToString(), Is.EqualTo(island), "an island keeps the rule");
            Assert.That(page.Root.Q("newgame.modifier.island").ClassListContains("os-selected"), Is.True);
            page.PasteMap(code);
            Assert.That(page.GeneratedCode.ToString(), Is.EqualTo(code));
            Assert.That(page.Root.Q("newgame.modifier.island").ClassListContains("os-selected"), Is.False, "the rule would have made another map");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheEnlargedPictureClosesBeforeThePage()
        {
            var host = new VisualElement();
            var page = new NewGamePage(() => host, NewGamePage.Source.Generated);
            Assert.That(page.ClosePicture(), Is.False, "nothing open: Escape leaves the page");
            for (int k = 0; page.Root.Q("newgame.map-facts").childCount == 0 && k < 6000; k++)
            {
                page.TakePreview();
                Thread.Sleep(10);
            }

            page.EnlargePreview();
            Assert.That(host.Q("newgame.map-enlarged"), Is.Not.Null);
            Assert.That(page.ClosePicture(), Is.True);
            Assert.That(host.Q("newgame.map-enlarged"), Is.Null);
            page.EnlargePreview();
            Assert.That(host.childCount, Is.EqualTo(1), "it can be opened again");
        }
    }
}
