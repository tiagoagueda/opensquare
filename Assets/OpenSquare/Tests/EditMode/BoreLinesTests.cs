using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>The utility lines a tunnel carries, each chosen on its own (#1745): the room of a bore, what may share it, prices and the old bundles.</summary>
    public class BoreLinesTests
    {
        static readonly BoreLineRules Rules = new BoreLineRules();

        static CrossSection Street => RoadPresets.Get(RoadPresets.Default);

        /// <summary>A tunnel of one use with so many bores of an inside width.</summary>
        static BoreLineSite Site(TunnelUse use, int bores = 1, float inner = 10f, TunnelShape shape = TunnelShape.Circular) =>
            new BoreLineSite { Use = use, Bores = new TunnelSection { Shape = shape, Bores = bores, InnerWidth = inner, InnerHeight = 7f } };

        static BoreLineSite WithServiceBore(BoreLineSite site)
        {
            site.Bores.HasService = true;
            site.Bores.ServiceInner = 4.8f;
            return site;
        }

        /// <summary>The same tunnel dug wider for its road's sidewalks, so many metres wide on each side.</summary>
        static BoreLineSite WithSidewalks(BoreLineSite site, float left, float right)
        {
            (site.SidewalkLeft, site.SidewalkRight) = (left, right);
            return site;
        }

        static BoreLineSet Set(params BoreLine[] lines)
        {
            BoreLineSet set = BoreLineSet.None;
            foreach (BoreLine line in lines) set = set.With(line);
            return set;
        }

        [Test]
        public void EveryLineHasAModuleANameAWordAndRules()
        {
            Assert.That(BoreLines.All, Is.EquivalentTo(System.Enum.GetValues(typeof(BoreLine))));
            foreach (BoreLine line in BoreLines.All)
            {
                (UtilityKind kind, ushort rating) = BoreLines.Module(line);
                // A second direct-current cable is another of the same: the section counts them.
                BoreLine first = line == BoreLine.SecondDirectCurrent ? BoreLine.DirectCurrent : line;
                Assert.That(BoreLines.LineOf(new UndergroundModule(kind, rating, 0f, 1f)), Is.EqualTo(first), line.ToString());
                Assert.That(BoreLines.Offered(line), Is.True, line + " has a pipe or cable in the catalogue");
                Assert.That(BoreLines.Name(line), Is.Not.Empty, line.ToString());
                Assert.That(BoreLines.Icon(line), Is.Not.Empty, line.ToString());
                Assert.That(BoreLines.TryParse(BoreLines.Word(line), out BoreLine read) && read == line, Is.True, BoreLines.Word(line));
                Assert.That(BoreLineRules.IndexOf(BoreLines.Key(first) + "_width"), Is.GreaterThanOrEqualTo(0), line.ToString());
                Assert.That(Rules.Width(line), Is.GreaterThan(0f), line.ToString());
                Assert.That(Rules.Get(BoreLines.Key(first) + "_width"), Is.EqualTo(Rules.Width(line)).Within(1e-6), line + " by its key");
                Assert.That(Rules.Get(BoreLines.Key(first) + "_apart"), Is.EqualTo((double)(int)Rules.Apart(line)), line + " by its key");
                Assert.That(BoreLineSet.None.With(line).Has(line), Is.True);
                Assert.That(System.Enum.IsDefined(typeof(BoreLineSet), BoreLineSet.None.With(line)), Is.True, line + " has its named bit");
            }

            Assert.That(BoreLines.TryParse("link", out BoreLine link) && link == BoreLine.Transmission, Is.True);
            Assert.That(BoreLines.TryParse("parking", out _), Is.False, "a road supplement that is no line");
            Assert.That(BoreLines.TryParse("nonsense", out _), Is.False);
        }

        [Test]
        public void ASectionGivesBackTheLinesLaidInItEachOnItsOwn()
        {
            CrossSection bare = Street;
            bare.Modules.Clear();
            BoreLineSet chosen = Set(BoreLine.Water, BoreLine.MediumVoltage, BoreLine.HighVoltage, BoreLine.Fibre);
            CrossSection laid = BoreLines.Apply(bare, chosen);
            Assert.That(BoreLines.Of(laid), Is.EqualTo(chosen));
            Assert.That(laid.Validate(), Is.Empty);
            Assert.That(bare.Modules, Is.Empty, "the section in hand is not changed");

            // One voltage out leaves the other; laying a line twice lays it once.
            CrossSection without = BoreLines.With(laid, BoreLine.HighVoltage, false);
            Assert.That(BoreLines.Of(without), Is.EqualTo(chosen.With(BoreLine.HighVoltage, false)));
            Assert.That(BoreLines.With(laid, BoreLine.Water, true).Modules.Count, Is.EqualTo(laid.Modules.Count));

            // Every line at once: four cables side by side, none on another, all inside the road.
            CrossSection all = BoreLines.Apply(bare, Set(BoreLines.All));
            Assert.That(BoreLines.Of(all), Is.EqualTo(Set(BoreLines.All)));
            Assert.That(all.Modules.Count, Is.EqualTo(BoreLines.All.Length));
            Assert.That(all.Validate(), Is.Empty);
            var power = all.Modules.FindAll(m => m.Kind == UtilityKind.Power);
            for (int i = 0; i < power.Count; i++)
            for (int j = i + 1; j < power.Count; j++)
            {
                Assert.That(System.Math.Abs(power[i].Offset - power[j].Offset), Is.GreaterThan(0.09f), "two cables in one place");
            }
        }

        [Test]
        public void TheRoadsOwnLinesStayWhenATunnelsAreLaid()
        {
            CrossSection street = Street.WithModule(UtilityKind.Power, true, Transmission.LowVoltage).WithModule(UtilityKind.Water, true, 200);
            CrossSection laid = BoreLines.Apply(street, Set(BoreLine.HighVoltage, BoreLine.Water));
            Assert.That(laid.Modules.Exists(m => m.Kind == UtilityKind.Power && m.Rating == Transmission.LowVoltage), Is.True, "the street's low voltage");
            Assert.That(laid.Modules.Exists(m => m.Kind == UtilityKind.Power && m.Rating == BoreLines.HighVoltage), Is.True);
            Assert.That(laid.Modules.FindAll(m => m.Kind == UtilityKind.Water).Count, Is.EqualTo(1));
            Assert.That(laid.Modules.Find(m => m.Kind == UtilityKind.Water).Rating, Is.EqualTo(200), "the main there is, not a second one");
        }

        [Test]
        public void TheOldBundlesAreSetsOfLines()
        {
            foreach (TunnelServices services in TunnelServicePresets.All)
            {
                Assert.That(TunnelServicePresets.Of(TunnelServicePresets.Lines(services)), Is.EqualTo(services), services.ToString());
            }

            Assert.That(TunnelServicePresets.Of(Set(BoreLine.Water)), Is.EqualTo(TunnelServicePresets.Mixed));
            Assert.That(TunnelServicePresets.Lines(TunnelServices.AsTheRoad), Is.EqualTo(BoreLineSet.None));

            CrossSection energy = BoreLines.Apply(Street, TunnelServicePresets.Lines(TunnelServices.Energy));
            Assert.That(energy.Modules.Exists(m => m.Kind == UtilityKind.Power && m.Rating == TunnelServicePresets.HighVoltage), Is.True, "60 kV cable");
            Assert.That(energy.Modules.Exists(m => m.Kind == UtilityKind.Power && m.Rating == 150), Is.True, "15 kV beside it");
            Assert.That(energy.Modules.Exists(m => m.Kind == UtilityKind.Fibre), Is.True);
            Assert.That(energy.Modules.Exists(m => m.Kind == UtilityKind.Gas), Is.True);
            Assert.That(energy.Modules.Exists(m => m.Kind == UtilityKind.Heating), Is.True);
            Assert.That(energy.Validate(), Is.Empty);

            // The bundle laid whole, as saved cities and the tests of #1679 lay it, holds the same lines.
            BoreLineSet whole = BoreLines.Of(TunnelServicePresets.Apply(Street, TunnelServices.Energy));
            Assert.That(whole & TunnelServicePresets.Lines(TunnelServices.Energy), Is.EqualTo(TunnelServicePresets.Lines(TunnelServices.Energy)));
        }

        [Test]
        public void ABoreHasRoomByItsSizeAndItsNumber()
        {
            BoreLineRoom one = BoreLines.Room(Site(TunnelUse.Road), Rules);
            Assert.That(one.Cables, Is.EqualTo(1.4f).Within(1e-4f));
            Assert.That(one.Pipes, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(one.Apart, Is.False);

            BoreLineRoom twin = BoreLines.Room(Site(TunnelUse.MainLine, 2, 8f), Rules);
            Assert.That(twin.Cables, Is.EqualTo(2.8f).Within(1e-4f));
            Assert.That(twin.Pipes, Is.EqualTo(4.8f).Within(1e-4f));
            Assert.That(twin.Apart, Is.False, "twin round bores have nothing between them");

            Assert.That(BoreLines.Room(Site(TunnelUse.FootCycle, 1, 4f, TunnelShape.Box), Rules).Cables, Is.EqualTo(0.6f).Within(1e-4f));

            BoreLineRoom service = BoreLines.Room(WithServiceBore(Site(TunnelUse.MainLine, 2, 8f)), Rules);
            Assert.That(service.Apart, Is.True);
            Assert.That(service.ApartCables, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(service.ApartPipes, Is.EqualTo(1.2f).Within(1e-4f));

            BoreLineSite box = Site(TunnelUse.Road, 2, 9f, TunnelShape.Box);
            BoreLineRoom gallery = BoreLines.Room(box, Rules);
            Assert.That(gallery.Apart, Is.True, "the gallery between a box's two cells");
            Assert.That(gallery.ApartCables, Is.EqualTo(0.6f).Within(1e-4f));
            box.Bores.ServiceCell = 3f;
            Assert.That(BoreLines.Room(box, Rules).ApartCables, Is.EqualTo(1f).Within(1e-4f), "a service passage is as good as a service bore");
        }

        [Test]
        public void ASmallBoreCannotTakeEveryLine()
        {
            BoreLineSite foot = Site(TunnelUse.FootCycle, 1, 4f, TunnelShape.Box);
            Assert.That(BoreLines.Refusal(Set(BoreLine.LowVoltage, BoreLine.MediumVoltage, BoreLine.Fibre), foot, Rules), Is.Null);
            Assert.That(BoreLines.Refusal(Set(BoreLine.LowVoltage, BoreLine.MediumVoltage, BoreLine.Fibre, BoreLine.HighVoltage), foot, Rules), Does.Contain("cables"));
            Assert.That(BoreLines.Refusal(Set(BoreLine.Water, BoreLine.Sewer), foot, Rules), Is.Null);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Water, BoreLine.Sewer, BoreLine.Heating), foot, Rules), Does.Contain("pipes"));

            // A two-lane road's bore takes everything that may lie beside its traffic.
            BoreLineSet beside = Set(BoreLines.All).With(BoreLine.Gas, false).With(BoreLine.Transmission, false)
                .With(BoreLine.DirectCurrent, false).With(BoreLine.SecondDirectCurrent, false);
            Assert.That(BoreLines.Refusal(beside, Site(TunnelUse.Road), Rules), Is.Null);
            Assert.That(BoreLines.Refusal(beside, Site(TunnelUse.Metro, 1, 5f), Rules), Is.Not.Null, "a single-track metro bore does not");
            Assert.That(BoreLines.Refusal(BoreLineSet.None, foot, Rules), Is.Null);
        }

        [Test]
        public void GasAndTheGridsCableLieApartFromTrafficAndHighVoltageApartFromTrains()
        {
            BoreLineSite road = Site(TunnelUse.Road), railway = Site(TunnelUse.MainLine, 2, 8f), metro = Site(TunnelUse.Metro, 2, 6f);

            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas), road, Rules), Does.Contain("gas main"));
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas), railway, Rules), Does.Contain("gas main"));
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas), WithServiceBore(road), Rules), Is.Null);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas), Site(TunnelUse.Road, 2, 9f, TunnelShape.Box), Rules), Is.Null, "in the gallery between the cells");

            Assert.That(BoreLines.Refusal(Set(BoreLine.HighVoltage), road, Rules), Is.Null, "60 kV beside road traffic");
            Assert.That(BoreLines.Refusal(Set(BoreLine.HighVoltage), Site(TunnelUse.FootCycle, 1, 4f), Rules), Is.Null);
            Assert.That(BoreLines.Refusal(Set(BoreLine.HighVoltage), railway, Rules), Does.Contain("railway"));
            Assert.That(BoreLines.Refusal(Set(BoreLine.HighVoltage), metro, Rules), Does.Contain("railway"));
            Assert.That(BoreLines.Refusal(Set(BoreLine.HighVoltage), WithServiceBore(railway), Rules), Is.Null);

            // The game's stand-in for the Channel Tunnel's power link (#1756): a cable of the grid in the service bore between two railway bores.
            Assert.That(BoreLines.Refusal(Set(BoreLine.Transmission), railway, Rules), Does.Contain("transmission cable"));
            Assert.That(BoreLines.Refusal(Set(BoreLine.Transmission, BoreLine.Fibre, BoreLine.Water), WithServiceBore(railway), Rules), Is.Null);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Transmission, BoreLine.HighVoltage), WithServiceBore(railway), Rules), Does.Contain("cables"),
                "one service bore has no room for both");

            // Water, drains and the small cables lie beside anything.
            Assert.That(BoreLines.Refusal(Set(BoreLine.Water, BoreLine.Fibre, BoreLine.MediumVoltage, BoreLine.LowVoltage, BoreLine.Telephone), metro, Rules), Is.Null);
            Assert.That(BoreLines.MustBeApart(BoreLine.HighVoltage, TunnelUse.Tram, Rules), Is.True);
            Assert.That(BoreLines.MustBeApart(BoreLine.HighVoltage, TunnelUse.BusRoad, Rules), Is.False);
        }

        [Test]
        public void ADirectCurrentLinkLiesBesideTheTrainsOneABore()
        {
            BoreLineSet first = Set(BoreLine.DirectCurrent), both = first.With(BoreLine.SecondDirectCurrent);
            BoreLineSite single = Site(TunnelUse.MainLine, 1, 8f), twin = Site(TunnelUse.MainLine, 2, 8f), road = Site(TunnelUse.Road);

            // Beside the trains though the tunnel has a service bore, as the real one lies (#1756).
            Assert.That(BoreLines.Refusal(first, single, Rules), Is.Null);
            Assert.That(BoreLines.Refusal(both, twin, Rules), Is.Null);
            BoreLineSite channel = WithServiceBore(twin);
            Assert.That(BoreLines.Places(both, channel, Rules).Apart, Is.EqualTo(BoreLineSet.None));
            Assert.That(BoreLines.DrawnIn(both, channel, false, true, Rules), Is.EqualTo(first), "the first in the first bore");
            Assert.That(BoreLines.DrawnIn(both, channel, false, false, Rules), Is.EqualTo(Set(BoreLine.SecondDirectCurrent)), "the second in the other");
            Assert.That(BoreLines.DrawnIn(both, channel, true, false, Rules), Is.EqualTo(BoreLineSet.None));
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.DirectCurrent, twin, Rules), Is.EqualTo(BoreLineWorks.Night), "works beside the trains are night works");
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.DirectCurrent, single, Rules), Is.EqualTo(BoreLineWorks.Closed));

            // One bore takes one link; a service bore takes the second.
            Assert.That(BoreLines.Refusal(both, single, Rules), Does.Contain("one direct-current link"));
            Assert.That(BoreLines.RefusalToAdd(first, BoreLine.SecondDirectCurrent, single, Rules), Does.Contain("twin bores"));
            Assert.That(BoreLines.Refusal(both, WithServiceBore(single), Rules), Is.Null);
            Assert.That(BoreLines.Places(both, WithServiceBore(single), Rules).Apart, Is.EqualTo(Set(BoreLine.SecondDirectCurrent)));

            // Apart from a road's traffic and from people on foot.
            Assert.That(BoreLines.Refusal(first, road, Rules), Does.Contain("beside trains"));
            Assert.That(BoreLines.Refusal(first, Site(TunnelUse.FootCycle, 1, 4f), Rules), Does.Contain("beside trains"));
            Assert.That(BoreLines.Refusal(both, WithServiceBore(road), Rules), Is.Null, "two of 0.5 m in 1 m");
            Assert.That(BoreLines.Refusal(first, Site(TunnelUse.Road, 2, 9f, TunnelShape.Box), Rules), Is.Null, "in the gallery");
            Assert.That(BoreLines.Refusal(first, WithSidewalks(road, 2f, 2f), Rules), Is.Null, "under a sidewalk");

            // The first before the second, and out after it.
            Assert.That(BoreLines.RefusalToAdd(BoreLineSet.None, BoreLine.SecondDirectCurrent, twin, Rules), Does.Contain("first"));
            Assert.That(BoreLines.OrderRefusal(BoreLineSet.None, first, BoreLine.SecondDirectCurrent, true), Does.Contain("first"), "still being laid");
            Assert.That(BoreLines.OrderRefusal(first, BoreLineSet.None, BoreLine.SecondDirectCurrent, true), Is.Null);
            Assert.That(BoreLines.OrderRefusal(both, BoreLineSet.None, BoreLine.DirectCurrent, false), Does.Contain("second"));
            Assert.That(BoreLines.OrderRefusal(both, BoreLineSet.None, BoreLine.SecondDirectCurrent, false), Is.Null);
        }

        [Test]
        public void TwoDirectCurrentCablesAreTwoModulesOfOneKind()
        {
            CrossSection bare = Street;
            bare.Modules.Clear();
            CrossSection one = BoreLines.With(bare, BoreLine.DirectCurrent, true), two = BoreLines.With(one, BoreLine.SecondDirectCurrent, true);
            Assert.That(BoreLines.Of(one), Is.EqualTo(BoreLineSet.DirectCurrent));
            Assert.That(BoreLines.Of(two), Is.EqualTo(BoreLineSet.DirectCurrent | BoreLineSet.SecondDirectCurrent));
            Assert.That(two.Modules.Count, Is.EqualTo(2));
            Assert.That(two.Validate(), Is.Empty);
            Assert.That(BoreLines.Of(BoreLines.With(two, BoreLine.SecondDirectCurrent, false)), Is.EqualTo(BoreLineSet.DirectCurrent));
            Assert.That(BoreLines.With(one, BoreLine.SecondDirectCurrent, false).Modules.Count, Is.EqualTo(1), "there is no second to take out");
            Assert.That(BoreLines.With(one, BoreLine.DirectCurrent, false).Modules, Is.Empty);
            long price = BoreLines.LayCents(bare, BoreLine.DirectCurrent, 1000.0);
            Assert.That(price, Is.EqualTo(UtilityCatalog.ForModule(UtilityKind.Power, Transmission.Dc320).CostCentsPerKm));
            Assert.That(BoreLines.LayCents(two, BoreLine.DirectCurrent, 1000.0), Is.EqualTo(price));
            Assert.That(BoreLines.LayCents(two, BoreLine.SecondDirectCurrent, 1000.0), Is.EqualTo(price));
        }

        [Test]
        public void ASecondDirectCurrentCableIsNoLongerWantedWithoutTheFirst()
        {
            BoreLineSet both = BoreLineSet.Fibre | BoreLineSet.DirectCurrent | BoreLineSet.SecondDirectCurrent;
            Assert.That(both.Chosen(BoreLine.DirectCurrent, false), Is.EqualTo(BoreLineSet.Fibre));
            Assert.That(both.Chosen(BoreLine.SecondDirectCurrent, false), Is.EqualTo(BoreLineSet.Fibre | BoreLineSet.DirectCurrent));
            Assert.That(both.Chosen(BoreLine.Fibre, false), Is.EqualTo(BoreLineSet.DirectCurrent | BoreLineSet.SecondDirectCurrent));
            Assert.That(BoreLineSet.None.Chosen(BoreLine.DirectCurrent, true), Is.EqualTo(BoreLineSet.DirectCurrent));
        }

        [Test]
        public void GasAndTheGridsCableMayLieUnderTheSidewalksOfARoadTunnel()
        {
            BoreLineSite plain = Site(TunnelUse.Road), road = WithSidewalks(plain, 2f, 2f);
            BoreLineRoom room = BoreLines.Room(road, Rules);
            Assert.That(room.Apart, Is.False, "sidewalks are no space apart");
            Assert.That(room.Under, Is.True);
            Assert.That(room.UnderLeft, Is.EqualTo(1.2f).Within(1e-4f), "0.6 of a 2 m sidewalk");
            Assert.That(room.UnderRight, Is.EqualTo(1.2f).Within(1e-4f));
            Assert.That(BoreLines.Room(plain, Rules).Under, Is.False);
            Assert.That(room.Cables, Is.EqualTo(BoreLines.Room(plain, Rules).Cables), "the bores' own room is what it was");

            // Each alone, and both: 0.4 m and 0.9 m do not fit one 1.2 m trench, so one lies under each sidewalk.
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas), road, Rules), Is.Null);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Transmission), road, Rules), Is.Null);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas, BoreLine.Transmission), road, Rules), Is.Null);
            BoreLinePlaces places = BoreLines.Places(Set(BoreLine.Gas, BoreLine.Transmission, BoreLine.Water), road, Rules);
            Assert.That(places.UnderLeft, Is.EqualTo(BoreLineSet.Transmission), "the widest first");
            Assert.That(places.UnderRight, Is.EqualTo(BoreLineSet.Gas));
            Assert.That(places.Apart, Is.EqualTo(BoreLineSet.None));
            Assert.That(BoreLines.UnderSidewalk(Set(BoreLine.Gas, BoreLine.Water), road, Rules), Is.EqualTo(BoreLineSet.Gas), "water lies in the bore as ever");

            // One wide sidewalk takes both; one sidewalk of 2 m takes either, not both.
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas, BoreLine.Transmission), WithSidewalks(plain, 2.5f, 0f), Rules), Is.Null, "1.3 m in a 1.5 m trench");
            BoreLineSite oneSide = WithSidewalks(plain, 0f, 2f);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Transmission), oneSide, Rules), Is.Null);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas, BoreLine.Transmission), oneSide, Rules), Does.Contain("under the sidewalks"));
            Assert.That(BoreLines.RefusalToAdd(Set(BoreLine.Transmission), BoreLine.Gas, oneSide, Rules), Does.Contain("under the sidewalks"), "what lies there counts");
            Assert.That(BoreLines.RefusalToAdd(Set(BoreLine.Transmission), BoreLine.Fibre, oneSide, Rules), Is.Null, "fibre lies in the bore");

            // Narrow sidewalks: 0.6 m of trench under 1 m takes a gas main, not the grid's three cables.
            BoreLineSite narrow = WithSidewalks(plain, 1f, 1f);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas), narrow, Rules), Is.Null);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Transmission), narrow, Rules), Does.Contain("under the sidewalks"));
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas), WithSidewalks(plain, 0.5f, 0.5f), Rules), Does.Contain("under the sidewalks"));

            // Without sidewalks the refusal names all three kinds of tunnel that can.
            foreach (BoreLine line in new[] { BoreLine.Gas, BoreLine.Transmission })
            {
                string why = BoreLines.Refusal(Set(line), plain, Rules);
                Assert.That(why, Does.Contain("service bore").And.Contain(line == BoreLine.Transmission ? "service passage" : "gallery").And.Contain("road tunnel with sidewalks"), line.ToString());
            }

            // Only a road's or a bus road's tunnel: a tram's, a railway's, a footpath's and a canal's have no such trench.
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas), WithSidewalks(Site(TunnelUse.BusRoad), 2f, 2f), Rules), Is.Null);
            foreach (TunnelUse use in new[] { TunnelUse.Tram, TunnelUse.MainLine, TunnelUse.Metro, TunnelUse.FootCycle, TunnelUse.Canal })
            {
                BoreLineSite other = WithSidewalks(Site(use, 1, 8f), 2f, 2f);
                Assert.That(BoreLines.Room(other, Rules).Under, Is.False, use.ToString());
                Assert.That(BoreLines.Refusal(Set(BoreLine.Gas), other, Rules), Does.Contain("gas main"), use.ToString());
            }

            // What lies under a sidewalk takes none of the bores' room.
            BoreLineSite small = Site(TunnelUse.Road, 1, 6f);
            BoreLineSet pipes = Set(BoreLine.Water, BoreLine.Sewer, BoreLine.Gas);
            Assert.That(BoreLines.RefusalToAdd(pipes, BoreLine.StormDrain, small, Rules), Does.Contain("pipes"), "2.1 m in 1.8 m of invert");
            Assert.That(BoreLines.RefusalToAdd(pipes, BoreLine.StormDrain, WithSidewalks(small, 2f, 2f), Rules), Is.Null, "the gas main is out of the invert");
        }

        [Test]
        public void ALineLiesInTheServiceBoreOrTheGalleryBeforeItLiesUnderASidewalk()
        {
            BoreLineSet both = Set(BoreLine.Gas, BoreLine.Transmission);
            BoreLinePlaces service = BoreLines.Places(both, WithSidewalks(WithServiceBore(Site(TunnelUse.Road)), 2f, 2f), Rules);
            Assert.That(service.Apart, Is.EqualTo(both), "a service bore has room for both");
            Assert.That(service.Under, Is.EqualTo(BoreLineSet.None));

            // A box's gallery takes the gas main; the grid's cable is too wide for it and goes under a sidewalk.
            BoreLineSite box = Site(TunnelUse.Road, 2, 9f, TunnelShape.Box);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Transmission), box, Rules), Does.Contain("cables"), "0.9 m in a gallery of 0.6 m");
            BoreLinePlaces gallery = BoreLines.Places(both, WithSidewalks(box, 2f, 2f), Rules);
            Assert.That(gallery.Apart, Is.EqualTo(BoreLineSet.Gas));
            Assert.That(gallery.UnderLeft, Is.EqualTo(BoreLineSet.Transmission));
            Assert.That(BoreLines.Refusal(both, WithSidewalks(box, 2f, 2f), Rules), Is.Null);

            // A tunnel from before the rules: gas beside the traffic is in no place apart, and stays where it is.
            BoreLinePlaces old = BoreLines.Places(both, Site(TunnelUse.Road), Rules);
            Assert.That(old.Apart | old.Under, Is.EqualTo(BoreLineSet.None));
            Assert.That(BoreLines.Places(BoreLineSet.None, WithSidewalks(Site(TunnelUse.Road), 2f, 2f), Rules).Under, Is.EqualTo(BoreLineSet.None));
        }

        [Test]
        public void GasUnderASidewalkCostsMoreAndRaisesTheRiskALittle()
        {
            CrossSection street = Street;
            long gas = BoreLines.LayCents(street, BoreLine.Gas, 1000.0), grid = BoreLines.LayCents(street, BoreLine.Transmission, 1000.0);
            Assert.That(BoreLines.SidewalkFactor(BoreLine.Gas, Rules), Is.EqualTo(1.5).Within(1e-9));
            Assert.That(BoreLines.SidewalkFactor(BoreLine.Transmission, Rules), Is.EqualTo(1.0));
            Assert.That(BoreLines.SidewalkExtraCents(street, BoreLine.Gas, 1000.0, Rules), Is.EqualTo((long)Math.Round(gas * 0.5)), "built with the tunnel: half as much again");
            Assert.That(BoreLines.SidewalkExtraCents(street, BoreLine.Transmission, 1000.0, Rules), Is.EqualTo(0));
            Assert.That(BoreLines.ChangeCents(street, BoreLine.Gas, true, 1000.0, Rules, underSidewalk: true), Is.EqualTo((long)Math.Round(gas * 1.5 * 1.5)), "laid later: both premiums");
            Assert.That(BoreLines.ChangeCents(street, BoreLine.Gas, false, 1000.0, Rules, underSidewalk: true), Is.EqualTo((long)Math.Round(gas * 1.5 * 0.2)));
            Assert.That(BoreLines.ChangeCents(street, BoreLine.Gas, true, 1000.0, Rules), Is.EqualTo((long)Math.Round(gas * 1.5)), "in a service bore as before");
            Assert.That(BoreLines.ChangeCents(street, BoreLine.Transmission, true, 1000.0, Rules, underSidewalk: true), Is.EqualTo((long)Math.Round(grid * 1.5)), "the cable costs the same there");

            var rules = new BoreLineRules();
            Assert.That(rules.Set("sidewalk_gas_factor", 2), Is.True);
            Assert.That(BoreLines.SidewalkExtraCents(street, BoreLine.Gas, 1000.0, rules), Is.EqualTo(gas));
            Assert.That(rules.Set("sidewalk_trench_share", 0), Is.True);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas), WithSidewalks(Site(TunnelUse.Road), 2f, 2f), rules), Does.Contain("gas main"), "no trench: as a plain bore");

            // The risk: a lorry's fire becomes major a tenth more often while gas lies under a sidewalk, and only then.
            BoreLineSite road = WithSidewalks(Site(TunnelUse.Road), 2f, 2f);
            Assert.That(BoreLines.MajorFireFactor(Set(BoreLine.Gas, BoreLine.Water), road, Rules), Is.EqualTo(1.1).Within(1e-9));
            Assert.That(BoreLines.MajorFireFactor(Set(BoreLine.Transmission, BoreLine.Water), road, Rules), Is.EqualTo(1.0));
            Assert.That(BoreLines.MajorFireFactor(Set(BoreLine.Gas), WithSidewalks(WithServiceBore(Site(TunnelUse.Road)), 2f, 2f), Rules), Is.EqualTo(1.0), "in the service bore");
            Assert.That(BoreLines.MajorFireFactor(Set(BoreLine.Gas), Site(TunnelUse.Road), Rules), Is.EqualTo(1.0));

            // In the rolls: every fire that was major still is, some lorry fires become major, and nothing else changes.
            var tunnels = new TunnelRules();
            int majors = 0, more = 0;
            for (long day = 0; day < 4000; day++)
            {
                TunnelFireKind plain = TunnelFires.Roll(tunnels, 11, day, 5, 2e6, 2e6, TunnelAdr.A, 200.0);
                TunnelFireKind withGas = TunnelFires.Roll(tunnels, 11, day, 5, 2e6, 2e6, TunnelAdr.A, 200.0, majorFactor: 2.0);
                Assert.That(TunnelFires.Roll(tunnels, 11, day, 5, 2e6, 2e6, TunnelAdr.A, 200.0, majorFactor: 1.0), Is.EqualTo(plain));
                if (plain == TunnelFireKind.Major)
                {
                    majors++;
                    Assert.That(withGas, Is.EqualTo(TunnelFireKind.Major));
                }
                else if (withGas != plain)
                {
                    more++;
                    Assert.That(plain, Is.EqualTo(TunnelFireKind.Lorry));
                    Assert.That(withGas, Is.EqualTo(TunnelFireKind.Major));
                }
            }

            Assert.That(majors, Is.GreaterThan(0));
            Assert.That(more, Is.GreaterThan(0));
        }

        [Test]
        public void LayingALineInAStandingTunnelTakesDaysByItsLengthAndCablesGoFasterThanPipes()
        {
            // A 420 m tunnel: a cable is pulled through 200 m a day, a pipe laid through 60 m.
            Assert.That(BoreLines.ChangeDays(BoreLine.Fibre, true, 420.0, Rules), Is.EqualTo(3));
            Assert.That(BoreLines.ChangeDays(BoreLine.Water, true, 420.0, Rules), Is.EqualTo(7), "a whole number of days is not rounded up");
            Assert.That(BoreLines.ChangeDays(BoreLine.Transmission, true, 5000.0, Rules), Is.EqualTo(25));
            Assert.That(BoreLines.ChangeDays(BoreLine.Gas, true, 5000.0, Rules), Is.EqualTo(84));
            foreach (BoreLine line in BoreLines.All)
            {
                Assert.That(BoreLines.ChangeDays(line, true, 30.0, Rules), Is.EqualTo(1), line + ": a day at least");
                Assert.That(BoreLines.ChangeDays(line, false, 30.0, Rules), Is.EqualTo(1), line + ": a day at least to take out");
                Assert.That(BoreLines.ChangeDays(line, true, 3000.0, Rules), Is.EqualTo(BoreLines.IsPipe(line) ? 50 : 15), line.ToString());
                Assert.That(BoreLines.ChangeDays(line, true, 0.0, Rules), Is.EqualTo(0), line + ": nothing to lay");
                // Taking it out: about a third of laying it.
                int laying = BoreLines.ChangeDays(line, true, 3000.0, Rules), out3 = BoreLines.ChangeDays(line, false, 3000.0, Rules);
                Assert.That(out3, Is.EqualTo((int)Math.Ceiling(laying * 0.33 - 1e-6)), line.ToString());
                Assert.That(out3, Is.LessThan(laying), line.ToString());
            }

            Assert.That(BoreLines.ChangeDays(BoreLine.Fibre, false, 420.0, Rules), Is.EqualTo(1));
            Assert.That(BoreLines.ChangeDays(BoreLine.Water, false, 420.0, Rules), Is.EqualTo(3));

            // A ruleset sets the pace; without one the line is laid at once and nothing closes.
            var rules = new BoreLineRules();
            Assert.That(rules.Set("cable_metres_per_day", 100), Is.True);
            Assert.That(rules.Set("pipe_metres_per_day", 0), Is.True);
            Assert.That(rules.Set("removal_days_share", 0.5), Is.True);
            Assert.That(BoreLines.ChangeDays(BoreLine.Fibre, true, 420.0, rules), Is.EqualTo(5));
            Assert.That(BoreLines.ChangeDays(BoreLine.Fibre, false, 420.0, rules), Is.EqualTo(3));
            Assert.That(BoreLines.ChangeDays(BoreLine.Water, true, 420.0, rules), Is.EqualTo(0));
            Assert.That(BoreLines.ChangeDays(BoreLine.Water, false, 420.0, rules), Is.EqualTo(0));
            Assert.That(rules.Set("cable_metres_per_day", -1), Is.False);
            Assert.That(Rules.CableMetresPerDay, Is.EqualTo(200.0));
            Assert.That(Rules.PipeMetresPerDay, Is.EqualTo(60.0));
            Assert.That(Rules.RemovalDaysShare, Is.EqualTo(0.33).Within(1e-9));
        }

        [Test]
        public void WorksOnALineInTheServiceBoreOrTheGalleryAreApartFromTheTraffic()
        {
            BoreLineSite plain = Site(TunnelUse.Road), service = WithServiceBore(plain), box = Site(TunnelUse.Road, 2, 9f, TunnelShape.Box);
            BoreLineSite railway = WithServiceBore(Site(TunnelUse.MainLine, 2, 8f));

            // What must lie apart lies in the service bore or the gallery: its works leave the traffic alone.
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Gas, service, Rules), Is.EqualTo(BoreLineWorks.Apart));
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Transmission, service, Rules), Is.EqualTo(BoreLineWorks.Apart));
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Gas, box, Rules), Is.EqualTo(BoreLineWorks.Apart), "a box's gallery");
            Assert.That(BoreLines.Works(Set(BoreLine.Fibre, BoreLine.Water), BoreLine.Transmission, railway, Rules), Is.EqualTo(BoreLineWorks.Apart), "the grid's cable through a railway's service bore");
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.HighVoltage, railway, Rules), Is.EqualTo(BoreLineWorks.Apart), "60 kV keeps away from the track");
            // Laying it and taking it out: the same place, so the same works.
            Assert.That(BoreLines.Works(Set(BoreLine.Gas), BoreLine.Gas, service, Rules), Is.EqualTo(BoreLineWorks.Apart));

            // Everything else lies beside the traffic, service bore or not, and so does a line under a sidewalk.
            foreach (BoreLine line in new[] { BoreLine.Water, BoreLine.Fibre, BoreLine.MediumVoltage, BoreLine.HighVoltage, BoreLine.Heating })
            {
                Assert.That(BoreLines.Works(BoreLineSet.None, line, service, Rules), Is.Not.EqualTo(BoreLineWorks.Apart), line + " beside a road");
                Assert.That(BoreLines.Works(BoreLineSet.None, line, plain, Rules), Is.EqualTo(BoreLineWorks.Closed), line + " in a plain bore");
            }

            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Fibre, railway, Rules), Is.Not.EqualTo(BoreLineWorks.Apart));
            BoreLineSite sidewalks = WithSidewalks(plain, 2f, 2f);
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Gas, sidewalks, Rules), Is.EqualTo(BoreLineWorks.Closed), "the trench is dug from the road");
            // A service bore that is full sends the next line under a sidewalk: those works are at the road again.
            BoreLineSite both = WithSidewalks(service, 2f, 2f);
            var tight = new BoreLineRules();
            Assert.That(tight.Set("service_pipe_room", 0.0), Is.True);
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Gas, both, Rules), Is.EqualTo(BoreLineWorks.Apart));
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Gas, both, tight), Is.Not.EqualTo(BoreLineWorks.Apart));

            // The player is told which.
            Assert.That(BoreLines.WorksNote(BoreLineWorks.Apart, false), Does.Contain("stays open"));
            Assert.That(BoreLines.WorksNote(BoreLineWorks.Apart, true), Is.EqualTo(BoreLines.WorksNote(BoreLineWorks.Apart, false)));
            Assert.That(BoreLines.WorksNote(BoreLineWorks.Closed, false), Does.Contain("closed"));
            Assert.That(BoreLines.WorksNote(BoreLineWorks.Closed, true), Does.Contain("Half"));
        }

        [Test]
        public void ALineThatLiesApartKeepsItsPlaceWhateverTheOrderTheLinesAreLaidIn()
        {
            // A railway with a service bore, which has 1 m for cables: the 60 kV cable (0.45 m) lies in it.
            BoreLineSite railway = WithServiceBore(Site(TunnelUse.MainLine, 2, 8f));
            Assert.That(BoreLines.Places(Set(BoreLine.HighVoltage), railway, Rules).Apart, Is.EqualTo(BoreLineSet.HighVoltage));
            // The grid's cable (0.9 m) is placed first and would take the service bore, and the 60 kV cable would lie beside the track.
            Assert.That(BoreLines.Places(Set(BoreLine.HighVoltage, BoreLine.Transmission), railway, Rules).Apart, Is.EqualTo(BoreLineSet.Transmission));
            Assert.That(BoreLines.RefusalToAdd(Set(BoreLine.HighVoltage), BoreLine.Transmission, railway, Rules), Does.Contain("cables"),
                "refused, as in the other order and as for a new tunnel with both");
            Assert.That(BoreLines.RefusalToAdd(Set(BoreLine.Transmission), BoreLine.HighVoltage, railway, Rules), Does.Contain("cables"));
            Assert.That(BoreLines.Refusal(Set(BoreLine.Transmission, BoreLine.HighVoltage), railway, Rules), Does.Contain("cables"));
            Assert.That(BoreLines.RefusalToAdd(Set(BoreLine.HighVoltage), BoreLine.Fibre, railway, Rules), Is.Null, "a line beside the track pushes nothing out");
            Assert.That(BoreLines.RefusalToAdd(Set(BoreLine.HighVoltage), BoreLine.Gas, railway, Rules), Is.Null, "pipes have their own room in the service bore");

            // A road tunnel with one sidewalk of 2 m, so one trench of 1.2 m: the gas main (0.4 m) lies in it.
            BoreLineSite oneSide = WithSidewalks(Site(TunnelUse.Road), 0f, 2f);
            Assert.That(BoreLines.UnderSidewalk(Set(BoreLine.Gas), oneSide, Rules), Is.EqualTo(BoreLineSet.Gas));
            Assert.That(BoreLines.UnderSidewalk(Set(BoreLine.Gas, BoreLine.Transmission), oneSide, Rules), Is.EqualTo(BoreLineSet.Transmission), "the widest first");
            Assert.That(BoreLines.RefusalToAdd(Set(BoreLine.Gas), BoreLine.Transmission, oneSide, Rules), Does.Contain("under the sidewalks"),
                "the cable would leave the gas main 0.3 m, and it would lie beside the traffic");
            Assert.That(BoreLines.RefusalToAdd(Set(BoreLine.Transmission), BoreLine.Gas, oneSide, Rules), Does.Contain("under the sidewalks"));

            // A trench on each side: the cable takes the left one and the gas main moves to the right. It still lies apart.
            BoreLineSite both = WithSidewalks(Site(TunnelUse.Road), 2f, 2f);
            Assert.That(BoreLines.Places(Set(BoreLine.Gas), both, Rules).UnderLeft, Is.EqualTo(BoreLineSet.Gas));
            Assert.That(BoreLines.RefusalToAdd(Set(BoreLine.Gas), BoreLine.Transmission, both, Rules), Is.Null);
            Assert.That(BoreLines.Places(Set(BoreLine.Gas, BoreLine.Transmission), both, Rules).UnderRight, Is.EqualTo(BoreLineSet.Gas));

            // What had no place before (a tunnel from before the rules) is still not judged.
            Assert.That(BoreLines.RefusalToAdd(Set(BoreLine.Transmission, BoreLine.HighVoltage), BoreLine.Fibre, railway, Rules), Is.Null);
            BoreLineSite old = Site(TunnelUse.MainLine, 2, 8f);
            Assert.That(BoreLines.RefusalToAdd(Set(BoreLine.HighVoltage), BoreLine.Fibre, old, Rules), Is.Null);
            Assert.That(BoreLines.RefusalToAdd(Set(BoreLine.HighVoltage), BoreLine.Water, old, Rules), Is.Null);
        }

        [Test]
        public void TheDaysOfWorksOnALineFollowTheGamesConstructionSpeed()
        {
            GameSetup before = GameSetup.Current;
            try
            {
                GameSetup.Current = new GameSetup();
                int cable = BoreLines.ChangeDays(BoreLine.Transmission, true, 50_000.0, Rules, BoreLineWorks.Apart);
                int night = BoreLines.ChangeDays(BoreLine.Fibre, true, 420.0, Rules, BoreLineWorks.Night);
                Assert.That((cable, night), Is.EqualTo((250, 7)));
                Assert.That((ConstructionSpeeds.NowDays(cable), ConstructionSpeeds.NowDays(night)), Is.EqualTo((250, 7)), "realistic");

                GameSetup.Current.ConstructionSpeed = ConstructionSpeed.Brisk;
                Assert.That((ConstructionSpeeds.NowDays(cable), ConstructionSpeeds.NowDays(night)), Is.EqualTo((50, 2)), "a fifth, rounded up");
                GameSetup.Current.ConstructionSpeed = ConstructionSpeed.Fast;
                Assert.That((ConstructionSpeeds.NowDays(cable), ConstructionSpeeds.NowDays(night)), Is.EqualTo((5, 1)), "a fiftieth, a day at least");
                Assert.That(ConstructionSpeeds.NowDays(0), Is.EqualTo(0), "no works stay no works");

                // The cheat builds at once, at any speed.
                GameSetup.Current.Cheats = Cheats.InstantConstruction;
                Assert.That((ConstructionSpeeds.NowDays(cable), ConstructionSpeeds.NowDays(night)), Is.EqualTo((0, 0)));
                GameSetup.Current.ConstructionSpeed = ConstructionSpeed.Realistic;
                Assert.That(ConstructionSpeeds.NowDays(cable), Is.EqualTo(0));
            }
            finally
            {
                GameSetup.Current = before;
            }
        }

        [Test]
        public void WorksBesideTheTrafficOfATunnelWithTwinBoresOrAServiceBoreAreNightWorks()
        {
            BoreLineSite single = Site(TunnelUse.Road), twin = Site(TunnelUse.Road, 2), service = WithServiceBore(Site(TunnelUse.Road));
            BoreLineSite railway = WithServiceBore(Site(TunnelUse.MainLine, 2, 8f)), box = Site(TunnelUse.Road, 2, 9f, TunnelShape.Box);

            // One bore and no service bore: closed for the days, as built.
            Assert.That(BoreLines.NightWorks(single.Bores, Rules), Is.False);
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Fibre, single, Rules), Is.EqualTo(BoreLineWorks.Closed));
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Gas, WithSidewalks(single, 2f, 2f), Rules), Is.EqualTo(BoreLineWorks.Closed), "under a sidewalk of a single bore");
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Fibre, Site(TunnelUse.MainLine, 1, 11f), Rules), Is.EqualTo(BoreLineWorks.Closed), "two tracks in one bore");

            // Twin bores, a box's two cells or a service bore: at night.
            foreach (BoreLineSite site in new[] { twin, service, railway, box })
            {
                Assert.That(BoreLines.NightWorks(site.Bores, Rules), Is.True);
                Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Fibre, site, Rules), Is.EqualTo(BoreLineWorks.Night));
                Assert.That(BoreLines.Works(Set(BoreLine.Water), BoreLine.Water, site, Rules), Is.EqualTo(BoreLineWorks.Night), "taking one out too");
            }

            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Gas, WithSidewalks(twin, 2f, 2f), Rules), Is.EqualTo(BoreLineWorks.Night), "under a sidewalk of twin bores");
            // What lies in the service bore is still laid from there, by day, with nothing closed.
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Transmission, railway, Rules), Is.EqualTo(BoreLineWorks.Apart));

            // Three times as long: a few hours a night. A day at least, and a third of that to take it out.
            Assert.That(BoreLines.ChangeDays(BoreLine.Fibre, true, 420.0, Rules, BoreLineWorks.Night), Is.EqualTo(7), "2.1 days by day");
            Assert.That(BoreLines.ChangeDays(BoreLine.Fibre, true, 420.0, Rules, BoreLineWorks.Closed), Is.EqualTo(3));
            Assert.That(BoreLines.ChangeDays(BoreLine.Fibre, true, 420.0, Rules, BoreLineWorks.Apart), Is.EqualTo(3), "by day in the service bore");
            Assert.That(BoreLines.ChangeDays(BoreLine.Fibre, true, 50_000.0, Rules, BoreLineWorks.Night), Is.EqualTo(750), "a cable through 50 km of railway tunnel");
            Assert.That(BoreLines.ChangeDays(BoreLine.Transmission, true, 50_000.0, Rules, BoreLineWorks.Apart), Is.EqualTo(250));
            Assert.That(BoreLines.ChangeDays(BoreLine.Water, false, 420.0, Rules, BoreLineWorks.Night), Is.EqualTo(7), "2.31 days by day");
            Assert.That(BoreLines.ChangeDays(BoreLine.Fibre, true, 30.0, Rules, BoreLineWorks.Night), Is.EqualTo(1));

            // From ten at night to five in the morning.
            Assert.That(Rules.NightWorksFromMinute, Is.EqualTo(22 * 60));
            Assert.That(Rules.NightWorksToMinute, Is.EqualTo(5 * 60));
            Assert.That(Rules.NightWorks, Is.True);

            // A ruleset sets the factor and the hours; without a factor, or with hours that are none, there are no night works.
            var rules = new BoreLineRules();
            Assert.That(rules.Set("night_works_factor", 2), Is.True);
            Assert.That(rules.Set("night_works_from", 0.5), Is.True);
            Assert.That(rules.Set("night_works_to", 4.5), Is.True);
            Assert.That(rules.NightWorksFromMinute, Is.EqualTo(30));
            Assert.That(rules.NightWorksToMinute, Is.EqualTo(270));
            Assert.That(BoreLines.ChangeDays(BoreLine.Fibre, true, 420.0, rules, BoreLineWorks.Night), Is.EqualTo(5));
            Assert.That(rules.Set("night_works_from", 25), Is.False, "not an hour of the day");
            Assert.That(rules.Set("night_works_to", 24), Is.True);
            Assert.That(rules.NightWorksToMinute, Is.EqualTo(0), "midnight");
            Assert.That(rules.Set("night_works_factor", 0), Is.True);
            Assert.That(rules.NightWorks, Is.False);
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Fibre, twin, rules), Is.EqualTo(BoreLineWorks.Closed));
            var allDay = new BoreLineRules();
            Assert.That(allDay.Set("night_works_from", 6), Is.True);
            Assert.That(allDay.Set("night_works_to", 6), Is.True);
            Assert.That(BoreLines.Works(BoreLineSet.None, BoreLine.Fibre, twin, allDay), Is.EqualTo(BoreLineWorks.Closed), "no hours: no night works");

            // The player is told.
            Assert.That(BoreLines.WorksNote(BoreLineWorks.Night, false), Does.Contain("night works").And.Contain("closed at night"));
            Assert.That(BoreLines.WorksNote(BoreLineWorks.Night, true), Does.Contain("night works").And.Contain("half"));
        }

        [Test]
        public void SidewalksOverAGasMainOrTheGridsCableCannotBeTakenOut()
        {
            Assert.That(BoreLines.SidewalksNeeded(BoreLineSet.None), Is.Null);
            Assert.That(BoreLines.SidewalksNeeded(BoreLineSet.Gas), Does.Contain("gas main").And.Contain("first"));
            Assert.That(BoreLines.SidewalksNeeded(BoreLineSet.Transmission), Does.Contain("transmission cable").And.Contain("first"));
            Assert.That(BoreLines.SidewalksNeeded(BoreLineSet.Gas | BoreLineSet.Transmission), Does.Contain("lines").And.Contain("first"));
            foreach (BoreLine line in BoreLines.All) Assert.That(BoreLines.UnderSidewalkNote(line), Does.Contain("under the sidewalk"), line.ToString());
        }

        [Test]
        public void AStandingTunnelKeepsWhatItCarriesAndIsJudgedOnWhatIsAdded()
        {
            BoreLineSite road = Site(TunnelUse.Road);
            BoreLineSet carried = Set(BoreLine.Gas, BoreLine.Heating);   // built before the rules: gas beside the traffic
            Assert.That(BoreLines.RefusalToAdd(carried, BoreLine.Fibre, road, Rules), Is.Null);
            Assert.That(BoreLines.RefusalToAdd(carried, BoreLine.Gas, road, Rules), Is.Null, "it is there already");
            Assert.That(BoreLines.RefusalToAdd(carried, BoreLine.Transmission, road, Rules), Does.Contain("transmission cable"));
            Assert.That(BoreLines.RefusalToAdd(carried, BoreLine.Water, Site(TunnelUse.Road, 1, 5f), Rules), Does.Contain("pipes"), "what is there counts against the room");
            Assert.That(BoreLines.RefusalToAdd(carried, BoreLine.MediumVoltage, Site(TunnelUse.Road, 1, 5f), Rules), Is.Null, "pipes take no room from cables");
        }

        [Test]
        public void ARulesetCanChangeTheRoomAndWhatSharesABore()
        {
            var rules = new BoreLineRules();
            Assert.That(rules.Set("gas_apart", 0), Is.True);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas), Site(TunnelUse.Road), rules), Is.Null);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Gas), Site(TunnelUse.Road), Rules), Is.Not.Null, "the game's own rules are not touched");
            Assert.That(rules.Set("gas_apart", 4), Is.False);
            Assert.That(rules.Set("water_apart", 1), Is.True);
            Assert.That(rules.Apart(BoreLine.Water), Is.EqualTo(BoreLineApart.FromTrains));
            Assert.That(BoreLines.Refusal(Set(BoreLine.Water), Site(TunnelUse.Metro), rules), Does.Contain("railway"));
            Assert.That(rules.Set("cable_room", 0.2), Is.True);
            Assert.That(BoreLines.Refusal(Set(BoreLine.MediumVoltage), Site(TunnelUse.Road), rules), Does.Contain("cables"));
            Assert.That(rules.Set("nonsense", 1), Is.False);
            Assert.That(rules.Set("cable_room", -1), Is.False);
            Assert.That(rules.Set("later_premium", double.NaN), Is.False);

            BoreLineRules copy = rules.Clone();
            copy.Set("cable_room", 5);
            Assert.That(rules.CableRoom, Is.EqualTo(0.2f).Within(1e-6f));
            foreach (string key in BoreLineRules.Keys) Assert.That(copy.Get(key), Is.GreaterThanOrEqualTo(0.0), key);

            TunnelRules tunnels = new TunnelRules(), cloned = tunnels.Clone();
            cloned.Lines.Set("removal_share", 0.9);
            Assert.That(tunnels.Lines.RemovalShare, Is.EqualTo(0.2).Within(1e-9));
        }

        [Test]
        public void EachLineHasItsPriceByLengthAndALaterChangeCostsMore()
        {
            CrossSection street = Street;
            foreach (BoreLine line in BoreLines.All)
            {
                long km = BoreLines.LayCents(street, line, 1000.0);
                Assert.That(km, Is.GreaterThan(0), line.ToString());
                Assert.That(BoreLines.LayCents(street, line, 2000.0), Is.EqualTo(2 * km).Within(2), line + " by length");
                Assert.That(BoreLines.ChangeCents(street, line, true, 1000.0, Rules), Is.EqualTo((long)System.Math.Round(km * 1.5)), line.ToString());
                Assert.That(BoreLines.ChangeCents(street, line, false, 1000.0, Rules), Is.EqualTo((long)System.Math.Round(km * 0.2)), line.ToString());
            }

            // The price is the line's own, whether or not the street has it already.
            CrossSection withWater = BoreLines.With(street, BoreLine.Water, true), noWater = BoreLines.With(street, BoreLine.Water, false);
            Assert.That(BoreLines.LayCents(withWater, BoreLine.Water, 500.0), Is.EqualTo(BoreLines.LayCents(noWater, BoreLine.Water, 500.0)));

            // The cables no street has are priced as the utility catalogue prices them, not as medium voltage.
            long high = BoreLines.LayCents(street, BoreLine.HighVoltage, 1000.0), grid = BoreLines.LayCents(street, BoreLine.Transmission, 1000.0);
            Assert.That(high, Is.EqualTo(UtilityCatalog.ForModule(UtilityKind.Power, BoreLines.HighVoltage).CostCentsPerKm));
            Assert.That(grid, Is.EqualTo(UtilityCatalog.ForModule(UtilityKind.Power, Transmission.Kv220).CostCentsPerKm));
            Assert.That(high, Is.GreaterThan(BoreLines.LayCents(street, BoreLine.MediumVoltage, 1000.0)));
            Assert.That(grid, Is.GreaterThan(high));

            // And kept at the share every line under a road is.
            CrossSection carrying = BoreLines.With(noWater, BoreLine.HighVoltage, true);
            long more = RoadCosts.UpkeepPerYear(carrying, 1000.0)[RoadCostItem.Utilities] - RoadCosts.UpkeepPerYear(BoreLines.With(carrying, BoreLine.HighVoltage, false), 1000.0)[RoadCostItem.Utilities];
            Assert.That(more, Is.EqualTo(high * RoadCostRules.Current.UtilitiesUpkeepBp / RoadCostRules.BasisPoints).Within(1));
        }

        sealed class Bores : ITunnelBores
        {
            public readonly List<TunnelBore> List = new List<TunnelBore>();
            public uint BoresVersion { get; set; } = 1;
            public void AddBores(List<TunnelBore> into) => into.AddRange(List);
        }

        [TearDown]
        public void Forget() => TunnelBoreRegistry.Clear();

        /// <summary>What is drawn inside a straight bore 60 m long that carries these lines.</summary>
        static List<InsideVertex> Inside(BoreOutline outline, BoreLineSet lines, TunnelUse use = TunnelUse.Road)
        {
            var bore = new TunnelBore
            {
                Path = new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 60f) }, Outline = outline, Use = use, Lines = lines, WalkwayRight = true,
                Start = TunnelMouth.Opens(TunnelPortalKind.Headwall), End = TunnelMouth.Opens(TunnelPortalKind.Headwall),
            };
            TunnelBoreRegistry.Clear();
            var source = new Bores();
            source.List.Add(bore);
            TunnelBoreRegistry.Register(source);
            TunnelBoreRegistry.Refresh();
            var vertices = new List<InsideVertex>();
            TunnelInsides.Build(bore, 0f, 60f, vertices);
            return vertices;
        }

        [Test]
        public void TheLinesAreDrawnAlongTheWallsInsideTheBore()
        {
            foreach (BoreOutline outline in new[] { BoreOutline.Round(5f, 2f), BoreOutline.Box(10f, 6f, -0.5f), BoreOutline.Arched(9f, 7f, -0.4f, 4.5f) })
            {
                List<InsideVertex> bare = Inside(outline, BoreLineSet.None);
                List<InsideVertex> cable = Inside(outline, BoreLineSet.MediumVoltage), pipe = Inside(outline, BoreLineSet.Water);
                List<InsideVertex> both = Inside(outline, BoreLineSet.MediumVoltage | BoreLineSet.Water | BoreLineSet.Fibre);
                Assert.That(cable.Count, Is.GreaterThan(bare.Count), "a cable is drawn");
                Assert.That(pipe.Count, Is.GreaterThan(cable.Count), "a pipe is a round, a cable a flat run");
                Assert.That(both.Count, Is.GreaterThan(pipe.Count));
                Assert.That(both.Count % 3, Is.EqualTo(0));

                // Over head height, and never through the lining: the cable on the right wall, over the walkway, the pipe on the left.
                float floor = Math.Max(-0.15f, outline.Floor);
                var blue = both.FindAll(v => v.Colour.Z > 0.65f && v.Colour.X < 0.3f);
                var red = both.FindAll(v => v.Colour.X > 0.6f && v.Colour.Y < 0.2f);
                Assert.That(blue, Is.Not.Empty);
                Assert.That(red, Is.Not.Empty);
                foreach (InsideVertex v in blue.Concat(red))
                {
                    Assert.That(v.Position.Y, Is.GreaterThanOrEqualTo(floor + TunnelInsides.LinesFrom - 1e-3f));
                    Assert.That(Math.Abs(v.Position.X), Is.LessThanOrEqualTo(outline.HalfWidthAt(v.Position.Y) + 1e-3f), "inside the lining");
                    Assert.That(v.Position.Y, Is.LessThan(outline.Roof));
                }

                Assert.That(blue.TrueForAll(v => v.Position.X < 0f), Is.True, "pipes on the wall without the walkway");
                Assert.That(red.TrueForAll(v => v.Position.X > 0f), Is.True, "cables over the walkway");
            }

            // A foot tunnel's lines are under its paving: nothing is drawn.
            BoreOutline foot = BoreOutline.Box(4f, 3f, -0.15f);
            Assert.That(Inside(foot, BoreLineSet.Water | BoreLineSet.Fibre, TunnelUse.FootCycle).Count, Is.EqualTo(Inside(foot, BoreLineSet.None, TunnelUse.FootCycle).Count));
            // A bore too low for a line over head height leaves it out.
            BoreOutline low = BoreOutline.Box(4f, 2.6f, -0.15f);
            Assert.That(Inside(low, BoreLineSet.StormDrain).Count, Is.EqualTo(Inside(low, BoreLineSet.None).Count));
        }

        [Test]
        public void LinesApartAreDrawnInTheServiceBoreAndTheRestInOneBoreWithTraffic()
        {
            BoreLineSet carried = Set(BoreLine.Gas, BoreLine.Water, BoreLine.Fibre, BoreLine.HighVoltage);
            BoreLineSite railway = WithServiceBore(Site(TunnelUse.MainLine, 2, 8f));
            Assert.That(BoreLines.DrawnIn(carried, railway, true, false, Rules), Is.EqualTo(Set(BoreLine.Gas, BoreLine.HighVoltage)));
            Assert.That(BoreLines.DrawnIn(carried, railway, false, true, Rules), Is.EqualTo(Set(BoreLine.Water, BoreLine.Fibre)));
            Assert.That(BoreLines.DrawnIn(carried, railway, false, false, Rules), Is.EqualTo(BoreLineSet.None), "not twice");

            // An old tunnel with gas beside its traffic shows it where it lies; a box's gallery hides what lies in it.
            Assert.That(BoreLines.DrawnIn(carried, Site(TunnelUse.Road), false, true, Rules), Is.EqualTo(carried));
            Assert.That(BoreLines.DrawnIn(carried, Site(TunnelUse.Road, 2, 9f, TunnelShape.Box), false, true, Rules), Is.EqualTo(Set(BoreLine.Water, BoreLine.Fibre, BoreLine.HighVoltage)));

            // Nor is what lies in the trench under a sidewalk seen in the bore.
            BoreLineSet withGrid = carried.With(BoreLine.Transmission);
            Assert.That(BoreLines.DrawnIn(withGrid, WithSidewalks(Site(TunnelUse.Road), 2f, 2f), false, true, Rules), Is.EqualTo(Set(BoreLine.Water, BoreLine.Fibre, BoreLine.HighVoltage)));
            Assert.That(BoreLines.DrawnIn(withGrid, WithSidewalks(Site(TunnelUse.Road), 2f, 2f), true, false, Rules), Is.EqualTo(BoreLineSet.None));
        }

        [Test]
        public void ARailwaysSectionCarriesLinesToo()
        {
            TunnelSection bores = TunnelProfiles.Rail(RailKind.Heavy, 2, Electrification.None, RailRules.StandardGaugeMm, TunnelShape.Circular, TunnelLayout.TwinBore, 3000f, DigClass.SoftRock);
            var site = new BoreLineSite { Use = TunnelUse.MainLine, Bores = bores };
            Assert.That(BoreLines.Refusal(Set(BoreLine.MediumVoltage, BoreLine.Fibre, BoreLine.Water), site), Is.Null);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Transmission), site), Is.Not.Null);
            site.Bores = TunnelProfiles.WithService(bores, DigClass.SoftRock);
            Assert.That(BoreLines.Refusal(Set(BoreLine.Transmission, BoreLine.MediumVoltage, BoreLine.Fibre), site), Is.Null, "with a service bore between its two");
        }
    }
}
