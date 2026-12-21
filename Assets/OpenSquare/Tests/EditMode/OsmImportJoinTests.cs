using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Joins the city import lost where OSM has two pieces meeting (issue #1211): the order a ramp down from a
    /// structure is built in, and how the network audit tells a lost join from a refused piece. Free of Unity.
    /// </summary>
    public class OsmImportJoinTests
    {
        // Cut from the #1188 test's street tiles (streetsrail1_-8.800_38.900_0.05.osm; names and refs left out):
        // a two-lane slip road (132482225) climbing 625 m from its motorway (132482196) to a viaduct (88819824,
        // layer 1) that crosses that motorway. The slip road is one street of five pieces; only its last, beside
        // the viaduct, ends at the viaduct's level. Built first to last, that piece found its start already on the
        // ground and its end in the air, 7.7 % over 91 m where a motorway's ramp may climb 4 %, and was refused:
        // two dead ends where OSM joins the street.
        const string SlipRoadToAViaduct = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<osm version=""0.6"">
<way id=""132482225""><nd ref=""1030699477"" lat=""38.8973977"" lon=""-8.7866982""/><nd ref=""9646929453"" lat=""38.8990282"" lon=""-8.7848454""/><nd ref=""1030699413"" lat=""38.8997731"" lon=""-8.7840295""/><nd ref=""1030699402"" lat=""38.9007693"" lon=""-8.7831939""/><nd ref=""9646929457"" lat=""38.9011849"" lon=""-8.7829629""/><nd ref=""1030699429"" lat=""38.9019585"" lon=""-8.7826264""/><tag k=""highway"" v=""motorway_link""/><tag k=""lanes"" v=""2""/><tag k=""maxspeed"" v=""120""/><tag k=""oneway"" v=""yes""/></way>
<way id=""88819824""><nd ref=""1030699429"" lat=""38.9019585"" lon=""-8.7826264""/><nd ref=""1030699427"" lat=""38.9030070"" lon=""-8.7823702""/><nd ref=""1030699479"" lat=""38.9038373"" lon=""-8.7823198""/><tag k=""bridge"" v=""viaduct""/><tag k=""highway"" v=""motorway_link""/><tag k=""lanes"" v=""2""/><tag k=""layer"" v=""1""/><tag k=""maxspeed"" v=""120""/><tag k=""oneway"" v=""yes""/></way>
<way id=""132482196""><nd ref=""1030699477"" lat=""38.8973977"" lon=""-8.7866982""/><nd ref=""1030699462"" lat=""38.8989061"" lon=""-8.7855060""/><nd ref=""9646929456"" lat=""38.9009581"" lon=""-8.7838599""/><nd ref=""89452112"" lat=""38.9038715"" lon=""-8.7813834""/><nd ref=""534347610"" lat=""38.9061601"" lon=""-8.7791276""/><nd ref=""13392133035"" lat=""38.9077260"" lon=""-8.7773781""/><nd ref=""534347612"" lat=""38.9088705"" lon=""-8.7759736""/><tag k=""highway"" v=""motorway""/><tag k=""lanes"" v=""2""/><tag k=""maxspeed"" v=""120""/><tag k=""oneway"" v=""yes""/></way>
</osm>";

        static OsmStreetNetwork Read(string xml) =>
            OsmStreetNetwork.Read(new MemoryStream(Encoding.UTF8.GetBytes(xml)), 38.9, -8.784, new Vector2(-1000f, -1000f), new Vector2(1000f, 1000f), false);

        /// <summary>The list positions of <paramref name="way"/>'s pieces in the order the import builds them.</summary>
        static List<int> Built(OsmStreetNetwork n, long way) =>
            OsmStreetNetwork.BuildOrder(n.Pieces).Where(i => n.Pieces[i].WayId == way).ToList();

        [Test]
        public void ASlipRoadUpToAViaductIsBuiltFromTheViaductBack()
        {
            OsmStreetNetwork n = Read(SlipRoadToAViaduct);
            List<OsmStreetPiece> ramp = n.Pieces.Where(p => p.WayId == 132482225).OrderBy(p => p.Index).ToList();
            Assume.That(ramp.Count, Is.GreaterThanOrEqualTo(2), "the slip road is fitted with several curves");
            Assume.That(n.Pieces.Where(p => p.WayId == 88819824).All(p => p.Lifted), Is.True, "the viaduct is lifted over the motorway it crosses");
            Assume.That(ramp.Last().EndLevel, Is.GreaterThan(0), "the slip road's last piece ends at the viaduct's level");
            Assume.That(ramp.Take(ramp.Count - 1).All(p => p.EndLevel == 0), Is.True, "its other joints are on the ground");

            List<int> built = Built(n, 132482225);
            Assert.That(built.Select(i => n.Pieces[i].Index), Is.EqualTo(ramp.Select(p => p.Index).Reverse()),
                "from the piece beside the viaduct back to the motorway, each finding its far end free");
            Assert.That(ramp.All(OsmStreetNetwork.BuiltFromItsEnd), Is.True);
        }

        [Test]
        public void TheOtherStreetsAreBuiltInTheOrderTheyCome()
        {
            OsmStreetNetwork n = Read(SlipRoadToAViaduct);
            int[] order = OsmStreetNetwork.BuildOrder(n.Pieces);
            Assert.That(order.OrderBy(i => i), Is.EqualTo(Enumerable.Range(0, n.Pieces.Count)), "every piece once");
            foreach (long way in new[] { 88819824L, 132482196L })
            {
                List<int> built = Built(n, way);
                Assert.That(built, Is.Ordered, $"way {way}: the viaduct and the motorway as they come");
            }

            // A street's pieces stay together, so a batch still never splits one (NextBatch).
            for (int k = 1; k < order.Length; k++)
            {
                if (n.Pieces[order[k]].Edge == n.Pieces[order[k - 1]].Edge) continue;
                Assert.That(order.Skip(k).Any(i => n.Pieces[i].Edge == n.Pieces[order[k - 1]].Edge), Is.False, "a street built in one go");
            }
        }

        static OsmStreetPiece Piece(int edge, int index, int edgeStartLevel, int edgeEndLevel, bool lifted = false) => new OsmStreetPiece
        {
            Edge = edge,
            Index = index,
            Profile = OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "primary_link", ["oneway"] = "yes" }),
            EdgeStartLevel = edgeStartLevel,
            EdgeEndLevel = edgeEndLevel,
            Lifted = lifted,
        };

        [Test]
        public void OnlyAStreetOnTheGroundEndingAtAStructureIsBuiltFromItsEnd()
        {
            var pieces = new List<OsmStreetPiece>
            {
                Piece(0, 0, 1, 1, lifted: true), Piece(0, 1, 1, 1, lifted: true),   // the structure itself: its heights are planned
                Piece(1, 0, 1, 0), Piece(1, 1, 1, 0),                                // down from the structure at its start: as it comes
                Piece(2, 0, 0, 1), Piece(2, 1, 0, 1), Piece(2, 2, 0, 1),             // up to the structure at its end: from the end back
                Piece(3, 0, 0, -1), Piece(3, 1, 0, -1),                              // down into a cutting at its end: from the end back
                Piece(4, 0, 0, 0), Piece(4, 1, 0, 0),                                // on the ground all along
                Piece(5, 0, 1, 1), Piece(5, 1, 1, 1),                                // between two structures: both ends fixed either way
            };
            Assert.That(OsmStreetNetwork.BuildOrder(pieces), Is.EqualTo(new[] { 0, 1, 2, 3, 6, 5, 4, 8, 7, 9, 10, 11, 12 }));
            Assert.That(OsmStreetNetwork.BuildOrder(null), Is.Empty);
        }

        // ---------------------------------------------------------------- the audit's dead ends

        [Test]
        public void TheAuditFindsEndsWithinAMetreAndAHalf()
        {
            var ends = new AuditEnds<string>();
            ends.Add(10.2f, -5.7f, "a");
            ends.Add(10.9f, -5.1f, "b");
            ends.Add(14f, -5f, "far");
            Assert.That(ends.Count, Is.EqualTo(3));
            Assert.That(ends.CountNear(10.5f, -5.5f), Is.EqualTo(2));
            Assert.That(ends.CountNear(11.6f, -4.2f), Is.EqualTo(2), "the next square over");
            Assert.That(ends.CountNear(-10.5f, 5.5f), Is.Zero, "not mirrored across the axes");
            Assert.That(ends.TryNear(10.5f, -5.5f, out string first), Is.True);
            Assert.That(first, Is.EqualTo("a"));
            Assert.That(ends.TryNear(20f, 20f, out _), Is.False);
        }

        [Test]
        public void ADeadEndBesideARefusedPieceIsTheRefusalsNotALostJoin()
        {
            // #1211: 686 of the 722 lost joins the #1188 test counted were the ends of pieces the import refused.
            Assert.That(AuditDeadEnds.Classify(false, 2, 1), Is.EqualTo(DeadEndKind.Refused), "OSM goes on; the piece on was refused");
            Assert.That(AuditDeadEnds.Classify(false, 2, 0), Is.EqualTo(DeadEndKind.LostJoin), "both pieces built, not joined");
            Assert.That(AuditDeadEnds.Classify(false, 3, 1), Is.EqualTo(DeadEndKind.LostJoin), "two pieces left to join, the game has one");
            Assert.That(AuditDeadEnds.Classify(false, 3, 2), Is.EqualTo(DeadEndKind.Refused));
            Assert.That(AuditDeadEnds.Classify(false, 1, 0), Is.EqualTo(DeadEndKind.Plain), "a dead end in OSM too");
            Assert.That(AuditDeadEnds.Classify(false, -1, 0), Is.EqualTo(DeadEndKind.Plain), "OSM not known");
            Assert.That(AuditDeadEnds.Classify(true, 2, 0), Is.EqualTo(DeadEndKind.MapEdge));
        }

        [Test]
        public void ADeadEndOfTheKeptClassesIsNotCalledAnEndOfOsm()
        {
            // #1238: at Buraca two trunk slip roads end where OSM goes on as a roundabout, a class the motorway test leaves out.
            Assert.That(AuditDeadEnds.OsmNote(1, null), Is.EqualTo("a dead end in OSM too; "), "every class imported");
            Assert.That(AuditDeadEnds.OsmNote(1, new string[0]), Is.EqualTo("a dead end in OSM too; "));
            string kept = AuditDeadEnds.OsmNote(1, new[] { "motorway", "trunk" });
            Assert.That(kept, Does.Contain("(motorway,trunk)"));
            Assert.That(kept, Does.Contain("may go on"));
            Assert.That(kept, Does.Not.Contain("in OSM too"));
            Assert.That(AuditDeadEnds.OsmNote(-1, new[] { "trunk" }), Is.EqualTo("OSM not known; "));
            Assert.That(AuditDeadEnds.OsmNote(0, new[] { "trunk" }), Is.EqualTo("no OSM end here; "));
        }
    }
}
