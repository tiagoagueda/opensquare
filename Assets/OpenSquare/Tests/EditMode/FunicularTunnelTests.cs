using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Funiculars in tunnels, and the planner lines share (#1679).</summary>
    public class FunicularTunnelTests
    {
        static FunicularType Hill => Funiculars.Type("funicular.hill");

        /// <summary>A hill along x: level to 100 m, up one in two to 400 m, down again to 700.</summary>
        static float Ground(float x) => x < 100f ? 0f : x < 400f ? (x - 100f) * 0.5f : Math.Max(20f, 150f - (x - 400f) * 0.6f);

        static LineTunnelPlan Plan(FunicularTrack track, float bottom = 0f, float top = 0f)
        {
            float from = FunicularTunnels.TunnelFrom(Hill);
            return LineTunnelPlanner.Plan(track.Route(5f), TunnelUse.Funicular, 25f, from, FunicularTunnels.Bore(Hill),
                FunicularTunnels.Wides(Hill, track, bottom, top, from), null, new StandInGround(), (x, z) => Ground(x), (x, z) => float.NaN);
        }

        static FunicularTrack Track(FunicularDig dig, params float[] xs)
        {
            var points = new List<(float x, float z)>();
            foreach (float x in xs) points.Add((x, 0f));
            FunicularTrack track = FunicularTrack.Plan(Hill, points);
            Assert.That(track.Problem, Is.Null);
            FunicularTunnels.SetGrades(track, dig, s => Ground(xs[0] + s));
            return track;
        }

        static float[] Survey(FunicularTrack track, float x0)
        {
            var g = new float[(int)Math.Ceiling(track.HorizontalM / 10f) + 1];
            for (int i = 0; i < g.Length; i++) g[i] = Ground(x0 + track.HorizontalM * i / (g.Length - 1));
            return g;
        }

        [Test]
        public void ALineRightThroughAHillOpensAtBothEnds()
        {
            // From the foot at 60 m through to the far slope, which it meets some 60 m up.
            FunicularTrack track = Track(new FunicularDig { Tunnel = true }, 60f, 550f);
            FunicularProfile p = Funiculars.Profile(track, Survey(track, 60f), FunicularTunnels.TunnelFrom(Hill));
            LineTunnelPlan plan = Plan(track);
            Assert.That(plan.Problem, Is.Null);
            Assert.That(plan.Entrances, Is.EqualTo(2));
            Assert.That(plan.Length, Is.InRange(300f, 480f));
            Assert.That(plan.Pieces.Count, Is.EqualTo(3), "bore, passing loop, bore");
            Assert.That(plan.Pieces[1].Wide, Is.True);
            Assert.That(plan.Pieces[1].Section.TotalWidth, Is.GreaterThan(plan.Pieces[0].Section.TotalWidth));
            Assert.That(plan.Pieces[0].PortalEnd, Is.EqualTo(TunnelPortalKind.Auto), "it goes on into the loop");
            long sum = 0;
            foreach (LineTunnelPiece piece in plan.Pieces) sum += piece.CostCents;
            Assert.That(sum, Is.EqualTo(plan.CostCents));
            Assert.That(plan.Days, Is.GreaterThan(0));
            Assert.That(p.MaxEarthworksM, Is.LessThan(FunicularTunnels.TunnelFrom(Hill)), "the hill over the tunnel is not dug away");
            Assert.That(p.SteepestGradientPct, Is.EqualTo(p.AverageGradientPct).Within(0.01f));
            TestContext.WriteLine($"{plan.Length} m, {plan.CostCents / 100} euros, {plan.Days} days, {plan.Pieces[0].Method}");
        }

        [Test]
        public void ATopStationInsideTheHillHasOneEntrance()
        {
            var dig = new FunicularDig { Tunnel = true, TopDepth = 30f };
            FunicularTrack track = Track(dig, 60f, 400f);
            Assert.That(track.HeightAt(track.HorizontalM), Is.EqualTo(120f).Within(0.01f));
            LineTunnelPlan plan = Plan(track, 0f, 30f);
            Assert.That(plan.Problem, Is.Null);
            Assert.That(plan.Entrances, Is.EqualTo(1));
            LineTunnelPiece last = plan.Pieces[plan.Pieces.Count - 1];
            Assert.That(last.Wide, Is.True, "the station's cavern");
            Assert.That(last.To, Is.EqualTo(track.HorizontalM).Within(0.1f));
            Assert.That(FunicularTunnels.AccessCents(30f, TunnelRules.Current), Is.GreaterThan(0));
            Assert.That(FunicularTunnels.AccessCents(0f, TunnelRules.Current), Is.Zero);
        }

        [Test]
        public void TheGradeChangesAtABendAndTheTrackKeepsItsLength()
        {
            var dig = new FunicularDig { Tunnel = true, BendDepths = new[] { 40f } };
            FunicularTrack track = Track(dig, 60f, 300f, 400f);
            Assert.That(track.GradeS.Count, Is.EqualTo(3));
            Assert.That(track.HeightAt(track.PointS[1]), Is.EqualTo(Ground(300f) - 40f).Within(0.01f));
            FunicularProfile p = Funiculars.Profile(track, Survey(track, 60f), FunicularTunnels.TunnelFrom(Hill));
            Assert.That(p.SteepestGradientPct, Is.EqualTo(90f).Within(0.1f), "60 m up to 150 m over the last 100 m");
            Assert.That(p.LengthM, Is.EqualTo((float)(Math.Sqrt(240 * 240 + 60 * 60) + Math.Sqrt(100 * 100 + 90 * 90))).Within(0.1f));
            Assert.That(track.AlongAt(track.HorizontalAt(200f)), Is.EqualTo(200f).Within(0.01f));
            List<Vector3> route = track.Route(5f);
            Assert.That(LineTunnelPlanner.Along(route)[route.Count - 1], Is.EqualTo(track.HorizontalM).Within(0.05f));
        }

        [Test]
        public void ALineThatWouldGoDownIsRefused()
        {
            var dig = new FunicularDig { Tunnel = true, BendDepths = new[] { 120f } };
            FunicularTrack track = Track(dig, 60f, 300f, 400f);
            FunicularProfile p = Funiculars.Profile(track, Survey(track, 60f), FunicularTunnels.TunnelFrom(Hill));
            Assert.That(p.DipPct, Is.GreaterThan(0f));
            Assert.That(Funiculars.Check(Hill, p), Is.EqualTo("The track must climb all the way up."));
        }

        [Test]
        public void TheLineNamedFromTheTopIsTheSame()
        {
            FunicularDig d = new FunicularDig { Tunnel = true, BottomDepth = 1f, TopDepth = 2f, BendDepths = new[] { 3f, 4f } }.Turned();
            Assert.That(d.BottomDepth, Is.EqualTo(2f));
            Assert.That(d.BendDepths, Is.EqualTo(new[] { 4f, 3f }));
        }

        [Test]
        public void BoresAreGivenToTheViewPieceByPiece()
        {
            LineTunnelPlan plan = Plan(Track(new FunicularDig { Tunnel = true }, 60f, 550f));
            var bores = new List<TunnelBore>();
            foreach (LineTunnelPiece p in plan.Pieces) LineTunnelBores.Add(p.Use, p.Section, p.Method, p.Route, p.PortalStart, p.PortalEnd, 0, bores);
            Assert.That(bores.Count, Is.EqualTo(3));
            Assert.That(bores[0].Start.Open && !bores[0].End.Open && bores[2].End.Open, Is.True);
            Assert.That(Vector3.Distance(bores[0].Path[bores[0].Path.Length - 1], bores[1].Path[0]), Is.LessThan(0.01f));
            Assert.That(bores[0].Outline.Contains(0f, 1.5f), Is.True);
        }

        [Test]
        public void UpkeepGrowsWithTraffic()
        {
            LineTunnelPiece p = Plan(Track(new FunicularDig { Tunnel = true }, 60f, 550f)).Pieces[0];
            TunnelUseRules rules = TunnelRules.Current.For(TunnelUse.Funicular);
            Assert.That(TunnelUpkeep.PerYearCents(p.Upkeep(200, 0), rules), Is.GreaterThan(TunnelUpkeep.PerYearCents(p.Upkeep(0, 0), rules)));
        }
    }
}
