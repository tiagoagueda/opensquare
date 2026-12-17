using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Networks.Parallel;

namespace OpenSquare.Tests
{
    /// <summary>Strands laid in parallel along one drawn path: exact offsets on straights and bends, props along curves, overlaps, templates.</summary>
    public class ParallelLayoutTests
    {
        /// <summary>A catalog with fixed widths: roads 12 m (cycle track 3 m), rail 7.5 m with 1.75 m cess, trees 1 m, cables underground.</summary>
        sealed class FakeCatalog : IStrandCatalog
        {
            public bool TryFootprint(ParallelStrand s, out StrandFootprint f, out string problem)
            {
                problem = null;
                switch (s.Kind)
                {
                    case StrandKind.Road:
                        f = new StrandFootprint(s.Preset == "core.cycle-track" ? 3.0 : s.Preset == "core.one-way-street" ? 10.7 : 12.0, s.Preset);
                        return true;
                    case StrandKind.Rail:
                        f = new StrandFootprint(7.5, s.Preset, sharedEdge: 1.75);
                        return true;
                    case StrandKind.Utility:
                        f = new StrandFootprint(s.Preset.Contains("overhead") ? 0.6 : 0.3, s.Preset, underground: !s.Preset.Contains("overhead"));
                        return true;
                    default:
                        if (s.Preset == "missing")
                        {
                            f = default;
                            problem = "no such prop";
                            return false;
                        }

                        f = new StrandFootprint(1.0, s.Preset);
                        return true;
                }
            }
        }

        static readonly FakeCatalog Catalog = new FakeCatalog();

        static PlanarPoint P(double x, double z) => new PlanarPoint(x, z);

        static List<PlanarCubic> Straight(double length) => new List<PlanarCubic> { PlanarCubic.Line(P(0, 0), P(0, length)) };

        /// <summary>A quarter circle of the given radius turning right, from the origin heading north.</summary>
        static List<PlanarCubic> QuarterRight(double radius) =>
            new List<PlanarCubic> { PlanarCubic.Arc(P(0, 0), P(0, 1), radius, Math.PI / 2) };

        [Test]
        public void ArcHelperIsACircle()
        {
            PlanarCubic arc = QuarterRight(100)[0];
            Assert.That(arc.D.X, Is.EqualTo(100).Within(1e-9));
            Assert.That(arc.D.Z, Is.EqualTo(100).Within(1e-9));
            for (int i = 0; i <= 20; i++)
            {
                double r = PlanarPoint.Distance(arc.Position(i / 20.0), P(100, 0));
                Assert.That(r, Is.EqualTo(100).Within(0.03), "a cubic arc is within 0.03 % of the circle");
            }

            Assert.That(arc.Curvature(0.5), Is.EqualTo(0.01).Within(1e-4), "bending right is positive curvature");
            Assert.That(arc.Length(), Is.EqualTo(Math.PI * 50).Within(0.05));
        }

        [Test]
        public void StraightOffsetsAreExact()
        {
            List<PlanarCubic> right = ParallelOffset.Offset(Straight(200), 4.5);
            Assert.That(right.Count, Is.EqualTo(1), "a straight parallel is one piece");
            Assert.That(right[0].A.X, Is.EqualTo(4.5).Within(1e-12), "right of north is east");
            Assert.That(right[0].D.X, Is.EqualTo(4.5).Within(1e-12));
            Assert.That(right[0].D.Z, Is.EqualTo(200).Within(1e-12));

            List<PlanarCubic> left = ParallelOffset.Offset(Straight(200), -2.25);
            Assert.That(left[0].A.X, Is.EqualTo(-2.25).Within(1e-12));
        }

        [TestCase(4.5)]
        [TestCase(-4.5)]
        [TestCase(30.0)]
        [TestCase(-60.0)]
        public void CurvedOffsetsKeepTheirDistanceAllTheWayRound(double offset)
        {
            List<PlanarCubic> guide = QuarterRight(80);
            List<PlanarCubic> parallel = ParallelOffset.Offset(guide, offset);
            Assert.That(parallel, Is.Not.Null);
            for (int p = 0; p < parallel.Count; p++)
            {
                for (int i = 0; i <= 40; i++)
                {
                    PlanarPoint q = parallel[p].Position(i / 40.0);
                    double d = guide[0].DistanceTo(q);
                    Assert.That(d, Is.EqualTo(Math.Abs(offset)).Within(ParallelOffset.DefaultTolerance + 1e-3),
                        $"piece {p} sample {i} is {d:0.###} m from the path");
                }
            }

            // The parallel of a quarter circle is a quarter circle of radius r − offset.
            Assert.That(PlanarPath.Length(parallel), Is.EqualTo(Math.PI / 2 * (80 - offset)).Within(0.05));
        }

        [Test]
        public void ParallelPiecesJoinWithoutGaps()
        {
            var guide = new List<PlanarCubic>
            {
                PlanarCubic.Line(P(0, 0), P(0, 50)),
                PlanarCubic.Arc(P(0, 50), P(0, 1), 40, Math.PI / 2),
                PlanarCubic.Line(P(40, 90), P(140, 90)),
            };
            List<PlanarCubic> parallel = ParallelOffset.Offset(guide, -7.0);
            for (int i = 1; i < parallel.Count; i++)
            {
                Assert.That(PlanarPoint.Distance(parallel[i - 1].D, parallel[i].A), Is.LessThan(1e-9));
            }

            Assert.That(PlanarPath.Length(parallel), Is.EqualTo(50 + Math.PI / 2 * 47 + 100).Within(0.1), "outside of the bend is longer");
        }

        [Test]
        public void OffsetBeyondTheRadiusFolds()
        {
            Assert.That(ParallelOffset.Offset(QuarterRight(20), 25.0), Is.Null, "inside the bend, past its centre");
            Assert.That(ParallelOffset.Offset(QuarterRight(20), -25.0), Is.Not.Null, "outside the bend is fine");

            var template = new ParallelTemplate("t", "t", new[] { ParallelStrand.Road("core.local-street", 16.0) });
            List<StrandPlan> plan = ParallelLayout.Plan(QuarterRight(20), template, Catalog);
            Assert.That(plan[0].Problem, Does.Contain("too tight"), "the inner edge at 22 m passes the 20 m radius");
        }

        [Test]
        public void PropsAreSpacedAlongTheCurveNotInAStraightLine()
        {
            List<PlanarCubic> guide = QuarterRight(100);
            var template = new ParallelTemplate("t", "t", new[] { ParallelStrand.Props("tree", -10.0, 8.0, 4.0) });
            StrandPlan row = ParallelLayout.Plan(guide, template, Catalog)[0];
            Assert.That(row.Ok, Is.True, row.Problem);

            // Outside of the bend: radius 110 m, a quarter is 172.8 m; trees at 4, 12, … 164 m (and 172 m).
            double length = Math.PI / 2 * 110;
            Assert.That(row.Props.Count, Is.EqualTo((int)Math.Floor((length - 4.0) / 8.0) + 1));
            for (int i = 0; i < row.Props.Count; i++)
            {
                double r = PlanarPoint.Distance(row.Props[i].point, P(100, 0));
                Assert.That(r, Is.EqualTo(110).Within(0.05));
                double angle = (4.0 + 8.0 * i) / 110.0;   // along the arc
                double heading = angle * 180.0 / Math.PI;  // turning right from north
                Assert.That(row.Props[i].heading, Is.EqualTo(heading).Within(0.1));
            }
        }

        [Test]
        public void TwoSingleTracksMayShareTheirCess()
        {
            var template = new ParallelTemplate("t", "t", new[]
            {
                ParallelStrand.Rail("heavy single overhead", -2.0),
                ParallelStrand.Rail("heavy single none", 2.0),
            });
            List<StrandPlan> plan = ParallelLayout.Plan(Straight(100), template, Catalog);
            Assert.That(ParallelLayout.AllOk(plan), Is.True, string.Join("; ", plan.Select(p => p.Problem)));
            Assert.That(plan[0].GapRight, Is.EqualTo(-3.5).Within(1e-9), "the two cesses merge");
            Assert.That(plan[0].SnapRadius, Is.EqualTo(1.8).Within(1e-9), "the tracks cannot join each other at their ends");

            template.Strands[1].Offset = 1.5;
            plan = ParallelLayout.Plan(Straight(100), template, Catalog);
            Assert.That(plan[1].Problem, Does.Contain("overlaps strand 1"));
        }

        [Test]
        public void RoadsMayNotOverlapButCablesPassUnder()
        {
            var template = new ParallelTemplate("t", "t", new[]
            {
                ParallelStrand.Road("core.local-street", 0.0),
                ParallelStrand.Utility("power.mv_cable", 3.0),
                ParallelStrand.Road("core.cycle-track", 7.0),
            });
            List<StrandPlan> plan = ParallelLayout.Plan(Straight(100), template, Catalog);
            Assert.That(plan[1].Ok, Is.True, "a cable under the street is fine");
            Assert.That(plan[2].Problem, Does.Contain("overlaps strand 1").And.Contain("0.5"));

            template.Strands[2].Offset = 8.0;
            plan = ParallelLayout.Plan(Straight(100), template, Catalog);
            Assert.That(ParallelLayout.AllOk(plan), Is.True);
            Assert.That(plan[0].GapRight, Is.EqualTo(0.5).Within(1e-9), "the gap read-out skips what is underground");
            Assert.That(plan[0].SnapRadius, Is.EqualTo(3.6).Within(1e-9));
        }

        [Test]
        public void ReversedStrandsRunTheOtherWay()
        {
            var template = new ParallelTemplate("t", "t", new[] { ParallelStrand.Road("core.one-way-street", -6.85, reversed: true) });
            StrandPlan p = ParallelLayout.Plan(Straight(100), template, Catalog)[0];
            Assert.That(p.Path[0].A.Z, Is.EqualTo(100).Within(1e-9));
            Assert.That(p.Path[0].A.X, Is.EqualTo(-6.85).Within(1e-9));
        }

        [Test]
        public void LeftTrafficMirrorsTheLayout()
        {
            ParallelTemplate t = ParallelTemplates.Get(ParallelTemplates.DualCarriageway);
            List<StrandPlan> plan = ParallelLayout.Plan(Straight(100), t, Catalog, leftTraffic: true);
            Assert.That(plan[0].Strand.Offset, Is.EqualTo(6.85).Within(1e-9), "the reversed carriageway moves to the right");
            Assert.That(ParallelLayout.AllOk(plan), Is.True);
            t.MirrorForLeftTraffic = false;
            plan = ParallelLayout.Plan(Straight(100), t, Catalog, leftTraffic: true);
            Assert.That(plan[0].Strand.Offset, Is.EqualTo(-6.85).Within(1e-9));
        }

        [Test]
        public void LinesFollowBendsInShortSpans()
        {
            var template = new ParallelTemplate("t", "t", new[] { ParallelStrand.Utility("power.mv_overhead", 9.0, 60.0) });
            List<PlanarCubic> guide = QuarterRight(150);
            StrandPlan p = ParallelLayout.Plan(guide, template, Catalog)[0];
            Assert.That(p.Joints.Count, Is.GreaterThan(3));
            for (int i = 1; i < p.Joints.Count; i++)
            {
                Assert.That(PlanarPoint.Distance(p.Joints[i - 1], p.Joints[i]), Is.LessThanOrEqualTo(60.0 + 1e-6));
                Assert.That(PlanarPath.DistanceTo(guide, p.Joints[i]), Is.EqualTo(9.0).Within(ParallelOffset.DefaultTolerance), "poles stand on the parallel");
            }
        }

        [Test]
        public void UnknownPresetsAreReported()
        {
            var template = new ParallelTemplate("t", "t", new[] { ParallelStrand.Props("missing", 2.0, 8.0) });
            Assert.That(ParallelLayout.Plan(Straight(50), template, Catalog)[0].Problem, Is.EqualTo("no such prop"));
        }

        [Test]
        public void BuiltInTemplatesFitTogether()
        {
            foreach (string id in ParallelTemplates.Ids)
            {
                ParallelTemplate t = ParallelTemplates.Get(id);
                List<StrandPlan> plan = ParallelLayout.Plan(Straight(100), t, Catalog);
                Assert.That(ParallelLayout.AllOk(plan), Is.True, id + ": " + string.Join("; ", plan.Where(p => !p.Ok).Select(p => p.Problem)));
            }
        }

        [Test]
        public void TemplatesRoundTripThroughJson()
        {
            ParallelTemplate t = ParallelTemplates.Get(ParallelTemplates.StreetCycleTrackTrees);
            t.Id = ParallelTemplate.UserIdFor("My \"street\", with trees!");
            t.Name = "My \"street\", with trees!";
            t.Strands[1].Turn = 12.5;
            t.Strands[2].Reversed = true;
            t.MirrorForLeftTraffic = false;
            string json = t.ToJson();
            ParallelTemplate back = ParallelTemplate.FromJson(json);
            Assert.That(back.Id, Is.EqualTo("user.my-street-with-trees"));
            Assert.That(back.Name, Is.EqualTo(t.Name));
            Assert.That(back.MirrorForLeftTraffic, Is.False);
            Assert.That(back.Strands.Count, Is.EqualTo(3));
            for (int i = 0; i < 3; i++)
            {
                Assert.That(back.Strands[i].ToString(), Is.EqualTo(t.Strands[i].ToString()));
                Assert.That(back.Strands[i].Spacing, Is.EqualTo(t.Strands[i].Spacing));
                Assert.That(back.Strands[i].Phase, Is.EqualTo(t.Strands[i].Phase));
                Assert.That(back.Strands[i].Turn, Is.EqualTo(t.Strands[i].Turn));
            }

            Assert.Throws<FormatException>(() => ParallelTemplate.FromJson("{\"id\":\"x\",\"strands\":[{\"kind\":\"boat\",\"preset\":\"y\"}]}"));
            Assert.Throws<FormatException>(() => ParallelTemplate.FromJson("not json"));
        }

        [Test]
        public void PlayersSaveAndRemoveTemplatesButNotBuiltInOnes()
        {
            try
            {
                var t = new ParallelTemplate("user.mine", "Mine", new[] { ParallelStrand.Road("core.cycle-track", 0.0) });
                Assert.That(ParallelTemplates.Register(t), Is.Null);
                Assert.That(ParallelTemplates.Ids, Does.Contain("user.mine"));
                Assert.That(ParallelTemplates.Remove(ParallelTemplates.TwoTracks), Is.False);
                Assert.That(ParallelTemplates.Remove("user.mine"), Is.True);
                Assert.That(ParallelTemplates.Register(new ParallelTemplate("user.empty", "Empty", new ParallelStrand[0])), Is.Not.Null);
            }
            finally
            {
                ParallelTemplates.ResetToBuiltIn();
            }
        }

        [Test]
        public void PackedOffsetsCentreTheLayout()
        {
            double[] offsets = ParallelLayout.Packed(new[] { 3.0, 1.0, 12.0 }, new[] { 1.0, 0.5 });
            // 3 + 1 + 1 + 0.5 + 12 = 17.5 m across, centred.
            Assert.That(offsets[0], Is.EqualTo(-7.25).Within(1e-9));
            Assert.That(offsets[1], Is.EqualTo(-4.25).Within(1e-9));
            Assert.That(offsets[2], Is.EqualTo(2.75).Within(1e-9));
        }

        [Test]
        public void PlansAreTheSameEveryTime()
        {
            ParallelTemplate t = ParallelTemplates.Get(ParallelTemplates.StreetCycleTrackTrees);
            var guide = new List<PlanarCubic> { PlanarCubic.FromQuadratic(P(3.1, -7.7), P(120.4, 33.3), P(80.2, 190.9)) };
            List<StrandPlan> a = ParallelLayout.Plan(guide, t, Catalog);
            List<StrandPlan> b = ParallelLayout.Plan(guide, t, Catalog);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.That(a[i].Path.Select(c => c.ToString()), Is.EqualTo(b[i].Path.Select(c => c.ToString())));
                Assert.That(a[i].Props.Count, Is.EqualTo(b[i].Props.Count));
            }
        }

        // ---- issue #1061: a peer's path and template are bounded before any offset is fitted ----

        [Test]
        public void ATemplateOfThousandsOfStrandsIsRefusedBeforeAnyOffsetIsFitted()
        {
            var strands = Enumerable.Range(0, 5000).Select(i => ParallelStrand.Props("tree", 1.0 + i * 0.01, 8.0));
            var template = new ParallelTemplate("t", "t", strands);
            List<StrandPlan> plan = ParallelLayout.Plan(Straight(100), template, Catalog);
            Assert.That(plan.Count, Is.EqualTo(ParallelLayout.MaxStrands), "no more plans than a template may have strands");
            Assert.That(plan.All(p => !p.Ok && p.Path.Count == 0 && p.Props.Count == 0), Is.True, "nothing is laid");
            Assert.That(plan[0].Problem, Does.Contain("at most 16 strands"));
            Assert.That(ParallelLayout.StrandsProblem(template), Is.Not.Null);
        }

        [Test]
        public void APathOfThousandsOfPiecesOrTooLongIsRefused()
        {
            var template = new ParallelTemplate("t", "t", new[] { ParallelStrand.Props("tree", 3.0, 8.0) });
            var pieces = Enumerable.Range(0, 4000).Select(i => PlanarCubic.Line(P(0, i), P(0, i + 1))).ToList();
            List<StrandPlan> plan = ParallelLayout.Plan(pieces, template, Catalog);
            Assert.That(plan.Single().Ok, Is.False);
            Assert.That(plan.Single().Path, Is.Empty);
            Assert.That(ParallelLayout.GuideProblem(pieces), Does.Contain("pieces"));

            Assert.That(ParallelLayout.GuideProblem(Straight(1e7)), Does.Contain("km"));
            Assert.That(ParallelLayout.Plan(Straight(1e7), template, Catalog).Single().Ok, Is.False);
            Assert.That(ParallelLayout.GuideProblem(Straight(double.NaN)), Is.Not.Null, "a point that is not a number");
            Assert.That(ParallelLayout.GuideProblem(null), Is.Not.Null);
            Assert.That(ParallelLayout.GuideProblem(Straight(ParallelLayout.MaxGuideLength - 1.0)), Is.Null, "the longest path is fine");
        }

        [Test]
        public void AMissingStrandOrNoNumberIsRefused()
        {
            var template = new ParallelTemplate("t", "t", new[] { ParallelStrand.Props("tree", 3.0, 8.0) });
            template.Strands.Add(null);
            Assert.That(ParallelLayout.StrandsProblem(template), Is.EqualTo("a strand is missing"));
            Assert.That(ParallelLayout.Plan(Straight(100), template, Catalog).All(p => !p.Ok), Is.True);

            var nan = new ParallelTemplate("t", "t", new[] { ParallelStrand.Props("tree", double.NaN, 8.0) });
            Assert.That(ParallelLayout.Plan(Straight(100), nan, Catalog)[0].Ok, Is.False, "an offset that is not a number");
            var spacing = new ParallelTemplate("t", "t", new[] { ParallelStrand.Props("tree", 3.0, double.NaN) });
            Assert.That(ParallelLayout.Plan(Straight(100), spacing, Catalog)[0].Ok, Is.False, "a spacing that is not a number");
        }

        [Test]
        public void ALineNeedsSpansOfSomeLength()
        {
            var tiny = new ParallelTemplate("t", "t", new[] { ParallelStrand.Utility("power.mv_overhead", 9.0, 0.001) });
            StrandPlan p = ParallelLayout.Plan(Straight(1000), tiny, Catalog)[0];
            Assert.That(p.Ok, Is.False);
            Assert.That(p.Joints, Is.Empty);

            var usual = new ParallelTemplate("t", "t", new[] { ParallelStrand.Utility("power.mv_overhead", 9.0, ParallelLayout.MinSpan) });
            Assert.That(ParallelLayout.Plan(Straight(100), usual, Catalog)[0].Ok, Is.True);
            var standard = new ParallelTemplate("t", "t", new[] { ParallelStrand.Utility("power.mv_overhead", 9.0) });
            Assert.That(ParallelLayout.Plan(Straight(100), standard, Catalog)[0].Ok, Is.True, "0 asks for the default span");
        }

        [TearDown] public void ResetLanguage() => OpenSquare.Core.Localization.Translations.Use(OpenSquare.Core.Localization.Translations.English, null);

        /// <summary>The problems a template or a path can have, each reached through the layout.</summary>
        static IEnumerable<StrandProblem> RefusedWholes()
        {
            var tree = new ParallelTemplate("t", "t", new[] { ParallelStrand.Props("tree", 3.0, 8.0) });
            var many = new ParallelTemplate("t", "t", Enumerable.Range(0, 40).Select(i => ParallelStrand.Props("tree", 1.0 + i, 8.0)));
            var missing = new ParallelTemplate("t", "t", new[] { ParallelStrand.Props("tree", 3.0, 8.0) });
            missing.Strands.Add(null);
            var longPath = Enumerable.Range(0, 300).Select(i => PlanarCubic.Line(P(0, i), P(0, i + 1))).ToList();
            yield return ParallelLayout.GuideIssue(null);
            yield return ParallelLayout.GuideIssue(longPath);
            yield return ParallelLayout.GuideIssue(Straight(1e7));
            yield return ParallelLayout.StrandsIssue(null);
            yield return ParallelLayout.StrandsIssue(many);
            yield return ParallelLayout.StrandsIssue(missing);
            Assert.That(ParallelLayout.StrandsIssue(tree).IsNone, Is.True);
        }

        [Test]
        public void NoStrandProblemReachesThePlayerUntranslated()
        {
            // Every text of the layout, from every route to it, in the made-up language: a text that skipped translation stays plain English.
            OpenSquare.Core.Localization.Translations.Use(OpenSquare.Core.Localization.Translations.Pseudo, null);
            var texts = new List<string>();
            foreach (StrandProblem whole in RefusedWholes())
            {
                texts.Add(StrandProblemText.Sentence(whole));
            }

            var strands = new[]
            {
                ParallelStrand.Road("core.local-street", 0.0),
                ParallelStrand.Road("core.local-street", 5.0),         // overlaps the first
                ParallelStrand.Props("tree", 300.0, 8.0),              // too far
                ParallelStrand.Props("tree", 3.0, 0.1),                // too close together
                ParallelStrand.Utility("power.mv_overhead", 9.0, 0.001), // spans too short
            };
            foreach (StrandPlan plan in ParallelLayout.Plan(Straight(100), new ParallelTemplate("t", "t", strands), Catalog))
            {
                if (!plan.Ok) texts.Add(plan.Problem);
            }

            var tight = new ParallelTemplate("t", "t", new[] { ParallelStrand.Road("core.local-street", 16.0) });
            texts.Add(ParallelLayout.Plan(QuarterRight(20), tight, Catalog)[0].Problem);
            texts.Add(ParallelLayout.Plan(Straight(100), new ParallelTemplate("t", "t", new[] { ParallelStrand.Props("missing", 2.0, 8.0) }), Catalog)[0].Problem); // the catalogue's own words

            // Every kind has a sentence of its own, the catalogue's aside (its text arrives translated).
            foreach (StrandProblemKind kind in Enum.GetValues(typeof(StrandProblemKind)))
            {
                if (kind == StrandProblemKind.None || kind == StrandProblemKind.Catalogue) continue;
                texts.Add(StrandProblemText.Sentence(new StrandProblem(kind, "x", 3, 1.5, 22.0)));
            }

            Assert.That(texts.Count, Is.GreaterThan(15));
            foreach (string text in texts)
            {
                if (text == "no such prop") continue; // the fake catalogue's reason: it is the catalogue's to translate
                Assert.That(text, Does.StartWith("["), "untranslated: " + text);
            }
        }

        [Test]
        public void ProblemValuesStayApartFromTheWordsAndShowAsMeasures()
        {
            Assert.That(StrandProblemText.Sentence(StrandProblem.None), Is.Null);
            var template = new ParallelTemplate("t", "t", new[]
            {
                ParallelStrand.Road("core.local-street", 0.0),
                ParallelStrand.Road("core.local-street", 11.6),
            });
            StrandPlan second = ParallelLayout.Plan(Straight(100), template, Catalog)[1];
            Assert.That(second.Why.Kind, Is.EqualTo(StrandProblemKind.Overlap));
            Assert.That(second.Why.Count, Is.EqualTo(1));
            Assert.That(second.Why.Metres, Is.EqualTo(0.4).Within(1e-9));
            Assert.That(second.Problem, Is.EqualTo("overlaps strand 1 by 0.4 m"));

            OpenSquare.Core.Setup.DisplayUnits.System = OpenSquare.Core.Setup.UnitSystem.Imperial;
            try
            {
                Assert.That(second.Problem, Does.Contain("ft").And.Not.Contain(" m"), "measures follow the player's units");
            }
            finally
            {
                OpenSquare.Core.Setup.DisplayUnits.System = OpenSquare.Core.Setup.UnitSystem.Metric;
            }
        }
    }
}
