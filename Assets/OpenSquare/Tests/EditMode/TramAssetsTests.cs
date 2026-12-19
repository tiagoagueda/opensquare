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
    /// tram-train and heritage trams of Hong Kong and Melbourne, made by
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
