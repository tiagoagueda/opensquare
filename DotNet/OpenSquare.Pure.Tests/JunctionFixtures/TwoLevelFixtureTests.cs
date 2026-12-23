using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Osm;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// Streets that cross on two levels in real junctions (issues #1205, #1206): a bridge must not become a level crossing.
    /// The wave 5 run joined the IC19 to the two bridges over it at Buraca, and slip roads at Lumiar to the viaducts they pass
    /// under. What OSM has cross on two levels is read from the clip itself here, not from the import.
    /// </summary>
    [TestFixture]
    public class TwoLevelFixtureTests
    {
        const string Buraca = "flyover-ic19-n117-buraca", Lumiar = "landings-link-eixo-ns-lumiar";

        static IEnumerable<string> Names() => ImportedJunction.Names();

        sealed class Way
        {
            public long Id;
            public int Level;
            public readonly List<long> Nodes = new List<long>();
        }

        /// <summary>The clip's ways that cross on two levels with no node in common within 30 m of the crossing, inside the box.</summary>
        static List<(long upper, long lower, NVector2 at)> OsmCrossings(ImportedJunction j)
        {
            var positions = new Dictionary<long, NVector2>();
            var ways = new List<Way>();
            var tags = new Dictionary<string, string>();
            using (XmlReader xml = XmlReader.Create(Path.Combine(ImportedJunction.Folder, j.Name + ".osm"), new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Ignore }))
            {
                Way way = null;
                while (xml.Read())
                {
                    if (xml.NodeType == XmlNodeType.EndElement && xml.Name == "way")
                    {
                        way.Level = OsmStreetTags.Read(tags)?.Level ?? 0;
                        ways.Add(way);
                        way = null;
                    }

                    if (xml.NodeType != XmlNodeType.Element) continue;
                    if (xml.Name == "node")
                    {
                        positions[long.Parse(xml.GetAttribute("id"), CultureInfo.InvariantCulture)] = OsmStreetNetwork.Project(j.CentreLatitude, j.CentreLongitude,
                            double.Parse(xml.GetAttribute("lon"), CultureInfo.InvariantCulture), double.Parse(xml.GetAttribute("lat"), CultureInfo.InvariantCulture));
                    }
                    else if (xml.Name == "way")
                    {
                        way = new Way { Id = long.Parse(xml.GetAttribute("id"), CultureInfo.InvariantCulture) };
                        tags.Clear();
                    }
                    else if (xml.Name == "nd" && way != null) way.Nodes.Add(long.Parse(xml.GetAttribute("ref"), CultureInfo.InvariantCulture));
                    else if (xml.Name == "tag" && way != null) tags[xml.GetAttribute("k")] = xml.GetAttribute("v");
                }
            }

            var found = new List<(long, long, NVector2)>();
            for (int a = 0; a < ways.Count; a++)
            for (int b = 0; b < ways.Count; b++)
            {
                if (ways[a].Level <= ways[b].Level) continue;
                for (int s = 1; s < ways[a].Nodes.Count; s++)
                for (int t = 1; t < ways[b].Nodes.Count; t++)
                {
                    if (!positions.TryGetValue(ways[a].Nodes[s - 1], out NVector2 p) || !positions.TryGetValue(ways[a].Nodes[s], out NVector2 p2)) continue;
                    if (!positions.TryGetValue(ways[b].Nodes[t - 1], out NVector2 q) || !positions.TryGetValue(ways[b].Nodes[t], out NVector2 q2)) continue;
                    NVector2 r = p2 - p, v = q2 - q;
                    float cross = r.X * v.Y - r.Y * v.X;
                    if (Math.Abs(cross) < 1e-6f) continue;
                    float tp = ((q.X - p.X) * v.Y - (q.Y - p.Y) * v.X) / cross, tq = ((q.X - p.X) * r.Y - (q.Y - p.Y) * r.X) / cross;
                    if (tp < 0f || tp > 1f || tq < 0f || tq > 1f) continue;
                    NVector2 at = p + r * tp;
                    if (j.AtEdge(at.X, at.Y)) continue;
                    if (ways[a].Nodes.Intersect(ways[b].Nodes).Any(n => positions.TryGetValue(n, out NVector2 c) && NVector2.Distance(c, at) < 30f)) continue;
                    found.Add((ways[a].Id, ways[b].Id, at));
                }
            }

            return found;
        }

        /// <summary>The nearest point of a piece's built curve to a place, its direction there and how far off it is.</summary>
        static float Nearest(OsmStreetPiece piece, NVector2 p, out NVector2 on, out NVector2 direction)
        {
            const int steps = 400;
            float best = float.MaxValue;
            on = direction = default;
            for (int k = 0; k <= steps; k++)
            {
                NVector2 q = OsmStreetNetwork.Bezier(piece.A, piece.B, piece.C, piece.D, k / (float)steps);
                float d = NVector2.Distance(p, q);
                if (d >= best) continue;
                best = d;
                on = q;
                float t0 = Math.Max(0, k - 1) / (float)steps, t1 = Math.Min(steps, k + 1) / (float)steps;
                direction = NVector2.Normalize(OsmStreetNetwork.Bezier(piece.A, piece.B, piece.C, piece.D, t1) - OsmStreetNetwork.Bezier(piece.A, piece.B, piece.C, piece.D, t0));
            }

            return best;
        }

        /// <summary>
        /// The joins the road editor makes or may make of streets OSM has cross on two levels: <paramref name="snapped"/>, ends of pieces within
        /// its flat end snap of the other street; <paramref name="byHeight"/>, crossings where it has only the heights to go by.
        /// With <paramref name="passes"/> the pieces' own crossings on two levels rule out those they hold, as in the editor.
        /// </summary>
        static void FalseJoinsOf(ImportedJunction j, bool passes, out int snapped, out int byHeight)
        {
            snapped = byHeight = 0;
            List<OsmStreetPiece> pieces = j.SegmentPiece;
            foreach ((long upper, long lower, NVector2 at) in OsmCrossings(j))
            {
                bool snaps = false, open = false;
                foreach (OsmStreetPiece a in pieces.Where(p => p.WayId == upper && Nearest(p, at, out _, out _) < Moved))
                foreach (OsmStreetPiece b in pieces.Where(p => p.WayId == lower && Nearest(p, at, out _, out _) < Moved))
                {
                    if (!Meet(a, b, out NVector2 where)) continue;   // the crossing lies on another piece of the way
                    snaps |= EndOn(a, b) || EndOn(b, a);
                    open |= !(passes && Knows(a, b, where) && Knows(b, a, where));
                }

                if (snaps) snapped++;
                if (open) byHeight++;
            }

            // An end of a piece the editor would snap to the other street's line.
            bool EndOn(OsmStreetPiece piece, OsmStreetPiece other)
            {
                foreach (NVector2 end in new[] { piece.A, piece.D })
                {
                    if (Nearest(other, end, out NVector2 on, out NVector2 direction) > ImportedJunction.Snap) continue;
                    if (!passes || !ImportPasses.Find(piece.Passes, on, direction, out _)) return true;
                }

                return false;
            }
        }

        /// <summary>How far a built street may stand from OSM's line, metres: one-way roads are moved so that their lanes sit on it (#1252), and two carriageways are set apart.</summary>
        const float Moved = 12f;

        /// <summary>Whether two pieces' built curves meet (or one ends within the snap of the other), and where.</summary>
        static bool Meet(OsmStreetPiece a, OsmStreetPiece b, out NVector2 where)
        {
            where = default;
            float best = ImportedJunction.Snap;
            const int steps = 400;
            for (int k = 0; k <= steps; k++)
            {
                NVector2 q = OsmStreetNetwork.Bezier(a.A, a.B, a.C, a.D, k / (float)steps);
                if (NVector2.Distance(q, b.A) > NVector2.Distance(b.A, b.D) * 1.5f + 1f) continue;
                float d = Nearest(b, q, out _, out _);
                if (d > best) continue;
                best = d;
                where = q;
            }

            return best < ImportedJunction.Snap;
        }

        static bool Knows(OsmStreetPiece piece, OsmStreetPiece other, NVector2 at)
        {
            Nearest(other, at, out NVector2 on, out NVector2 direction);
            return ImportPasses.Find(piece.Passes, on, direction, out _);
        }

        /// <summary>No street is joined, nor left to its height, where OSM has it cross another on two levels: every clip.</summary>
        [TestCaseSource(nameof(Names))]
        public void StreetsOnTwoLevelsAreNeverJoined(string fixture)
        {
            ImportedJunction j = ImportedJunction.Of(fixture);
            int crossings = OsmCrossings(j).Count;
            FalseJoinsOf(j, passes: false, out int snappedBefore, out int byHeightBefore);
            FalseJoinsOf(j, passes: true, out int snapped, out int byHeight);
            TestContext.Progress.WriteLine($"{fixture}: {crossings} crossings on two levels; ends snapped to the other street {snappedBefore} -> {snapped}; left to the heights {byHeightBefore} -> {byHeight}");
            Assert.That(snapped, Is.Zero, "an end joined to a street of another level");
            Assert.That(byHeight, Is.Zero, "a crossing the heights alone would decide");
        }

        /// <summary>
        /// Where OSM does join two streets, at a bridge's end too, neither knows the other as one it passes: every clip. As the road
        /// editor asks at a node (<see cref="ImportPasses.PassedAtNode"/>, #1238): by its direction alone the next piece of a
        /// tunnel link was taken for the link over it, and the links of a square over a tunnel for the tunnel (Lisbon).
        /// </summary>
        [TestCaseSource(nameof(Names))]
        public void StreetsOsmJoinsStillJoin(string fixture)
        {
            ImportedJunction j = ImportedJunction.Of(fixture);
            var kept = new List<string>();
            foreach (OsmStreetPiece a in j.SegmentPiece.Where(p => p.Passes != null))
            foreach (OsmStreetPiece b in j.SegmentPiece)
            {
                if (ReferenceEquals(a, b)) continue;
                foreach (NVector2 end in new[] { a.A, a.D })
                {
                    if (NVector2.Distance(end, b.A) > 0.01f && NVector2.Distance(end, b.D) > 0.01f) continue;   // they share their OSM node
                    Nearest(b, end, out NVector2 on, out NVector2 direction);
                    if (ImportPasses.PassedAtNode(a.Passes, a.Joins, on, direction)) kept.Add($"way {a.WayId} and way {b.WayId} at ({end.X:0},{end.Y:0})");
                }
            }

            Assert.That(kept, Is.Empty);
        }

        /// <summary>The IC19's two carriageways under the two bridges at Buraca: four crossings, the IC19 under in each.</summary>
        [Test]
        public void TheIc19PassesUnderBothBridgesAtBuraca()
        {
            ImportedJunction j = ImportedJunction.Of(Buraca);
            foreach (long road in new long[] { 22117101, 417441128 })
            foreach (long bridge in new long[] { 26979947, 26979949 })
            {
                NVector2 at = OsmCrossings(j).Single(c => c.upper == bridge && c.lower == road).at;
                OsmStreetPass below = PassAt(j, road, at), above = PassAt(j, bridge, at);
                Assert.That(below.Over, Is.False, $"way {road} under way {bridge}");
                Assert.That(above.Over, Is.True, $"way {bridge} over way {road}");
            }
        }

        static OsmStreetPass PassAt(ImportedJunction j, long way, NVector2 at) =>
            j.SegmentPiece.Where(p => p.WayId == way && p.Passes != null).SelectMany(p => p.Passes).OrderBy(c => NVector2.Distance(c.At, at)).First(c => NVector2.Distance(c.At, at) < Moved);

        /// <summary>The slip road at Lumiar ends a piece right under the viaduct: the flat snap would join it there, and does not.</summary>
        [Test]
        public void ASlipRoadEndingAPieceUnderAViaductIsNotSnappedToIt()
        {
            ImportedJunction j = ImportedJunction.Of(Lumiar);
            NVector2 at = OsmCrossings(j).Single(c => c.upper == 22875284 && c.lower == 29992982).at;
            Assert.That(PassAt(j, 29992982, at).Over, Is.False);
            FalseJoinsOf(j, passes: true, out int after, out _);
            Assert.That(after, Is.Zero);

            // That piece now ends off the deck's line (#1238); beside it, two slip roads end pieces on the lines of flyovers.
            j = ImportedJunction.Of("flyovers-link-eixo-ns-lumiar");
            FalseJoinsOf(j, passes: false, out int before, out _);
            FalseJoinsOf(j, passes: true, out after, out _);
            Assert.That(before, Is.GreaterThan(0), "a piece ends on a deck's line");
            Assert.That(after, Is.Zero);
        }

        /// <summary>The audit sees the wrong junction of the wave 5 run at Buraca, and nothing where the ways end or the road runs on.</summary>
        [Test]
        public void TheAuditFindsAJoinOsmDoesNotHave()
        {
            ImportedJunction j = ImportedJunction.Of(Buraca);
            var joins = new FalseJoins();
            foreach (OsmStreetPiece piece in j.SegmentPiece) joins.Add(piece);
            Assert.That(joins.Count, Is.GreaterThanOrEqualTo(4));
            (long upper, long _, NVector2 at) = OsmCrossings(j).First(c => c.upper == 26979949);
            OsmStreetPass pass = PassAt(j, upper, at);
            NVector2 a = pass.Along, o = pass.Other;
            at = pass.At;
            Assert.That(joins.At(at.X, at.Y, new[] { a.X, -a.X, o.X, -o.X }, new[] { a.Y, -a.Y, o.Y, -o.Y }, out long way), Is.True, "a crossroads there");
            Assert.That(way, Is.EqualTo(upper));
            Assert.That(joins.At(at.X, at.Y, new[] { o.X, -o.X }, new[] { o.Y, -o.Y }, out _), Is.False, "the road below runs on");
            Assert.That(joins.At(at.X + 60f * o.X, at.Y + 60f * o.Y, new[] { a.X, o.X, -o.X }, new[] { a.Y, o.Y, -o.Y }, out _), Is.False, "a junction away from the bridge");
        }
    }
}
