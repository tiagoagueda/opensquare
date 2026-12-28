using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Pictures;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The freight terminals' models (#1363, core.freight-parts, <c>Tools/assets/freight_parts.py</c>): each shipped at the
    /// size its table says, every kind of place and store drawn but what airports report
    /// (#1421), its pieces on its footprint, its store drawn as full as it is; the wagons and the milk lorry no other pack
    /// has, on every gauge; and the glyphs. Plain .NET.
    /// </summary>
    public class FreightPartModelsTests
    {
        const string PackageId = "core.freight-parts";

        static readonly FreightPlaceRules Rules = FreightPlaceRules.Default();

        static readonly int[] WideGauges = { 1435, 1520, 1668, 1676 };
        static readonly int[] NarrowGauges = { 1000, 1067 };
        /// <summary>Goods wagons, but none for trailers or lorries (#1695).</summary>
        const int IrishGauge = 1600;

        static List<AssetDefinition> s_Assets;

        static string Folder() => Path.Combine(BasePackDatesTests.PackagesFolder(), PackageId);

        static List<AssetDefinition> Shipped()
        {
            if (s_Assets != null) return s_Assets;
            using ModPackage package = ModPackage.Open(Folder());
            Assert.That(package.Id, Is.EqualTo(PackageId));
            var errors = new List<string>();
            List<AssetDefinition> all = AssetDefinition.ReadAll(package, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return s_Assets = all;
        }

        static IEnumerable<LoadingPlaceKind> Places() => LoadingPlaceKinds.Drawn;

        static IEnumerable<FreightStorageKind> Stores()
        {
            for (int k = 1; k < FreightStorageKinds.Count; k++) yield return (FreightStorageKind)k;
        }

        static List<PartPiece> Of(LoadingPlaceKind kind, float length, float width, int positions, float fill = 1f, PlaceFlags flags = PlaceFlags.None)
        {
            var into = new List<PartPiece>();
            FreightPartModels.Pieces(kind, length, width, positions, flags, fill, into);
            return into;
        }

        static List<PartPiece> Of(FreightStorageKind kind, float length, float width, int size = 0, float fill = 1f, TankProduct product = TankProduct.None)
        {
            var into = new List<PartPiece>();
            FreightPartModels.Pieces(kind, length, width, size, product, fill, into);
            return into;
        }

        static PartModel ModelOf(PartPiece p)
        {
            PartModel m = FreightPartModels.All.FirstOrDefault(x => x.Id == p.Id);
            Assert.That(m.IsSet, Is.True, p.Id + " is in the table");
            return m;
        }

        static void OnItsGround(List<PartPiece> pieces, float length, float width, float reach, string what)
        {
            foreach (PartPiece p in pieces)
            {
                PartModel m = ModelOf(p);
                foreach (float s in new[] { p.ScaleX, p.ScaleY, p.ScaleZ }) Assert.That(s, Is.GreaterThan(0f).And.LessThan(20f), $"{what}: {p}");
                float x = m.Width * p.ScaleX * 0.5f, z = m.Length * p.ScaleZ * 0.5f;
                Assert.That(p.Across - x, Is.GreaterThanOrEqualTo(-width * 0.5f - 0.02f), $"{what}: {p} off the back");
                Assert.That(p.Across + x, Is.LessThanOrEqualTo(width * 0.5f + reach + 0.02f), $"{what}: {p} off the front");
                Assert.That(Math.Abs(p.Along) + z, Is.LessThanOrEqualTo(length * 0.5f + 0.02f), $"{what}: {p} off the end");
                Assert.That(p.Up, Is.GreaterThanOrEqualTo(0f), $"{what}: {p}");
            }
        }

        [Test]
        public void EachModelIsShippedAtItsSize()
        {
            Dictionary<string, AssetDefinition> shipped = Shipped().Where(a => a.Type != BuildingType.Vehicle && !a.Id.StartsWith("air-", StringComparison.Ordinal))   // the airports' (#1421): AirCargoModelsTests
                .ToDictionary(a => AssetDefinition.FullId(PackageId, a.Id));
            Assert.That(FreightPartModels.All.Select(m => m.Id), Is.EquivalentTo(shipped.Keys), "the table is the package's parts");
            foreach (PartModel m in FreightPartModels.All)
            {
                AssetDefinition a = shipped[m.Id];
                Assert.That(a.DepthMetres, Is.EqualTo(m.Length).Within(0.02), m.Id + ": its length");
                Assert.That(a.WidthMetres, Is.EqualTo(m.Width).Within(0.02), m.Id + ": its width");
                Assert.That(a.HeightMetres, Is.InRange(m.Rise - 0.25f, m.Rise + 0.02f), m.Id + ": its top (a crane stands on its rail, not the ground)");
            }
        }

        [Test]
        public void EveryModelPassesTheChecksWithoutWarnings()
        {
            var problems = new List<string>();
            using ModPackage package = ModPackage.Open(Folder());
            foreach (AssetDefinition a in Shipped())
            {
                GltfInfo model = GltfInfo.Read(package.ReadBytes($"{AssetDefinition.Folder}/{a.Id}/{a.Model}"));
                problems.AddRange(AssetChecks.Run(a, model).Where(c => c.Severity != CheckSeverity.Info).Select(c => $"{a.Id}: {c}"));
                Assert.That(a.Description, Is.Not.Empty, a.Id);
                if (a.Type != BuildingType.Prop) Assert.That(a.Available.HasValue, Is.True, a.Id + ": dated, as the base packs' buildings and vehicles");
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void WhatAYardDrawsByTheHundredIsLight()
        {
            using ModPackage package = ModPackage.Open(Folder());
            foreach ((PartModel m, int most) in new[]
            {
                (FreightPartModels.Container, 260), (FreightPartModels.ContainerReefer, 350), (FreightPartModels.Car, 300), (FreightPartModels.LorryBay, 60),
                (FreightPartModels.LogStack, 800), (FreightPartModels.Trailer, 800), (FreightPartModels.RollCage, 450),
            })
            {
                AssetDefinition a = Shipped().Single(x => AssetDefinition.FullId(PackageId, x.Id) == m.Id);
                Assert.That(GltfInfo.Read(package.ReadBytes($"{AssetDefinition.Folder}/{a.Id}/{a.Model}")).Triangles, Is.LessThanOrEqualTo(most), m.Id);
            }
        }

        [Test]
        public void EveryKindIsDrawnButTheAirports()
        {
            foreach (LoadingPlaceKind kind in Places())
            {
                PlaceRule rule = Rules.Of(kind);
                float length = Math.Max(60f, rule.MinLength);
                foreach (float width in new[] { rule.Width.Hard, rule.Width.Preferred, rule.WidestWidth })
                {
                    foreach (float fill in new[] { 0f, 0.5f, 1f })
                    {
                        List<PartPiece> pieces = Of(kind, length, width, Math.Max(1, rule.Positions(length)), fill, PlaceFlags.Reefer);
                        Assert.That(pieces, Is.Not.Empty, kind.ToString());
                        OnItsGround(pieces, length, width, FreightPartModels.MaxReach, $"{kind} {width} m wide");
                    }
                }
            }

            foreach (LoadingPlaceKind kind in new[] { LoadingPlaceKind.None, LoadingPlaceKind.CargoStand, LoadingPlaceKind.UldHall })
            {
                Assert.That(Of(kind, 60f, 20f, 2), Is.Empty, kind.ToString());
            }

            foreach (FreightStorageKind kind in Stores())
            {
                List<PartPiece> pieces = Of(kind, 60f, 30f, 1_000);
                Assert.That(pieces, Is.Not.Empty, kind.ToString());
                OnItsGround(pieces, 60f, 30f, 0f, kind.ToString());
            }
        }

        [Test]
        public void ARampHasPensBehindItWhereThereIsRoom()
        {
            int Count(List<PartPiece> pieces, PartModel m) => pieces.Count(p => p.Id == m.Id);
            List<PartPiece> narrow = Of(LoadingPlaceKind.LivestockRamp, 20f, 6f, 1), wide = Of(LoadingPlaceKind.LivestockRamp, 20f, 20f, 1);
            Assert.That(narrow.Select(p => p.Id), Is.EqualTo(new[] { FreightPartModels.LivestockRamp.Id }), "the ramp alone fills it");
            Assert.That(Count(wide, FreightPartModels.LivestockRamp), Is.EqualTo(1));
            Assert.That(Count(wide, FreightPartModels.LivestockPen), Is.GreaterThan(0));
            PartPiece ramp = wide.Single(p => p.Id == FreightPartModels.LivestockRamp.Id);
            Assert.That(ramp.Across + FreightPartModels.LivestockRamp.Width * 0.5f, Is.EqualTo(10f).Within(0.01f), "at the edge, by the wagons");
            Assert.That(ramp.Along, Is.EqualTo(0f));
        }

        [Test]
        public void PensAreAlwaysThereAndTheAnimalsOnlyWhenTheyWait()
        {
            int Pens(float fill) => Of(FreightStorageKind.Pen, 40f, 20f, 0, fill).Count(p => p.Id == FreightPartModels.LivestockPen.Id);
            int Groups(float fill) => Of(FreightStorageKind.Pen, 40f, 20f, 0, fill).Count(p => p.Id == FreightPartModels.Cattle.Id);
            Assert.That(Pens(0f), Is.GreaterThan(1).And.EqualTo(Pens(1f)));
            Assert.That(Groups(0f), Is.Zero);
            Assert.That(Groups(1f), Is.EqualTo(2 * Pens(1f)), "two groups fill a pen");
            Assert.That(Groups(0.5f), Is.InRange(1, Groups(1f) - 1));
            Assert.That(Of(FreightStorageKind.Pen, 40f, 20f, 0, 0.5f), Is.EqualTo(Of(FreightStorageKind.Pen, 40f, 20f, 0, 0.5f)), "the same every time");
        }

        [Test]
        public void TheTinyPartsOfConvertedYardsStayOnTheirGround()
        {
            foreach (LoadingPlaceKind kind in Places())
            {
                if (kind == LoadingPlaceKind.TrailerTransfer || kind == LoadingPlaceKind.RollingRoadRamp || kind == LoadingPlaceKind.ParcelPlatform) continue; // no old yard had one
                foreach ((float length, float width) in new[] { (12f, 2.4f), (25f, 5f), (100f, 2.4f), (18f, 9f) })
                {
                    List<PartPiece> pieces = Of(kind, length, width, 1);
                    Assert.That(pieces, Is.Not.Empty, kind.ToString());
                    OnItsGround(pieces, length, width, FreightPartModels.MaxReach, $"{kind} {length} x {width}");
                }
            }

            foreach (FreightStorageKind kind in Stores())
            {
                foreach ((float length, float width) in new[] { (8f, 2.4f), (2.4f, 2.4f), (14f, 14f) })
                {
                    OnItsGround(Of(kind, length, width, 1_000), length, width, 0f, $"{kind} {length} x {width}");
                }
            }
        }

        [Test]
        public void NothingIsDrawnForNoGround()
        {
            Assert.That(Of(LoadingPlaceKind.ContainerPad, 0f, 20f, 1), Is.Empty);
            Assert.That(Of(LoadingPlaceKind.ContainerPad, float.NaN, 20f, 1), Is.Empty);
            Assert.That(Of(FreightStorageKind.Stockpile, 20f, float.PositiveInfinity), Is.Empty);
            Assert.That(Of(LoadingPlaceKind.TankRack, 20f, 10f, 0), Is.Not.Empty, "a place of no position is drawn as one");
        }

        [Test]
        public void AMachineStandsAtEachPositionAndReachesTheTrack()
        {
            foreach ((LoadingPlaceKind kind, PartModel machine) in new[]
            {
                (LoadingPlaceKind.ContainerGantry, FreightPartModels.Portal), (LoadingPlaceKind.BulkLoader, FreightPartModels.BulkLoader),
                (LoadingPlaceKind.BulkGrab, FreightPartModels.GrabCrane), (LoadingPlaceKind.TankRack, FreightPartModels.TankRack),
                (LoadingPlaceKind.SteelHall, FreightPartModels.HallCrane), (LoadingPlaceKind.GasRack, FreightPartModels.GasRack), (LoadingPlaceKind.RotaryDumper, FreightPartModels.RotaryDumper),
            })
            {
                PlaceRule rule = Rules.Of(kind);
                List<PartPiece> pieces = Of(kind, 180f, rule.Width.Preferred, 3).Where(p => p.Id == machine.Id).ToList();
                Assert.That(pieces.Count, Is.EqualTo(3), kind.ToString());
                float front = pieces[0].Across + machine.Width * pieces[0].ScaleX * 0.5f - rule.Width.Preferred * 0.5f;
                Assert.That(front, Is.GreaterThanOrEqualTo(PlatformGeometry.TrackToEdge - 0.01f), kind + ": over the track's centre");
                Assert.That(pieces.Select(p => p.Along), Is.Ordered);
            }
        }

        [Test]
        public void AStoreIsDrawnAsFullAsItIs()
        {
            int Boxes(float fill) => Of(FreightStorageKind.ContainerStack, 100f, 20f, 0, fill).Count;
            Assert.That(Boxes(0f), Is.EqualTo(0));
            Assert.That(Boxes(0.5f), Is.InRange((int)(Boxes(1f) * 0.4f), (int)(Boxes(1f) * 0.6f)));
            Assert.That(Of(FreightStorageKind.ContainerStack, 100f, 20f, 0, 0.5f), Is.EqualTo(Of(FreightStorageKind.ContainerStack, 100f, 20f, 0, 0.5f)), "the same every time");

            foreach (FreightStorageKind kind in new[] { FreightStorageKind.CarPark, FreightStorageKind.LogDeck, FreightStorageKind.TrailerPark, FreightStorageKind.Pen })
            {
                Assert.That(Of(kind, 100f, 40f, 0, 0.3f).Count, Is.LessThan(Of(kind, 100f, 40f).Count), kind.ToString());
            }

            float Heap(float fill) => Of(FreightStorageKind.Stockpile, 40f, 30f, 0, fill)[0].ScaleY;
            Assert.That(Heap(0.2f), Is.LessThan(Heap(1f)));
            Assert.That(Of(FreightStorageKind.Stockpile, 40f, 30f, 0, 0f), Is.Empty);
        }

        [Test]
        public void ATankIsItsProductsAndABiggerOneIsHigher()
        {
            Assert.That(Of(FreightStorageKind.Tank, 14f, 14f, 1_000, 1f, TankProduct.Oil)[0].Id, Is.EqualTo(FreightPartModels.Tank.Id));
            Assert.That(Of(FreightStorageKind.Tank, 14f, 14f, 1_000, 1f, TankProduct.Food)[0].Id, Is.EqualTo(FreightPartModels.TankFood.Id));
            Assert.That(Of(FreightStorageKind.GasTank, 14f, 14f, 1_000, 1f, TankProduct.Gas)[0].Id, Is.EqualTo(FreightPartModels.GasTank.Id));
            PartPiece small = Of(FreightStorageKind.Tank, 14f, 14f, 1_000, 1f, TankProduct.Oil)[0];
            Assert.That((small.ScaleX, small.ScaleY, small.ScaleZ), Is.EqualTo((1f, 1f, 1f)), "built for 1,000 m3 on 14 m");
            Assert.That(Of(FreightStorageKind.Tank, 20f, 20f, 5_000, 1f, TankProduct.Oil)[0].ScaleY, Is.GreaterThan(1f));
            Assert.That(Of(FreightStorageKind.Silo, 40f, 16f, 5_000).Count, Is.EqualTo(10), "ten silos of 500 t");
        }

        [Test]
        public void ChilledPlacesHaveChilledContainers()
        {
            bool Chilled(PlaceFlags flags) => Of(LoadingPlaceKind.ContainerPad, 100f, 30f, 1, 1f, flags).Any(p => p.Id == FreightPartModels.ContainerReefer.Id);
            Assert.That(Chilled(PlaceFlags.Reefer), Is.True);
            Assert.That(Chilled(PlaceFlags.None), Is.False);
        }

        [Test]
        public void EveryGaugeHasTheWagonsNoOtherPackHas()
        {
            List<AssetDefinition> wagons = Shipped().Where(a => a.Role == "wagon").ToList();
            Assert.That(wagons.Count, Is.EqualTo(4 * 7 + 2 * 4));
            foreach (AssetDefinition w in wagons)
            {
                Assert.That(w.Spec.SystemId, Is.EqualTo("freight"), w.Id);
                Assert.That(w.Spec.GrossMassTonnes / w.Spec.Axles, Is.LessThanOrEqualTo(25.0), w.Id + ": the usual axle load");
            }

            bool Has(int gauge, StockClass s) => wagons.Any(w => w.Spec.GaugeMm == gauge && StockClasses.Fits(s, w.Spec));
            foreach (int gauge in WideGauges.Concat(NarrowGauges).Append(IrishGauge))
            {
                bool wide = WideGauges.Contains(gauge);
                Assert.That(Has(gauge, StockClass.FoodLiquid), Is.True, $"milk on {gauge}");
                Assert.That(Has(gauge, StockClass.Gas), Is.True, $"gas on {gauge}");
                Assert.That(Has(gauge, StockClass.Parcels), Is.True, $"parcels on {gauge}");
                Assert.That(wagons.Count(w => w.Spec.GaugeMm == gauge && w.Spec.CargoKind == "livestock"), Is.EqualTo(1), $"live animals on {gauge}");
                Assert.That(Has(gauge, StockClass.Trailer), Is.EqualTo(wide), $"trailers on {gauge}");
                Assert.That(wagons.Any(w => w.Spec.GaugeMm == gauge && w.Spec.CarriesVehicles.Contains("lorry")), Is.EqualTo(wide), $"lorries on {gauge}");
                Assert.That(Has(gauge, StockClass.Oil) || Has(gauge, StockClass.Chemicals) || Has(gauge, StockClass.Vehicles), Is.False, $"nothing else on {gauge}");
            }
        }

        /// <summary>Animals go by rail everywhere at any date (#1365): the generic wagon is on sale from the first day a game can start, and holds what stands on its floor.</summary>
        [Test]
        public void TheLivestockWagonIsAlwaysOnSale()
        {
            List<AssetDefinition> wagons = Shipped().Where(a => a.Spec?.CargoKind == "livestock").ToList();
            Assert.That(wagons, Is.Not.Empty);
            foreach (AssetDefinition w in wagons)
            {
                Assert.That(w.Available.HasValue && w.Available.Value.Year == 1, Is.True, w.Id + ": from the start");
                Assert.That(w.Discontinued.HasValue, Is.False, w.Id + ": never withdrawn");
                // Its floor inside the walls and headstocks, at what a pen holds (375 kg/m2: a head of 0.6 t on 1.6 m2).
                double floor = (w.DepthMetres - 1.9) * (w.WidthMetres - 0.2);
                Assert.That(w.CargoTonnes, Is.InRange(floor * 0.375 * 0.9, floor * 0.375 * 1.02), w.Id + ": as many as stand on its floor");
            }
        }

        [Test]
        public void TheMilkLorryCarriesOnlyFoodLiquids()
        {
            AssetDefinition lorry = Shipped().Single(a => a.Id == "milk-tank-lorry");
            Assert.That(lorry.Spec.FoodGrade, Is.True);
            Assert.That(StockClasses.Fits(StockClass.FoodLiquid, lorry.Spec), Is.True);
            Assert.That(StockClasses.Fits(StockClass.Oil, lorry.Spec), Is.False);
            Assert.That(lorry.Spec.GrossMassTonnes / lorry.Spec.Axles, Is.LessThanOrEqualTo(11.5));
        }

        // The kinds of tank with their products, and every size the rules sell.
        static IEnumerable<(FreightStorageKind kind, TankProduct product, int step)> Tanks()
        {
            foreach (int step in Rules.Of(FreightStorageKind.Tank).Steps)
            {
                foreach (TankProduct p in new[] { TankProduct.Oil, TankProduct.Chemicals, TankProduct.Food }) yield return (FreightStorageKind.Tank, p, step);
            }

            foreach (int step in Rules.Of(FreightStorageKind.GasTank).Steps) yield return (FreightStorageKind.GasTank, TankProduct.Gas, step);
        }

        [Test]
        public void ATankOfEverySizeShowsHowFullItIs()
        {
            foreach ((FreightStorageKind kind, TankProduct product, int step) in Tanks())
            {
                string what = $"{product} {step}";
                float side = FreightPartChecks.StepSide(kind, step);
                List<PartPiece> empty = Of(kind, side, side, step, 0f, product), half = Of(kind, side, side, step, 0.5f, product), full = Of(kind, side, side, step, 1f, product);
                Assert.That(empty.Count, Is.EqualTo(1), what + ": the tank alone");
                Assert.That(empty[0].Id, Is.EqualTo((product == TankProduct.Food ? FreightPartModels.TankFood : product == TankProduct.Gas ? FreightPartModels.GasTank : FreightPartModels.Tank).Id), what);
                Assert.That(half[1].Id, Is.EqualTo(FreightPartModels.TankLevel.Id), what);
                Assert.That(half[1].ScaleY, Is.EqualTo(full[1].ScaleY / 2f).Within(1e-4f), what);
                OnItsGround(full, side, side, 0f, what);
                float top = FreightPartModels.TankLevel.Rise * full[1].ScaleY + full[1].Up, shell = ModelOf(full[0]).Rise * full[0].ScaleY;
                Assert.That(top, Is.LessThan(shell).And.GreaterThan(shell * 0.5f), what + ": up the shell when full");
            }
        }

        [Test]
        public void TheSignStandsOnItsGround()
        {
            void Check(float length, float width, string what)
            {
                var into = new List<PartPiece>();
                FreightPartModels.Sign(length, width, into);
                Assert.That(into.Count, Is.EqualTo(1), what);
                OnItsGround(into, length, width, 0f, what);
            }

            foreach ((FreightStorageKind kind, TankProduct product, int step) in Tanks()) Check(FreightPartChecks.StepSide(kind, step), FreightPartChecks.StepSide(kind, step), $"{product} {step}");
            foreach (LoadingPlaceKind kind in Places())
            {
                PlaceRule rule = Rules.Of(kind);
                if (kind == LoadingPlaceKind.TankRack || kind == LoadingPlaceKind.GasRack || (LoadingPlaceKinds.FlagsOf(kind) & PlaceFlags.DangerousGoods) != 0)
                    Check(FreightDrawing.GhostLength(rule), rule.Width.Hard, kind.ToString());
            }

            Assert.That(FreightPartModels.HasSign(PlaceFlags.None, TankProduct.Food), Is.False, "milk is no danger");
            Assert.That(FreightPartModels.HasSign(PlaceFlags.None, TankProduct.Oil), Is.True);
            Assert.That(FreightPartModels.HasSign(PlaceFlags.DangerousGoods, TankProduct.None), Is.True);
            Assert.That(FreightPartModels.HasSign(PlaceFlags.Reefer, TankProduct.None), Is.False);
        }

        [Test]
        public void EveryKindRoleAndFlagHasItsGlyph()
        {
            var glyphs = new List<string> { FreightGlyphs.Gate };
            glyphs.AddRange(Places().Select(FreightGlyphs.Of));
            glyphs.AddRange(Stores().Select(FreightGlyphs.Of));
            glyphs.AddRange(FreightTrackRoles.All.Select(FreightGlyphs.Of));
            glyphs.Add(FreightGlyphs.Of(FreightTrackRole.None));
            glyphs.AddRange(new[] { PlaceFlags.Reefer, PlaceFlags.DangerousGoods, PlaceFlags.FoodGrade }.Select(FreightGlyphs.Of));
            for (UnClass c = UnClass.C11; c <= UnClass.C9; c++) glyphs.Add(FreightGlyphs.Of(c));
            Assert.That(glyphs, Is.Unique);
            foreach (string glyph in glyphs)
            {
                foreach (int size in GlyphNames.Sizes) Assert.That(CorePicturesTests.HasGlyph(glyph, size), Is.True, $"{glyph} at {size}");
            }
        }
    }
}
