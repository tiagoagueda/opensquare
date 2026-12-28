using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>The ridge cells of the junction test grid (#1763): their kinds, and hills that the mouth rule itself goes straight into.</summary>
    public class JunctionGridRidgesTests
    {
        const float Bank = 1.5f;

        /// <summary>About how deep each kind of line runs where its bore has its cover, metres: a path, a street, a railway, a fast one, a maglev, and deeper than any.</summary>
        static readonly float[] Bores = { 3.5f, 6.9f, 8.6f, 12.6f, 20.4f, 32f };

        static RidgeNeeds Level(float from) => new RidgeNeeds { From = from, HalfWidth = 12f, Open = 60f, Past = 10f };

        static RidgeNeeds Beam(float from) => new RidgeNeeds { From = from, Over = 12f, HalfWidth = 7f, Open = 66f, Length = 404f, Past = 45f };

        static RidgeNeeds Climb(float from) => new RidgeNeeds { From = from, HalfWidth = 4.5f, Open = 49f, Length = 100f, Past = 10f, Grade = 0.2f, Terrace = 20f, Crest = 83f };

        static readonly Func<float, RidgeNeeds>[] s_Lines = { Level, Beam, Climb };

        /// <summary>The line's tunnel as the rule places it, in metres along x from the centre.</summary>
        static MouthedRun Through(RidgeShape ridge, in RidgeNeeds needs, MouthApproach start, MouthApproach end, TunnelMouthRules rules)
        {
            var route = new List<Vector3>();
            int steps = (int)Math.Ceiling((ridge.End - ridge.Start) / 4f);
            for (int i = 0; i <= steps; i++)
            {
                float x = ridge.Start + (ridge.End - ridge.Start) * i / steps;
                route.Add(new Vector3(x, ridge.LineAt(x) + needs.Over, 0f));
            }

            float[] along = LineTunnelPlanner.Along(route);
            List<(float from, float to)> runs = LineTunnelPlanner.Runs(route, along, needs.From, ridge.GroundAt);
            Assert.That(runs.Count, Is.EqualTo(1), "one tunnel, from one side to the other");
            MouthedRun run = TunnelMouthPlacing.PlaceAll(route, along, runs, needs.From, start, end, null, ridge.GroundAt, null, rules)[0];
            run.From += ridge.Start;
            run.To += ridge.Start;
            return run;
        }

        [Test]
        public void TheRuleGoesStraightIntoBothFacesOfEveryRidge([ValueSource(nameof(Bores))] float from)
        {
            TunnelMouthRules rules = TunnelRules.Current.Mouths;
            foreach (Func<float, RidgeNeeds> line in s_Lines)
            {
                RidgeNeeds needs = line(from);
                RidgeShape ridge = RidgeShape.Of(rules, needs, Bank);
                foreach (MouthApproach asked in new[] { MouthApproach.Auto, MouthApproach.Straight })
                {
                    MouthedRun run = Through(ridge, needs, asked, asked, rules);
                    foreach (MouthPlace mouth in new[] { run.Start, run.End })
                    {
                        string what = $"{line.Method.Name}, {from} m deep, {asked}";
                        Assert.That(mouth.Problem, Is.Null, what);
                        Assert.That(mouth.Approach, Is.EqualTo(MouthApproach.Straight), what);
                        Assert.That(mouth.FaceSlope, Is.EqualTo(ridge.Slope).Within(0.1f * ridge.Slope), what);
                        Assert.That(mouth.AcrossSlope, Is.EqualTo(0f).Within(1e-3f), what);
                        Assert.That(mouth.BuiltOut, Is.LessThan(rules.BuiltOut(null)), what);
                    }
                }
            }
        }

        [Test]
        public void OneCellShowsAStraightEntranceAndOneInACutting([ValueSource(nameof(Bores))] float from)
        {
            TunnelMouthRules rules = TunnelRules.Current.Mouths;
            RidgeKind kind = RidgeKind.Parse("ridge:motorway");
            foreach (Func<float, RidgeNeeds> line in s_Lines)
            {
                RidgeNeeds needs = line(from);
                RidgeShape ridge = RidgeShape.Of(rules, needs, Bank);
                MouthedRun run = Through(ridge, needs, kind.Start, kind.End, rules);
                Assert.That(run.Start.Approach, Is.EqualTo(MouthApproach.Straight));
                Assert.That(run.End.Approach, Is.EqualTo(MouthApproach.Cutting));
                Assert.That(run.Start.Depth, Is.EqualTo(rules.StraightDepth).Within(0.1f));
                Assert.That(run.End.Depth, Is.EqualTo(from).Within(0.5f));
                Assert.That(run.From, Is.GreaterThanOrEqualTo(ridge.StartFoot - 0.1f));
                Assert.That(run.To, Is.LessThan(ridge.EndFoot));
            }
        }

        [Test]
        public void ARidgeFollowsTheRulesInForce()
        {
            var rules = new TunnelMouthRules();
            Assert.That(RidgeShape.SlopeFor(rules, 8f), Is.EqualTo(1f).Within(1e-4f), "twice 1 in 2");
            rules.Set("straight_from", 0.9);
            rules.Set("built_out", 12.0);
            foreach (Func<float, RidgeNeeds> line in s_Lines)
            {
                RidgeNeeds needs = line(12.6f);
                RidgeShape ridge = RidgeShape.Of(rules, needs, Bank);
                MouthedRun run = Through(ridge, needs, MouthApproach.Auto, MouthApproach.Auto, rules);
                Assert.That(run.Start.Approach, Is.EqualTo(MouthApproach.Straight), line.Method.Name);
                Assert.That(run.End.Approach, Is.EqualTo(MouthApproach.Straight), line.Method.Name);
            }
        }

        [Test]
        public void TheTopIsTooDeepToDigFromTheSurface([ValueSource(nameof(Bores))] float from)
        {
            foreach (Func<float, RidgeNeeds> line in s_Lines)
            {
                RidgeNeeds needs = line(from);
                RidgeShape ridge = RidgeShape.Of(new TunnelMouthRules(), needs, Bank);
                foreach (float x in new[] { -ridge.Crest * 0.5f, 0f, ridge.Crest * 0.5f })
                {
                    float deep = ridge.GroundAt(x, 0f) - ridge.LineAt(x) - needs.Over;
                    Assert.That(deep, Is.GreaterThanOrEqualTo(from + RidgeShape.LeastAbove - 0.1f));
                    Assert.That(deep, Is.GreaterThan(DigRates.Default.CutAndCoverMaxDepth));
                }
            }
        }

        [Test]
        public void ARidgeEndsInsideItsCell()
        {
            foreach (float from in Bores)
            foreach (Func<float, RidgeNeeds> line in s_Lines)
            {
                RidgeNeeds needs = line(from);
                RidgeShape ridge = RidgeShape.Of(new TunnelMouthRules(), needs, Bank);
                Assert.That(ridge.End - ridge.Start, Is.GreaterThanOrEqualTo(needs.Length - 0.01f));
                Assert.That(ridge.StartFoot - ridge.Start, Is.GreaterThanOrEqualTo(needs.Open - 0.01f));
                Assert.That(ridge.End - ridge.EndFoot, Is.GreaterThanOrEqualTo(needs.Open - 0.01f));
                Assert.That(ridge.GroundAt(ridge.Start, 0f), Is.EqualTo(0f).Within(1e-3f));
                Assert.That(ridge.GroundAt(ridge.End, 0f), Is.EqualTo(ridge.LineAt(ridge.End)).Within(1e-3f));
                for (float t = -1f; t <= 1f; t += 0.05f)
                {
                    foreach (int side in new[] { -1, 1 })
                    {
                        Assert.That(ridge.GroundAt(side * ridge.Along, t * ridge.Across), Is.EqualTo(0f).Within(1e-3f), "at its ends");
                        Assert.That(ridge.GroundAt(t * ridge.Along, side * ridge.Across), Is.EqualTo(0f).Within(1e-3f), "at its sides");
                    }
                }

                Assert.That(ridge.AlongSpacing, Is.GreaterThan(2f * ridge.Along));
                Assert.That(ridge.AcrossSpacing, Is.GreaterThan(2f * ridge.Across));
            }
        }

        [Test]
        public void OneOfEachFitsASmallPartOfTheMap()
        {
            var rules = new TunnelMouthRules();
            var ridges = Bores.SelectMany(from => s_Lines.Select(line => line(from)).Append(RidgeNeeds.Track(from, 45f))).Select(needs => RidgeShape.Of(rules, needs, Bank)).ToList();
            ridges.AddRange(MonorailCatalog.Types.Select(type => RidgeShape.Of(rules, RidgeNeeds.Of(type), Bank)));
            float pitch = ridges.Max(r => r.AlongSpacing), spacing = Math.Max(300f, ridges.Max(r => r.AcrossSpacing));
            TestContext.WriteLine($"{pitch:0} m along x, {spacing:0} m from row to row");
            const int Columns = 10;
            int rows = JunctionGridChecks.Rows(Enumerable.Repeat(1, 60), Columns, true);
            Assert.That(rows, Is.EqualTo(6));
            Assert.That((Columns + 1) * pitch, Is.LessThan(8192f));
            Assert.That((rows + 1) * spacing, Is.LessThan(4096f));
        }

        // ---- the lines that are not roads, planned as their commands plan them ----

        sealed class Soil : IGroundModel
        {
            public DigClass DigClassAt(float x, float z, float depth) => DigClass.Soil;
            public float WaterTableDepth(float x, float z) => 5f;
        }

        static readonly IGroundModel[] s_Grounds = { new StandInGround(), new Soil() };

        static readonly (MouthApproach start, MouthApproach end)[] s_Asked =
        {
            (MouthApproach.Straight, MouthApproach.Cutting), (MouthApproach.Straight, MouthApproach.Straight),
            (MouthApproach.Cutting, MouthApproach.Cutting), (MouthApproach.Auto, MouthApproach.Auto),
        };

        static void IsBuiltAsAsked(string what, Func<LineTunnelWish, IGroundModel, LineTunnelPlan> planned)
        {
            foreach (IGroundModel ground in s_Grounds)
            foreach ((MouthApproach start, MouthApproach end) in s_Asked)
            {
                string how = $"{what}, {start} and {end}, {ground.GetType().Name}";
                LineTunnelPlan plan = planned(new LineTunnelWish { ApproachStart = start, ApproachEnd = end }, ground);
                Assert.That(plan.Problem, Is.Null, how);
                Assert.That(plan.Entrances, Is.EqualTo(2), how);
                Assert.That(plan.Pieces[0].ApproachStart, Is.EqualTo(start == MouthApproach.Auto ? MouthApproach.Straight : start), how);
                Assert.That(plan.Pieces[plan.Pieces.Count - 1].ApproachEnd, Is.EqualTo(end == MouthApproach.Auto ? MouthApproach.Straight : end), how);
                Assert.That(plan.Pieces[0].Method, Is.Not.EqualTo(DigMethod.CutAndCover), how);
            }
        }

        [Test]
        public void EveryMonorailGoesStraightOnThroughItsRidge()
        {
            Assert.That(MonorailCatalog.Types.Count, Is.GreaterThan(1));
            foreach (MonorailType type in MonorailCatalog.Types)
            {
                RidgeShape ridge = RidgeShape.Of(TunnelRules.Current.Mouths, RidgeNeeds.Of(type), Bank);
                MonorailLayout layout = MonorailLayout.Plan(type, new[] { new MonorailWaypoint(ridge.Start, 0f, true), new MonorailWaypoint(ridge.End, 0f, true) }, ridge.GroundAt, new[] { 0f });
                Assert.That(layout.Problem, Is.Null, type.Id);
                foreach (MonorailSupport p in layout.Supports) Assert.That(p.Y, Is.EqualTo(type.BeamHeightM).Within(0.05f), type.Id + " is level");
                List<Vector3> route = MonorailTunnels.TunnelRoute(type, layout.Supports, 5f, ridge.GroundAt, out float before, out List<LineTunnelPlanner.Wide> halls);
                IsBuiltAsAsked(type.Id, (wish, ground) => LineTunnelPlanner.Plan(route, TunnelUse.Monorail, type.TopSpeedMs * 3.6f, MonorailTunnels.TunnelFrom(type), MonorailTunnels.Bore(type, wish.Layout),
                    halls, null, ground, ridge.GroundAt, null, wish: wish, open: MonorailTunnels.InTheOpen(type, layout.Supports, before, ridge.GroundAt)));
            }
        }

        [Test]
        public void EveryFunicularThatMayHaveATunnelClimbsThroughItsRidge()
        {
            List<FunicularType> types = Funiculars.Types.Where(t => !t.Street).ToList();
            Assert.That(types, Is.Not.Empty);
            foreach (FunicularType type in types)
            {
                RidgeShape ridge = RidgeShape.Of(TunnelRules.Current.Mouths, RidgeNeeds.Of(type), Bank);
                FunicularTrack track = FunicularTrack.Plan(type, new List<(float x, float z)> { (ridge.Start, 0f), (ridge.End, 0f) });
                Assert.That(track.Problem, Is.Null, type.Id);
                FunicularTunnels.SetGrades(track, new FunicularDig { Tunnel = true }, s => ridge.GroundAt(ridge.Start + s, 0f));
                float from = FunicularTunnels.TunnelFrom(type);
                int steps = (int)Math.Ceiling(track.HorizontalM / 5f);
                float[] ground = Enumerable.Range(0, steps + 1).Select(i => ridge.GroundAt(ridge.Start + track.HorizontalM * i / steps, 0f)).ToArray();
                Assert.That(Funiculars.Check(type, Funiculars.Profile(track, ground, from)), Is.Null, type.Id);
                IsBuiltAsAsked(type.Id, (wish, model) => LineTunnelPlanner.Plan(track.Route(5f), TunnelUse.Funicular, type.SpeedMs * 3.6f, from, FunicularTunnels.Bore(type),
                    FunicularTunnels.Wides(type, track, 0f, 0f, from), null, model, ridge.GroundAt, null, wish: wish, open: FunicularTunnels.InTheOpen(type, track, 0f, 0f, from)));
            }
        }

        [Test]
        public void EveryClassOfCanalGoesThroughItsRidge()
        {
            for (int boat = CanalTunnels.FirstClass; CanalTunnels.IsClass(boat); boat++)
            {
                int b = boat;
                RidgeShape ridge = RidgeShape.Of(TunnelRules.Current.Mouths, RidgeNeeds.OfCanal(b), Bank);
                float off = RidgeNeeds.CanalGap + RidgeNeeds.CanalIn;
                Assert.That(ridge.StartFoot - off, Is.GreaterThan(ridge.Start + 20f), "a canal to begin in");
                var line = new[] { new Vector2(ridge.StartFoot - off, 0f), new Vector2(ridge.EndFoot + off, 0f) };
                Assert.That(CanalTunnels.Refusal(line, b, -0.5f, -0.5f), Is.Null);
                List<Vector3> route = CanalTunnels.Route(line, -0.5f, 5f);
                IsBuiltAsAsked("canal " + b, (wish, ground) =>
                {
                    LineTunnelPlan plan = LineTunnelPlanner.Plan(route, TunnelUse.Canal, CanalTunnels.Speed * 3.6f, CanalTunnels.TunnelFrom(b, false, false), CanalTunnels.Bore(b, false, false),
                        null, null, ground, ridge.GroundAt, null, wish: wish);
                    Assert.That(CanalTunnels.Refusal(plan, line[1].X - line[0].X, false), Is.Null);
                    return plan;
                });
            }
        }

        [Test]
        public void AWideRoadIsBoredThroughItsRidgeInAnyGround([Values(2, 4, 6, 8)] int lanes)
        {
            var road = new RoadTunnelNeeds { Lanes = lanes, LaneWidth = 3.75f, Clearance = 4.7f, Divided = lanes > 2 };
            foreach (TunnelLayout layout in new[] { TunnelLayout.SingleBore, TunnelLayout.TwinBore })
            foreach (IGroundModel ground in s_Grounds)
            {
                TunnelDesigner.SectionFor bore = (shape, dug) => TunnelProfiles.Road(road, shape, layout, 0f, dug);
                float from = TunnelDesigner.TunnelFrom(2f, bore);
                RidgeNeeds needs = RidgeNeeds.Track(from, lanes * 3.75f + 10f);
                RidgeShape ridge = RidgeShape.Of(TunnelRules.Current.Mouths, needs, Bank);
                var route = new List<Vector3>();
                for (float x = ridge.Start; x <= ridge.End; x += 4f) route.Add(new Vector3(x, 0f, 0f));
                LineTunnelPlan plan = LineTunnelPlanner.Plan(route, TunnelUse.Road, 80f, from, bore, null, null, ground, ridge.GroundAt, null);
                string what = $"{layout}, {ground.GetType().Name}, from {from:0.0} m";
                Assert.That(plan.Problem, Is.Null, what);
                Assert.That(plan.Entrances, Is.EqualTo(2), what);
            }
        }

        [TestCase("ridge:core.motorway", RidgeLine.Track, "core.motorway", MouthApproach.Straight, MouthApproach.Cutting)]
        [TestCase("ridge:core.motorway/straight", RidgeLine.Track, "core.motorway", MouthApproach.Straight, MouthApproach.Straight)]
        [TestCase("ridge:avenue+TramTracks:Grass/cutting", RidgeLine.Track, "avenue+TramTracks:Grass", MouthApproach.Cutting, MouthApproach.Cutting)]
        [TestCase("ridge:monorail:monorail.straddle/auto", RidgeLine.Monorail, "monorail.straddle", MouthApproach.Auto, MouthApproach.Auto)]
        [TestCase("ridge:funicular:funicular.hill", RidgeLine.Funicular, "funicular.hill", MouthApproach.Straight, MouthApproach.Cutting)]
        [TestCase("ridge:canal:4/straight", RidgeLine.Canal, "4", MouthApproach.Straight, MouthApproach.Straight)]
        [TestCase("ridge:motorway/steep", RidgeLine.Track, "motorway/steep", MouthApproach.Straight, MouthApproach.Cutting)]
        public void Kinds_AreRead(string kind, RidgeLine line, string inner, MouthApproach start, MouthApproach end)
        {
            RidgeKind ridge = RidgeKind.Parse(kind);
            Assert.That(ridge.Line, Is.EqualTo(line));
            Assert.That(ridge.Inner, Is.EqualTo(inner));
            Assert.That(ridge.Start, Is.EqualTo(start));
            Assert.That(ridge.End, Is.EqualTo(end));
        }

        [Test]
        public void Kinds_AreWrittenOutAndNamed()
        {
            static string Full(string id) => id.Contains(".") ? id : "core." + id;
            Assert.That(RidgeKind.Is("tunnel:motorway"), Is.False);
            Assert.That(RidgeKind.Parse("motorway"), Is.Null);
            Assert.That(RidgeKind.Full("ridge:motorway/cutting", Full), Is.EqualTo("ridge:core.motorway/cutting"));
            Assert.That(RidgeKind.Full("ridge:monorail:suspended", Full), Is.EqualTo("ridge:monorail:monorail.suspended"));
            Assert.That(RidgeKind.Full("ridge:canal:3/auto", Full), Is.EqualTo("ridge:canal:3/auto"));
            Assert.That(RidgeKind.Short("ridge:core.motorway/cutting"), Is.EqualTo("ridge_motorway_cutting"));
            Assert.That(RidgeKind.Short("ridge:canal:3"), Is.EqualTo("ridge_canal_3"));
            Assert.That(RidgeKind.All(new[] { "core.avenue" }, new[] { "monorail.straddle" }, new[] { "funicular.hill" }, new[] { "1", "2" }), Is.EqualTo(new[]
            {
                "ridge:core.avenue", "ridge:monorail:monorail.straddle", "ridge:funicular:funicular.hill", "ridge:canal:1", "ridge:canal:2",
            }));
        }
    }
}
