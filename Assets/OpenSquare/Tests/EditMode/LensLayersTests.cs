using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>Contour intervals (#413), the lens following the tool (#481), the lens favourites (#478) and the minimap's colours (#482).</summary>
    public class LensLayersTests
    {
        sealed class FakeScreen : LensFollower.IScreen
        {
            public string Lens { get; set; }
            public readonly HashSet<string> On = new HashSet<string>();
            public readonly HashSet<string> Missing = new HashSet<string>();
            public bool CanShow(string lens) => !Missing.Contains(lens);
            public void SetLens(string lens) => Lens = lens;
            public bool Layer(string layer) => On.Contains(layer);
            public void SetLayer(string layer, bool on) { if (on) On.Add(layer); else On.Remove(layer); }
        }

        [Test]
        public void TheIntervalGrowsWithTheCameraHeight()
        {
            Assert.That(ContourIntervals.Minor(10f), Is.EqualTo(0.5f));
            Assert.That(ContourIntervals.Minor(100f), Is.EqualTo(5f));
            Assert.That(ContourIntervals.Minor(2000f), Is.EqualTo(50f));
            Assert.That(ContourIntervals.Minor(1e9f), Is.EqualTo(1000f));
            float last = 0f;
            for (float h = 5f; h < 20000f; h *= 1.5f)
            {
                float step = ContourIntervals.Minor(h);
                Assert.That(step, Is.GreaterThanOrEqualTo(last));
                last = step;
            }
        }

        [Test]
        public void ThePlayersIntervalWinsAndSettingsAreClamped()
        {
            Assert.That(ContourIntervals.Minor(5000f, 3f), Is.EqualTo(3f));
            Assert.That(ContourIntervals.ClampOpacity(5f), Is.EqualTo(1f));
            Assert.That(ContourIntervals.ClampOpacity(0f), Is.EqualTo(0.1f));
            Assert.That(ContourIntervals.ClampOverride(-2f), Is.EqualTo(0f));
        }

        [Test]
        public void EveryFifthLineIsMajor()
        {
            Assert.That(ContourIntervals.IsMajor(50f, 10f), Is.True);
            Assert.That(ContourIntervals.IsMajor(30f, 10f), Is.False);
            Assert.That(ContourIntervals.IsMajor(-50f, 10f), Is.True);
        }

        [Test]
        public void ARuleComesFromTheToolThenItsGroup()
        {
            Assert.That(LensRules.For("x", "Storm drains").Lens, Is.EqualTo("storm"));
            Assert.That(LensRules.For("water.dam", "Water").Lens, Is.EqualTo("water"));
            Assert.That(LensRules.For("terrain.raise", "Terrain").Lens, Is.Null);
            Assert.That(LensRules.For("terrain.raise", "Terrain").Layers, Does.Contain(LensLayers.Contours));
            Assert.That(LensRules.For("road.straight", "Roads"), Is.Null);
        }

        [Test]
        public void EveryLensTheRulesAskForIsInTheTaxonomyAndEveryLayerIsKnown()
        {
            var known = new List<string>(LensTaxonomy.Ids);
            foreach (string lens in LensRules.Lenses) Assert.That(known, Does.Contain(lens), lens);
            foreach (string layer in LensRules.Layers) Assert.That(LensLayers.All, Does.Contain(layer), layer);
        }

        [Test]
        public void ThePlayersLensAndLayersComeBackWhenTheToolIsPutAway()
        {
            var screen = new FakeScreen { Lens = "traffic" };
            var follower = new LensFollower(screen);
            var rule = new LensRule("storm", LensLayers.Contours);
            follower.Tick(rule);
            Assert.That(screen.Lens, Is.EqualTo("storm"));
            Assert.That(screen.On, Does.Contain(LensLayers.Contours));
            follower.Tick(rule);
            follower.Tick(null);
            Assert.That(screen.Lens, Is.EqualTo("traffic"));
            Assert.That(screen.On, Is.Empty);
            Assert.That(follower.Following, Is.False);
        }

        [Test]
        public void NoLensBeforeMeansNoLensAfter()
        {
            var screen = new FakeScreen();
            var follower = new LensFollower(screen);
            follower.Tick(new LensRule("power"));
            Assert.That(screen.Lens, Is.EqualTo("power"));
            follower.Tick(null);
            Assert.That(screen.Lens, Is.Null);
        }

        [Test]
        public void ALayerTheyHadOnStaysOn()
        {
            var screen = new FakeScreen();
            screen.On.Add(LensLayers.Contours);
            var follower = new LensFollower(screen);
            follower.Tick(new LensRule(null, LensLayers.Contours));
            follower.Tick(null);
            Assert.That(screen.On, Does.Contain(LensLayers.Contours));
        }

        [Test]
        public void ALensTheyChoseMeanwhileIsLeftAlone()
        {
            var screen = new FakeScreen { Lens = "traffic" };
            var follower = new LensFollower(screen);
            var rule = new LensRule("storm");
            follower.Tick(rule);
            screen.Lens = "noise"; // the player picked another
            follower.Tick(rule);
            Assert.That(screen.Lens, Is.EqualTo("noise"));
            follower.Tick(null);
            Assert.That(screen.Lens, Is.EqualTo("noise"));
        }

        [Test]
        public void MovingBetweenToolsKeepsTheFirstMemory()
        {
            var screen = new FakeScreen { Lens = "traffic" };
            var follower = new LensFollower(screen);
            follower.Tick(new LensRule("storm", LensLayers.Contours));
            follower.Tick(new LensRule("sewage", LensLayers.Contours));
            Assert.That(screen.Lens, Is.EqualTo("sewage"));
            follower.Tick(null);
            Assert.That(screen.Lens, Is.EqualTo("traffic"));
            Assert.That(screen.On, Is.Empty);
        }

        [Test]
        public void ALensThatIsNotThereYetIsSkipped()
        {
            var screen = new FakeScreen { Lens = "traffic" };
            screen.Missing.Add("storm");
            var follower = new LensFollower(screen);
            follower.Tick(new LensRule("storm"));
            Assert.That(screen.Lens, Is.EqualTo("traffic"));
        }

        [Test]
        public void FavouritesTakeTheFirstFreeKeyAndLeaveAgain()
        {
            string[] slots = null;
            Assert.That(LensFavourites.Toggle(ref slots, "noise"), Is.True);
            Assert.That(LensFavourites.Toggle(ref slots, "heat"), Is.True);
            Assert.That(LensFavourites.SlotOf(slots, "heat"), Is.EqualTo(1));
            Assert.That(LensFavourites.Toggle(ref slots, "noise"), Is.True);
            Assert.That(LensFavourites.SlotOf(slots, "noise"), Is.EqualTo(-1));
            Assert.That(LensFavourites.Toggle(ref slots, "trees"), Is.True);
            Assert.That(LensFavourites.SlotOf(slots, "trees"), Is.EqualTo(0));
        }

        [Test]
        public void ThereAreOnlyFourFavouritesAndSettingsAreCleaned()
        {
            string[] slots = { "a", "b", "c", "d" };
            Assert.That(LensFavourites.Toggle(ref slots, "e"), Is.False);
            string[] cleaned = LensFavourites.Clean(new[] { "a", "a", null, "b", "c", "d", "e" });
            Assert.That(cleaned, Is.EqualTo(new[] { "a", string.Empty, string.Empty, "b" }));
        }

        [Test]
        public void WaterIsBluerThanLandAndABlendMeetsInTheMiddle()
        {
            uint water = MinimapColours.Water(10f), land = MinimapColours.Ground(20f, 0f);
            Assert.That(water & 0xFF, Is.GreaterThan(water >> 16 & 0xFF));
            Assert.That(land >> 8 & 0xFF, Is.GreaterThan(land & 0xFF));
            Assert.That(MinimapColours.Blend(0x000000, 0xFEFEFE, 0.5f), Is.EqualTo(0x7F7F7Fu).Or.EqualTo(0x808080u));
            Assert.That(MinimapColours.Ground(3000f, 0f), Is.GreaterThan(MinimapColours.Ground(20f, 0f)));
        }
    }
}
