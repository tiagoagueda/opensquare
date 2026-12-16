using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The 25 de Abril Bridge's north viaduct stands its piers clear of the
    /// streets that pass under it (#1112), and its railway ends where the real
    /// one leaves it (#1105). The streets are the ways the #1098 import audit
    /// refused for the viaduct's piers, on its map "Ponte 25 Norte 500 Sul"
    /// (500 m across, centred 38.70401,-9.1780), from end to end in that map's
    /// metres as the audit gives them; the railway's node is from its map
    /// "Ponte 25 Norte 500" (centred 38.7085,-9.1780).
    /// </summary>
    public class PonteViaductPiersTests
    {
        const string Pack = "core.landmarks-portugal";
        const string Viaduto = "ponte-25-de-abril-viaduto-norte";
        const double CentreLatitude = 38.70401, CentreLongitude = -9.1780;

        static string PackageFolder(string id)
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", id);
                    if (Directory.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }

            Assert.Fail($"{id} not found; run python3 Tools/assets/landmarks_portugal.py");
            return null;
        }

        static AssetDefinition Viaduct()
        {
            using ModPackage package = ModPackage.Open(PackageFolder(Pack));
            var errors = new List<string>();
            AssetDefinition viaduct = AssetDefinition.ReadAll(package, errors).Single(a => a.Id == Viaduto);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return viaduct;
        }

        /// <summary>The viaduct's solids placed on the audit's map, as the game places them.</summary>
        static List<ClearanceSolid> Solids()
        {
            AssetDefinition viaduct = Viaduct();
            (double x, double z) = viaduct.Location.ToMap(CentreLatitude, CentreLongitude);
            double heading = viaduct.Location.MapHeading(CentreLatitude, CentreLongitude);
            var solids = new List<ClearanceSolid>();
            viaduct.Clearance.Place((float)x, (float)z, (float)heading, 0f, solids, null);
            return solids;
        }

        /// <summary>
        /// The first solid a street from <paramref name="a"/> to <paramref name="b"/>, carried
        /// <paramref name="beyond"/> metres on past each end, comes into with
        /// <paramref name="halfWidth"/> either side of its centre line: the game's check for a
        /// road under a landmark (a profile point within the solid's box widened by the road's
        /// half width is refused as Pier). -1 when none.
        /// </summary>
        static int FirstHit(List<ClearanceSolid> solids, (double X, double Z) a, (double X, double Z) b, double beyond, double halfWidth)
        {
            double run = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
            double ux = (b.X - a.X) / run, uz = (b.Z - a.Z) / run;
            int steps = (int)Math.Ceiling(run + 2 * beyond);
            for (int k = 0; k <= steps; k++)
            {
                double along = -beyond + (run + 2 * beyond) * k / steps;
                double px = a.X + ux * along, pz = a.Z + uz * along;
                for (int i = 0; i < solids.Count; i++)
                {
                    ClearanceSolid s = solids[i];
                    double dx = px - s.X, dz = pz - s.Z;
                    double alongBox = dx * s.AxisX + dz * s.AxisZ, acrossBox = dx * s.AxisZ - dz * s.AxisX;
                    if (Math.Abs(alongBox) <= s.HalfAlong + halfWidth && Math.Abs(acrossBox) <= s.HalfAcross + halfWidth) return i;
                }
            }

            return -1;
        }

        [Test]
        public void TheStreetsUnderTheViaductPassBetweenItsPiers()
        {
            List<ClearanceSolid> solids = Solids();
            Assert.That(solids.Count, Is.GreaterThanOrEqualTo(10));
            // Rua Primeiro de Maio (way 1387133090, secondary: two 3.25 m lanes and 3 m pavements), crossing
            // under the viaduct at a slant, and Rua Leão de Oliveira (way 35593496, residential: two 3 m lanes
            // and 2 m pavements); both go on past these ends, so 10 m more each way.
            Assert.That(FirstHit(solids, (-165, -120), (-125, -61), 10, 6.25), Is.EqualTo(-1), "Rua Primeiro de Maio");
            Assert.That(FirstHit(solids, (-90, 220), (-75, 179), 10, 5.0), Is.EqualTo(-1), "Rua Leão de Oliveira");
        }

        [Test]
        public void TheSameStreetMovedAlongTheViaductMeetsAPier()
        {
            // The check finds a pier in the way where there is one: Rua Primeiro de Maio moved 20 m
            // or more along the viaduct (about north there) meets a column.
            List<ClearanceSolid> solids = Solids();
            foreach (double shift in new[] { -40.0, -20.0, 20.0, 40.0 })
            {
                Assert.That(FirstHit(solids, (-165, -120 + shift), (-125, -61 + shift), 10, 6.25), Is.GreaterThanOrEqualTo(0), $"moved {shift} m");
            }
        }

        [Test]
        public void TheRailwayEndsWhereTheRealOneLeavesTheRoadForCampolide()
        {
            // OSM's railway (way 1161702515) runs under the motorway and leaves its axis at the node the
            // audit put at (-12,-93), curving off east to (23,-29), 21 m from the axis, while the road goes
            // on 80 m to land on the hillside. The deck's railway ends at that node, so the railway OSM
            // draws on from there is joined to it, and is well short of the road's end.
            AssetDefinition viaduct = Viaduct();
            (double x, double z) = viaduct.Location.ToMap(38.7085, CentreLongitude);
            double heading = viaduct.Location.MapHeading(38.7085, CentreLongitude);
            List<(double X, double Y, double Z)> rail = viaduct.Decks.Single(d => d.Name == "railway").Place(x, z, heading, 0);
            List<(double X, double Y, double Z)> road = viaduct.Decks.Single(d => d.Name == "motorway").Place(x, z, heading, 0);
            (double X, double Y, double Z) end = rail[rail.Count - 1], landing = road[road.Count - 1];
            Assert.That(Math.Sqrt((end.X + 12) * (end.X + 12) + (end.Z + 93) * (end.Z + 93)), Is.LessThan(2.0), $"ends at ({end.X:0.0}, {end.Z:0.0})");
            Assert.That(Math.Sqrt((end.X - landing.X) * (end.X - landing.X) + (end.Z - landing.Z) * (end.Z - landing.Z)), Is.GreaterThan(70));
        }
    }
}
