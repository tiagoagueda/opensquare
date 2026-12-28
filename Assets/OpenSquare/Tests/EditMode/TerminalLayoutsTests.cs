using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The game's freight yards as parts (#1363): converted, a yard works as it did; at its true size it passes the checks of any drawing.</summary>
    public class TerminalLayoutsTests
    {
        static readonly string[] s_Yards = { "rail.freight.sidings", "rail.goods.shed" };

        [SetUp, TearDown]
        public void Reset()
        {
            FreightFixtures.ResetRules();
            RailRules.Current = null;
            PlatformRules.Current = null;
        }

        static TransportFacilityType Yard(string id) => TransportCatalog.Type(id);

        [TestCaseSource(nameof(s_Yards))]
        public void AConvertedYardHasWhatTheOldOneHad(string id)
        {
            TransportFacilityType type = Yard(id);
            FreightYard old = FreightYard.Of(type, new MapPoint(3, 4));
            TerminalModel now = TerminalLayouts.Model(type, new MapPoint(3, 4), 42, FreightFixtures.Goods.Goods);
            int Positions(params LoadingPlaceKind[] kinds) => now.Places.Where(p => kinds.Contains(p.Kind)).Sum(p => p.Positions);

            Assert.That((now.Key, now.Facility, now.Gate, now.LegacyAccess), Is.EqualTo((42L, 42L, old.Gate, true)));
            Assert.That(Positions(LoadingPlaceKind.ContainerPad), Is.EqualTo(old.Cranes));
            Assert.That(Positions(LoadingPlaceKind.BulkPit), Is.EqualTo(old.Hoppers));
            Assert.That(Positions(LoadingPlaceKind.TankRack), Is.EqualTo(old.Pumps));
            Assert.That(Positions(LoadingPlaceKind.GoodsDockRail), Is.EqualTo(old.Forklifts));
            Assert.That(Positions(LoadingPlaceKind.VehicleRamp), Is.EqualTo(old.Ramps));
            Assert.That(now.LorryDocks, Is.EqualTo(old.LorryGates));
            Assert.That(now.Holds(null, RailFreight.Train.LengthMetres), Is.EqualTo(old.TrainsHeld));
            Assert.That(now.Tracks.Count, Is.EqualTo(type.Sidings));
            Assert.That(now.Tracks.All(t => t.HasPlace && t.Length == type.SidingMetres), Is.True);
            Assert.That(now.Connection, Is.Not.EqualTo(YardConnection.None));
            Assert.That(now.Figures(null, RailFreight.LocoMetres, RailFreight.WagonMetres).Missing, Is.Null, "it stays open");
        }

        /// <summary>The train the game makes up for new cars on wired main-line track: 22 car carriers of 22 t behind the electric locomotive of the first wagon's own package (at-car-carrier, at-freight-electric).</summary>
        const long CarTrainKg = 22 * 22_000L;

        [Test]
        public void AConvertedYardStillTakesItsGoodsAndStoresTrains()
        {
            TerminalModel sidings = TerminalLayouts.Model(Yard(s_Yards[0]), default, 1);
            foreach (string id in new[] { "grain", "milk", "fuel", "chemicals", "textiles", "fish", "vehicles", "logs" })
            {
                GoodDef good = FreightFixtures.Good(id);
                Assert.That(sidings.Takes(good, FreightDirection.Import) && sidings.Takes(good, FreightDirection.Export), Is.True, id);
                StockClass stock = sidings.StockOf(good);
                bool tank = StockClasses.ProductOf(stock) != TankProduct.None;
                long train = stock == StockClass.Vehicles ? CarTrainKg : RailFreight.TrainKg;
                Assert.That(sidings.CapKg(stock, id), Is.GreaterThanOrEqualTo(tank ? RailFreight.TrainKg * 85 / 100 : 2 * train), id);
            }

            // Old yards had no pens: animals go by road from there once it is converted (#1365), and the player is told before.
            GoodDef animals = FreightFixtures.Good("livestock");
            Assert.That(sidings.Takes(animals, FreightDirection.Import) || sidings.Takes(animals, FreightDirection.Export), Is.False);

            // New cars are light for their room: two trains of them, not thousands of cars.
            Assert.That(sidings.Stores.Single(s => s.Kind == FreightStorageKind.CarPark).CapKg, Is.EqualTo(2 * CarTrainKg), "beside what waits on the ramp itself");
            TerminalModel shed = TerminalLayouts.Model(Yard(s_Yards[1]), default, 1);
            Assert.That(shed.Stores.Single(s => s.Kind == FreightStorageKind.CarPark).CapKg, Is.EqualTo(CarTrainKg));
        }

        [Test]
        public void AConvertedYardTakesDangerousBoxesUnlessTheRulesHaveNone()
        {
            GoodDef flares = FreightFixtures.Made("flares", CargoClass.General, UnClass.C13, boxed: true);
            foreach (string id in s_Yards)
            {
                FreightPlaceRules none = FreightPlaceRules.Default();
                none.EnabledFlags &= ~PlaceFlags.DangerousGoods;
                FreightPlaceRules.Set(none);
                TerminalModel now = TerminalLayouts.Model(Yard(id), default, 1, new[] { flares });
                Assert.That(now.Takes(flares, FreightDirection.Export) || now.Takes(flares, FreightDirection.Import), Is.False, id);
                Assert.That(now.Places.Any(p => (p.Flags & PlaceFlags.DangerousGoods) != 0), Is.False, id);
                Assert.That(now.Stores.Any(s => (s.Flags & PlaceFlags.DangerousGoods) != 0 || s.Classes != 0), Is.False, id);
                Assert.That(now.Places.Any(p => (p.Flags & PlaceFlags.Reefer) != 0), Is.True, id + ": it keeps its cold places");

                FreightPlaceRules.Set(null);
                Assert.That(TerminalLayouts.Model(Yard(id), default, 1, new[] { flares }).Takes(flares, FreightDirection.Export), Is.True, id);
            }
        }

        [TestCase(FreightTrackRole.Hump)]
        [TestCase(FreightTrackRole.Bowl)]
        public void ADeclaredSortingTrackIsWorthItsMachinesToo(FreightTrackRole role)
        {
            FreightPartCosts costs = FreightPartCosts.Current;
            FreightPlaceRules rules = FreightPlaceRules.Current;
            DeclaredPart sorting = new DeclaredPart { Kind = TerminalLayouts.TrackKind, Role = role, Length = 100f }, plain = sorting;
            plain.Role = FreightTrackRole.Loading;
            Assert.That(costs.RoleCents(role) > 0 && costs.RoleUpkeepCents(role) > 0, Is.True);
            Assert.That(TerminalLayouts.ValueCents(sorting, rules, costs) - TerminalLayouts.ValueCents(plain, rules, costs), Is.EqualTo(costs.RoleCents(role)));
            Assert.That(TerminalLayouts.UpkeepCents(sorting, rules, costs) - TerminalLayouts.UpkeepCents(plain, rules, costs), Is.EqualTo(costs.RoleUpkeepCents(role)));
        }

        [TestCaseSource(nameof(s_Yards))]
        public void ABuiltYardPaysForItsPartsAndWhatSortsOnItsTracks(string id)
        {
            FreightPlaceRules rules = FreightPlaceRules.Current;
            FreightPartCosts costs = FreightPartCosts.Current;
            List<DeclaredPart> parts = TerminalLayouts.Of(Yard(id)).ToList();
            long said = TerminalLayouts.BuiltUpkeepCents(parts, rules, costs), apart = parts.Where(p => !p.IsTrack).Sum(p => TerminalLayouts.UpkeepCents(p, rules, costs));
            Assert.That(said, Is.EqualTo(apart).Within(parts.Count), "its tracks are the railways' to keep");
            parts.Add(new DeclaredPart { Kind = TerminalLayouts.TrackKind, Role = FreightTrackRole.Hump, Length = 100f });
            Assert.That(TerminalLayouts.BuiltUpkeepCents(parts, rules, costs) - said, Is.EqualTo(costs.RoleUpkeepCents(FreightTrackRole.Hump)));
        }

        [TestCaseSource(nameof(s_Yards))]
        public void EveryPartIsWorthSomethingAndCostsUpkeep(string id)
        {
            FreightPlaceRules rules = FreightPlaceRules.Current;
            FreightPartCosts costs = FreightPartCosts.Current;
            foreach (DeclaredPart p in TerminalLayouts.Of(Yard(id)).Concat(TerminalLayouts.Preset(Yard(id))))
            {
                bool join = p.Connection != YardConnection.None;
                Assert.That(TerminalLayouts.ValueCents(p, rules, costs) > 0, Is.EqualTo(!join), p.Kind);
                Assert.That(TerminalLayouts.UpkeepCents(p, rules, costs) > 0, Is.EqualTo(!join), p.Kind);
            }
        }

        // ---- the ready-made yards ---------------------------------------------------------

        static Rect2 Ground(in DeclaredPart p) => new Rect2(new float2(p.X, p.Z), new float2(0f, -1f), new float2(p.HalfExtent.x, p.HalfExtent.z));

        static PlatformTrack Track(in DeclaredPart p)
        {
            CrossSection section = RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current, 1435));
            return PlatformTrack.Of(Bezier3.Line(new float3(p.X - p.Length / 2f, 0f, p.Z), new float3(p.X + p.Length / 2f, 0f, p.Z)), section);
        }

        [TestCaseSource(nameof(s_Yards))]
        public void ThePresetPassesTheChecksOfAnyDrawing(string id)
        {
            // Everything it has, as if every kind were in the game already.
            FreightPlaceRules rules = FreightFixtures.AllKinds();
            FreightPlaceRules.Set(rules);
            IReadOnlyList<GoodDef> goods = FreightFixtures.Goods.Goods;
            IReadOnlyList<DeclaredPart> parts = TerminalLayouts.Preset(Yard(id));
            List<DeclaredPart> tracks = parts.Where(p => p.IsTrack).ToList();
            Assert.That(tracks, Is.Not.Empty);

            uint ClassesOf(in DeclaredPart p) => p.Place != LoadingPlaceKind.None
                ? rules.ClassesOf(p.Place, LoadingPlaceKinds.FlagsOf(p.Place), p.Product, goods) : rules.ClassesOf(p.Store, FreightStorageKinds.FlagsOf(p.Store), p.Product, goods);
            var sites = new List<HazardSite>();
            for (int i = 0; i < parts.Count; i++)
            {
                DeclaredPart p = parts[i];
                if (p.Place == LoadingPlaceKind.None && p.Store == FreightStorageKind.None) continue;
                bool rack = p.Place == LoadingPlaceKind.TankRack, tank = p.Store == FreightStorageKind.Tank;
                uint classes = ClassesOf(p);
                sites.Add(new HazardSite
                {
                    Kind = rack ? HazardSiteKind.Rack : tank ? HazardSiteKind.Tank : HazardSiteKind.Place, Id = i + 1, Terminal = 1, Footprint = Ground(p), Classes = classes, Food = classes == 0, Product = p.Product,
                });
            }

            for (int i = 0; i < parts.Count; i++)
            {
                DeclaredPart p = parts[i];
                string part = $"{i + 1} {p.Kind}";
                List<HazardSite> others = sites.Where(s => s.Id != i + 1).ToList();
                if (p.Store != FreightStorageKind.None)
                {
                    Judgement near = HazardZones.Site(sites.Single(s => s.Id == i + 1), others);
                    Assert.That(near.IsOk, Is.True, $"{part}: {near}");
                    if (FreightStorageKinds.IsStepped(p.Store)) Assert.That(rules.Of(p.Store).Steps, Does.Contain(p.Size), part);
                    Assert.That(TerminalLayouts.CapKgOf(p, rules, TerminalLayouts.BoxesOf(parts)), Is.GreaterThan(0), part);
                }

                if (p.Place == LoadingPlaceKind.None) continue;
                var request = new LoadingPlaceRequest
                {
                    Kind = p.Place, Flags = LoadingPlaceKinds.FlagsOf(p.Place), Product = p.Product, Width = p.Width, Classes = ClassesOf(p), Food = ClassesOf(p) == 0, Terminal = 1,
                };
                LoadingPlacePlan plan;
                if (LoadingPlaceKinds.Host(p.Place) == LoadingHost.Ground)
                {
                    request.Ground = Ground(p);
                    plan = LoadingPlaceChecks.OnGround(request, true, 0f, others, rules, null);
                }
                else
                {
                    DeclaredPart on = tracks[p.Track - 1];
                    (request.From, request.To, request.Side) = TerminalLayouts.Stretch(p, on);
                    plan = LoadingPlaceChecks.OnTrack(request, Track(on), on.Role, false, others, rules, null, null);
                    Rect2 drawn = LoadingPlaceChecks.StretchOf(Track(on), request.From / on.Length, request.To / on.Length, request.Side, p.Width);
                    Assert.That(math.distance(drawn.Centre, new float2(p.X, p.Z)), Is.LessThan(0.1f), part + " is where its track puts it");
                }

                Assert.That(plan.Allowed && !plan.Warns, Is.True, $"{part}: {plan.Reason}");
            }
        }

        // Each part of a ready-made terminal as a site, all with the marks their kinds can have or none with the dangerous goods mark.
        static List<HazardSite> Sites(string id, IReadOnlyList<GoodDef> goods, bool marked, out List<DeclaredPart> parts)
        {
            FreightPlaceRules rules = FreightPlaceRules.Current;
            var sites = new List<HazardSite>();
            parts = TerminalLayouts.Preset(Yard(id)).Where(p => p.Place != LoadingPlaceKind.None || p.Store != FreightStorageKind.None).ToList();
            foreach (DeclaredPart p in parts)
            {
                PlaceFlags flags = p.Place != LoadingPlaceKind.None ? rules.FlagsOf(p.Place) : rules.FlagsOf(p.Store);
                if (!marked) flags &= ~PlaceFlags.DangerousGoods;
                sites.Add(new HazardSite
                {
                    Kind = p.Place == LoadingPlaceKind.TankRack ? HazardSiteKind.Rack : p.Store == FreightStorageKind.Tank ? HazardSiteKind.Tank : HazardSiteKind.Other,
                    Terminal = -1, Footprint = Ground(p), Product = p.Product, Food = p.Product == TankProduct.Food || p.Store == FreightStorageKind.Shed,
                    Classes = p.Place != LoadingPlaceKind.None ? rules.ClassesOf(p.Place, flags, p.Product, goods) : rules.ClassesOf(p.Store, flags, p.Product, goods),
                });
            }

            return sites;
        }

        [TestCaseSource(nameof(s_Yards))]
        public void EveryPartOfAPresetHasTheDangerousGoodsMarkInTheGameAsShipped(string id)
        {
            IReadOnlyList<GoodDef> goods = FreightFixtures.Goods.Goods;
            Assert.That(PresetMarks.Of(Sites(id, goods, false, out _), Sites(id, goods, true, out _)), Is.All.True);
        }

        [Test]
        public void WithAnyDangerousPackagedGoodAPresetsPartsStillKeepTheirDistances()
        {
            for (UnClass c = UnClass.C11; c <= UnClass.C9; c++)
            {
                GoodDef made = FreightFixtures.Made("made", CargoClass.General, c, boxed: true);
                List<GoodDef> goods = FreightFixtures.Goods.Goods.Append(made).ToList();
                foreach (string id in s_Yards)
                {
                    List<HazardSite> plain = Sites(id, goods, false, out List<DeclaredPart> parts), all = Sites(id, goods, true, out _);
                    bool[] marked = PresetMarks.Of(plain, all);
                    List<HazardSite> built = all.Select((s, i) => marked[i] ? s : plain[i]).ToList();
                    for (int i = 0; i < built.Count; i++)
                    {
                        Assert.That(HazardZones.Site(built[i], built.Where((_, k) => k != i).ToList()).IsRefused, Is.False, $"{id} {c}: {parts[i].Kind}");
                    }

                    Assert.That(marked[parts.FindIndex(p => p.Store == FreightStorageKind.Shed)], Is.False, $"{id} {c}: it stands at its dock");
                    if (c != UnClass.C9) continue;
                    // The sidings have room enough for their pad and its stack both to have the mark; at the goods shed the pad is across the track from the dock.
                    Assert.That(marked[parts.FindIndex(p => p.Place == LoadingPlaceKind.ContainerPad)], Is.EqualTo(id == s_Yards[0]), id);
                    if (id == s_Yards[0]) Assert.That(marked[parts.FindIndex(p => p.Store == FreightStorageKind.ContainerStack)], Is.True, id);
                }
            }
        }

        [TestCaseSource(nameof(s_Yards))]
        public void NothingOfAPresetOverlaps(string id)
        {
            IReadOnlyList<DeclaredPart> parts = TerminalLayouts.Preset(Yard(id));
            var grounds = new List<(string name, Rect2 at)>();
            for (int i = 0; i < parts.Count; i++)
            {
                DeclaredPart p = parts[i];
                if (p.IsTrack) grounds.Add(($"{i + 1} track", new Rect2(new float2(p.X, p.Z), new float2(0f, 1f), new float2(p.Length / 2f, PlatformGeometry.TrackToEdge - 0.05f))));
                else if (p.Length > 0f) grounds.Add(($"{i + 1} {p.Kind}", Ground(p)));
            }

            for (int i = 0; i < grounds.Count; i++)
            {
                for (int k = 0; k < i; k++) Assert.That(Rect2.Overlap(grounds[i].at, grounds[k].at, 0f), Is.False, $"{grounds[i].name} and {grounds[k].name}");
            }

            FreightTrackRules rules = FreightTrackRules.Current;
            List<DeclaredPart> tracks = parts.Where(p => p.IsTrack).ToList();
            for (int i = 1; i < tracks.Count; i++) Assert.That(math.abs(tracks[i].Z - tracks[i - 1].Z), Is.GreaterThanOrEqualTo(rules.Spacing.Preferred - 0.01f));
        }

        // ---- reading -------------------------------------------------------------------------

        static DeclaredPart[] Read(string toml, out string problem)
        {
            TerminalLayouts.TryRead(TomlLite.Parse("parts = " + toml)["parts"], out DeclaredPart[] parts, out problem);
            return parts;
        }

        [Test]
        public void PartsAreReadFromInlineTables()
        {
            DeclaredPart[] parts = Read("[ { kind = \"track\", role = \"loading\", x = -1.5, z = 2, length = 60 },\n { kind = \"tank\", product = \"food\", size = 1000, yaw = 90 }, { kind = \"signalled\" } ]", out _);
            Assert.That(parts.Length, Is.EqualTo(3));
            Assert.That((parts[0].IsTrack, parts[0].Role, parts[0].X, parts[0].Z, parts[0].Length), Is.EqualTo((true, FreightTrackRole.Loading, -1.5f, 2f, 60f)));
            Assert.That((parts[1].Store, parts[1].Product, parts[1].Size), Is.EqualTo((FreightStorageKind.Tank, TankProduct.Food, 1_000)));
            Assert.That(parts[2].Connection, Is.EqualTo(YardConnection.Signalled));
        }

        [TestCase("[ { kind = \"crane\" } ]", "kind")]
        [TestCase("[ { x = 1 } ]", "kind")]
        [TestCase("[ { kind = \"gate\", colour = 1 } ]", "colour")]
        [TestCase("[ { kind = \"gate\", count = 1.5 } ]", "count")]
        [TestCase("[ { kind = \"track\", role = \"sleeping\" } ]", "role")]
        [TestCase("[ { kind = \"track\", length = -4 } ]", "length")]
        [TestCase("[ 5 ]", "list of parts")]
        [TestCase("5", "list of parts")]
        public void WrongPartsAreRefusedWithTheReason(string toml, string says)
        {
            Assert.That(Read(toml, out string problem), Is.Null);
            Assert.That(problem, Does.Contain(says));
        }

        [Test]
        public void TheShippedYardsHaveNoProblems()
        {
            foreach (string id in s_Yards)
            {
                var problems = new List<string>();
                TerminalLayouts.Check(Yard(id), problems);
                Assert.That(problems, Is.Empty, id);
            }
        }
    }

    /// <summary>Inline tables in the game's TOML (#1363).</summary>
    public class TomlInlineTableTests
    {
        static object Value(string text) => TomlLite.Parse("v = " + text)["v"];

        [Test]
        public void TablesReadInOneLineOrSeveral()
        {
            var t = (IDictionary<string, object>)Value("{ a = 1, \"b c\" = 'x, }', d = { e = [1, 2] } } # end");
            Assert.That(t["a"], Is.EqualTo(1L));
            Assert.That(t["b c"], Is.EqualTo("x, }"));
            Assert.That(((IDictionary<string, object>)t["d"])["e"], Is.EqualTo(new object[] { 1L, 2L }));
            Assert.That((IDictionary<string, object>)Value("{}"), Is.Empty);
            var list = (IList<object>)Value("[\n  { a = 1.5, b = true }, # one\n  { a = 2 },\n]");
            Assert.That(list.Count, Is.EqualTo(2));
            Assert.That(((IDictionary<string, object>)list[0])["a"], Is.EqualTo(1.5));
            Assert.That(((IDictionary<string, object>)list[0])["b"], Is.EqualTo(true));
        }

        [TestCase("{ a = 1, a = 2 }")]
        [TestCase("{ a = 1")]
        [TestCase("{ a 1 }")]
        [TestCase("{ a = 1 b = 2 }")]
        [TestCase("{ a = 1 } 5")]
        [TestCase("{ , }")]
        public void DamagedTablesAreErrors(string text) => Assert.Throws<TomlLite.ParseException>(() => Value(text));

        [Test]
        public void NestingHasAnEnd()
        {
            string deep = string.Concat(Enumerable.Repeat("{ a = ", 5_000)) + "1" + new string('}', 5_000);
            Assert.Throws<TomlLite.ParseException>(() => Value(deep));
        }
    }
}
