using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Which vehicles share a line and which builds are offered for it, by gauge as the line tool compares them (#1344). Free of Unity.</summary>
    public class FleetFitsTests
    {
        GameSetup m_Setup;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            RailRules.Current = RailRules.Default();
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current = m_Setup;
            RailRules.Current = null;
        }

        static TransitVehicleType T(string id) => TransitVehicleCatalog.Type(id);

        [Test]
        public void ATramWithNoGaugeGivenIsAStandardGaugeTram()
        {
            var unset = new TransitVehicleType { Id = "a", Mode = TransitMode.Tram, UsesWire = true, DoubleEnded = true, GaugeMm = TrackGauges.Unset };
            var standard = new TransitVehicleType { Id = "b", Mode = TransitMode.Tram, UsesWire = true, DoubleEnded = true, GaugeMm = 1435 };
            Assert.That(FleetFits.Mixes(unset, standard), Is.True);
            Assert.That(FleetFits.Mixes(standard, unset), Is.True);
            var metre = new TransitVehicleType { Id = "c", Mode = TransitMode.Tram, UsesWire = true, DoubleEnded = true, GaugeMm = 1000 };
            Assert.That(FleetFits.Mixes(unset, metre), Is.False);
            var guided = new TransitVehicleType { Id = "d", Mode = TransitMode.Tram, UsesWire = true, DoubleEnded = true, GaugeMm = CentralRail.GaugeMm };
            Assert.That(FleetFits.Mixes(unset, guided), Is.False, "a central rail is no track for steel wheels");
            Assert.That(FleetFits.Mixes(guided, guided), Is.True);
            standard.DoubleEnded = false;
            Assert.That(FleetFits.Mixes(unset, standard), Is.False, "the ends still count");
        }

        [Test]
        public void GaugesOfOneFamilyShareALine()
        {
            var milan = new TransitVehicleType { Id = "m", Mode = TransitMode.Tram, UsesWire = true, DoubleEnded = true, GaugeMm = 1445 };
            Assert.That(FleetFits.SameTrack(T("tram.lowfloor"), milan), Is.True, "Milan's track takes both");
            Assert.That(FleetFits.SameTrack(T("tram.lowfloor"), T("tram.lowfloor@1450")), Is.False, "Dresden's does not");
            Assert.That(FleetFits.SameTrack(T("tram.hill"), T("tram.lowfloor")), Is.False);
        }

        [Test]
        public void ATrainWithNoGaugeGivenIsBuiltToTheRulesGauge()
        {
            TransitVehicleType emu = T("commuter.emu4"), broad = T("commuter.emu4@1668");
            Assert.That(broad, Is.Not.Null);
            Assert.That(FleetFits.Mixes(emu, broad), Is.False);
            RailRules rules = RailRules.Default();
            rules.Kind(RailKind.Commuter).GaugeMm = 1668;
            RailRules.Current = rules;
            Assert.That(FleetFits.Mixes(emu, broad), Is.True, "where the commuter lines are Iberian gauge, one that names none is too");

            RailRules.Current = RailRules.Default();
            var line = new TransitVehicleType { Id = "x", Mode = TransitMode.HighSpeedRail, UsesWire = true, DoubleEnded = true, GaugeMm = 1668 };
            TransitVehicleType variable = T("highspeed.variable");
            Assert.That(FleetFits.SameTrack(line, variable), Is.True, "a variable-gauge train runs on either of its gauges");
            Assert.That(FleetFits.SameTrack(T("bus.city"), T("bus.articulated")), Is.True);
            Assert.That(FleetFits.SameTrack(T("bus.city"), T("tram.lowfloor")), Is.False);
        }

        [Test]
        public void TheBuildsForTheLinesGaugesCanBeBoughtAhead()
        {
            List<string> builds = FleetFits.BuildsFor(new[] { T("tram.lowfloor@1450"), T("bus.city"), null, T("tram.lowfloor@1450"), T("commuter.emu4@1668") }).Select(t => t.Id).ToList();
            Assert.That(builds, Has.Member("tram.lowfloor@1450"));
            Assert.That(builds, Has.Member("tram.heritage@1450"), "every model built to the line's gauge, not only its own");
            Assert.That(builds, Has.Member("regional.dmu2@1668"));
            Assert.That(builds, Is.Unique);
            Assert.That(builds.Intersect(TransitVehicleCatalog.Types.Select(t => t.Id)), Is.Empty, "the catalog's own are listed already");
            Assert.That(builds.Exists(id => id.StartsWith("tram.hill")), Is.False, "a metre-gauge tram is not built to it");
            Assert.That(builds.Select(T), Has.None.Null, "each can be bought by its id");

            Assert.That(FleetFits.BuildsFor(new[] { T("tram.lowfloor"), T("bus.city") }), Is.Empty, "lines on the usual gauge need no other");
        }
    }
}
