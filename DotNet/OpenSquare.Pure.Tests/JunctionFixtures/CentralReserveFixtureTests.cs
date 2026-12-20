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
