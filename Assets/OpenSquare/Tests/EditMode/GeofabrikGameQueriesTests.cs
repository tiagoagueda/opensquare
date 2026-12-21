using System;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain.Import;
using Unity.Mathematics;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// Every Overpass query a real map's build sends is one the Geofabrik
    /// path answers (issue #1099), including those built by code that is not
    /// Unity-free (water, land use, boundaries, transit), so a new kind of
    /// query cannot slip past it. Unity only: the Pure tests cover the rest.
    /// </summary>
    public class GeofabrikGameQueriesTests
    {
        [Test]
        public void EveryQueryOfARealMapIsAnsweredFromAnExtract()
        {
            var bounds = new double4(-9.17, 38.69, -9.13, 38.73);
            string[] queries =
            {
                RealMapBuilder.OverpassWaterQuery(bounds),
                LandUseFeatures.OverpassQuery(bounds),
                OpenSquare.Core.Territory.AdminBoundaries.OverpassQuery(bounds.x, bounds.y, bounds.z, bounds.w, 38.71, -9.15),
                OpenSquare.Core.Transit.OsmTransitRoutes.OverpassQuery(bounds.x, bounds.y, bounds.z, bounds.w),
                OpenSquare.Core.Roads.Osm.OsmStreetNetwork.StreetsAndRailsQuery(-9.2, 38.7, -9.15, 38.75),
                OpenSquare.Core.Roads.Osm.OsmStreetNetwork.TollsQuery(-9.2, 38.7, -9.15, 38.75),
                OsmBuildings.OverpassQuery(-9.2, 38.7, -9.15, 38.75),
                RealPlots.OverpassQuery(-9.2, 38.7, -9.15, 38.75),
            };

            string folder = Path.Combine(Path.GetTempPath(), "opensquare-queries-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string pbf = new OsmPbfFixture()
                    .Node(1, 38.71, -9.15, "highway=traffic_signals")
                    .Node(2, 38.72, -9.14)
                    .Way(10, new long[] { 1, 2 }, "highway=residential")
                    .Write(Path.Combine(folder, "a.osm.pbf"));
                OsmExtract data = OsmExtract.Clip(new[] { pbf }, -9.3, 38.6, -9.0, 38.8);
                foreach (string q in queries)
                {
                    OsmExtractQuery.Parsed parsed = OsmExtractQuery.Parse(q);
                    Assert.That(parsed.TryBounds(out double w, out double s, out double e, out double n), Is.True, q);
                    Assert.That(data.Covers(w, s, e, n), Is.True, q);
                    string path = Path.Combine(folder, "answer.osm");
                    OsmExtractQuery.Run(parsed, data, path);
                    Assert.That(DownloadChecks.OverpassFileProblem(path), Is.Null, q);
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
