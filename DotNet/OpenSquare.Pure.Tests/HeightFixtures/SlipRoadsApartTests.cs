using System;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Tests.JunctionFixtures;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests.HeightFixtures
{
    /// <summary>
    /// Slip roads that pass under one another and run on side by side at different heights (#1205): at the Eixo Norte-Sul in Lumiar the
    /// slip road under the viaduct (way 115227260) was drawn 3 m into the carriageway beside it (way 115227251) and slid under its edge
    /// in a trench. It is moved out, and the slip road down from the viaduct (way 391516523) off it, but for where the two join.
    /// </summary>
    [TestFixture]
    public class SlipRoadsApartTests
    {
        const string Lumiar = "viaduct-turns-eixo-ns-lumiar";

        /// <summary>The most two streets' edges lie over each other, metres, where they run beside each other more than <paramref name="fromJoin"/> from where the first joins anything.</summary>
        static float Overlap(OsmStreetNetwork streets, long a, long b, float fromJoin)
        {
            var ends = streets.Pieces.Where(p => p.WayId != a).SelectMany(p => new[] { p.A, p.D }).ToList();
            float most = float.MinValue;
            foreach (OsmStreetPiece p in streets.Pieces.Where(p => p.WayId == a))
            {
                for (int i = 0; i <= 50; i++)
                {
                    NVector2 at = OsmStreetNetwork.Bezier(p.A, p.B, p.C, p.D, i / 50f);
                    if (ends.Any(e => NVector2.Distance(e, at) < fromJoin)) continue;
                    float nearest = float.MaxValue, half = 0f;
                    foreach (OsmStreetPiece q in streets.Pieces.Where(q => q.WayId == b))
                    {
                        for (int j = 1; j < 50; j++)   // beside it, not past its ends
                        {
                            float d = NVector2.Distance(at, OsmStreetNetwork.Bezier(q.A, q.B, q.C, q.D, j / 50f));
                            if (d >= nearest) continue;
                            nearest = d;
                            half = q.Profile.TotalWidth * 0.5f;
                        }
                    }

                    if (nearest < float.MaxValue) most = Math.Max(most, p.Profile.TotalWidth * 0.5f + half - nearest);
                }
            }

            return most;
        }

        [Test]
        public void ASlipRoadUnderAViaductIsMovedClearOfTheCarriagewayBesideIt()
        {
            var fixture = new HeightFixture(Lumiar, ImportedJunction.Folder);
            float carriageway = Overlap(fixture.Streets, 115227260, 115227251, 25f);
            TestContext.WriteLine($"over the carriageway {carriageway:0.00} m; {fixture.Streets.LevelsPushedApart} points moved");
            Assert.That(carriageway, Is.LessThan(0f), "the lower slip road off the carriageway");   // 2.2 m over it before, the shoulders counted
        }
    }
}
