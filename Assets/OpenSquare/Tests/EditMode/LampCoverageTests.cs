using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Street lamps lit, dark or automatic (issue #1146), the Unity-free parts: each kind of road's
    /// default and a ruleset's say over it, where an automatic road is lit (through towns, near
    /// junctions, in tunnels, dark across open country, with no flicker of lamps), and OSM's lit tag.
    /// </summary>
    public class LampCoverageTests
    {
        const float Reach = LampRules.DefaultJunctionReach;

        [TearDown]
        public void Reset() => LampRules.Current = null;

        /// <summary>A straight road along X at z, from x0 to x1.</summary>
        static System.Func<float, (float x, float z)> Along(float x0, float x1, float z) => t => (x0 + (x1 - x0) * t, z);

        static LampCoverage.LitSpan[] Lit(float length, BuiltLand land, bool startJunction = false, bool endJunction = false, bool tunnel = false) =>
            LampCoverage.Lit(length, Along(0f, length, 0f), startJunction, endJunction, tunnel ? _ => true : (System.Func<float, bool>)null, land, Reach);

        // ---------------------------------------------------------------- defaults

        [Test]
        public void RoadsBetweenTownsAreAutomaticAndStreetsInTownLit()
        {
            Assert.That(LampRules.BuiltIn(RoadClass.Motorway), Is.EqualTo(LampChoice.Auto));
            Assert.That(LampRules.BuiltIn(RoadClass.Trunk), Is.EqualTo(LampChoice.Auto), "trunk roads: lit through towns (decided 15 Dec)");
            Assert.That(LampRules.BuiltIn(RoadClass.Rural), Is.EqualTo(LampChoice.Auto), "rural roads, country lanes, gravel roads and tracks");
            foreach (RoadClass town in new[] { RoadClass.Local, RoadClass.Collector, RoadClass.Arterial, RoadClass.Footway })
            {
                Assert.That(LampRules.BuiltIn(town), Is.EqualTo(LampChoice.Lit), town.ToString());
            }

            Assert.That(LampRules.DefaultFor(RoadClass.Motorway), Is.EqualTo(LampChoice.Auto), "with no ruleset, the game's default");
            Assert.That(LampRules.InForce.JunctionReach, Is.EqualTo(LampRules.DefaultJunctionReach));
        }

        [Test]
        public void ARulesetMayLightItsMotorwaysOrDarkenItsStreets()
        {
            LampRules.Current = LampRules.From(c => c switch
            {
                RoadClass.Motorway => LampChoice.Lit,
                RoadClass.Local => LampChoice.Dark,
                _ => (LampChoice?)null,
            }, 120f);
            Assert.That(LampRules.DefaultFor(RoadClass.Motorway), Is.EqualTo(LampChoice.Lit));
            Assert.That(LampRules.DefaultFor(RoadClass.Local), Is.EqualTo(LampChoice.Dark));
            Assert.That(LampRules.DefaultFor(RoadClass.Trunk), Is.EqualTo(LampChoice.Auto), "a kind the ruleset does not name keeps the game's default");
            Assert.That(LampRules.Current.JunctionReach, Is.EqualTo(120f));
            Assert.That(LampRules.From(null, 9999f).JunctionReach, Is.EqualTo(LampRules.MaxJunctionReach));
            Assert.That(LampRules.From(null, -5f).JunctionReach, Is.EqualTo(LampRules.MinJunctionReach));
        }

        [Test]
        public void AChoiceReadFromASaveOrAPeerIsKnown()
        {
            Assert.That(LampChoices.Known(0), Is.EqualTo(LampChoice.Lit), "the older saves' lamps on");
            Assert.That(LampChoices.Known(1), Is.EqualTo(LampChoice.Dark), "the older saves' lamps off");
            Assert.That(LampChoices.Known(2), Is.EqualTo(LampChoice.Auto));
            Assert.That(LampChoices.Known(200), Is.EqualTo(LampChoice.Lit), "an unknown value: lit, as every older road");
            Assert.That(LampChoices.Next(LampChoices.Next(LampChoices.Next(LampChoice.Auto))), Is.EqualTo(LampChoice.Auto), "a click cycles through the three");
            Assert.That(LampChoices.TryParse("auto", out LampChoice auto) && auto == LampChoice.Auto, Is.True);
            Assert.That(LampChoices.TryParse("off", out LampChoice off) && off == LampChoice.Dark, Is.True);
            Assert.That(LampChoices.TryParse("sometimes", out _), Is.False);
            Assert.That(LampChoices.Badge(LampChoice.Auto), Is.EqualTo("A"));
            Assert.That(LampChoices.Icon(LampChoice.Dark), Is.Not.EqualTo(LampChoices.Icon(LampChoice.Lit)));
        }

        // ---------------------------------------------------------------- where an automatic road is lit

        [Test]
        public void AnAutomaticRoadAcrossOpenCountryIsDark()
        {
            Assert.That(Lit(1000f, null), Is.Empty);
            Assert.That(Lit(1000f, new BuiltLand()), Is.Empty);
            var farAway = new BuiltLand();
            farAway.AddPoint(500f, 400f);
            Assert.That(Lit(1000f, farAway), Is.Empty, "a town 400 m off the road lights none of it");
        }

        [Test]
        public void AMotorwayIsLitThroughATownAndDarkEitherSide()
        {
            var town = new BuiltLand();
            town.AddArea(400f, 20f, 600f, 200f); // houses beside the road from x 400 to 600
            LampCoverage.LitSpan[] spans = Lit(1000f, town);
            Assert.That(spans.Length, Is.EqualTo(1), string.Join(", ", spans));
            Assert.That(spans[0].From * 1000f, Is.InRange(340f, 400f), "lit from about the town's first cell");
            Assert.That(spans[0].To * 1000f, Is.InRange(600f, 680f));
            Assert.That(LampCoverage.Covers(spans, 0.1f), Is.False, "dark before the town");
            Assert.That(LampCoverage.Covers(spans, 0.5f), Is.True, "lit through it");
            Assert.That(LampCoverage.Covers(spans, 0.9f), Is.False, "dark after it");
            Assert.That(LampCoverage.LitShare(spans), Is.InRange(0.2f, 0.35f));
        }

        [Test]
        public void AJunctionIsLitWithinItsReach()
        {
            LampCoverage.LitSpan[] spans = Lit(1000f, null, startJunction: true, endJunction: true);
            Assert.That(spans.Length, Is.EqualTo(2), string.Join(", ", spans));
            Assert.That(spans[0].From, Is.EqualTo(0f));
            Assert.That(spans[0].To * 1000f, Is.InRange(Reach - LampCoverage.SampleMetres, Reach + LampCoverage.SampleMetres));
            Assert.That(spans[1].To, Is.EqualTo(1f));
            Assert.That(spans[1].From * 1000f, Is.InRange(1000f - Reach - LampCoverage.SampleMetres, 1000f - Reach + LampCoverage.SampleMetres));

            // A slip road between two junctions of an interchange: lit the whole way.
            Assert.That(Lit(100f, null, startJunction: true, endJunction: true), Is.EqualTo(LampCoverage.Whole));
        }

        [Test]
        public void ATunnelIsLitTheWholeWay() => Assert.That(Lit(700f, null, tunnel: true), Is.EqualTo(LampCoverage.Whole));

        [Test]
        public void ARuralRoadGetsLampsAsHousesComeBesideIt()
        {
            var land = new BuiltLand();
            Assert.That(Lit(800f, land), Is.Empty, "no houses yet");
            land.AddArea(380f, 10f, 420f, 30f);
            Assert.That(LampCoverage.Covers(Lit(800f, land), 0.5f), Is.True, "a house: the road beside it is lit");
        }

        [Test]
        public void ShortDarkGapsAreLitAndShortLitStretchesGoDark()
        {
            // Samples 8 m apart: lit, a 32 m gap (4 samples), lit: the gap is filled.
            var lit = new[] { false, true, true, true, true, true, false, false, false, false, true, true, true, true, true, false };
            LampCoverage.Smooth(lit, new bool[lit.Length], 8f);
            Assert.That(lit[7], Is.True, "a 32 m dark gap between lamps is lit");

            // A lone 16 m lit stretch inside the road goes dark; one at the road's end stays (it goes on along the next road).
            var lone = new[] { false, false, false, true, true, false, false, false, false, false, false, false, false, true, true };
            LampCoverage.Smooth(lone, new bool[lone.Length], 8f);
            Assert.That(lone[3] || lone[4], Is.False, "a lone 16 m stretch goes dark");
            Assert.That(lone[13] && lone[14], Is.True, "a stretch at an end stays");

            // A short tunnel or junction stretch stays lit.
            var tunnel = new[] { false, false, true, true, false, false };
            var forced = new[] { false, false, true, true, false, false };
            LampCoverage.Smooth(tunnel, forced, 8f);
            Assert.That(tunnel[2] && tunnel[3], Is.True);

            // A long gap is left dark: two towns 64 m apart.
            var towns = new[] { true, true, true, true, true, true, false, false, false, false, false, false, false, false, true, true, true, true, true, true };
            LampCoverage.Smooth(towns, new bool[towns.Length], 8f);
            Assert.That(towns[10], Is.False, "a 64 m gap between two towns stays dark");
            Assert.That(LampCoverage.SpansOf(towns).Length, Is.EqualTo(2));
        }

        [Test]
        public void TheAnswerIsTheSameWhicheverOrderTheTownWasAddedIn()
        {
            var a = new BuiltLand();
            var b = new BuiltLand();
            var points = new List<(float x, float z)> { (100f, 10f), (480f, 20f), (900f, -15f), (520f, 40f) };
            foreach ((float x, float z) p in points) a.AddPoint(p.x, p.z);
            points.Reverse();
            foreach ((float x, float z) p in points) b.AddPoint(p.x, p.z);
            Assert.That(LampCoverage.Same(Lit(1000f, a, true, false), Lit(1000f, b, true, false)), Is.True);
            Assert.That(LampCoverage.Same(null, null), Is.True);
            Assert.That(LampCoverage.Same(LampCoverage.None, LampCoverage.Whole), Is.False);
            Assert.That(LampCoverage.LitShare(null), Is.EqualTo(1f), "a road lit as built: the whole way");
            Assert.That(LampCoverage.Covers(null, 0.3f), Is.True);
        }

        // ---------------------------------------------------------------- OSM's lit tag

        [Test]
        public void OsmLitTagsReadAsLitDarkOrAutomatic()
        {
            Assert.That(OsmStreetTags.LitOf("yes"), Is.EqualTo(LampChoice.Lit));
            Assert.That(OsmStreetTags.LitOf("24/7"), Is.EqualTo(LampChoice.Lit));
            Assert.That(OsmStreetTags.LitOf("sunset-sunrise"), Is.EqualTo(LampChoice.Lit));
            Assert.That(OsmStreetTags.LitOf("Mo-Su 18:00-01:00"), Is.EqualTo(LampChoice.Lit), "opening hours: lit at night");
            Assert.That(OsmStreetTags.LitOf("no"), Is.EqualTo(LampChoice.Dark));
            Assert.That(OsmStreetTags.LitOf(" No "), Is.EqualTo(LampChoice.Dark));
            Assert.That(OsmStreetTags.LitOf("automatic"), Is.EqualTo(LampChoice.Auto));
            Assert.That(OsmStreetTags.LitOf("limited"), Is.EqualTo(LampChoice.Auto));
            Assert.That(OsmStreetTags.LitOf(null), Is.Null, "missing: the kind's default");
            Assert.That(OsmStreetTags.LitOf("maybe"), Is.Null);

            var tags = new Dictionary<string, string> { ["highway"] = "motorway", ["lit"] = "yes" };
            OsmStreetProfile lit = OsmStreetTags.Read(tags, false);
            Assert.That(lit.Lit, Is.EqualTo(LampChoice.Lit));
            tags.Remove("lit");
            OsmStreetProfile plain = OsmStreetTags.Read(tags, false);
            Assert.That(plain.Lit, Is.Null);
            Assert.That(plain.ToString(), Is.Not.EqualTo(lit.ToString()), "a lit motorway and a plain one are not the same street");
        }
    }
}
