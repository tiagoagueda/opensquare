using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Transit;
using Unity.Mathematics;
using StairRules = OpenSquare.Core.Roads.StairRules;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Every design of bridge under everything that crosses on one (#1765): what the menu offers is accepted, and what it
    /// does not offer is refused with a sentence. Then each kind of line with its own way of planning: funiculars on
    /// their slope, monorails on longer beams or a bridge under them, and paths drawn freehand. True scale, metres.
    /// </summary>
    public class OtherLineBridgeMatrixTests
    {
        static BridgeRules Rules => BridgeRules.Default();

        static MonorailType Straddle => MonorailCatalog.Type(MonorailCatalog.Straddle);

        static readonly (string Name, BridgeLoads Loads, float Width)[] s_Carried =
        {
            ("path", BridgeLoads.Foot, 3f), ("road", BridgeLoads.Road | BridgeLoads.Foot, 12f), ("tram", BridgeLoads.Tram, 8f), ("railway", BridgeLoads.Rail, 10f),
            ("high speed", BridgeLoads.HighSpeed, 12f), ("maglev", BridgeLoads.Maglev, 12f), ("vacuum tube", BridgeLoads.Tube, 12f), ("monorail", BridgeLoads.Monorail, 6f), ("funicular", BridgeLoads.Funicular, 5.5f),
        };

        /// <summary>A line 60 m over a valley with a stretch in its middle where no pier may stand.</summary>
        static List<BridgeStation> Over(float gap, float approach, out BridgeObstacle obstacle)
        {
            float length = gap + 2f * approach;
            var list = new List<BridgeStation>();
            int n = (int)Math.Ceiling(length / 4f);
            for (int k = 0; k <= n; k++)
            {
                float x = length * k / n;
                list.Add(new BridgeStation(x, 60f, x < 20f || x > length - 20f ? 59.5f : 0f, float.NaN, x, 0f));
            }

            obstacle = new BridgeObstacle(ObstacleKind.Building, approach + Rules.PierMargin, approach + gap - Rules.PierMargin, 5f, true);
            return list;
        }

        [Test]
        public void WhatIsOfferedIsAcceptedAndWhatIsNotSaysWhy()
        {
            BridgeRules rules = Rules;
            var wrong = new List<string>();
            foreach ((string name, BridgeLoads loads, float width) in s_Carried)
            {
                int offered = 0;
                foreach (BridgeFormSpec form in rules.Forms.Where(f => f.Drawn))
                {
                    foreach (float gap in new[] { 25f, 60f, 150f, 400f, 1_000f, 2_500f })
                    {
                        List<BridgeStation> line = Over(gap, math.max(200f, gap), out BridgeObstacle below);
                        // A span that opens goes over a channel.
                        if (form.Family.IsMovable()) below = new BridgeObstacle(ObstacleKind.Channel, below.From, below.To, below.Top, true);
                        BridgeDesign design = BridgeDesigner.Design(line, new[] { below }, width, new BridgeWish(form.Family.Style(), form.Form, BridgePierForm.Auto, loads, 2020), rules);
                        // The menu asks with the gap the design measured, as the tools do.
                        BridgeIssue? refusal = BridgeChoice.Refusal(form, design.LongestGap, loads, 2020, design.GapStraight, width);
                        string what = $"{name}, {form.Key}, {gap} m";
                        if (refusal is BridgeIssue why)
                        {
                            if (string.IsNullOrEmpty(BuildProblemText.BridgeSentence(why, true, null))) wrong.Add(what + ": refused without a word");
                            if (design.Valid) wrong.Add(what + $": not offered ({why.Kind}) and yet accepted");
                        }
                        else
                        {
                            offered++;
                            // A design may still ask for more height or fewer metres in all, which the menu cannot know.
                            foreach (BridgeIssue issue in design.Issues)
                            {
                                if (issue.Kind is BridgeIssueKind.LowClearance or BridgeIssueKind.NoRoomUnder or BridgeIssueKind.TooLongInAll) continue;
                                // Nor how thick its piers are: a gap nearly as long as the design's longest span may be too wide once they stand clear of it.
                                if (issue.Kind == BridgeIssueKind.StyleCannotSpan && issue.Short <= 16f && gap > 0.8f * form.MaxSpan) continue;
                                wrong.Add(what + $": offered and refused ({issue.Kind})");
                            }

                            if (design.Structures.Count == 0) wrong.Add(what + ": no bridge");
                        }
                    }
                }

                if (offered == 0) wrong.Add(name + ": no design at all");
            }

            Assert.That(wrong, Is.Empty, string.Join("\n", wrong.Take(60)));
        }

        [Test]
        public void TheGamesOwnPickCarriesEveryKindOfLine()
        {
            foreach ((string name, BridgeLoads loads, float width) in s_Carried)
            {
                foreach (float gap in new[] { 25f, 60f, 150f, 400f })
                {
                    List<BridgeStation> line = Over(gap, 200f, out BridgeObstacle below);
                    BridgeDesign design = BridgeDesigner.Design(line, new[] { below }, width, new BridgeWish(BridgeStyle.Auto, loads: loads, year: 2020), Rules);
                    Assert.That(design.Issues.Select(i => i.Kind), Is.Empty, $"{name}, {gap} m");
                    foreach (BridgeSpan span in design.Structures.SelectMany(s => s.Spans)) Assert.That(Rules.FormOf(span.Type, span.Form).MayCarry(loads), Is.True, $"{name}, {gap} m");
                }
            }
        }

        [Test]
        public void BridgesThatOpenCarryNoGuidewayBeamOrCable()
        {
            foreach (BridgeFormSpec form in Rules.Forms.Where(f => f.Family.IsMovable()))
            {
                foreach (BridgeLoads loads in new[] { BridgeLoads.Maglev, BridgeLoads.Tube, BridgeLoads.Monorail, BridgeLoads.Funicular }) Assert.That(form.MayCarry(loads), Is.False, form.Key + " " + loads);
            }
        }

        // ------------------------------------------------------------------ funiculars

        [Test]
        public void AFunicularsViaductIsPricedAlongItsSlope()
        {
            LineBridgePlan On(float grade)
            {
                var line = new List<BridgeStation>();
                for (int k = 0; k <= 75; k++)
                {
                    float x = k * 4f;
                    line.Add(new BridgeStation(x, 100f + x * grade, x < 40f || x > 260f ? 99.5f + x * grade : 80f + x * grade, float.NaN, x, 0f));
                }

                return LineBridgePlanner.OnGrade(line, Array.Empty<BridgeObstacle>(), 5.5f, 5.5f, 0f, 0f, new BridgeWish(BridgeStyle.Auto, loads: BridgeLoads.Funicular, year: 2020), Rules);
            }

            LineBridgePlan level = On(0f), steep = On(0.6f);
            Assert.That((level.Problem, steep.Problem), Is.EqualTo(((string)null, (string)null)));
            Assert.That(level.Pieces.Count, Is.EqualTo(1));
            Assert.That(steep.Length, Is.EqualTo(level.Length).Within(0.5f));
            Assert.That(steep.CostCents / (double)level.CostCents, Is.EqualTo(Math.Sqrt(1.0 + 0.36)).Within(0.02));
        }

        // ------------------------------------------------------------------ monorails

        /// <summary>A monorail 900 m long over water <paramref name="width"/> metres wide in its middle.</summary>
        static MonorailLayout Monorail(MonorailType type, float width, BridgeAsk ask, BridgeObstacle[] under = null, BridgeRules rules = null)
        {
            var points = new List<MonorailWaypoint> { new MonorailWaypoint(0f, 0f, true), new MonorailWaypoint(0f, 900f, true) };
            float a = 450f - width * 0.5f, b = 450f + width * 0.5f;
            var water = new[] { new BridgeObstacle(ObstacleKind.Channel, a, b, 8f, true) };
            MonorailLayout Lay(IReadOnlyList<LineGap> gaps) => MonorailLayout.Plan(type, points, (x, z) => 0f, null, null, gaps);
            IReadOnlyList<BridgeStation> Survey(MonorailLayout layout)
            {
                var line = new List<BridgeStation>();
                int k = 0;
                for (float s = 0f; s <= 900f; s += 3f)
                {
                    while (k < layout.Supports.Count - 2 && layout.Supports[k + 1].Z < s) k++;
                    MonorailSupport p = layout.Supports[k], q = layout.Supports[k + 1];
                    line.Add(new BridgeStation(s, p.Y + (q.Y - p.Y) * math.saturate((s - p.Z) / math.max(0.01f, q.Z - p.Z)), 0f, float.NaN, 0f, s));
                }

                return line;
            }

            return MonorailBridges.Span(type, Lay(null), Lay, Survey, water, under, ask, 2020, rules ?? Rules);
        }

        static float Clear(MonorailLayout layout, float width) =>
            layout.Supports.Where(s => s.Pier && s.Z > 450f - width * 0.5f && s.Z < 450f + width * 0.5f).Select(s => s.Z).DefaultIfEmpty(float.NaN).First();

        [Test]
        public void AMonorailSpansWhatItsBeamIsTooShortFor()
        {
            BridgeRules rules = Rules;
            float beam = Straddle.MaxSpanM;
            float narrow = beam - 2f * rules.PierMargin - 2f, middle = rules.TrackBeamSpan - 2f * rules.PierMargin - 2f;

            MonorailLayout own = Monorail(Straddle, narrow, default);
            Assert.That(own.Problem, Is.Null);
            Assert.That(own.Bridges, Is.Null, "its own beam reaches");
            Assert.That(Clear(own, narrow), Is.NaN, "no pier in the channel");

            MonorailLayout steel = Monorail(Straddle, middle, default);
            Assert.That(steel.Problem, Is.Null);
            Assert.That(steel.Bridges.Pieces.Select(p => p.TrackBeam), Is.EqualTo(new[] { true }));
            Assert.That(steel.Bridges.Main.Length, Is.LessThanOrEqualTo(rules.TrackBeamSpan + 1e-3f));
            Assert.That(steel.Bridges.CostCents, Is.GreaterThan(0));
            Assert.That(Clear(steel, middle), Is.NaN);

            foreach (float width in new[] { 100f, 220f })
            {
                MonorailLayout deck = Monorail(Straddle, width, default);
                Assert.That(deck.Problem, Is.Null, width + " m");
                Assert.That(deck.Bridges.Pieces.Select(p => p.TrackBeam), Is.EqualTo(new[] { false }), width + " m");
                Assert.That(deck.Bridges.Main.Length, Is.GreaterThanOrEqualTo(width));
                Assert.That(Clear(deck, width), Is.NaN);
                Assert.That(deck.BuildCents(Straddle, 0), Is.GreaterThan(deck.Bridges.CostCents));
            }
        }

        [Test]
        public void AMonorailTakesEveryDesignItIsOfferedAndSaysWhyNotForTheRest()
        {
            var wrong = new List<string>();
            foreach (BridgeFormSpec form in Rules.Forms.Where(f => f.Drawn))
            {
                MonorailLayout layout = Monorail(Straddle, 60f, new BridgeAsk(form.Family.Style(), form.Form));
                bool offered = BridgeChoice.Refusal(form, 60f + 2f * Rules.PierMargin, BridgeLoads.Monorail, 2020, true, MonorailBridges.DeckWidth(Straddle)) == null;
                if (offered && layout.Problem != null) wrong.Add(form.Key + ": " + layout.Problem);
                if (offered && layout.Problem == null && layout.Bridges == null) wrong.Add(form.Key + ": no bridge");
                if (!offered && string.IsNullOrEmpty(layout.Problem)) wrong.Add(form.Key + ": accepted");
            }

            Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
        }

        [Test]
        public void AMonorailRisesOverWhatItsBridgeMustClear()
        {
            MonorailLayout low = Monorail(Straddle, 100f, default);
            MonorailLayout high = Monorail(Straddle, 100f, default, new[] { new BridgeObstacle(ObstacleKind.Road, 440f, 460f, 14f, false) });
            Assert.That(high.Problem, Is.Null);
            Assert.That(high.Supports.Max(s => s.Y), Is.GreaterThan(low.Supports.Max(s => s.Y) + 1f));
            Assert.That(high.Supports.Max(s => s.Y), Is.GreaterThan(14f + MonorailBridges.BeamDepth));
        }

        [Test]
        public void AMonorailThatHangsUnderItsBeamHasNoBridge()
        {
            MonorailType hanging = MonorailCatalog.Type(MonorailCatalog.Suspended);
            Assert.That(Monorail(hanging, 60f, default).Bridges, Is.Null);
            Assert.That(Monorail(hanging, 60f, new BridgeAsk(BridgeStyle.Arch)).Problem, Is.EqualTo(MonorailBridges.HangsUnder));
        }

        /// <summary>A straddled monorail from a station at 0 to one at 900 m and one at 2,900 m: a river 100 m wide over its way at <paramref name="river"/> metres, with tunnels as <paramref name="depths"/> ask.</summary>
        static MonorailLayout Diving(float river, float[] depths, float ramp, float road, out MonorailLayout first)
        {
            var points = new List<MonorailWaypoint> { new MonorailWaypoint(0f, 0f, true), new MonorailWaypoint(0f, 900f, true), new MonorailWaypoint(0f, 2_900f, true) };
            bool Wet(float s) => math.abs(s - river) < 50f;
            float Ground(float s) => Wet(s) ? -4f : 0f;
            MonorailLayout Lay(IReadOnlyList<LineGap> gaps) => MonorailLayout.Plan(Straddle, points, (x, z) => Ground(z), depths, null, gaps, ramp);
            IReadOnlyList<BridgeStation> Survey(MonorailLayout layout)
            {
                var line = new List<BridgeStation>();
                foreach (System.Numerics.Vector3 p in MonorailTunnels.Route(layout.Supports, 5f)) line.Add(new BridgeStation(p.Z, p.Y, Ground(p.Z), Wet(p.Z) ? 0f : float.NaN, p.X, p.Z));
                return line;
            }

            first = Lay(null);
            Assert.That(first.Problem, Is.Null);
            var track = new[] { new BridgeObstacle(ObstacleKind.Rail, road - 5f, road + 5f, 6f, true) };
            var street = new[] { new BridgeObstacle(ObstacleKind.Road, road + 40f, road + 60f, 5f, false) };
            return MonorailBridges.Span(Straddle, first, Lay, Survey, track, street, default, 2020, Rules);
        }

        [Test]
        public void AMonorailInATunnelHasNoBridgeOverWhatItPassesUnder()
        {
            MonorailLayout layout = Diving(1_900f, new[] { float.NaN, 18f }, 1f, 1_600f, out MonorailLayout first);
            Assert.That(layout, Is.SameAs(first), "neither lifted out of its tunnel nor bridged");
            Assert.That(layout.Bridges, Is.Null);
            Assert.That(layout.Supports.Min(s => s.Y), Is.EqualTo(-22f).Within(1f), "18 m under the river's bed");

            // The same railway where the line stands on its piers asks for a gap in them.
            Assert.That(Diving(1_900f, new[] { float.NaN, 18f }, 1f, 450f, out first), Is.Not.SameAs(first));
        }

        /// <summary>The steepest span of a line beyond its station at 900 m.</summary>
        static float SteepestWayDown(MonorailLayout layout)
        {
            float steepest = 0f;
            for (int i = 1; i < layout.Supports.Count; i++)
            {
                MonorailSupport a = layout.Supports[i - 1], b = layout.Supports[i];
                if (a.Z >= 900f && b.Z - a.Z > 0.1f) steepest = math.max(steepest, math.abs(b.Y - a.Y) / (b.Z - a.Z));
            }

            return steepest;
        }

        [TestCase(1f)]
        [TestCase(0.5f)]
        public void AMonorailMayHaveABridgeAndATunnelAndKeepsItsSlope(float ramp)
        {
            MonorailLayout layout = Diving(450f, new[] { float.NaN, 18f }, ramp, 1_900f, out MonorailLayout first);
            Assert.That(layout.Problem, Is.Null);
            Assert.That(layout.Bridges.Pieces.Count, Is.EqualTo(1));
            Assert.That(layout.Bridges.Pieces[0].From, Is.LessThan(430f));
            Assert.That(layout.Bridges.Pieces[0].To, Is.GreaterThan(470f).And.LessThan(900f));
            Assert.That(layout.Supports.Min(s => s.Y), Is.EqualTo(-18f).Within(1f));

            // The span over the edge of a way down comes out a little steeper than the slope picked, never than the type climbs.
            Assert.That(SteepestWayDown(first), Is.InRange(Straddle.MaxGradient * ramp * 0.8f, math.min(Straddle.MaxGradient, Straddle.MaxGradient * ramp * 1.1f) + 1e-4f));
            Assert.That(SteepestWayDown(layout), Is.EqualTo(SteepestWayDown(first)).Within(1e-3f), "the bridge leaves the slope as it was picked");
        }

        [Test]
        public void AFunicularsCutIsCountedWithoutWhatIsOffTheGround()
        {
            FunicularType hill = Funiculars.Type("funicular.hill");
            FunicularTrack track = FunicularTrack.Plan(hill, new List<(float x, float z)> { (0f, 0f), (300f, 0f) });
            var ground = new float[31];
            for (int i = 0; i < ground.Length; i++) ground[i] = i * 3f + (i < 10 ? 6f : 0f);   // 6 m deep over its first third
            FunicularTunnels.SetGrades(track, new FunicularDig { Tunnel = true }, s => s * 0.3f);
            FunicularProfile p = Funiculars.Profile(track, ground, FunicularTunnels.TunnelFrom(hill));
            float Rails(float s) => s * 0.3f;
            Funiculars.OnlyEarthworks(ref p, ground, Rails, s => false);
            Assert.That(p.MeanCutM, Is.EqualTo(60f / 31f).Within(0.05f));
            Assert.That(p.MeanEarthworksM, Is.GreaterThanOrEqualTo(p.MeanCutM - 1e-3f), "what is raised is never less than nothing");
            Funiculars.OnlyEarthworks(ref p, ground, Rails, s => s < 100f);
            Assert.That(p.MeanCutM, Is.Zero.Within(0.01f));
            Assert.That(p.MeanEarthworksM, Is.Zero.Within(0.01f));
        }

        [Test]
        public void TheSteelTrackBeamIsAsDeepAsOsakas()
        {
            Assert.That(Rules.TrackBeamDepthAt(48f), Is.EqualTo(3.3f).Within(1e-3f));
            Assert.That(Rules.TrackBeamDepthAt(25f), Is.EqualTo(2.25f).Within(1e-3f));
        }

        // ------------------------------------------------------------------ paths drawn freehand

        const float PathGrade = 1f / 12f, Least = 9f;

        static List<Bezier3> Stroke(params float[] joints)
        {
            var pieces = new List<Bezier3>();
            for (int i = 1; i < joints.Length; i++) pieces.Add(Bezier3.Line(new float3(joints[i - 1], 0f, 0f), new float3(joints[i], 0f, 0f)));
            return pieces;
        }

        static FreePathPlan Path(float length, float grade, BridgeAsk ask, params BridgeObstacle[] crossed)
        {
            var line = new List<BridgeStation>();
            for (float x = 0f; x <= length + 0.01f; x += 2f)
            {
                bool wet = crossed.Any(o => o.Kind == ObstacleKind.Water && x > o.From && x < o.To);
                line.Add(new BridgeStation(x, 0f, wet ? -3f : 0f, wet ? 0f : float.NaN, x, 0f));
            }

            return FreePathOver.Plan(Stroke(0f, length * 0.3f, length * 0.7f, length), line, crossed, 3f, ask.Wish(BridgeLoads.Foot, 2020), grade, Least, Rules);
        }

        [Test]
        public void APathClimbsOverARoadAndComesDownAgain()
        {
            FreePathPlan plan = Path(400f, PathGrade, default, new BridgeObstacle(ObstacleKind.Road, 190f, 210f, 5f, true));
            Assert.That(plan.Ok, Is.True);
            float height = 0f, end = 0f;
            foreach (FreePathPiece piece in plan.Pieces)
            {
                Assert.That(math.abs(piece.Curve.A.x - end), Is.LessThan(0.05f), "end to end");
                end = piece.Curve.D.x;
                Assert.That(piece.Curve.Length(), Is.GreaterThanOrEqualTo(RoadSpec.MinSegmentLength));
                if (!piece.Raised)
                {
                    Assert.That(height, Is.Zero.Within(0.05f), "back on the ground");
                    continue;
                }

                Assert.That(piece.StartHeight, Is.EqualTo(height).Within(0.05f), "no step");
                Assert.That(math.abs(piece.EndHeight - piece.StartHeight) / piece.Curve.Length(), Is.LessThanOrEqualTo(PathGrade + 1e-3f));
                height = piece.EndHeight;
            }

            Assert.That(end, Is.EqualTo(400f).Within(0.05f));
            FreePathPiece over = plan.Pieces.Single(p => p.Raised && p.Curve.A.x <= 190f && p.Curve.D.x >= 210f);
            Assert.That(over.StartHeight, Is.EqualTo(over.EndHeight).And.GreaterThan(5f));
            Assert.That(plan.RaisedLength, Is.LessThan(220f), "it leaves the ground late");
            Assert.That(plan.Pieces.Count(p => p.Crossing), Is.EqualTo(1), "a bridge between two ramps");
            Assert.That(over.Crossing, Is.True);
        }

        [Test]
        public void APathWithNoRoomToClimbSaysHowMuchIsMissing()
        {
            var road = new BridgeObstacle(ObstacleKind.Road, 50f, 70f, 5f, true);
            FreePathPlan ramps = Path(120f, PathGrade, default, road);
            Assert.That(ramps.Ok, Is.False);
            Assert.That(ramps.Short, Is.InRange(5f, 60f));
            Assert.That(Path(120f, StairRules.MaxGrade, default, road).Ok, Is.True, "stairs climb it");
        }

        [Test]
        public void CrossingsCloseTogetherArePassedOverTogether()
        {
            FreePathPlan plan = Path(500f, PathGrade, default, new BridgeObstacle(ObstacleKind.Rail, 200f, 210f, 6f, true), new BridgeObstacle(ObstacleKind.Road, 240f, 250f, 5f, true));
            Assert.That(plan.Ok, Is.True);
            Assert.That(plan.Pieces.Count(p => p.Raised && p.StartHeight > 1f && math.abs(p.StartHeight - p.EndHeight) < 0.01f), Is.EqualTo(1));

            FreePathPlan apart = Path(900f, PathGrade, default, new BridgeObstacle(ObstacleKind.Rail, 200f, 210f, 6f, true), new BridgeObstacle(ObstacleKind.Road, 690f, 700f, 5f, true));
            Assert.That(apart.Pieces.Count(p => p.Raised && p.StartHeight > 1f && math.abs(p.StartHeight - p.EndHeight) < 0.01f), Is.EqualTo(2));
        }

        [Test]
        public void APathWithNothingInItsWayIsLeftAsDrawn()
        {
            FreePathPlan plan = Path(300f, PathGrade, default);
            Assert.That(plan.Pieces.Count, Is.EqualTo(3));
            Assert.That(plan.Pieces.Any(p => p.Raised), Is.False);
        }

        [Test]
        public void ADesignTakenForAPathIsWhatItsCrossingClears()
        {
            foreach (BridgeFormSpec form in Rules.Forms.Where(f => f.Drawn && f.MayCarry(BridgeLoads.Foot) && f.MaxSpan >= 40f))
            {
                FreePathPlan plan = Path(900f, PathGrade, new BridgeAsk(form.Family.Style(), form.Form), new BridgeObstacle(ObstacleKind.Water, 440f, 460f, 1f, true));
                Assert.That(plan.Ok, Is.True, form.Key);
                Assert.That(plan.RaisedLength, Is.GreaterThan(20f), form.Key);
            }
        }

        /// <summary>A path of 600 m straight over a river 20 m wide between banks <paramref name="rim"/> metres over its water, each <paramref name="slope"/> metres long.</summary>
        static FreePathPlan Valley(float rim, float slope, float grade)
        {
            const float From = 290f, To = 310f;
            var line = new List<BridgeStation>();
            for (float x = 0f; x <= 600.01f; x += 2f)
            {
                bool wet = x > From && x < To;
                float away = math.max(From - x, x - To), ground = wet ? -3f : rim * math.saturate(away / slope);
                line.Add(new BridgeStation(x, ground, ground, wet ? 0f : float.NaN, x, 0f));
            }

            var water = new List<BridgeObstacle>();
            BridgeDesigner.AddWater(line, Rules, water);
            Assert.That(water, Is.Not.Empty);
            return FreePathOver.Plan(Stroke(0f, 200f, 400f, 600f), line, water, 3f, default(BridgeAsk).Wish(BridgeLoads.Foot, 2020), grade, Least, Rules);
        }

        [TestCase(10f, 12f)]
        [TestCase(30f, 20f)]
        public void APathCrossesAValleyFromRimToRim(float rim, float slope)
        {
            FreePathPlan plan = Valley(rim, slope, PathGrade);
            Assert.That(plan.Ok, Is.True, "nothing has to be climbed");
            float Ground(float x) => rim * math.saturate(math.max(290f - x, x - 310f) / slope);
            foreach (FreePathPiece piece in plan.Pieces.Where(p => p.Raised))
            {
                for (int k = 0; k <= 10; k++)
                {
                    float x = math.lerp(piece.Curve.A.x, piece.Curve.D.x, k / 10f), height = math.lerp(piece.StartHeight, piece.EndHeight, k / 10f);
                    if (x > 290f && x < 310f) continue;
                    Assert.That(height, Is.GreaterThan(Ground(x) - 1f), $"not through the bank at {x} m");
                }
            }

            FreePathPiece over = plan.Pieces.Single(p => p.Raised && p.Curve.A.x <= 290f && p.Curve.D.x >= 310f);
            Assert.That(over.StartHeight, Is.GreaterThan(rim - 3f).And.LessThan(rim + 2f));
        }

        [Test]
        public void AGentleValleyIsStillCrossedLowAtTheWater()
        {
            FreePathPlan plan = Valley(10f, 250f, PathGrade);
            Assert.That(plan.Ok, Is.True);
            Assert.That(plan.Pieces.Where(p => p.Raised).Max(p => math.max(p.StartHeight, p.EndHeight)), Is.LessThan(6f));
        }

        [Test]
        public void APathOnABridgeThatOpensStaysLowOverTheShipsChannel()
        {
            // A river 90 m wide and 12 m deep: its ships need far more than a footbridge's height.
            var line = new List<BridgeStation>();
            for (float x = 0f; x <= 1200.01f; x += 2f)
            {
                bool wet = x > 555f && x < 645f;
                line.Add(new BridgeStation(x, 2f, wet ? -12f : 2f, wet ? 0f : float.NaN, x, 0f));
            }

            var water = new List<BridgeObstacle>();
            BridgeDesigner.AddWater(line, Rules, water);
            BridgeObstacle channel = water.Single(o => o.Kind == ObstacleKind.Channel);
            float Height(BridgeAsk ask)
            {
                FreePathPlan plan = FreePathOver.Plan(Stroke(0f, 400f, 800f, 1200f), line, water, 3f, ask.Wish(BridgeLoads.Foot, 2020), PathGrade, Least, Rules);
                Assert.That(plan.Ok, Is.True, ask.Form.ToString());
                return plan.Pieces.Where(p => p.Raised).Max(p => math.max(p.StartHeight, p.EndHeight));
            }

            float still = Height(default);
            Assert.That(still, Is.GreaterThan(channel.Top));
            Assert.That(Height(new BridgeAsk(BridgeStyle.Bascule, BridgeForm.Folding)), Is.LessThan(still - 2f));
        }
    }
}
