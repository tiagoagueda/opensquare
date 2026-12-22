using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The guided trams on a central rail (#1261, core.vehicles-guided-trams, made by
    /// Tools/assets/guided_trams.py): the Translohr STE3, STE4, STE5 (#1285) and STE6 at their real lengths and the
    /// type's sourced width, curve, grade and axle load; each runs only on central-rail tram track.
    /// Free of Unity.
    /// </summary>
    public class GuidedTramPackTests
    {
        const string Pack = "core.vehicles-guided-trams";

        static readonly (string id, double metres, int axles)[] Trams =
        {
            ("translohr-ste3", 25.0, 4),   // Paris T5, Padua
            ("translohr-ste4", 32.0, 5),   // Clermont-Ferrand, Venice-Mestre
            ("translohr-ste5", 39.0, 6),   // Medellín (#1285)
            ("translohr-ste6", 46.0, 7),   // Paris T6
        };

        static string PackFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", Pack);
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail($"{Pack} not found; run python3 Tools/assets/guided_trams.py");
            return null;
        }

        static Dictionary<string, (AssetDefinition asset, GltfInfo model)> Stock()
        {
            using ModPackage package = ModPackage.Open(PackFolder());
            var errors = new List<string>();
            List<AssetDefinition> assets = AssetDefinition.ReadAll(package, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return assets.ToDictionary(a => a.Id, a => (a, GltfInfo.Read(package.ReadBytes($"{AssetDefinition.Folder}/{a.Id}/{a.Model}"))));
        }

        [Test]
        public void EachLengthIsAGuidedTramOfTheTypesFigures()
        {
            var stock = Stock();
            Assert.That(stock.Keys, Is.EquivalentTo(Trams.Select(t => t.id)));
            foreach ((string id, double metres, int axles) in Trams)
            {
                (AssetDefinition a, GltfInfo model) = stock[id];
                Assert.That(a.Spec.RunningGear, Is.EqualTo(RunningGear.CentralRail), id);
                Assert.That(a.Spec.LineKind, Is.EqualTo("tram"), id);
                Assert.That(a.DepthMetres, Is.EqualTo(metres).Within(0.05), $"{id}: its real length");
                Assert.That(a.WidthMetres, Is.EqualTo(CentralRail.BodyWidthMetres).Within(0.01), $"{id}: 2.20 m wide");
                Assert.That(a.Spec.MaxGradientPercent, Is.EqualTo(CentralRail.SteepestGradePercent), id);
                Assert.That(a.Spec.Axles, Is.EqualTo(axles), id);
                Assert.That(a.Spec.GrossMassTonnes / a.Spec.Axles, Is.LessThanOrEqualTo(9.0), $"{id}: at most 9 t an axle");
                Assert.That(a.Spec.PowerSystems.Select(p => p.ToString()), Is.EquivalentTo(new[] { PowerSystem.Dc750V.ToString() }), $"{id}: 750 V DC");
                Assert.That(a.Available, Is.Not.Null, id);
                Assert.That(AssetChecks.Run(a, model).Where(r => r.Severity == CheckSeverity.Error), Is.Empty, id);
            }
        }

        [Test]
        public void EachRunsOnlyOnCentralRailTrack()
        {
            RailRules.Current = RailRules.Default();
            try
            {
                foreach ((AssetDefinition a, _) in Stock().Values)
                {
                    TransitVehicleType t = TransitVehicleCatalog.FromAsset(a.Id, a.Name, TransitMode.Tram, AssetDefinition.FullId(Pack, a.Id), a);
                    Assert.That(t.CentralRail, Is.True, a.Id);
                    Assert.That(Traction.TramTrackFits(t, CentralRail.GaugeMm), Is.True, a.Id);
                    Assert.That(Traction.TramTrackFits(t, TrackGauges.Unset), Is.False, $"{a.Id}: not on a street's rails");
                    Assert.That(Traction.Climbs(t, 130), Is.True, $"{a.Id}: 13 %");
                    Assert.That(Traction.Climbs(t, 140), Is.False, a.Id);
                }
            }
            finally
            {
                RailRules.Current = null;
            }
        }
    }
}
