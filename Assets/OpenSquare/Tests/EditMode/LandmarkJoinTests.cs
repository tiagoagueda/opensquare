using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Every structure the catalogue builds in pieces (the Vasco da Gama, the Oresund, the Great Belt, the Rio-Niteroi
    /// bridges ...): wherever two located assets' decks end within two metres of each other on a map centred between them,
    /// placing both through the map's projection (issue #951, <see cref="PlacementFrame"/>) on a map centred far away must
    /// keep that join, whatever it is, to a few centimetres. Rigid, the same pieces drift apart by up to 1.5 m. Two pieces
    /// of one work (one real name in one package) must meet to ten centimetres as well (#1594), unless they are of two
    /// stages that never stand together (#1667).
    /// </summary>
    public class LandmarkJoinTests
    {
        const double Meets = 2.0, Keeps = 0.1, OneWorkMeets = 8.0;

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

        static List<(string Id, List<(double X, double Y, double Z)> Line)> Decks(AssetDefinition a, double latitude, double longitude)
        {
            var result = new List<(string, List<(double, double, double)>)>();
            AssetLocation l = a.Location;
            // As PlaceAssetsCommand.EnqueueRealWorld and PlacedAssets keep them: the centimetre, the hundredth, floats.
            (double x, double z) = l.ToMap(latitude, longitude);
            float yaw = PlacementSnap.Yaw((float)l.MapHeading(latitude, longitude));
            PlacementFrame frame = l.MapFrame(latitude, longitude, yaw);
            foreach (StructureDeck deck in a.Decks)
            {
                if (deck.Line.Count < 2) continue;
                result.Add((a.Id, deck.Place((float)Math.Round(x, 2), (float)Math.Round(z, 2), yaw, 0, frame)));
            }

            return result;
        }

        static double Apart((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
            Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

        [Test]
        public void EveryJoinOfEveryStructureInPiecesIsKeptOnMapsCentredFarAway()
        {
            int joins = 0;
            var problems = new List<string>();
            foreach (string folder in Directory.GetDirectories(PackagesFolder()).Where(f => Path.GetFileName(f).Contains("landmarks")))
            {
                using ModPackage package = ModPackage.Open(folder);
                var errors = new List<string>();
                List<AssetDefinition> located = AssetDefinition.ReadAll(package, errors)
                    .Where(a => a.Location != null && a.Decks != null && a.Decks.Count > 0 && !double.IsNaN(a.Location.Latitude)).ToList();
                List<HashSet<string>> wholes = BlueprintCatalog.Load(new[] { package }, errors).Entries
                    .Select(e => new HashSet<string>(e.Blueprint.Units.Select(u => u.Asset.Substring(u.Asset.IndexOf('/') + 1)))).ToList();
                for (int i = 0; i < located.Count; i++)
                {
                    for (int j = i + 1; j < located.Count; j++)
                    {
                        AssetLocation p = located[i].Location, q = located[j].Location;
                        double midLat = (p.Latitude + q.Latitude) * 0.5, midLon = (p.Longitude + q.Longitude) * 0.5;
                        if (p.MetresTo(q) > 40_000) continue;
                        var near = Decks(located[i], midLat, midLon);
                        var other = Decks(located[j], midLat, midLon);
                        bool together = wholes.Any(w => w.Contains(located[i].Id) && w.Contains(located[j].Id)) ||
                            !wholes.Any(w => w.Contains(located[i].Id)) || !wholes.Any(w => w.Contains(located[j].Id));
                        if (together && located[i].RealName.Length > 0 && located[i].RealName == located[j].RealName)
                        {
                            var ends = other.SelectMany(o => new[] { o.Line[0], o.Line[o.Line.Count - 1] }).ToList();
                            foreach (var end in near.SelectMany(o => new[] { o.Line[0], o.Line[o.Line.Count - 1] }))
                            {
                                double gap = ends.Min(o => Apart(end, o));
                                if (gap > Keeps && gap < OneWorkMeets) problems.Add($"{located[i].Id} and {located[j].Id}, pieces of one work, are {gap:F3} m apart at their join");
                            }
                        }

                        for (int a = 0; a < near.Count; a++)
                        {
                            for (int b = 0; b < other.Count; b++)
                            {
                                foreach ((int ea, int eb) in new[] { (0, 0), (0, 1), (1, 0), (1, 1) })
                                {
                                    var ra = ea == 0 ? near[a].Line[0] : near[a].Line[near[a].Line.Count - 1];
                                    var rb = eb == 0 ? other[b].Line[0] : other[b].Line[other[b].Line.Count - 1];
                                    double reference = Apart(ra, rb);
                                    if (reference > Meets) continue;
                                    joins++;
                                    foreach ((double dLat, double dLon) in new[] { (0.0, 0.0), (0.15, 0.0), (-0.15, 0.0), (0.0, 0.2), (0.0, -0.2) })
                                    {
                                        var fa = Decks(located[i], midLat + dLat, midLon + dLon)[a].Line;
                                        var fb = Decks(located[j], midLat + dLat, midLon + dLon)[b].Line;
                                        double apart = Apart(ea == 0 ? fa[0] : fa[fa.Count - 1], eb == 0 ? fb[0] : fb[fb.Count - 1]);
                                        if (Math.Abs(apart - reference) > Keeps)
                                        {
                                            problems.Add($"{located[i].Id} to {located[j].Id}: {reference:F3} m on the map centred between them, {apart:F3} m on one {dLat:F2}, {dLon:F2} degrees away");
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }

            Assert.That(joins, Is.GreaterThanOrEqualTo(7), "the Vasco da Gama alone has seven joins");
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }
    }
}
