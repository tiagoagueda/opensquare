using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace OpenSquare.Tests
{
    /// <summary>
    /// How many homes a zoned block builds (issue #1170): one 100 m row of plots on one side of a street, laid out
    /// with the real frontage rule (<see cref="PlotLayout"/>) from the base game's own models, flat and on slopes of
    /// 5, 10 and 15 %, for the default apartment zone and the French and Portuguese dense zones. Averaged over seeds.
    /// </summary>
    public class ConstructionDensityTests
    {
        const float RowLength = 100f;
        const int Seeds = 24;

        static readonly string[] Packs = { "core.europe-blocks", "core.europe-city", "core.europe-starter" };

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail("Assets/StreamingAssets/Packages not found");
            return null;
        }

        static AssetCatalog Catalog(List<ModPackage> opened)
        {
            string root = PackagesFolder();
            foreach (string pack in Packs) opened.Add(ModPackage.Open(Path.Combine(root, pack)));
            var errors = new List<string>();
            AssetCatalog c = AssetCatalog.Build(opened, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return c;
        }

        // The planning rules of the zones the issue measured, as their rulesets write them.
        static ZoneRules Apartments() => Zone("residential_high", 60f, 3.0f, 0.5f, 3f, 5f, 8f, 25f, 50f, 30f, 50f, 0.3f, 0.2f, 1.2f);
        static ZoneRules FranceUb() => Zone("ub", 15f, 1.8f, 0.6f, 3f, 0f, 5f, 10f, 20f, 25f, 40f, 0.3f, 0f, 0.01f);
        static ZoneRules PortugalHabitacional() => Zone("habitacional", 16f, 1.6f, 0.5f, 3f, 0f, 6f, 10f, 20f, 25f, 40f, 0.2f, 0f, 0.01f);
        static ZoneRules Houses() => Zone("residential_low", 10f, 0.6f, 0.4f, 5f, 3f, 6f, 12f, 20f, 25f, 40f, 0.15f, 0.1f, 1.5f);

        static ZoneRules Zone(string id, float height, float far, float coverage, float front, float side, float rear,
            float minFrontage, float maxFrontage, float minDepth, float maxDepth, float shops, float offices, float perHome)
        {
            return new ZoneRules
            {
                Index = 0, Id = id, Name = id, Group = "residential",
                MaxHeight = height, MaxFloorAreaRatio = far, MaxSiteCoverage = coverage,
                FrontSetback = front, SideSetback = side, RearSetback = rear,
                MinFrontage = minFrontage, MaxFrontage = maxFrontage, MinDepth = minDepth, MaxDepth = maxDepth,
                Uses = new[]
                {
                    new UseShare(BuildingUse.Housing, 700, 1000),
                    new UseShare(BuildingUse.Shops, 0, (int)(shops * 1000)),
                    new UseShare(BuildingUse.Offices, 0, (int)(offices * 1000)),
                },
                ParkingPerHome = perHome,
                ParkingPer100m2Housing = perHome > 0.5f ? 0f : 1f,
                ParkingPer100m2Shops = 2f,
                ParkingPer100m2Offices = 1.5f,
            };
        }

        /// <summary>Homes built along one 100 m row of plots, averaged over seeds, on ground falling away from the street at <paramref name="grade"/>.</summary>
        static float HomesPerRow(ZoneRules zone, IReadOnlyList<CatalogAsset> growables, float grade, out float plotsPerRow)
        {
            PlotWidths widths = PackBuildings.WidthsFor(zone, growables);
            var construction = new ConstructionRules();
            double homes = 0, plots = 0;
            for (int seed = 1; seed <= Seeds; seed++)
            {
                var random = new Random((uint)(seed * 7919 + 13));
                float s = 0f;
                bool first = true;
                while (s < RowLength - 4f)
                {
                    float remaining = RowLength - s;
                    float frontage;
                    if (!PlotLayout.FrontageFor(widths, zone, ref random, -1, first, false, remaining, false, out frontage))
                    {
                        frontage = math.min(remaining, math.round(random.NextFloat(zone.MinFrontage, zone.MaxFrontage) * 2f) * 0.5f);
                    }

                    frontage = math.min(frontage, remaining);
                    float depth = math.round(random.NextFloat(zone.MinDepth, zone.MaxDepth));
                    var plot = new Plot
                    {
                        Area = new Rect2(new float2(s + frontage * 0.5f, -depth * 0.5f), new float2(0f, 1f), new float2(frontage * 0.5f, depth * 0.5f)),
                        Zone = 1,
                        Key = (ulong)(seed * 1000 + (int)s),
                        Ends = (first ? PlotEnds.OpenLeft : PlotEnds.None) | (s + frontage >= RowLength - 4f ? PlotEnds.OpenRight : PlotEnds.None),
                    };
                    first = false;
                    s += frontage;
                    plots++;

                    Building b;
                    if (!PackBuildings.TryPick(plot, zone, construction, growables, ref random, out b) &&
                        !BuildingGenerator.TryGenerate(plot, zone, construction, ref random, out b))
                    {
                        continue;
                    }

                    // The ground falls away from the street at the given grade, under the whole footprint.
                    float w = b.Footprint.HalfSize.x * 2f, d = b.Footprint.HalfSize.y * 2f;
                    var ground = new SlopeSurvey(-grade * d, -grade * d, 0f, 0f, -grade * d * 0.5f, w, d);
                    if (!SlopedSite.Fits(ground, SlopedSite.MaxSlope((int)b.MainUse))) continue;
                    homes += b.Homes;
                }
            }

            plotsPerRow = (float)(plots / Seeds);
            return (float)(homes / Seeds);
        }

        static readonly float[] Grades = { 0f, 0.05f, 0.10f, 0.15f };

        [Test]
        public void HomesPerBlockRowFlatAndOnSlopes()
        {
            var opened = new List<ModPackage>();
            try
            {
                AssetCatalog c = Catalog(opened);
                foreach ((string name, ZoneRules zone) in new[]
                         {
                             ("default apartments", Apartments()), ("France UB", FranceUb()),
                             ("Portugal habitacional", PortugalHabitacional()), ("default houses", Houses()),
                         })
                {
                    var line = new List<string>();
                    foreach (float grade in Grades)
                    {
                        line.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0}%: {1:0.0} homes", grade * 100f, HomesPerRow(zone, c.Growables, grade, out _)));
                    }

                    Console.WriteLine($"DENSITY {name} (per 100 m row): {string.Join(", ", line)}");
                }
            }
            finally
            {
                foreach (ModPackage p in opened) p.Dispose();
            }
        }

        [Test]
        public void DenseZonesBuildDenseHomes()
        {
            var opened = new List<ModPackage>();
            try
            {
                AssetCatalog c = Catalog(opened);
                // One-home terraces made UB and the habitacional zone barely denser than houses: a row of them held 15 homes or fewer.
                Assert.That(HomesPerRow(FranceUb(), c.Growables, 0f, out _), Is.GreaterThan(25f), "France UB");
                Assert.That(HomesPerRow(PortugalHabitacional(), c.Growables, 0f, out _), Is.GreaterThan(25f), "Portugal habitacional");
                Assert.That(HomesPerRow(Apartments(), c.Growables, 0f, out _), Is.GreaterThan(55f), "default apartments");
                // The zone for houses still grows houses.
                float houses = HomesPerRow(Houses(), c.Growables, 0f, out _);
                Assert.That(houses, Is.GreaterThan(2f).And.LessThan(25f), "houses");
            }
            finally
            {
                foreach (ModPackage p in opened) p.Dispose();
            }
        }

        [Test]
        public void SlopesOfFifteenPercentCostHousingNoHomes()
        {
            var opened = new List<ModPackage>();
            try
            {
                AssetCatalog c = Catalog(opened);
                foreach (ZoneRules zone in new[] { Apartments(), FranceUb(), PortugalHabitacional(), Houses() })
                {
                    float flat = HomesPerRow(zone, c.Growables, 0f, out _);
                    float sloped = HomesPerRow(zone, c.Growables, 0.15f, out _);
                    Assert.That(sloped, Is.EqualTo(flat).Within(0.01f), zone.Id);
                }
            }
            finally
            {
                foreach (ModPackage p in opened) p.Dispose();
            }
        }

        [Test]
        public void ADenseModelIsOneThatUsesMostOfWhatTheZoneAllows()
        {
            Assert.That(PackBuildings.IsDense(700f, 1000f), Is.True);
            Assert.That(PackBuildings.IsDense(500f, 1000f), Is.False, "a terrace on a block's plot");
            Assert.That(PackBuildings.IsDense(1200f, 1000f), Is.False, "over the allowance: it does not fit anyway");
            Assert.That(PackBuildings.IsDense(100f, 0f), Is.False);
        }

        [Test]
        public void SteepestPlotsPerUseGrowWithHousingSteepestOfAll()
        {
            Assert.That(SlopedSite.MaxSlope((int)BuildingUse.Housing), Is.GreaterThanOrEqualTo(0.45f));
            Assert.That(SlopedSite.MaxSlope((int)BuildingUse.Industry), Is.GreaterThanOrEqualTo(0.15f));
        }
    }
}
