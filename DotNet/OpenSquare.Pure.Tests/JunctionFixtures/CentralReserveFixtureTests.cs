using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// The central reserves of real imported junctions (#1253, #1238 wave 5): no strip lies over any road. Each road is a
    /// plain ribbon of its own width here, from node to node; the game bounds the strips by its road meshes the same way.
    /// </summary>
    public class CentralReserveFixtureTests
    {
        static IEnumerable<string> Names() => ImportedJunction.Names();

        static void Read(ImportedJunction j, List<CentralReserve.Carriageway> roads, DrawnSurfaces drawn)
        {
            for (int i = 0; i < j.Input.Segments.Count; i++)
            {
                NetworkInput.Segment s = j.Input.Segments[i];
                bool forward = s.Section.Count(LaneType.Driving, LaneDirection.Forward) > 0;
                int pieces = Math.Max(1, (int)Math.Ceiling(s.Curve.Length() / 5f));
                var line = new NVector3[pieces + 1];
                for (int k = 0; k <= pieces; k++)
                {
                    float3 p = s.Curve.Position((forward ? k : pieces - k) / (float)pieces);
                    line[k] = new NVector3(p.x, p.y, p.z);
                }

                if (!s.Tunnel) drawn.AddRibbon(i, line, s.Section.HalfWidth);
                if (s.Section.Class != RoadClass.Motorway && s.Section.Class != RoadClass.Trunk || !s.Section.IsOneWay) continue;
                roads.Add(new CentralReserve.Carriageway
                {
                    Id = i, HalfWidth = s.Section.HalfWidth, Line = line, Link = s.Section.Link,
                    FromNode = forward ? s.Start : s.End, ToNode = forward ? s.End : s.Start,
                    Hidden = s.Tunnel ? Enumerable.Repeat(true, line.Length).ToArray() : null,
                });
            }
        }

        [TestCaseSource(nameof(Names))]
        public void NoStripLiesOverARoad(string name)
        {
            var roads = new List<CentralReserve.Carriageway>();
            var drawn = new DrawnSurfaces();
            Read(ImportedJunction.Of(name), roads, drawn);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            List<CentralReserve.Section> sections = CentralReserve.Find(roads, drawn);
            TestContext.WriteLine($"{name}: {roads.Count} carriageway pieces, {roads.Sum(r => Length(r.Line)):0} m; {sections.Count} reserves, {sections.Sum(s => s.Length):0} m; {watch.ElapsedMilliseconds} ms");
            var spans = new List<DrawnSurfaces.Span>();
            int over = 0;
            string first = null;
            foreach (CentralReserve.Section s in sections)
            {
                for (int k = 0; k + 1 < s.Samples.Count; k++)
                {
                    if (Thin(s.Samples[k], s.Samples[k + 1])) continue;
                    for (int q = 0; q < 4; q++)
                    {
                        NVector3 l = NVector3.Lerp(s.Samples[k].Left, s.Samples[k + 1].Left, q / 4f), r = NVector3.Lerp(s.Samples[k].Right, s.Samples[k + 1].Right, q / 4f);
                        drawn.Cross(new NVector2(l.X, l.Z), new NVector2(r.X, r.Z), spans);
                        foreach (DrawnSurfaces.Span span in spans)
                        {
                            if (Math.Abs(span.FromY - l.Y) > CentralReserve.LevelMetres || span.To - span.From < 0.1f) continue;
                            over++;
                            first ??= $"{s.First}-{s.Second} over {span.Owner} by {span.To - span.From:0.00} m at {l}, samples {s.Samples[k].Left} {s.Samples[k].Right} - {s.Samples[k + 1].Left} {s.Samples[k + 1].Right}, quarter {q}, {k} of {s.Samples.Count}";
                        }
                    }
                }
            }

            Assert.That(over, Is.Zero, first);
        }

        static CentralReserve.Book BookOf(List<CentralReserve.Carriageway> roads, Dictionary<long, List<NVector3>> surfaces)
        {
            var book = new CentralReserve.Book();
            foreach (KeyValuePair<long, List<NVector3>> s in surfaces) book.SetSurface(DrawnSurfaces.PieceOf(s.Key, s.Value));
            foreach (CentralReserve.Carriageway r in roads) book.SetRoad(r);
            return book;
        }

        static string Text(CentralReserve.Section s) =>
            $"{s.First}-{s.Second} {s.Wide} {s.Deck} {s.Length:R}: " + string.Join(" ", s.Samples.Select(p => $"{p.Left:R}{p.Right:R}"));

        /// <summary>What is drawn in a square: each stretch's make, whether it ends there, and its cross-sections (the chains' ids are no part of it).</summary>
        static List<string> Tile(CentralReserve.Book book, (int, int) tile) =>
            book.Tile(tile).Select(r => $"{r.Section.Wide} {r.Section.Deck} {r.From == 0} {r.To == r.Section.Samples.Count - 1}: " +
                string.Join(" ", r.Section.Samples.Skip(r.From).Take(r.To - r.From + 1).Select(p => $"{p.Left:R}{p.Right:R}"))).ToList();

        /// <summary>The clip's roads and surfaces, by owner.</summary>
        static void Load(string name, out List<CentralReserve.Carriageway> roads, out Dictionary<long, List<NVector3>> surfaces)
        {
            roads = new List<CentralReserve.Carriageway>();
            ImportedJunction j = ImportedJunction.Of(name);
            Read(j, roads, new DrawnSurfaces());
            surfaces = new Dictionary<long, List<NVector3>>();
            for (int i = 0; i < j.Input.Segments.Count; i++)
            {
                NetworkInput.Segment s = j.Input.Segments[i];
                if (s.Tunnel) continue;
                var line = Enumerable.Range(0, 21).Select(k => s.Curve.Position(k / 20f)).Select(p => new NVector3(p.x, p.y, p.z)).ToList();
                surfaces[i] = DrawnSurfaces.Ribbon(line, s.Section.HalfWidth);
            }
        }

        /// <summary>
        /// Edit after edit (a road removed, put back, widened, renamed), the reserves are those of a full build, section
        /// for section and square for square; only the squares handed out as changed differ; and only a few pieces near
        /// the edit are worked out again.
        /// </summary>
        [TestCaseSource(nameof(Names))]
        public void AnEditGivesWhatAFullBuildDoes(string name)
        {
            Load(name, out List<CentralReserve.Carriageway> roads, out Dictionary<long, List<NVector3>> surfaces);
            CentralReserve.Book book = BookOf(roads, surfaces);
            Assert.That(book.Work(), Is.True);
            var drawn = new Dictionary<(int, int), List<string>>(); // as a view would have it, drawn anew where told
            void Draw()
            {
                var changed = new List<(int, int)>();
                book.TakeChangedTiles(changed);
                foreach ((int, int) t in changed) drawn[t] = Tile(book, t);
            }

            Draw();
            var random = new Random(1238);
            int worst = 0, edits = 0, chains = 0;
            for (int round = 0; round < 12; round++)
            {
                int at = random.Next(roads.Count);
                CentralReserve.Carriageway road = roads[at];
                List<NVector3> surface = surfaces.TryGetValue(road.Id, out List<NVector3> known) ? known : null;
                for (int kind = 0; kind < 4; kind++)
                {
                    book.ResetCounts();
                    switch (kind)
                    {
                        case 0: // demolished
                            roads.Remove(road);
                            book.RemoveRoad(road.Id);
                            surfaces.Remove(road.Id);
                            book.RemoveSurface(road.Id);
                            break;
                        case 1: // built again
                            roads.Add(road);
                            book.SetRoad(road);
                            if (surface == null) break;
                            surfaces[road.Id] = surface;
                            book.SetSurface(DrawnSurfaces.PieceOf(road.Id, surface));
                            break;
                        case 2: // drawn a metre wider each side
                            if (surface == null) break;
                            surfaces[road.Id] = DrawnSurfaces.Ribbon(road.Line, road.HalfWidth + 1f);
                            book.SetSurface(DrawnSurfaces.PieceOf(road.Id, surfaces[road.Id]));
                            break;
                        case 3: // renamed
                            roads.Remove(road);
                            road = new CentralReserve.Carriageway
                            {
                                Id = road.Id, Name = "other", FromNode = road.FromNode, ToNode = road.ToNode, Link = road.Link,
                                HalfWidth = road.HalfWidth, Line = road.Line, Deck = road.Deck, Hidden = road.Hidden,
                            };
                            roads.Add(road);
                            book.SetRoad(road);
                            break;
                    }

                    // A few pieces at a time, as the game does it over frames.
                    int calls = 0;
                    while (!book.Work(() => false)) Assert.That(++calls, Is.LessThan(10000));
                    CentralReserve.Book full = BookOf(roads, surfaces);
                    full.Work();
                    Assert.That(book.Sections().Select(Text), Is.EqualTo(full.Sections().Select(Text)), $"round {round}, edit {kind} of {road.Id}");
                    Draw();
                    var all = new List<(int, int)>();
                    full.TakeChangedTiles(all);
                    foreach ((int, int) t in all.Union(drawn.Keys))
                    {
                        List<string> was = drawn.TryGetValue(t, out List<string> d) ? d : new List<string>();
                        Assert.That(was, Is.EqualTo(Tile(full, t)), $"square {t} after edit {kind} of {road.Id}");
                    }

                    int beside = roads.Count(r => r.Id == road.Id || Near(r, road));
                    Assert.That(book.PiecesWorked, Is.LessThanOrEqualTo(beside), "only pieces near the edit");
                    worst = Math.Max(worst, book.PiecesWorked);
                    chains = Math.Max(chains, book.ChainsWorked);
                    edits++;
                }
            }

            TestContext.WriteLine($"{name}: {edits} edits, at most {worst} of {book.PieceCount} pieces and {chains} of {book.ChainCount} chains worked out again");
        }

        /// <summary>Roads that change while the work is still under way (building, an import) end in the same as a full build, and in the same squares.</summary>
        [TestCaseSource(nameof(Names))]
        public void AnEditAmidTheWorkGivesWhatAFullBuildDoes(string name)
        {
            Load(name, out List<CentralReserve.Carriageway> roads, out Dictionary<long, List<NVector3>> surfaces);
            CentralReserve.Book book = BookOf(roads, surfaces);
            var drawn = new Dictionary<(int, int), List<string>>();
            var random = new Random(1253);
            for (int round = 0; round < 8; round++)
            {
                for (int edit = 0; edit < 12; edit++)
                {
                    int steps = random.Next(round % 2 == 0 ? 6 : 60);
                    for (int i = 0; i < steps; i++) book.Work(() => false);
                    CentralReserve.Carriageway road = roads[random.Next(roads.Count)];
                    surfaces.TryGetValue(road.Id, out List<NVector3> surface);
                    book.RemoveRoad(road.Id);
                    book.RemoveSurface(road.Id);
                    if (edit % 4 == 3 && roads.Count > 4)
                    {
                        roads.Remove(road);
                        surfaces.Remove(road.Id);
                        continue;
                    }

                    if (random.Next(2) == 0) book.Work(() => false);
                    book.SetRoad(road);
                    if (surface == null) continue;
                    if (edit % 4 == 2) surfaces[road.Id] = surface = DrawnSurfaces.Ribbon(road.Line, road.HalfWidth + 1f);
                    book.SetSurface(DrawnSurfaces.PieceOf(road.Id, surface));
                }

                while (!book.Work(() => false)) { }
                var changed = new List<(int, int)>();
                book.TakeChangedTiles(changed);
                foreach ((int, int) t in changed) drawn[t] = Tile(book, t);
                CentralReserve.Book full = BookOf(roads, surfaces);
                full.Work();
                Assert.That(book.Sections().Select(Text), Is.EqualTo(full.Sections().Select(Text)), $"round {round}");
                var all = new List<(int, int)>();
                full.TakeChangedTiles(all);
                foreach ((int, int) t in all.Union(drawn.Keys))
                {
                    Assert.That(drawn.TryGetValue(t, out List<string> d) ? d : new List<string>(), Is.EqualTo(Tile(full, t)), $"square {t}, round {round}");
                }
            }
        }

        /// <summary>Whether two roads' boxes lie within a reserve's reach of each other.</summary>
        static bool Near(CentralReserve.Carriageway a, CentralReserve.Carriageway b)
        {
            const float Reach = 40f;
            return a.Line.Min(p => p.X) - Reach <= b.Line.Max(p => p.X) + 8f && a.Line.Max(p => p.X) + Reach >= b.Line.Min(p => p.X) - 8f &&
                   a.Line.Min(p => p.Z) - Reach <= b.Line.Max(p => p.Z) + 8f && a.Line.Max(p => p.Z) + Reach >= b.Line.Min(p => p.Z) - 8f;
        }

        /// <summary>A step square across: both cross-sections on one line, so nothing is drawn between them.</summary>
        static bool Thin(CentralReserve.Sample a, CentralReserve.Sample b)
        {
            NVector3 across = NVector3.Normalize(a.Right - a.Left);
            float Off(NVector3 p) => Math.Abs((p.X - a.Left.X) * across.Z - (p.Z - a.Left.Z) * across.X);
            return Off(b.Left) < 0.01f && Off(b.Right) < 0.01f;
        }

        static float Length(NVector3[] line)
        {
            float length = 0f;
            for (int k = 1; k < line.Length; k++) length += NVector3.Distance(line[k - 1], line[k]);
            return length;
        }
    }
}
