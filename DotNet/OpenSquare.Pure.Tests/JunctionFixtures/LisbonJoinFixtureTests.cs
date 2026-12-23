using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Tests.HeightFixtures;
using Unity.Mathematics;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// Joins the 78 km Lisbon run lost (#1238), on clips cut where they broke. The generic checks
    /// (<see cref="JunctionFixtureTests"/>, <see cref="TwoLevelFixtureTests"/>) run on these clips too.
    /// </summary>
    [TestFixture]
    public class LisbonJoinFixtureTests
    {
        /// <summary>The way a piece leaves its start, or its end: along its curve, or straight to its other end where the curve has no handle.</summary>
        static Vector2 Leaving(OsmStreetPiece piece, bool start)
        {
            Vector2 way = start ? piece.B - piece.A : piece.C - piece.D;
            if (way.LengthSquared() < 1e-6f) way = start ? piece.D - piece.A : piece.A - piece.D;
            return Vector2.Normalize(way);
        }

        /// <summary>The pieces that end within the import's snap of a place, each with the end that does.</summary>
        static List<(OsmStreetPiece Piece, bool Start)> EndsAt(ImportedJunction j, Vector2 at)
        {
            var ends = new List<(OsmStreetPiece, bool)>();
            foreach (OsmStreetPiece piece in j.SegmentPiece)
            {
                if (Vector2.Distance(piece.A, at) <= ImportedJunction.Snap) ends.Add((piece, true));
                else if (Vector2.Distance(piece.D, at) <= ImportedJunction.Snap) ends.Add((piece, false));
            }

            return ends;
        }

        /// <summary>
        /// Avenida Infante Dom Henrique at Moscavide: a one-lane tunnel link (way 216926430, 68 m) bends 20 degrees at its
        /// middle node and is cut in two there, and a link on the ground (ways 624924167 and 743625705) crosses over it at a
        /// glancing angle. By its direction alone the piece before the bend was taken for the link over the piece after it:
        /// the two were not joined, and two nodes stood on one place (dead-end-lost-join, road-cut-in-two 0 m apart).
        /// Waits for the clip <c>tunnel-link-bend-av-infante-d-henrique</c> (its row is in Tools/osm/junction_clips.tsv).
        /// </summary>
        [Test]
        public void ATunnelLinkCutAtABendUnderALinkIsJoinedToItself()
        {
            ImportedJunction j = ImportedJunction.Of("tunnel-link-bend-av-infante-d-henrique");
            OsmStreetPiece[] tunnel = j.SegmentPiece.Where(p => p.WayId == 216926430).ToArray();
            Assert.That(tunnel.Length, Is.GreaterThanOrEqualTo(2), "cut at its bend");

            int told = 0, byDirection = 0;
            foreach (OsmStreetPiece piece in tunnel.Where(p => p.Passes != null))
            foreach (OsmStreetPiece other in tunnel)
            {
                if (ReferenceEquals(piece, other)) continue;
                foreach (bool start in new[] { true, false })
                {
                    // The node between two pieces of the link, as this one finds it when the other is built first.
                    Vector2 end = start ? piece.A : piece.D;
                    bool otherStarts = Vector2.Distance(other.A, end) <= ImportedJunction.Snap;
                    if (!otherStarts && Vector2.Distance(other.D, end) > ImportedJunction.Snap) continue;
                    Vector2 way = Leaving(other, otherStarts);
                    told++;
                    if (ImportPasses.Find(piece.Passes, end, way, out _)) byDirection++;
                    Assert.That(ImportPasses.PassedAtNode(piece.Passes, piece.Joins, end, way), Is.False,
                        $"the link's own next piece at ({end.X:0},{end.Y:0}) is not the street over it");
                }
            }

            Assert.That(told, Is.GreaterThan(0), "a piece of the link passes under the link on the ground");
            Assert.That(byDirection, Is.GreaterThan(0), "what the clip was cut for: by its direction alone a piece of the link is taken for the street over it");
        }

        /// <summary>
        /// Avenida Infante Dom Henrique, two kilometres south: a signalised square of some twenty trunk links 4 to 12 m long
        /// round a 10 m loop, over the two tubes of the avenue's tunnel. Their junctions merge into one point a few
        /// decimetres from a tube's line, and every link ending there passes over that tube. The links that run as the
        /// tunnel does were taken for it by the others: seven roads met on three nodes (crossing-no-node, junction-all-out),
        /// and the audit saw a join OSM does not have (joined-not-in-osm, way 313194487).
        /// Waits for the clip <c>square-over-tunnel-av-infante-d-henrique</c> (its row is in Tools/osm/junction_clips.tsv).
        /// </summary>
        [Test]
        public void TheLinksOfASquareOverATunnelAreJoinedToEachOther()
        {
            ImportedJunction j = ImportedJunction.Of("square-over-tunnel-av-infante-d-henrique");

            // The square's merged junction: the end of way 313194487 where the most pieces end.
            List<(OsmStreetPiece Piece, bool Start)> ends = null;
            Vector2 at = default;
            foreach (OsmStreetPiece link in j.SegmentPiece.Where(p => p.WayId == 313194487))
            foreach (Vector2 end in new[] { link.A, link.D })
            {
                List<(OsmStreetPiece Piece, bool Start)> here = EndsAt(j, end);
                if (ends != null && here.Count <= ends.Count) continue;
                ends = here;
                at = end;
            }

            Assert.That(ends, Is.Not.Null, "way 313194487 is in the clip");
            Assert.That(ends.Count, Is.GreaterThanOrEqualTo(4), "the square's links meet on one point");
            Assert.That(ends.Any(e => e.Piece.Passes != null && e.Piece.Passes.Any(c => c.Over)), Is.True, "over the tunnel");

            int byDirection = 0;
            foreach ((OsmStreetPiece piece, bool _) in ends.Where(e => e.Piece.Passes != null))
            foreach ((OsmStreetPiece other, bool otherStarts) in ends)
            {
                if (ReferenceEquals(piece, other)) continue;
                Vector2 way = Leaving(other, otherStarts);
                if (ImportPasses.Find(piece.Passes, at, way, out _)) byDirection++;
                Assert.That(ImportPasses.PassedAtNode(piece.Passes, piece.Joins, at, way), Is.False,
                    $"way {other.WayId} is joined to way {piece.WayId} there, not the tunnel under it");
            }

            Assert.That(byDirection, Is.GreaterThan(0), "what the clip was cut for: by its direction alone a link is taken for the tunnel");

            // The audit sees no join there that OSM does not have.
            var joins = new FalseJoins();
            foreach (OsmStreetPiece piece in j.SegmentPiece) joins.Add(piece);
            float[] dx = ends.Select(e => Leaving(e.Piece, e.Start).X).ToArray(), dz = ends.Select(e => Leaving(e.Piece, e.Start).Y).ToArray();
            Assert.That(joins.At(at.X, at.Y, dx, dz, out long upper), Is.False, "joined-not-in-osm with way " + upper + " on top");
        }

        /// <summary>
        /// The Vasco da Gama Bridge's north viaduct at Sacavem, which a landmark carries. Slip road way 22935178 (124 m, a
        /// bridge of OSM layer 1) leaves the viaduct's collector lane 200 m from the deck's west end and turns away north.
        /// Its first point off the deck lay 120 m from that end, inside the reach the 91 m cut off gave it: the import
        /// started it at the deck's end, 120 m on, and it doubled back from there (refused: a curve of no radius, the
        /// road cut in two). It is joined to the deck's side where it leaves the deck's line.
        /// Waits for the clip <c>landmark-deck-side-exit-pvg-sacavem</c> (its row is in Tools/osm/junction_clips.tsv).
        /// </summary>
        [Test]
        public void ASlipRoadOffALandmarksDeckFarFromItsEndsIsJoinedAtTheDecksSide()
        {
            // Not the shared import: the decks move and mark its pieces.
            ImportedJunction j = ImportedJunction.Without("landmark-deck-side-exit-pvg-sacavem", 0);

            // The deck as the tests of its end have it (TwoLevelRoomTests, clip landmark-deck-end-a1-sacavem): 480 m from its west end.
            Vector2 west = OsmStreetNetwork.Project(j.CentreLatitude, j.CentreLongitude, -9.1060865, 38.7859564);
            Vector2 east = OsmStreetNetwork.Project(j.CentreLatitude, j.CentreLongitude, -9.1005583, 38.7864631);
            Vector2 outward = Vector2.Normalize(west - east);
            var deck = new DeckEnds.Line { Network = DeckNetwork.Road, Reach = 21 };
            deck.Points.Add((west.X, 40, west.Y));
            deck.Points.Add((east.X, 41, east.Y));
            var decks = new[] { deck };
            var ends = new List<DeckEnd> { new DeckEnd(0, true, DeckNetwork.Road, west.X, 40, west.Y, outward.X, outward.Y, 0) };
            OsmDeckJoins.Mark(j.Streets.Pieces, decks, ends, _ => DeckNetwork.Road, (x, z) => 0);

            // The slip road's first piece: the one that starts where OSM has it leave the collector lane (node 3508431338).
            Vector2 leaves = OsmStreetNetwork.Project(j.CentreLatitude, j.CentreLongitude, -9.1037596, 38.7863336);
            OsmStreetPiece[] slip = j.Streets.Pieces.Where(p => p.WayId == 22935178 && p.Profile != null).ToArray();
            OsmStreetPiece first = slip.Single(p => Vector2.Distance(p.A, leaves) < 3f);
            Assert.That(first.OnDeck, Is.False, "the deck does not carry it");

            DeckEnds.Fit fit = OsmDeckJoins.Fit(first, DeckNetwork.Road, decks, ends, (x, z) => 0);
            Assert.That(fit.Points, Is.Not.Null);
            Assert.That(fit.Cut, Is.True, "its start is on the deck: cut off");
            Assert.That(fit.StartEnd, Is.EqualTo(-1), "not tied to the deck's end, which it never runs to");
            Assert.That(fit.StartOn.HasValue, Is.True, "joined to the deck's side");
            var on = new Vector2((float)fit.StartOn.Value.X, (float)fit.StartOn.Value.Z);
            Assert.That(Vector2.Distance(on, leaves), Is.LessThan((float)deck.Reach), "where it leaves the deck");
            Assert.That(Vector2.Distance(on, west), Is.GreaterThan(150f), "far from the deck's end");
            Assert.That(System.Math.Abs(Vector2.Dot(on - west, new Vector2(-outward.Y, outward.X))), Is.LessThan(0.01f), "on the deck's line");
            Assert.That(fit.StartOn.Value.Y, Is.InRange(40.0, 41.0), "at the deck's height there");
            Assert.That(fit.Points[0], Is.EqualTo((fit.StartOn.Value.X, fit.StartOn.Value.Z)));

            // It runs on the way OSM has it go, and never back along the deck.
            Vector2 way = Vector2.Normalize(first.D - first.A);
            for (int i = 1; i < fit.Points.Count; i++)
            {
                var step = new Vector2((float)(fit.Points[i].X - fit.Points[i - 1].X), (float)(fit.Points[i].Z - fit.Points[i - 1].Z));
                Assert.That(Vector2.Dot(Vector2.Normalize(step), way), Is.GreaterThan(0.8f), $"step {i} of the fitted line");
            }

            Assert.That(Vector2.Distance(new Vector2((float)fit.Points[fit.Points.Count - 1].X, (float)fit.Points[fit.Points.Count - 1].Z), first.D), Is.LessThan(0.01f),
                "its other end stays where it was");

            // What it was: by the reach alone its start was put 100 m and more from where it leaves the deck.
            var line = new List<(double X, double Z)>();
            foreach (Vector2 p in first.Points ?? new[] { first.A, first.D }) line.Add((p.X, p.Y));
            DeckEnds.Fit old = DeckEnds.FitApproach(line, DeckNetwork.Road, elevated: true, decks, ends, DeckEnds.ImportRadius, (x, z) => 0);
            Assert.That(old.StartOn.HasValue, Is.False);
            Assert.That(Vector2.Distance(new Vector2((float)old.Points[0].X, (float)old.Points[0].Z), on), Is.GreaterThan(50f), "what the clip was cut for");

            // The rest of the slip road is off the deck: as mapped.
            foreach (OsmStreetPiece piece in slip.Where(p => !ReferenceEquals(p, first)))
            {
                Assert.That(OsmDeckJoins.Fit(piece, DeckNetwork.Road, decks, ends, (x, z) => 0).Changed, Is.False, "a later piece of way 22935178");
            }
        }

        /// <summary>
        /// The same slip road (way 22935178) once it is joined to the deck's side: it leaves the deck's line at 20 degrees and
        /// runs more than 50 m over the deck's footprint, at the deck's own height, before it is past the deck's side. Held
        /// there to the deck's top (which is what stands on the deck too, 12.8 m over its underside) and the building
        /// clearance over that, it was refused as a bridge too low over a building, 17 m short (wave 18, Parque das Nacoes
        /// box: import-refused-bridge, LowClearance over Building, and a dead end on the deck). The deck carries it as far
        /// as it stays on it (<see cref="DeckCarries"/>): no point of it is left to be measured against the deck it stands on.
        /// </summary>
        [Test]
        public void ASlipRoadJoinedToALandmarksDeckIsCarriedByItUntilItIsPastItsSide()
        {
            ImportedJunction j = ImportedJunction.Without("landmark-deck-side-exit-pvg-sacavem", 0);
            Vector2 west = OsmStreetNetwork.Project(j.CentreLatitude, j.CentreLongitude, -9.1060865, 38.7859564);
            Vector2 east = OsmStreetNetwork.Project(j.CentreLatitude, j.CentreLongitude, -9.1005583, 38.7864631);
            Vector2 outward = Vector2.Normalize(west - east);
            var deck = new DeckEnds.Line { Network = DeckNetwork.Road, Reach = 21 };
            deck.Points.Add((west.X, 40, west.Y));
            deck.Points.Add((east.X, 41, east.Y));
            var decks = new[] { deck };
            var ends = new List<DeckEnd> { new DeckEnd(0, true, DeckNetwork.Road, west.X, 40, west.Y, outward.X, outward.Y, 0) };
            OsmDeckJoins.Mark(j.Streets.Pieces, decks, ends, _ => DeckNetwork.Road, (x, z) => 0);
            Vector2 leaves = OsmStreetNetwork.Project(j.CentreLatitude, j.CentreLongitude, -9.1037596, 38.7863336);
            OsmStreetPiece first = j.Streets.Pieces.Single(p => p.WayId == 22935178 && p.Profile != null && Vector2.Distance(p.A, leaves) < 3f);
            DeckEnds.Fit fit = OsmDeckJoins.Fit(first, DeckNetwork.Road, decks, ends, (x, z) => 0);
            Assert.That(fit.StartOn.HasValue, Is.True, "joined to the deck's side");

            // As it is built: from the deck's height where it leaves the deck's line, falling 3 m to its far end, in points 2 m apart.
            float deckY = (float)fit.StartOn.Value.Y;
            var road = new List<Unity.Mathematics.float3>();
            float length = 0f, along = 0f;
            for (int i = 1; i < fit.Points.Count; i++) length += Step(fit, i).Length();
            for (int i = 1; i < fit.Points.Count; i++)
            {
                Vector2 from = new Vector2((float)fit.Points[i - 1].X, (float)fit.Points[i - 1].Z), step = Step(fit, i);
                int n = System.Math.Max(1, (int)System.Math.Ceiling(step.Length() / 2f));
                for (int k = i == 1 ? 0 : 1; k <= n; k++)
                {
                    Vector2 at = from + step * (k / (float)n);
                    road.Add(new Unity.Mathematics.float3(at.X, deckY - 3f * (along + step.Length() * k / n) / length, at.Y));
                }

                along += step.Length();
            }

            // The deck's [clearance] as the north viaduct's asset has it: 15 m to each side from 30 m inside its end, its
            // underside 2.8 m under the road, its top 12.8 m over the underside.
            Vector2 inside = west - outward * 30f;
            var piece = new ClearanceDeckPiece(inside.X, inside.Y, east.X, east.Y, 15f, deckY - 2.8f, deckY + 10f);
            float reach = System.Math.Max(1f, first.Profile.TotalWidth * 0.5f - 0.5f), join = 2f;

            bool[] carried = DeckCarries.Points(road, new[] { piece }, reach, join);
            Assert.That(carried, Is.Not.Null);
            Assert.That(carried[0], Is.True, "where it leaves the deck's line");
            Assert.That(carried[carried.Length - 1], Is.False, "its far end is off the deck");
            int over = 0;
            for (int k = 0; k < road.Count; k++)
            {
                bool on = DeckCarries.On(piece, road[k], reach, join);
                if (on) over++;
                Assert.That(carried[k], Is.EqualTo(on), $"point {k}: every point over the deck is carried, and none past its side");
                // What it was refused for: over the footprint, under the deck's top and the building clearance over it.
                if (on) Assert.That(road[k].y, Is.LessThan(piece.Top + new BridgeRules().BuildingClearance));
            }

            Assert.That(over * 2, Is.GreaterThan(40), "metres of it over the deck's footprint: what the clip holds");
            Assert.That(over, Is.LessThan(road.Count - 10), "and 20 m and more of it past the deck's side");
        }

        /// <summary>A landmark's deck as a motorway viaduct has it: three lanes each way with a reserve between, its own lanes and not the import's.</summary>
        static CrossSection ViaductDeck(bool leftHand)
        {
            var strips = new List<LaneSpec> { new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 2.2f) };
            for (int i = 0; i < 3; i++) strips.Add(new LaneSpec(LaneType.Driving, LaneDirection.Backward, 3.5f));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 0.5f));
            strips.Add(new LaneSpec(LaneType.Median, LaneDirection.Both, 2.6f));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 0.5f));
            for (int i = 0; i < 3; i++) strips.Add(new LaneSpec(LaneType.Driving, LaneDirection.Forward, 3.5f));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 2.2f));
            var section = new CrossSection("test.landmark", "test", RoadClass.Motorway, 120f / 3.6f, strips);
            return leftHand ? section.Mirrored() : section;
        }

        /// <summary>
        /// The west end of the Vasco da Gama Bridge's north viaduct (clip <c>landmark-deck-end-a1-sacavem</c>) laid as the game lays it
        /// with the landmark there: the deck as the tests of its end have it (TwoLevelRoomTests), the streets the bridge carries
        /// left to it, those OSM joins to them ended at the deck's end (<see cref="OsmDeckJoins.Mark"/>), and the deck one fixed
        /// two-way piece from that end. <paramref name="ofWay"/>: the pieces of each OSM way.
        /// </summary>
        static MotorwayRibbons AtTheViaductsEnd(bool leftHand, out int node, out Dictionary<long, List<int>> ofWay)
        {
            const string clip = "landmark-deck-end-a1-sacavem";
            ImportedJunction box = ImportedJunction.Of(clip);   // for its place only: the decks move and mark the pieces, so they are loaded apart
            OsmStreetNetwork streets = OsmStreetNetwork.Load(System.IO.Path.Combine(ImportedJunction.Folder, clip + ".osm"), box.CentreLatitude, box.CentreLongitude,
                box.Min, box.Max, leftHandTraffic: leftHand);
            var ground = new HeightFixture(clip, ImportedJunction.Folder);
            var end = new DeckEnd(0, true, DeckNetwork.Road, 0.3, 40, -0.4, -0.9932, -0.116, 0);
            var line = new DeckEnds.Line { Network = DeckNetwork.Road, Reach = 21 };
            line.Points.Add((0.3, 40, -0.4));
            line.Points.Add((480, 41, 56));
            OsmDeckJoins.Mark(streets.Pieces, new[] { line }, new List<DeckEnd> { end }, _ => DeckNetwork.Road, ground.Ground);

            var input = new NetworkInput { Side = leftHand ? TrafficSide.Left : TrafficSide.Right };
            var sections = new OsmStreetSections();
            var places = new List<Vector2>();
            int NodeAt(Vector2 p)
            {
                for (int i = 0; i < places.Count; i++)
                {
                    if (Vector2.Distance(places[i], p) <= ImportedJunction.Snap) return i;
                }

                places.Add(p);
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(p.X, 0f, p.Y) });
                return places.Count - 1;
            }

            var built = new List<OsmStreetPiece>();
            foreach (OsmStreetPiece piece in streets.Pieces)
            {
                if (piece.Profile == null || piece.Profile.Rail != null || piece.Profile.Class == RoadClass.Footway || piece.OnDeck) continue;
                int start = NodeAt(piece.A), finish = NodeAt(piece.D);
                if (start == finish) continue;
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(input.Segments.Count + 1), Start = start, End = finish, Section = sections.For(piece.Profile), Tunnel = piece.Tunnel,
                    Curve = new Bezier3(new float3(piece.A.X, 0f, piece.A.Y), new float3(piece.B.X, 0f, piece.B.Y), new float3(piece.C.X, 0f, piece.C.Y), new float3(piece.D.X, 0f, piece.D.Y)),
                });
                built.Add(piece);
            }

            node = NodeAt(new Vector2(0.3f, -0.4f));
            int far = NodeAt(new Vector2(480f, 56f));
            input.Segments.Add(new NetworkInput.Segment
            {
                Key = (ulong)(input.Segments.Count + 1), Start = node, End = far, Section = ViaductDeck(leftHand),
                Curve = Bezier3.Line(new float3(0.3f, 0f, -0.4f), new float3(480f, 0f, 56f)),
            });
            built.Add(null);
            input.ShapeJunctions();

            var ribbons = new MotorwayRibbons { Side = input.Side };
            foreach (NetworkInput.Node n in input.Nodes) ribbons.Nodes.Add(new MotorwayRibbons.Node { Position = n.Position });
            ofWay = new Dictionary<long, List<int>>();
            for (int i = 0; i < input.Segments.Count; i++)
            {
                NetworkInput.Segment seg = input.Segments[i];
                bool deck = built[i] == null;
                if (!deck && !MotorwayRibbons.IsLaid(seg.Section))
                {
                    foreach (int n in new[] { seg.Start, seg.End })
                    {
                        MotorwayRibbons.Node at = ribbons.Nodes[n];
                        at.Others++;
                        ribbons.Nodes[n] = at;
                    }

                    continue;
                }

                if (!deck)
                {
                    if (!ofWay.TryGetValue(built[i].WayId, out List<int> pieces)) ofWay[built[i].WayId] = pieces = new List<int>();
                    pieces.Add(ribbons.Pieces.Count);
                }

                ribbons.Pieces.Add(new MotorwayRibbons.Piece
                {
                    Start = seg.Start, End = seg.End, Curve = seg.Curve, Length = seg.Curve.Length(), Section = seg.Section, StartTrim = seg.StartTrim, EndTrim = seg.EndTrim,
                    OffGround = deck || seg.Tunnel || built[i].Bridge || built[i].Lifted, Fixed = deck, Deck = deck,
                });
            }

            ribbons.Solve();
            return ribbons;
        }

        /// <summary>
        /// The west end of the Vasco da Gama Bridge's north viaduct (#1238, Parque das Nações box, node 261). On the bridge two slip roads
        /// (ways 344100529 and 344100528, the second from way 22935457) come together in one collector lane (way 405180969), which joins
        /// the carriageway (way 8136818) further along the viaduct. The landmark's deck carries the viaduct and has no such lane, so
        /// both slip roads end at the deck's end beside the carriageway (way 22935272). One slip road beside its carriageway was
        /// laid there; the second was taken for no join at all, and the node kept a plate with jagged edges and no markings on it.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void TwoSlipRoadsThatComeTogetherOnALandmarksDeckAreLaidAtItsEndWithoutAPlate(bool leftHand)
        {
            MotorwayRibbons ribbons = AtTheViaductsEnd(leftHand, out int node, out Dictionary<long, List<int>> ofWay);
            var here = new List<(int Piece, bool AtStart)>();
            for (int i = 0; i < ribbons.Pieces.Count; i++)
            {
                if (ribbons.Pieces[i].Start == node) here.Add((i, true));
                if (ribbons.Pieces[i].End == node) here.Add((i, false));
            }

            long WayOf(int piece) => ofWay.FirstOrDefault(w => w.Value.Contains(piece)).Key;
            Assert.That(here.Select(a => WayOf(a.Piece)).OrderBy(w => w).ToArray(), Is.EqualTo(new long[] { 0, 4319262, 22935272, 22935457, 344100529, 405372526 }),
                "the deck, a carriageway and its slip road going west, a carriageway and its two slip roads going east");
            Assert.That(ribbons.Open[node], Is.True, "no plate at the deck's end");

            // Each slip road opens out of nothing at the outer edge of its carriageway.
            foreach ((long carriageway, long[] slips) in new[] { (22935272L, new[] { 22935457L, 344100529L }), (4319262L, new[] { 405372526L }) })
            {
                (int piece, bool atStart) = here.Single(a => WayOf(a.Piece) == carriageway);
                MotorwayRibbonFixtureTests.End(ribbons, piece, atStart, out float2 left, out float2 right, out _);
                foreach (long slip in slips)
                {
                    (int slipPiece, bool slipAtStart) = here.Single(a => WayOf(a.Piece) == slip);
                    MotorwayRibbonFixtureTests.End(ribbons, slipPiece, slipAtStart, out float2 slipLeft, out float2 slipRight, out _);
                    Assert.That(math.distance(slipLeft, slipRight), Is.LessThan(0.05f), $"way {slip} is as wide as nothing at the deck's end");
                    Assert.That(math.min(math.distance(slipLeft, left), math.distance(slipLeft, right)), Is.LessThan(0.05f),
                        $"way {slip} begins on an edge of its carriageway's lanes: {slipLeft} against {left} and {right}");
                }
            }

            // The slip road further out grows out of the other's edge: cut where it lies over it, and nothing cut away for good.
            int first = here.Single(a => WayOf(a.Piece) == 22935457).Piece, second = here.Single(a => WayOf(a.Piece) == 344100529).Piece;
            Assert.That(ribbons.Ribbons[first].Cuts.Count + ribbons.Ribbons[second].Cuts.Count, Is.EqualTo(1), "one of the two is cut at the other's edge");
            Assert.That(ribbons.BareStretches(), Is.Empty);
        }

        static Vector2 Step(DeckEnds.Fit fit, int i) =>
            new Vector2((float)(fit.Points[i].X - fit.Points[i - 1].X), (float)(fit.Points[i].Z - fit.Points[i - 1].Z));

        /// <summary>
        /// The Radial de Odivelas (A40) where it leaves the CRIL: three one-way roads run side by side for 140 m into one node
        /// (25434853), the trunk road (way 182887119), a slip road beside it (way 970130218, which a viaduct link goes on as)
        /// and another slip road beside that (way 24583197), each some 4 m from the next. The middle one, moved off the trunk
        /// road as a slip road at another height may be (<c>KeepLevelsApart</c>), was moved onto the outer one's line: the outer
        /// one is not moved (it passes under nothing), and only carriageways and moved slip roads counted. The two were
        /// joined 42 m before their node, and the rest of the middle one was refused as a road built twice (import-refused
        /// Duplicate, import-gap).
        /// Waits for the clip <c>three-roads-merge-radial-odivelas</c> (its row is in Tools/osm/junction_clips.tsv); the box
        /// holds the links the viaduct link passes over 250 m back, without which the middle one is not moved at all.
        /// </summary>
        [Test]
        public void ASlipRoadBetweenACarriagewayAndAnotherSlipRoadIsNotMovedOntoTheOther()
        {
            ImportedJunction j = ImportedJunction.Of("three-roads-merge-radial-odivelas");
            Vector2 node = OsmStreetNetwork.Project(j.CentreLatitude, j.CentreLongitude, -9.1726168, 38.7935385);
            OsmStreetPiece[] middle = j.Streets.Pieces.Where(p => p.WayId == 970130218 && p.Profile != null).ToArray();
            OsmStreetPiece[] outer = j.Streets.Pieces.Where(p => p.WayId == 24583197 && p.Profile != null).ToArray();
            Assert.That(middle, Is.Not.Empty);
            Assert.That(outer, Is.Not.Empty);
            Assert.That(j.Streets.Pieces.Any(p => p.WayId == 24583198) && j.Streets.Pieces.Any(p => p.WayId == 24583205 || p.WayId == 14813718), Is.True,
                "the viaduct link the middle one goes on from, and a link under it: what has the middle one moved");
            Assert.That(middle.Min(p => System.Math.Min(Vector2.Distance(p.A, node), Vector2.Distance(p.D, node))), Is.LessThan(3f), "the middle slip road reaches the node");
            Assert.That(outer.Min(p => System.Math.Min(Vector2.Distance(p.A, node), Vector2.Distance(p.D, node))), Is.LessThan(3f), "the outer slip road reaches the node");

            // More than 30 m before the node OSM has them 1.6 m and more apart: never on one line.
            const int samples = 100;
            float nearest = float.MaxValue;
            Vector2 where = default;
            foreach (OsmStreetPiece p in middle)
            {
                for (int i = 0; i <= samples; i++)
                {
                    Vector2 at = OsmStreetNetwork.Bezier(p.A, p.B, p.C, p.D, i / (float)samples);
                    if (Vector2.Distance(at, node) < 30f) continue;
                    foreach (OsmStreetPiece q in outer)
                    {
                        for (int k = 0; k <= samples; k++)
                        {
                            float d = Vector2.Distance(at, OsmStreetNetwork.Bezier(q.A, q.B, q.C, q.D, k / (float)samples));
                            if (d >= nearest) continue;
                            nearest = d;
                            where = at;
                        }
                    }
                }
            }

            Assert.That(nearest, Is.GreaterThan(1f), $"the middle slip road lies on the outer one's line at ({where.X:0.0},{where.Y:0.0})");

            // And no piece of the middle one ends on the outer one before the node: the join OSM does not have.
            foreach (OsmStreetPiece p in middle)
            foreach (Vector2 end in new[] { p.A, p.D })
            {
                if (Vector2.Distance(end, node) < 3f) continue;
                foreach (OsmStreetPiece q in outer)
                {
                    Assert.That(Vector2.Distance(end, q.A), Is.GreaterThan(ImportedJunction.Snap), "ends on an end of the outer one");
                    Assert.That(Vector2.Distance(end, q.D), Is.GreaterThan(ImportedJunction.Snap), "ends on an end of the outer one");
                }
            }
        }
    }
}
