using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Which dangerous goods stay how far apart (#1363): the segregation table, and explosives in a train.</summary>
    public class SegregationTests
    {
        [SetUp, TearDown]
        public void Reset() => FreightFixtures.ResetRules();

        [Test]
        public void TheTableIsTheSameBothWays()
        {
            for (UnClass a = UnClass.None; a <= UnClass.C9; a++)
            {
                for (UnClass b = UnClass.None; b <= UnClass.C9; b++)
                {
                    Assert.That(Segregation.Code(a, b), Is.EqualTo(Segregation.Code(b, a)), $"{a} {b}");
                    Assert.That(Segregation.Code(a, b), Is.InRange(0, 4));
                }
            }
        }

        // IMDG 7.2.4 as the research copied it (#1363, comment 36337): the classes of a row, then its codes in the rows' order;
        // X: none in general, *: rules of its own inside class 1.
        static readonly (string classes, string codes)[] s_Book =
        {
            ("1.1 1.2 1.5", "***4224444442424X"),
            ("1.3", "***4224334442422X"),
            ("1.4 1.6", "***211222222X422X"),
            ("2.1", "442XXX212222X421X"),
            ("2.2", "221XXX1X1XX1X21XX"),
            ("2.3", "221XXX2X2XX2X21XX"),
            ("3", "442212XX2222X32XX"),
            ("4.1", "4321XXXX1X12X321X"),
            ("4.2", "43221221X1221321X"),
            ("4.3", "4422XX2X1X22X221X"),
            ("5.1", "4422XX2122X21312X"),
            ("5.2", "44221222222X1322X"),
            ("6.1", "22XXXXXX1X11X1XXX"),
            ("6.2", "4444223332331X33X"),
            ("7", "222211222212X3X2X"),
            ("8", "4221XXX11122X32XX"),
            ("9", "XXXXXXXXXXXXXXXXX"),
        };

        [Test]
        public void EveryCellIsTheBooks()
        {
            var seen = new HashSet<UnClass>();
            foreach ((string classes, string codes) in s_Book)
            {
                Assert.That(codes.Length, Is.EqualTo(s_Book.Length), classes);
                foreach (string row in classes.Split(' '))
                {
                    UnClass a = Segregation.Parse(row);
                    Assert.That(a != UnClass.None && seen.Add(a), Is.True, row);
                    for (int i = 0; i < codes.Length; i++)
                    {
                        int code = char.IsDigit(codes[i]) ? codes[i] - '0' : 0;
                        foreach (string column in s_Book[i].classes.Split(' '))
                            Assert.That(Segregation.Code(a, Segregation.Parse(column)), Is.EqualTo(code), $"{row} against {column}");
                    }
                }
            }

            Assert.That(seen.Count, Is.EqualTo((int)UnClass.C9), "every class");
        }

        // Read off IMDG 7.2.4.
        [TestCase(UnClass.C11, UnClass.C21, 4)]
        [TestCase(UnClass.C15, UnClass.C22, 2)]
        [TestCase(UnClass.C13, UnClass.C3, 4)]
        [TestCase(UnClass.C13, UnClass.C41, 3)]
        [TestCase(UnClass.C14, UnClass.C3, 2)]
        [TestCase(UnClass.C16, UnClass.C62, 4)]
        [TestCase(UnClass.C21, UnClass.C3, 2)]
        [TestCase(UnClass.C21, UnClass.C21, 0)]
        [TestCase(UnClass.C22, UnClass.C3, 1)]
        [TestCase(UnClass.C3, UnClass.C51, 2)]
        [TestCase(UnClass.C3, UnClass.C62, 3)]
        [TestCase(UnClass.C3, UnClass.C61, 0)]
        [TestCase(UnClass.C51, UnClass.C52, 2)]
        [TestCase(UnClass.C52, UnClass.C62, 3)]
        [TestCase(UnClass.C62, UnClass.C7, 3)]
        [TestCase(UnClass.C8, UnClass.C62, 3)]
        [TestCase(UnClass.C9, UnClass.C11, 0)]
        [TestCase(UnClass.C11, UnClass.C13, 0)]
        public void CodesAreTheCodesOfTheBook(UnClass a, UnClass b, int code)
        {
            Assert.That(Segregation.Code(a, b), Is.EqualTo(code));
            Assert.That(Segregation.Metres(a, b), Is.EqualTo(new[] { 0f, 3f, 6f, 12f, 24f }[code]));
        }

        [Test]
        public void ClassesAreWrittenAsOnAPlacard()
        {
            for (UnClass c = UnClass.C11; c <= UnClass.C9; c++) Assert.That(Segregation.Parse(Segregation.Text(c)), Is.EqualTo(c));
            Assert.That(Segregation.Text(UnClass.C21), Is.EqualTo("2.1"));
            Assert.That(Segregation.Parse("10"), Is.EqualTo(UnClass.None));
            Assert.That(Segregation.Text(UnClass.None), Is.Empty);
        }

        [Test]
        public void SitesKeepTheMostOfZoneClassAndFood()
        {
            HazardSite Site(HazardSiteKind kind, uint classes, long terminal = 1, bool food = false, TankProduct product = TankProduct.None) =>
                new HazardSite { Kind = kind, Classes = classes, Terminal = terminal, Food = food, Product = product };
            uint fuel = UnClassSet.Of(UnClass.C3), bombs = UnClassSet.Of(UnClass.C11);
            HazardSite rack = Site(HazardSiteKind.Rack, fuel, product: TankProduct.Oil), tank = Site(HazardSiteKind.Tank, fuel, product: TankProduct.Oil);
            HazardSite plain = Site(HazardSiteKind.Place, 0), food = Site(HazardSiteKind.Place, 0, food: true);

            Assert.That(Segregation.RequiredMetres(plain, food, true), Is.Zero);
            Assert.That(Segregation.RequiredMetres(rack, plain, true), Is.EqualTo(7.6f));
            Assert.That(Segregation.RequiredMetres(plain, rack, false), Is.EqualTo(15f), "both ways round");
            Assert.That(Segregation.RequiredMetres(Site(HazardSiteKind.Place, bombs), rack, true), Is.EqualTo(24f));
            Assert.That(Segregation.RequiredMetres(rack, tank, true), Is.Zero, "a rack beside its own tank");
            tank.Terminal = 2;
            Assert.That(Segregation.RequiredMetres(rack, tank, true), Is.EqualTo(7.6f), "not another terminal's");
            Assert.That(Segregation.RequiredMetres(Site(HazardSiteKind.Tank, UnClassSet.Of(UnClass.C61)), food, true), Is.EqualTo(7.6f), "the zone is more than the food distance");
            var rules = FreightPlaceRules.Default();
            rules.DangerousZone = Limit.AtLeast(0f, 0f);
            FreightPlaceRules.Set(rules);
            Assert.That(Segregation.RequiredMetres(Site(HazardSiteKind.Tank, UnClassSet.Of(UnClass.C61)), food, true), Is.EqualTo(Segregation.FoodMetres), "which holds where the zone is none");
        }

        [Test]
        public void ExplosivesKeepAWagonFromWhatBurns()
        {
            Assert.That(Segregation.MayCouple(UnClass.C11, UnClass.C3, 0f, 0), Is.False);
            Assert.That(Segregation.MayCouple(UnClass.C3, UnClass.C11, 17.9f, 3), Is.False);
            Assert.That(Segregation.MayCouple(UnClass.C3, UnClass.C11, 18f, 0), Is.True);
            Assert.That(Segregation.MayCouple(UnClass.C52, UnClass.C15, 0f, 4), Is.True);
            Assert.That(Segregation.MayCouple(UnClass.C14, UnClass.C3, 0f, 0), Is.True, "label 1.4 is free of it");
            Assert.That(Segregation.MayCouple(UnClass.C11, UnClass.C8, 0f, 0), Is.True);
            Assert.That(Segregation.MayCouple(UnClass.None, UnClass.C11, 0f, 0), Is.True);
        }
    }

    /// <summary>Loading a train with explosives in it (#1363, RID 7.5.3).</summary>
    public class TrainFormationTests
    {
        const long Wagon = 60_000;
        static readonly uint s_Bombs = UnClassSet.Of(UnClass.C11), s_Fuel = UnClassSet.Of(UnClass.C3);

        static long Room(uint next, long wanted, int wagons, params (uint, long)[] aboard) => TrainFormation.RoomKg(aboard, next, wanted, wagons, Wagon, 4, 15f);

        [Test]
        public void WithoutExplosivesOnlyTheWeightCounts()
        {
            Assert.That(Room(s_Fuel, 1_000_000, 3, (0, 10_000)), Is.EqualTo(170_000));
            Assert.That(Room(0, 5_000, 3, (s_Fuel, 170_000)), Is.EqualTo(5_000));
            Assert.That(Room(0, 5_000, 3, (s_Fuel, 180_000)), Is.Zero);
            Assert.That(Room(0, 0, 3), Is.Zero);
        }

        [Test]
        public void ExplosivesLeaveAWagonFreeBeforeWhatBurns()
        {
            Assert.That(Room(s_Bombs, 1_000_000, 4, (s_Fuel, 60_000)), Is.EqualTo(120_000), "one wagon of fuel, one empty");
            Assert.That(Room(s_Fuel, 1_000_000, 4, (s_Bombs, 1)), Is.EqualTo(120_000));
            Assert.That(Room(s_Fuel, 1_000_000, 2, (s_Bombs, 1)), Is.Zero, "no room for the gap: it waits");
            Assert.That(Room(s_Fuel, 1_000_000, 4, (s_Bombs, 1), (0, 60_000)), Is.EqualTo(120_000), "a wagon of other goods is the gap");
            Assert.That(Room(0, 1_000_000, 4, (s_Bombs, 1), (s_Fuel, 1)), Is.EqualTo(120_000), "goods may fill the gap");
        }

        [Test]
        public void ExplosivesShareNoWagon()
        {
            Assert.That(Room(0, 1_000_000, 3, (s_Bombs, 1_000)), Is.EqualTo(120_000));
            Assert.That(Room(s_Bombs, 1_000_000, 3, (0, 1_000)), Is.EqualTo(120_000));
            Assert.That(Room(s_Bombs, 1_000_000, 3, (s_Bombs, 1_000)), Is.EqualTo(179_000));
        }

        [Test]
        public void ShortWagonsMakeTheGapTogether()
        {
            Assert.That(TrainFormation.GapWagons(4, 12f), Is.EqualTo(1));
            Assert.That(TrainFormation.GapWagons(2, 20f), Is.EqualTo(1), "long enough by itself");
            Assert.That(TrainFormation.GapWagons(2, 12f), Is.EqualTo(2));
            Assert.That(TrainFormation.RoomKg(new[] { (s_Bombs, 1L) }, s_Fuel, 1_000_000, 4, Wagon, 2, 12f), Is.EqualTo(60_000));
        }
    }

    /// <summary>What dangerous places keep clear of (#1363).</summary>
    public class HazardZonesTests
    {
        [SetUp, TearDown]
        public void Reset() => FreightFixtures.ResetRules();

        static Rect2 Box(float x, float z, float halfWidth = 5f, float halfDepth = 5f) => new Rect2(new float2(x, z), new float2(0f, 1f), new float2(halfWidth, halfDepth));

        static HazardSite Rack(float x, long id = 1) => new HazardSite { Kind = HazardSiteKind.Rack, Id = id, Terminal = 1, Footprint = Box(x, 0f), Classes = UnClassSet.Of(UnClass.C3), Product = TankProduct.Oil };

        [Test]
        public void DistancesAreBetweenEdges()
        {
            Assert.That(HazardZones.Distance(Box(0, 0), new float2(8f, 9f)), Is.EqualTo(5f).Within(1e-4f));
            Assert.That(HazardZones.Distance(Box(0, 0), new float2(1f, 1f)), Is.Zero);
            Assert.That(HazardZones.Distance(Box(0, 0), Box(20f, 0f)), Is.EqualTo(10f).Within(1e-4f));
            Assert.That(HazardZones.Distance(Box(0, 0), Box(9f, 0f)), Is.Zero);
            var turned = new Rect2(new float2(20f, 0f), new float2(1f, 1f), new float2(5f, 5f));
            Assert.That(HazardZones.Distance(Box(0, 0), turned), Is.EqualTo(15f - 5f * math.sqrt(2f)).Within(1e-3f), "its corner");
        }

        [Test]
        public void SitesWarnNearAndRefuseNearer()
        {
            var plain = new HazardSite { Kind = HazardSiteKind.Place, Footprint = Box(0, 0) };
            Assert.That(HazardZones.Site(plain, new[] { Rack(26f) }).IsOk, Is.True);
            Judgement near = HazardZones.Site(plain, new[] { Rack(26f), Rack(20f, 2) });
            Assert.That(near.IsWarning, Is.True);
            Assert.That(near.Reason, Is.EqualTo(FreightPlaceRules.NearDanger));
            Assert.That(HazardZones.Site(plain, new[] { Rack(17f) }).Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger));
            Assert.That(HazardZones.Site(Rack(0f), new[] { new HazardSite { Footprint = Box(17f, 0f) } }).IsRefused, Is.True, "the other way round");
            Assert.That(HazardZones.Site(Rack(0f, 9), new[] { Rack(1f, 9) }).IsOk, Is.True, "itself");
            Assert.That(HazardZones.Site(plain, null).IsOk, Is.True);
        }

        // A platform on the right of a track along +x at x 100 to 200, its rails at y; the site stands this far behind its back.
        static PlatformPlan Platform(float y = 0f, Bezier3? track = null)
        {
            var section = RailSections.FromRail(RailPresets.Compose(RailKind.Metro, 1, Electrification.None, RailRules.Current, 1435));
            section.SpeedLimit = 60f / 3.6f;
            Bezier3 curve = track ?? Bezier3.Line(new float3(0f, y, 0f), new float3(400f, y, 0f));
            return PlatformPlan.Check(PlatformTrack.Of(curve, section), 100f, 200f, 1, 4f, default, PlatformRules.Default());
        }

        static HazardSite Behind(PlatformPlan platform, float metres, float x = 150f) => new HazardSite
        {
            Kind = HazardSiteKind.Tank, Classes = UnClassSet.Of(UnClass.C3), Footprint = Box(x, platform.BackPoints[0].z - metres - 5f),
        };

        [Test]
        public void PassengerPlatformsKeepTheZoneOfABuilding()
        {
            PlatformPlan platform = Platform();
            List<PlatformZone.Piece> pieces = PlatformZone.Pieces(platform);
            Assert.That(pieces.Count, Is.GreaterThan(10));
            Assert.That(PlatformZone.Distance(pieces, false, Behind(platform, 9f)), Is.EqualTo(9f).Within(0.05f));
            Assert.That(PlatformZone.Judge(pieces, false, Behind(platform, 7f)).Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger));
            Assert.That(PlatformZone.Judge(pieces, false, Behind(platform, 7f)).IsRefused, Is.True);
            Judgement near = PlatformZone.Judge(pieces, false, Behind(platform, 9f));
            Assert.That(near.IsWarning, Is.True);
            Assert.That(near.Reason, Is.EqualTo(FreightPlaceRules.NearDanger));
            Assert.That(PlatformZone.Judge(pieces, false, Behind(platform, 16f)).IsOk, Is.True);
            Assert.That(PlatformZone.Judge(pieces, false, Behind(platform, 2f, 230f)).IsOk, Is.True, "25 m past its end");
            HazardSite milk = Behind(platform, 2f);
            milk.Classes = 0;
            Assert.That(PlatformZone.Judge(pieces, false, milk).IsOk, Is.True, "harmless goods have no zone");
        }

        [Test]
        public void ARaisedOrSunkPlatformPassesOverOrUnderAsARoadDoes()
        {
            foreach (float y in new[] { 6f, -8f })
            {
                PlatformPlan platform = Platform(y);
                List<PlatformZone.Piece> pieces = PlatformZone.Pieces(platform);
                Assert.That(PlatformZone.Judge(pieces, true, Behind(platform, 1f)).IsOk, Is.True, $"{y}");
                Assert.That(PlatformZone.Judge(pieces, false, Behind(platform, 1f)).IsRefused, Is.True, $"{y}: on a bank or in a cutting it does not pass");
            }

            PlatformPlan low = Platform(3f);
            Assert.That(PlatformZone.Judge(PlatformZone.Pieces(low), true, Behind(low, 1f)).IsRefused, Is.True, "too low");
        }

        [Test]
        public void APlatformInABendIsMeasuredAlongIt()
        {
            // The bend swings 40 m to the platform's side: a rectangle round the whole would reach the site inside it.
            var bend = new Bezier3(new float3(0f, 0f, 0f), new float3(130f, 0f, 60f), new float3(270f, 0f, 60f), new float3(400f, 0f, 0f));
            PlatformPlan platform = Platform(track: bend);
            List<PlatformZone.Piece> pieces = PlatformZone.Pieces(platform);
            var site = new HazardSite { Classes = UnClassSet.Of(UnClass.C3), Footprint = Box(100f, 5f, 2f, 2f) };
            float nearest = float.PositiveInfinity;
            foreach (float3 b in platform.BackPoints) nearest = math.min(nearest, HazardZones.Distance(site.Footprint, b.xz));
            Assert.That(PlatformZone.Distance(pieces, false, site), Is.EqualTo(nearest).Within(0.3f));
        }

        [Test]
        public void BuildingsAndRoadsKeepTheZone()
        {
            HazardSite[] sites = { Rack(0f), new HazardSite { Footprint = Box(100f, 0f) } };
            Assert.That(HazardZones.Building(Box(17f, 0f), sites).IsRefused, Is.True);
            Assert.That(HazardZones.Building(Box(24f, 0f), sites).IsWarning, Is.True);
            Assert.That(HazardZones.Building(Box(100f, 0f), sites).IsOk, Is.True, "a harmless place has no zone");

            Judgement Road(float x, float y = 0f, bool bridge = false) =>
                HazardZones.Road(Bezier3.Line(new float3(x, y, -200f), new float3(x, y, 200f)), y, y, bridge, 4f, sites);
            Assert.That(Road(12f).IsRefused, Is.True);
            Assert.That(Road(18f).IsWarning, Is.True);
            Assert.That(Road(25f).IsOk, Is.True);
            Assert.That(Road(0f, 6f, bridge: true).IsOk, Is.True, "well over it");
            Assert.That(Road(0f, 3f, bridge: true).IsRefused, Is.True, "too low");
            Assert.That(Road(0f, 6f).IsRefused, Is.True, "on a bank it cannot pass");
        }
    }
}
