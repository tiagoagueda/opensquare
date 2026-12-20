using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The choices a structure's decks offer (#823): asset.toml's keys read,
    /// written back and refused when wrong; a choice as text; which a deck
    /// allows; what a save keeps when the asset has changed; each gauge
    /// combination on two pairs of tracks; the refusals for trains and joined
    /// track; the price; and the deck's ends.
    /// </summary>
    public class DeckChoiceTests
    {
        const string Head = @"id = ""tagus-bridge""
name = ""A bridge with two pairs of tracks""
type = ""landmark""
model = ""model.glb""
width_m = 40.0
depth_m = 2000.0
height_m = 190.0
";

        // Two pairs on the lower deck, written as two decks: each may be Iberian, standard or dual gauge.
        const string Decks = @"
[deck-conventional]
network = ""rail""
rail = ""heavy""
tracks = 2
electrification = ""overhead""
power = ""25kV 50Hz""
gauge_mm = 1668
gauges = [""1435"", ""1668+1435""]
electrifications = [""none""]
powers = [""3kV DC""]
track_counts = [1]
line = [[-6.0, 60.0, -1000.0], [-6.0, 60.0, 1000.0]]

[deck-high-speed]
network = ""rail""
rail = ""high_speed""
tracks = 2
electrification = ""overhead""
gauge_mm = 1435
gauges = [""1668"", ""1668+1435""]
line = [[6.0, 60.0, -1000.0], [6.0, 60.0, 1000.0]]

[deck-road]
network = ""road""
preset = ""core.motorway""
lanes = [3, 3]
presets = [""core.avenue""]
line = [[0.0, 70.0, -1000.0], [0.0, 70.0, 1000.0]]
";

        static AssetDefinition Parse(string decks) => AssetDefinition.Parse(Head + decks);

        static StructureDeck Deck(string name)
        {
            foreach (StructureDeck d in Parse(Decks).Decks)
            {
                if (d.Name == name) return d;
            }

            return null;
        }

        [Test]
        public void TheChoicesAreReadAndWrittenBack()
        {
            StructureDeck rail = Deck("conventional");
            Assert.That(rail.HasChoices, Is.True);
            Assert.That(rail.GaugeChoices, Is.EqualTo(new List<(int, int)> { (1435, 0), (1668, 1435) }));
            Assert.That(rail.ElectrificationChoices, Is.EqualTo(new List<string> { "none" }));
            Assert.That(rail.PowerChoices, Is.EqualTo(new List<PowerSystem> { PowerSystem.Dc3kV }));
            Assert.That(rail.Power, Is.EqualTo(PowerSystem.Ac25kV50Hz), "read into the type vehicles' power_systems are read into");
            Assert.That(rail.TrackChoices, Is.EqualTo(new List<int> { 1 }));
            Assert.That(Deck("road").PresetChoices, Is.EqualTo(new List<string> { "core.avenue" }));

            AssetDefinition again = AssetDefinition.Parse(Parse(Decks).ToToml());
            StructureDeck back = again.Decks.Find(d => d.Name == "conventional");
            Assert.That(back.GaugeChoices, Is.EqualTo(rail.GaugeChoices));
            Assert.That(back.ElectrificationChoices, Is.EqualTo(rail.ElectrificationChoices));
            Assert.That(back.PowerChoices, Is.EqualTo(rail.PowerChoices));
            Assert.That(back.TrackChoices, Is.EqualTo(rail.TrackChoices));
            Assert.That(again.Decks.Find(d => d.Name == "road").PresetChoices, Is.EqualTo(new List<string> { "core.avenue" }));
        }

        [Test]
        public void DualGaugeHasAKeyOfItsOwn()
        {
            AssetDefinition a = Parse(@"
[deck-dual]
network = ""rail""
gauge_mm = 1668
second_gauge_mm = 1435
line = [[0.0, 60.0, -100.0], [0.0, 60.0, 100.0]]
");
            Assert.That((a.Decks[0].GaugeMm, a.Decks[0].SecondGaugeMm), Is.EqualTo((1668, 1435)));
            Assert.That(AssetDefinition.Parse(a.ToToml()).Decks[0].SecondGaugeMm, Is.EqualTo(1435));
            RailCrossSection track = DeckChoices.RailOf(a.Decks[0], RailRules.Default());
            Assert.That((track.GaugeMm, track.SecondGaugeMm), Is.EqualTo((1668, 1435)));
        }

        [TestCase("network = \"road\"\npreset = \"core.motorway\"\ngauges = [\"1435\"]", "for rail decks")]
        [TestCase("network = \"rail\"\npresets = [\"core.avenue\"]", "for road and path decks")]
        [TestCase("network = \"rail\"\ngauge_mm = 1668\ngauges = [\"1435+1435\"]", "gauges are millimetres")]
        [TestCase("network = \"rail\"\ngauges = [\"1435\"]", "states its own gauge_mm")]
        [TestCase("network = \"rail\"\nsecond_gauge_mm = 1435", "needs a gauge_mm of another width")]
        [TestCase("network = \"rail\"\npreset = \"core.rail.heavy-double-overhead-25kv-50hz-standard\"\ntrack_counts = [1]", "not by preset")]
        [TestCase("network = \"rail\"\ntrack_counts = [5]", "track_counts")]
        [TestCase("network = \"rail\"\nelectrifications = [\"steam\"]", "electrifications are none")]
        [TestCase("network = \"rail\"\npowers = [\"9 volts\"]", "is not a power system")]
        public void WrongChoicesAreRefused(string keys, string message)
        {
            var e = Assert.Throws<ModException>(() => Parse("\n[deck-x]\n" + keys + "\nline = [[0.0, 60.0, -100.0], [0.0, 60.0, 100.0]]\n"));
            Assert.That(e.Message, Does.Contain(message));
        }

        [Test]
        public void AChoiceIsTextTheSameOnEveryMachine()
        {
            var c = new DeckChoice { Tracks = 1, GaugeMm = 1668, SecondGaugeMm = 1435, Electrification = "overhead", Power = PowerSystem.Dc3kV };
            string text = c.Format();
            Assert.That(text, Is.EqualTo("tracks=1;gauge=1668+1435;electrification=overhead;power=3kV DC"));
            Assert.That(DeckChoice.TryParse(text, out DeckChoice back), Is.True);
            Assert.That(back, Is.EqualTo(c));
            Assert.That(DeckChoice.TryParse(string.Empty, out DeckChoice none) && none.IsEmpty, Is.True);
            Assert.That(new DeckChoice { Preset = "core.avenue" }.Format(), Is.EqualTo("preset=core.avenue"));

            foreach (string bad in new[] { "tracks=9", "gauge=12", "gauge=1435+1435", "colour=red", "tracks=1;tracks=2", "preset=a b", "power=9 volts", "electrification=steam", "tracks" })
            {
                Assert.That(DeckChoice.TryParse(bad, out _), Is.False, bad);
            }

            Assert.That(DeckChoices.Validate("Decks", new[] { "", "tracks=1" }), Is.Null);
            Assert.That(DeckChoices.Validate("Decks", new[] { "tracks=7" }), Is.Not.Null);
            Assert.That(DeckChoices.Validate("Decks", new string[StructureDeck.MaxDecks + 1]), Is.Not.Null);
        }

        [Test]
        public void ADeckTakesOnlyWhatItOffers()
        {
            StructureDeck rail = Deck("conventional"), road = Deck("road");
            Assert.That(DeckChoices.Refusal(rail, new DeckChoice { GaugeMm = 1435 }), Is.Null);
            Assert.That(DeckChoices.Refusal(rail, new DeckChoice { GaugeMm = 1668 }), Is.Null, "its own");
            Assert.That(DeckChoices.Refusal(rail, new DeckChoice { GaugeMm = 1000 }), Is.Not.Null);
            Assert.That(DeckChoices.Refusal(rail, new DeckChoice { Tracks = 1 }), Is.Null);
            Assert.That(DeckChoices.Refusal(rail, new DeckChoice { Tracks = 3 }), Is.Not.Null);
            Assert.That(DeckChoices.Refusal(rail, new DeckChoice { Electrification = "third-rail" }), Is.Not.Null);
            Assert.That(DeckChoices.Refusal(rail, new DeckChoice { Power = PowerSystem.Dc3kV }), Is.Null);
            Assert.That(DeckChoices.Refusal(rail, new DeckChoice { Preset = "core.avenue" }), Is.Not.Null, "a railway has no road preset");
            Assert.That(DeckChoices.Refusal(road, new DeckChoice { Preset = "core.avenue" }), Is.Null);
            Assert.That(DeckChoices.Refusal(road, new DeckChoice { Preset = "core.local" }), Is.Not.Null);
            Assert.That(DeckChoices.Refusal(road, new DeckChoice { Tracks = 1 }), Is.Not.Null, "a road has no tracks");
        }

        [Test]
        public void TheChoiceIsCarriedByTheDeck()
        {
            StructureDeck rail = Deck("conventional");
            StructureDeck chosen = DeckChoices.Applied(rail, new DeckChoice { Tracks = 1, GaugeMm = 1435 });
            Assert.That((chosen.Tracks, chosen.GaugeMm, chosen.SecondGaugeMm), Is.EqualTo((1, 1435, 0)));
            Assert.That((rail.Tracks, rail.GaugeMm), Is.EqualTo((2, 1668)), "the asset's own deck is left as written");

            // Another electrification takes the rules' power unless one is chosen.
            StructureDeck unwired = rail.With(new DeckChoice { Electrification = "none" });
            Assert.That((unwired.Electrification, unwired.Power), Is.EqualTo(("none", default(PowerSystem))));

            // A road preset of its own is taken as it is: the deck's lanes were written for its own.
            StructureDeck avenue = Deck("road").With(new DeckChoice { Preset = "core.avenue" });
            Assert.That((avenue.Preset, avenue.LanesForward, avenue.LanesBackward), Is.EqualTo(("core.avenue", -1, -1)));

            // A choice the deck does not offer leaves it as written.
            Assert.That(DeckChoices.Applied(rail, new DeckChoice { GaugeMm = 1000 }).GaugeMm, Is.EqualTo(1668));
        }

        [Test]
        public void EachGaugeCombinationOnTwoPairs()
        {
            RailRules rules = RailRules.Default();
            StructureDeck conventional = Deck("conventional"), highSpeed = Deck("high-speed");
            var gauges = new[] { (1668, 0), (1435, 0), (1668, 1435) };
            foreach ((int g1, int s1) in gauges)
            {
                foreach ((int g2, int s2) in gauges)
                {
                    DeckChoice a = DeckChoices.WithGauge(conventional, default, g1, s1);
                    DeckChoice b = DeckChoices.WithGauge(highSpeed, default, g2, s2);
                    Assert.That(DeckChoices.Refusal(conventional, a), Is.Null);
                    Assert.That(DeckChoices.Refusal(highSpeed, b), Is.Null);
                    RailCrossSection one = DeckChoices.RailOf(DeckChoices.Applied(conventional, a), rules);
                    RailCrossSection two = DeckChoices.RailOf(DeckChoices.Applied(highSpeed, b), rules);
                    Assert.That((one.GaugeMm, one.SecondGaugeMm), Is.EqualTo((g1, s1)), $"{g1}+{s1} with {g2}+{s2}");
                    Assert.That((two.GaugeMm, two.SecondGaugeMm), Is.EqualTo((g2, s2)), $"{g1}+{s1} with {g2}+{s2}");
                    Assert.That(one.Kind, Is.EqualTo(RailKind.Heavy));
                    Assert.That(two.Kind, Is.EqualTo(RailKind.HighSpeed));
                }
            }
        }

        [Test]
        public void ASaveKeepsWhatTheAssetStillOffers()
        {
            StructureDeck rail = Deck("conventional");
            var dropped = new List<string>();
            DeckChoice kept = DeckChoices.Keep(rail, new DeckChoice { Tracks = 1, GaugeMm = 1000, Electrification = "third-rail" }, dropped);
            Assert.That(kept.Tracks, Is.EqualTo(1));
            Assert.That(kept.GaugeMm, Is.EqualTo(OpenSquare.Core.Rail.TrackGauges.Unset));
            Assert.That(kept.Electrification, Is.Null.Or.Empty);
            Assert.That(dropped, Has.Member("gauge 1000"));
            Assert.That(dropped, Has.Member("electrification third-rail"));
            Assert.That(dropped.Count, Is.EqualTo(2));
        }

        [Test]
        public void ATrainRunningOnTheDeckRefusesAGaugeItCannotRunOn()
        {
            RailRules rules = RailRules.Default();
            StructureDeck rail = Deck("conventional");
            var iberian = new TransitVehicleType { Id = "test.iberian", Mode = TransitMode.HeavyRail, Energy = EnergySource.OverheadWire, GaugeMm = 1668 };
            var diesel = new TransitVehicleType { Id = "test.diesel", Mode = TransitMode.HeavyRail, Energy = EnergySource.Diesel, GaugeMm = 1668 };

            RailCrossSection standard = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { GaugeMm = 1435 }), rules);
            RailCrossSection dual = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { GaugeMm = 1668, SecondGaugeMm = 1435 }), rules);
            RailCrossSection unwired = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { Electrification = "none" }), rules);

            Assert.That(DeckChoices.TrainRefusal(new[] { iberian }, standard, rules), Is.Not.Null, "an Iberian train on standard gauge");
            Assert.That(DeckChoices.TrainRefusal(new[] { iberian }, dual, rules), Is.Null, "dual gauge keeps it running");
            Assert.That(DeckChoices.TrainRefusal(new[] { iberian }, unwired, rules), Is.Not.Null, "an electric train with the wires down");
            Assert.That(DeckChoices.TrainRefusal(new[] { diesel }, unwired, rules), Is.Null, "a diesel needs no wire");
            Assert.That(DeckChoices.TrainRefusal(new TransitVehicleType[0], standard, rules), Is.Null, "no train on it");
        }

        [Test]
        public void TrackJoinedAtAnEndMustShareAGauge()
        {
            RailRules rules = RailRules.Default();
            StructureDeck rail = Deck("conventional");
            RailCrossSection standard = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { GaugeMm = 1435 }), rules);
            RailCrossSection dual = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { GaugeMm = 1668, SecondGaugeMm = 1435 }), rules);

            Electrification power = standard.Electrification;
            PowerSystem system = standard.Power;
            var iberianAtStart = new[] { (true, 1668, 0, power, system) };
            var iberianAtEnd = new[] { (false, 1668, 0, power, system) };
            Assert.That(DeckChoices.JoinRefusal(iberianAtStart, standard), Does.Contain("start"));
            Assert.That(DeckChoices.JoinRefusal(iberianAtEnd, standard), Does.Contain("end"));
            Assert.That(DeckChoices.JoinRefusal(iberianAtStart, dual), Is.Null, "dual gauge meets either");
            Assert.That(DeckChoices.JoinRefusal(new[] { (true, 1668, 1435, power, system) }, standard), Is.Null, "dual-gauge approach meets standard");
        }

        [Test]
        public void ALineRoutedOverTheDeckRefusesTrackItsVehiclesCannotRunOn()
        {
            RailRules rules = RailRules.Default();
            StructureDeck rail = Deck("conventional");
            var iberian = new TransitVehicleType { Id = "test.iberian", Mode = TransitMode.HeavyRail, Energy = EnergySource.OverheadWire, GaugeMm = 1668 };
            var diesel = new TransitVehicleType { Id = "test.diesel", Mode = TransitMode.HeavyRail, Energy = EnergySource.Diesel, GaugeMm = 1668 };
            RailCrossSection standard = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { GaugeMm = 1435 }), rules);
            RailCrossSection dual = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { GaugeMm = 1668, SecondGaugeMm = 1435 }), rules);
            RailCrossSection unwired = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { GaugeMm = 1668, Electrification = "none" }), rules);

            string gauge = DeckChoices.LineRefusal(new[] { iberian }, standard, rules);
            Assert.That(gauge, Does.Contain("line"), "a line's Iberian trains on standard gauge, none on the deck now");
            Assert.That(gauge, Is.Not.EqualTo(DeckChoices.TrainRefusal(new[] { iberian }, standard, rules)), "its own reason, apart from a train on it");
            Assert.That(DeckChoices.LineRefusal(new[] { iberian }, dual, rules), Is.Null, "dual gauge keeps the line");
            Assert.That(DeckChoices.LineRefusal(new[] { diesel, iberian }, unwired, rules), Is.Not.Null, "the mixed fleet's electric train with the wires down");
            Assert.That(DeckChoices.LineRefusal(new[] { diesel }, unwired, rules), Is.Null, "a diesel line needs no wire");
            Assert.That(DeckChoices.LineRefusal(null, standard, rules), Is.Null, "no line over it");
        }

        [Test]
        public void TrackJoinedAtAnEndIsCheckedByPowerToo()
        {
            RailRules rules = RailRules.Default();
            StructureDeck rail = Deck("conventional");
            RailCrossSection wired = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { GaugeMm = 1435, Electrification = "overhead" }), rules);
            StructureDeck conductor = rail.Copy(); // the bridge offers no third rail; laid with one here
            conductor.Electrification = "third-rail";
            conductor.Power = default;
            RailCrossSection third = DeckChoices.RailOf(DeckChoices.Applied(conductor, new DeckChoice { GaugeMm = 1435 }), rules);
            RailCrossSection unwired = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { GaugeMm = 1435, Electrification = "none" }), rules);
            Assert.That(wired.Electrification, Is.EqualTo(Electrification.Overhead));
            Assert.That(third.Electrification, Is.EqualTo(Electrification.ThirdRail));
            Assert.That(unwired.Electrification, Is.EqualTo(Electrification.None));

            var electric = new TransitVehicleType { Id = "test.electric", Mode = TransitMode.HeavyRail, Energy = EnergySource.OverheadWire, GaugeMm = 1435 };
            var dualSystem = new TransitVehicleType { Id = "test.dual", Mode = TransitMode.HeavyRail, Energy = EnergySource.OverheadWire, SecondEnergy = EnergySource.ThirdRail, GaugeMm = 1435 };
            var bimode = new TransitVehicleType { Id = "test.bimode", Mode = TransitMode.HeavyRail, Energy = EnergySource.OverheadWire, SecondEnergy = EnergySource.Diesel, GaugeMm = 1435 };
            var diesel = new TransitVehicleType { Id = "test.diesel", Mode = TransitMode.HeavyRail, Energy = EnergySource.Diesel, GaugeMm = 1435 };

            var wiredAtStart = new[] { (true, 1435, 0, Electrification.Overhead, wired.Power) };
            var wiredAtEnd = new[] { (false, 1435, 0, Electrification.Overhead, wired.Power) };
            var unwiredAtStart = new[] { (true, 1435, 0, Electrification.None, default(PowerSystem)) };

            // Wire to third rail at the joint: only a train of both systems crosses it.
            Assert.That(DeckChoices.JoinRefusal(wiredAtStart, third, new[] { electric }), Does.Contain("start").And.Contain("powered"));
            Assert.That(DeckChoices.JoinRefusal(wiredAtEnd, third, new[] { electric }), Does.Contain("end").And.Contain("powered"));
            Assert.That(DeckChoices.JoinRefusal(wiredAtStart, third, new[] { dualSystem }), Is.Null, "a dual-system train runs on both");
            Assert.That(DeckChoices.JoinRefusal(wiredAtStart, third, new[] { dualSystem, electric }), Is.Not.Null, "every vehicle in use must");

            // Unelectrified approach, wired deck: trains that carry their own power.
            Assert.That(DeckChoices.JoinRefusal(unwiredAtStart, wired, new[] { diesel }), Is.Null, "a diesel runs on either");
            Assert.That(DeckChoices.JoinRefusal(unwiredAtStart, wired, new[] { bimode }), Is.Null, "a bimode carries its own power off the wire");
            Assert.That(DeckChoices.JoinRefusal(unwiredAtStart, wired, new[] { electric }), Is.Not.Null, "an electric train stops at the end of the wire");

            // Wires taken down on the deck, the approach still wired.
            Assert.That(DeckChoices.JoinRefusal(wiredAtStart, unwired, new[] { bimode }), Is.Null);
            Assert.That(DeckChoices.JoinRefusal(wiredAtStart, unwired, new[] { electric }), Is.Not.Null);

            // The same power, or no vehicle in use, lets it; a gauge mismatch is told first.
            Assert.That(DeckChoices.JoinRefusal(wiredAtStart, wired, new[] { electric }), Is.Null, "the same supply");
            Assert.That(DeckChoices.JoinRefusal(wiredAtStart, third, null), Is.Null, "nothing runs there");
            Assert.That(DeckChoices.JoinRefusal(new[] { (true, 1668, 0, Electrification.Overhead, wired.Power) }, third, new[] { electric }), Does.Contain("gauge"));
        }

        [Test]
        public void TheUpgradeIsPricedByWhatChanges()
        {
            RailRules rules = RailRules.Default();
            StructureDeck rail = Deck("conventional");
            RailCrossSection own = DeckChoices.RailOf(rail, rules);
            RailCrossSection standard = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { GaugeMm = 1435 }), rules);
            RailCrossSection dual = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { GaugeMm = 1668, SecondGaugeMm = 1435 }), rules);
            RailCrossSection rewired = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { Power = PowerSystem.Dc3kV }), rules);
            RailCrossSection unwired = DeckChoices.RailOf(DeckChoices.Applied(rail, new DeckChoice { Electrification = "none" }), rules);
            const double Metres = 1000;

            Assert.That(DeckChoices.RailPriceCents(own, own, Metres, rules), Is.EqualTo(0), "nothing changed");
            long regauged = DeckChoices.RailPriceCents(own, standard, Metres, rules);
            Assert.That(regauged, Is.EqualTo(rules.CostPerMetreCents(standard) * (long)Metres), "relaid as new track");
            Assert.That(DeckChoices.RailPriceCents(own, dual, Metres, rules), Is.GreaterThan(regauged), "a third rail costs its premium");
            long wires = DeckChoices.RailPriceCents(own, rewired, Metres, rules);
            Assert.That(wires, Is.GreaterThan(0).And.LessThan(regauged), "only the wiring");
            long down = DeckChoices.RailPriceCents(own, unwired, Metres, rules);
            Assert.That(down, Is.GreaterThan(0).And.LessThan(wires), "taking wires down costs less than putting them up");
        }

        [Test]
        public void TheOptionsListTheDecksOwnFirst()
        {
            StructureDeck rail = Deck("conventional");
            Assert.That(DeckChoices.GaugeOptions(rail), Is.EqualTo(new List<(int, int)> { (1668, 0), (1435, 0), (1668, 1435) }));
            Assert.That(DeckChoices.TrackOptions(rail), Is.EqualTo(new List<int> { 2, 1 }));
            Assert.That(DeckChoices.ElectrificationOptions(rail), Is.EqualTo(new List<string> { "overhead", "none" }));
            Assert.That(DeckChoices.PresetOptions(Deck("road")), Is.EqualTo(new List<string> { "core.motorway", "core.avenue" }));
            Assert.That(DeckChoices.GaugeOptions(Deck("road")), Is.Empty);

            // Picking the deck's own clears the field: the smallest choice that says it.
            DeckChoice c = DeckChoices.WithGauge(rail, new DeckChoice { GaugeMm = 1435 }, 1668, 0);
            Assert.That(c.IsEmpty, Is.True);
        }

        [Test]
        public void TheDecksEndsAreWhereARoadOrTrackBuiltOnMeetsThem()
        {
            StructureDeck rail = Deck("conventional");
            // Placed facing north at the origin: the line runs south to north, the model's x mirrored.
            List<PlacedDeckEnd> ends = rail.Ends(0, 0, 0, 10);
            Assert.That(ends.Count, Is.EqualTo(2));
            Assert.That(ends[0].AtStart && !ends[1].AtStart, Is.True);
            Assert.That(ends[0].X, Is.EqualTo(6.0).Within(1e-6), "the model's x mirrored");
            Assert.That(ends[0].Y, Is.EqualTo(70.0).Within(1e-6));
            Assert.That(ends[0].Z, Is.EqualTo(-1000.0).Within(1e-6));
            Assert.That(ends[0].HeadingDegrees, Is.EqualTo(180.0).Within(1e-6), "leaving the start southwards");
            Assert.That(ends[1].HeadingDegrees, Is.EqualTo(0.0).Within(1e-6), "leaving the end northwards");
            Assert.That(ends[1].Network, Is.EqualTo(DeckNetwork.Rail));
            Assert.That(ends[0].Joins && ends[1].Joins, Is.True);
        }
    }
}
