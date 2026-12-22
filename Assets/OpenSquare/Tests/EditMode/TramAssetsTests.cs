using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The tram assets of #1264 (plan #1256): core.vehicles-trams (a dual-system
    /// tram-train, Toronto's streetcar (#1317) and heritage trams of Hong Kong and Melbourne, made by
    /// Tools/assets/world_trams.py), the wall rosette and curve pull-off that
    /// hold tram wires round tight corners (core.europe-catenary), and where the
    /// overhead wire presenter fixes a span wire to a wall (<see cref="TramWireAnchors"/>).
    /// Free of Unity.
    /// </summary>
    public class TramAssetsTests
    {
        const string Pack = "core.vehicles-trams";
        const string Catenary = "core.europe-catenary";

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(Path.Combine(candidate, Pack))) return candidate;
                }
            }

            Assert.Fail($"{Pack} not found; run python3 Tools/assets/world_trams.py");
            return null;
        }

        static List<AssetDefinition> ReadAssets(ModPackage package)
        {
            var errors = new List<string>();
            List<AssetDefinition> assets = AssetDefinition.ReadAll(package, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return assets;
        }

        static Dictionary<string, AssetDefinition> Trams()
        {
            using ModPackage package = ModPackage.Open(Path.Combine(PackagesFolder(), Pack));
            Assert.That(package.Id, Is.EqualTo(Pack));
            return ReadAssets(package).ToDictionary(a => a.Id);
        }

        /// <summary>The tightest curve a vehicle's file gives (#1258 reads it; read here from the text so this test does not wait for it).</summary>
        static double MinCurveRadius(string id)
        {
            string toml = File.ReadAllText(Path.Combine(PackagesFolder(), Pack, "assets", id, "asset.toml"));
            Match m = Regex.Match(toml, "^min_curve_radius_m\\s*=\\s*([0-9.]+)", RegexOptions.Multiline);
            Assert.That(m.Success, Is.True, $"{id} gives min_curve_radius_m");
            return double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        [Test]
        public void EveryTramPassesTheChecksWithoutWarnings()
        {
            var problems = new List<string>();
            using ModPackage package = ModPackage.Open(Path.Combine(PackagesFolder(), Pack));
            Assert.That(package.Manifest.Categories, Has.Member(ModCategory.Vehicles));
            List<AssetDefinition> assets = ReadAssets(package);
            Assert.That(assets.Select(a => a.Id), Is.EquivalentTo(new[] { "tram-train", "hk-double-deck-tram", "au-w-class-tram", "ca-toronto-streetcar" }));
            foreach (AssetDefinition v in assets)
            {
                Assert.That(v.Type, Is.EqualTo(BuildingType.Vehicle), v.Id);
                Assert.That(v.Role, Is.EqualTo("tram"), v.Id);
                Assert.That(v.Spec.LineKind, Is.EqualTo("tram"), v.Id);
                Assert.That(v.Name, Is.Not.EqualTo(v.Id), $"{v.Id} needs an en-GB name");
                Assert.That(v.Available.HasValue, Is.True, $"{v.Id} has a date");
                Assert.That(v.Spec.PowerSystems, Is.Not.Empty, $"{v.Id} names its power systems");
                GltfInfo model = GltfInfo.Read(package.ReadBytes($"{AssetDefinition.Folder}/{v.Id}/{v.Model}"));
                problems.AddRange(AssetChecks.Run(v, model).Where(r => r.Severity != CheckSeverity.Info).Select(r => $"{v.Id}: {r}"));
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void EachTramGivesItsSourcedTightestCurve()
        {
            // Stadler's CITYLINK VDV TramTrain data sheet: 22 m. Hong Kong (1967 report): 36 ft. Melbourne: an estimate.
            Assert.That(MinCurveRadius("tram-train"), Is.EqualTo(22.0).Within(0.01));
            Assert.That(MinCurveRadius("hk-double-deck-tram"), Is.EqualTo(11.0).Within(0.01));
            Assert.That(MinCurveRadius("au-w-class-tram"), Is.InRange(12.0, 25.0));
            // Transit Toronto on the first car of the type: 10,973 mm (36 ft).
            Assert.That(MinCurveRadius("ca-toronto-streetcar"), Is.EqualTo(10.97).Within(0.01));
        }

        [Test]
        public void TheTorontoStreetcarTakesItsNetworksTightestCurveAndSteepestGrade()
        {
            // #1317: 1495 mm track may be laid with curves of 11 m, and every other tram built to it needs more.
            RailRules rules = RailRules.Default();
            AssetDefinition t = Trams()["ca-toronto-streetcar"];
            Assert.That(t.Spec.GaugeMm, Is.EqualTo(TramGaugeRules.TorontoGaugeMm));
            Assert.That(TramGaugeRules.Interworks(rules, t.Spec.GaugeMm, TramGaugeRules.TorontoGaugeMm), Is.True);
            Assert.That(TramGaugeRules.Interworks(rules, t.Spec.GaugeMm, RailRules.StandardGaugeMm), Is.False, "Toronto's gauge is its own");
            Assert.That(t.Spec.MinCurveRadiusMetres, Is.LessThanOrEqualTo(TramGaugeRules.MinRadius(rules, TramGaugeRules.TorontoGaugeMm)));
            Assert.That(t.Spec.MaxGradientPercent, Is.EqualTo(100.0 * TramGaugeRules.MaxGrade(rules, TramGaugeRules.TorontoGaugeMm)).Within(0.01));
            Assert.That(t.Spec.Cabs, Is.EqualTo(1), "doors on the right only: it turns on loops");
            Assert.That(t.Spec.PowerSystems, Is.EqualTo(new[] { PowerSystem.Dc600V }));
            Assert.That(t.DepthMetres, Is.EqualTo(30.2).Within(0.1));
            Assert.That(t.WidthMetres, Is.EqualTo(2.54).Within(0.02));
            Assert.That(t.Spec.Sections.Count, Is.EqualTo(5));
        }

        [Test]
        public void TheTramTrainRunsOnStreetWireAndMainLineWire()
        {
            // T7 (#1263) tells a tram-train by `tram_train = true`; it may run onto main-line track only under a wire it takes.
            AssetDefinition t = Trams()["tram-train"];
            Assert.That(t.Spec.GaugeMm, Is.EqualTo(RailRules.StandardGaugeMm));
            Assert.That(t.Spec.PowerSystems, Is.EquivalentTo(new[] { PowerSystem.Dc750V, PowerSystem.Ac15kV16Hz7 }));
            Assert.That(t.Spec.PowerSystems.Any(p => p.Ac), Is.True, "a main-line AC system");
            string toml = File.ReadAllText(Path.Combine(PackagesFolder(), Pack, "assets", "tram-train", "asset.toml"));
            Assert.That(Regex.IsMatch(toml, "^tram_train\\s*=\\s*true", RegexOptions.Multiline), Is.True, "marked as a tram-train for #1263's rule");
            Assert.That(t.MaxSpeedKmh, Is.EqualTo(100.0).Within(0.1));
            Assert.That(t.DepthMetres, Is.EqualTo(37.2).Within(0.2));
            Assert.That(t.WidthMetres, Is.EqualTo(2.65).Within(0.02));
        }

        [Test]
        public void TheHeritageTramsKeepTheirGaugesAndSizes()
        {
            Dictionary<string, AssetDefinition> t = Trams();
            AssetDefinition hk = t["hk-double-deck-tram"];
            Assert.That(hk.Spec.GaugeMm, Is.EqualTo(RailRules.CapeGaugeMm), "Hong Kong's 3 ft 6 in");
            Assert.That(hk.Spec.Cabs, Is.EqualTo(1), "doors on one side only: it turns on loops");
            Assert.That(hk.HeightMetres, Is.GreaterThan(4.3), "two decks");
            Assert.That(hk.DepthMetres, Is.EqualTo(8.84).Within(0.1));
            AssetDefinition w = t["au-w-class-tram"];
            Assert.That(w.Spec.GaugeMm, Is.EqualTo(RailRules.StandardGaugeMm));
            Assert.That(w.Spec.PowerSystems, Is.EqualTo(new[] { PowerSystem.Dc600V }));
            Assert.That(w.DepthMetres, Is.EqualTo(14.6).Within(0.1));
            Assert.That(w.WidthMetres, Is.EqualTo(2.74).Within(0.02));
        }

        [Test]
        public void TheWallFittingsHangAtTheirFixingNotOnTheGround()
        {
            using ModPackage package = ModPackage.Open(Path.Combine(PackagesFolder(), Catenary));
            Dictionary<string, AssetDefinition> a = ReadAssets(package).ToDictionary(x => x.Id);
            foreach (string id in new[] { "tram-wall-rosette", "tram-curve-pull-off" })
            {
                Assert.That(a.ContainsKey(id), Is.True, id);
                Assert.That(a[id].Type, Is.EqualTo(BuildingType.Prop), $"{id}: drawn by the wires, not bought");
                Assert.That(a[id].HeightMetres, Is.LessThan(0.5), $"{id}: drawn about its fixing, which the presenter puts up at the wire");
                Assert.That(a[id].DepthMetres, Is.InRange(0.4, 1.0), $"{id}: reaches out from the wall or the wire");
            }
        }

        [Test]
        public void ASpanWireIsFixedToTheWallOnlyWhereAPavementIsTooNarrowForAPole()
        {
            Assert.That(TramWireAnchors.MinPolePavement, Is.EqualTo(2.1f).Within(1e-4f));
            Assert.That(TramWireAnchors.OnWall(1.2f, true), Is.True, "a Lisbon pavement: the rosette on the house front");
            Assert.That(TramWireAnchors.OnWall(3f, true), Is.False, "the tram street's 3 m pavements keep their poles");
            Assert.That(TramWireAnchors.OnWall(1.2f, false), Is.False, "a verge or a cess has no wall to fix to");
            Assert.That(TramWireAnchors.OnWall(0f, true), Is.False, "nothing outside the kerb");
            Assert.That(TramWireAnchors.Pavement(7.5f, -6f), Is.EqualTo(1.5f).Within(1e-4f));
            Assert.That(TramWireAnchors.Pavement(5f, 6f), Is.EqualTo(0f));
        }
    }
}
