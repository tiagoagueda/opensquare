using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The ribbons of a city's imported motorways kept through edits (#1250, <see cref="MotorwayRibbonLayout"/>): after an
    /// edit only the roads near it are laid again, and everything lies as if all had been laid afresh.
    /// </summary>
    public class MotorwayRibbonLayoutTests
    {
        /// <summary>A road network as the layout is given it, edited by hand.</summary>
        internal sealed class Roads
        {
            public sealed class Road
            {
                public long Start, End;
                public uint Revision = 1;
                public Bezier3 Curve;
                public CrossSection Section;
                public float StartTrim, EndTrim;
                public bool OffGround;
            }

            public readonly SortedDictionary<long, Road> All = new SortedDictionary<long, Road>();
            public readonly Dictionary<long, float3> Nodes = new Dictionary<long, float3>();
            public readonly List<long> OtherEnds = new List<long>();

            public void Feed(MotorwayRibbonLayout layout, bool backwards = false)
            {
                layout.Begin();
                var order = new List<long>(All.Keys);
                if (backwards) order.Reverse();
                foreach (long id in order)
                {
                    Road r = All[id];
                    if (!layout.Add(id, r.Revision, out MotorwayRibbonLayout.Road road)) continue;
                    road.Start = r.Start;
                    road.End = r.End;
                    road.StartAt = Nodes[r.Start];
                    road.EndAt = Nodes[r.End];
                    road.Piece = new MotorwayRibbons.Piece { Curve = r.Curve, Length = r.Curve.Length(), Section = r.Section, StartTrim = r.StartTrim, EndTrim = r.EndTrim, OffGround = r.OffGround };
                }

                if (layout.Read()) layout.Lay(OtherEnds);
            }

            public void Change(long id)
            {
                All[id].Revision++;
            }

            /// <summary>What lies elsewhere than in a layout made afresh, by more than a millimetre.</summary>
            public List<string> Differences(MotorwayRibbonLayout layout, out float furthest)
            {
                var fresh = new MotorwayRibbonLayout { Side = layout.Side };
                Feed(fresh, backwards: true);
                var wrong = new List<string>();
                float most = 0f;
                void Near(string what, float2 a, float2 b)
                {
                    float d = math.distance(a, b);
                    most = math.max(most, d);
                    if (d > 1e-3f) wrong.Add($"{what}: {d:0.0000} m apart");
                }

                foreach (long id in All.Keys)
                {
                    Assert.That(layout.TryRoad(id, out MotorwayRibbons ra, out int pa) && fresh.TryRoad(id, out _, out _), $"road {id} is laid");
                    fresh.TryRoad(id, out MotorwayRibbons rb, out int pb);
                    MotorwayRibbons.Ribbon a = ra.Ribbons[pa], b = rb.Ribbons[pb];
                    if (ra.Within(pa) != rb.Within(pb)) wrong.Add($"road {id}: within a crossroads in one");
                    if ((a == null) != (b == null))
                    {
                        wrong.Add($"road {id}: moved in one");
                        continue;
                    }

                    if (a == null) continue;
                    if (a.StartOpen != b.StartOpen || a.EndOpen != b.EndOpen || math.abs(a.Lift - b.Lift) > 1e-5f || a.Cuts.Count != b.Cuts.Count || a.RaisedCuts.Count != b.RaisedCuts.Count ||
                        math.abs(a.StartTaperLength - b.StartTaperLength) + math.abs(a.EndTaperLength - b.EndTaperLength) > 1e-3f || (a.Band == null) != (b.Band == null))
                    {
                        wrong.Add($"road {id}: laid otherwise");
                        continue;
                    }

                    for (int k = 0; k < a.To.Length; k++)
                    {
                        Near($"road {id} point {k}", a.To[k], b.To[k]);
                        Near($"road {id} line across {k}", a.ToRight[k], b.ToRight[k]);
                        if (a.Band != null) Near($"road {id} band {k}", a.Band[k], b.Band[k]);
                    }

                    for (int c = 0; c < a.Cuts.Count; c++)
                    {
                        if (a.Cuts[c].Points.Length != b.Cuts[c].Points.Length) wrong.Add($"road {id}: cut {c} is longer in one");
                        else for (int k = 0; k < a.Cuts[c].Points.Length; k++) Near($"road {id} cut {c}", a.Cuts[c].Points[k], b.Cuts[c].Points[k]);
                    }
                }

                var used = new HashSet<long>();
                foreach (Road r in All.Values)
                {
                    used.Add(r.Start);
                    used.Add(r.End);
                }

                foreach (long id in used)
                {
                    Assert.That(layout.TryNode(id, out MotorwayRibbons ra, out int na) && fresh.TryNode(id, out _, out _), $"node {id} is laid");
                    fresh.TryNode(id, out MotorwayRibbons rb, out int nb);
                    MotorwayRibbons.ForkPlan a = ra.Forks[na], b = rb.Forks[nb];
                    if (ra.Open[na] != rb.Open[nb] || (a == null) != (b == null) || ra.Crossroads[na] < 0 != rb.Crossroads[nb] < 0) wrong.Add($"node {id}: drawn otherwise");
                    else if (a != null && a.Stations.Count != b.Stations.Count) wrong.Add($"fork {id}: {a.Stations.Count} cross-sections, {b.Stations.Count} afresh");
                    else
                    {
                        for (int k = 0; a != null && k < a.Stations.Count; k++)
                        {
                            Near($"fork {id} edge {k}", a.Stations[k].Edge.xz, b.Stations[k].Edge.xz);
                            Near($"fork {id} width {k}", new float2(a.Stations[k].Near, a.Stations[k].Far), new float2(b.Stations[k].Near, b.Stations[k].Far));
                        }
                    }
                }

                furthest = most;
                return wrong;
            }
        }

        static CrossSection Section(int lanes, bool link = false)
        {
            var strips = new List<LaneSpec>();
            if (!link) strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 1f));
            for (int i = 0; i < lanes; i++) strips.Add(new LaneSpec(LaneType.Driving, LaneDirection.Forward, 3.5f));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, link ? 1.5f : 2.5f));
            return new CrossSection(OsmStreetSections.Id, "test", RoadClass.Motorway, (link ? 60f : 120f) / 3.6f, strips) { Link = link };
        }

        /// <summary>A winding motorway of pieces 100 m long, <paramref name="kilometres"/> long, with a slip road off it or onto it every 500 m and a lane more or less now and then.</summary>
        static Roads Motorway(int kilometres)
        {
            var roads = new Roads();
            int n = kilometres * 10;
            float3 At(int i) => new float3(120f * math.sin(i * 0.11f), 0f, 100f * i);
            float3 Along(int i) => math.normalize(new float3(13.2f * math.cos(i * 0.11f), 0f, 100f));
            for (int i = 0; i <= n; i++) roads.Nodes[i] = At(i);
            for (int i = 0; i < n; i++)
            {
                roads.All[i] = new Roads.Road
                {
                    Start = i, End = i + 1, Curve = new Bezier3(At(i), At(i) + Along(i) * 33f, At(i + 1) - Along(i + 1) * 33f, At(i + 1)), Section = Section(i % 10 < 5 ? 4 : 3), StartTrim = 2f, EndTrim = 2f,
                };
            }

            for (int i = 5; i < n - 3; i += 5)
            {
                // Off it where it loses a lane, onto it where it gains one; to the kerb side.
                bool off = i % 10 == 5;
                float3 near = At(i), far = At(off ? i + 2 : i - 2) + new float3(45f, 0f, 0f);
                long end = 10000 + i;
                roads.Nodes[end] = far;
                float3 a = off ? near : far, b = off ? far : near;
                roads.All[20000 + i] = new Roads.Road
                {
                    Start = off ? i : end, End = off ? end : i, Section = Section(1, link: true), StartTrim = 2f, EndTrim = 2f,
                    Curve = new Bezier3(a, a + Along(off ? i : i - 2) * 60f, b - Along(off ? i + 2 : i) * 60f, b),
                };
            }

            return roads;
        }

        [Test]
        public void AnEditLaysOnlyWhatIsNearAndAllLiesAsIfLaidAfresh()
        {
            Roads roads = Motorway(20);
            var layout = new MotorwayRibbonLayout();
            roads.Feed(layout);
            Assert.That(layout.LaidLast, Is.EqualTo(roads.All.Count));
            var edits = new (string what, System.Action<Roads> edit)[]
            {
                ("a lane less", r => { r.All[71].Section = Section(2); r.Change(71); }),
                ("a slip road gone", r => r.All.Remove(20000 + 105)),
                ("a piece gone", r => r.All.Remove(140)),
                ("a piece split", r =>
                {
                    Roads.Road old = r.All[33];
                    old.Curve.Split(0.4f, out Bezier3 first, out Bezier3 second);
                    r.Nodes[90000] = first.D;
                    r.All.Remove(33);
                    r.All[91000] = new Roads.Road { Start = old.Start, End = 90000, Curve = first, Section = old.Section, StartTrim = 2f, EndTrim = 2f };
                    r.All[91001] = new Roads.Road { Start = 90000, End = old.End, Curve = second, Section = Section(3), StartTrim = 2f, EndTrim = 2f };
                }),
                ("a street joined to a node", r => r.OtherEnds.Add(57)),
                ("a piece bent", r =>
                {
                    Roads.Road road = r.All[160];
                    road.Curve = new Bezier3(road.Curve.A, road.Curve.B + new float3(6f, 0f, 0f), road.Curve.C + new float3(6f, 0f, 0f), road.Curve.D);
                    r.Change(160);
                }),
                ("a trim and nothing else", r => { r.All[180].EndTrim = 9f; r.Change(180); }),
                ("the far end", r => r.All.Remove(199)),
            };
            foreach ((string what, System.Action<Roads> edit) in edits)
            {
                edit(roads);
                // A street joined on its own changes the trims there too, as the road editor does.
                if (what == "a street joined to a node") roads.Change(57);
                roads.Feed(layout);
                List<string> wrong = roads.Differences(layout, out float furthest);
                Assert.That(wrong, Is.Empty, what);
                Assert.That(layout.LaidLast, Is.GreaterThan(0).And.LessThan(roads.All.Count / 5), $"{what}: {layout.LaidLast} of {roads.All.Count} laid, {furthest} m apart");
            }
        }

        [Test]
        public void NothingIsLaidWhenNothingChanged()
        {
            Roads roads = Motorway(3);
            var layout = new MotorwayRibbonLayout();
            roads.Feed(layout);
            int version = layout.Version;
            roads.Feed(layout, backwards: true);
            Assert.That(layout.Version, Is.EqualTo(version));
        }

        [Test]
        public void RoadsThatWaitedAreLaidTogether()
        {
            Roads roads = Motorway(2);
            var layout = new MotorwayRibbonLayout();
            roads.Feed(layout);
            roads.All.Remove(3);
            layout.Begin();
            foreach (KeyValuePair<long, Roads.Road> r in roads.All) layout.Add(r.Key, r.Value.Revision, out _);
            Assert.That(layout.Read(), Is.True);
            Assert.That(layout.Waiting, Is.True, "an import is still building");
            roads.Feed(layout);
            Assert.That(layout.Waiting, Is.False);
            Assert.That(roads.Differences(layout, out _), Is.Empty);
        }
    }
}
