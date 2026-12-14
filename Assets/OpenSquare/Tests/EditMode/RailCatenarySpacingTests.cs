using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A railway's catenary masts (#989): about 55 m apart on straight track,
    /// so the contact wire's zigzag sweeps across at a railway's pace, nearer
    /// on curves so the wire stays over the track; streets keep 30 m.
    /// </summary>
    public class RailCatenarySpacingTests
    {
        static OverheadRun Run(params Bezier3[] curves)
        {
            var pieces = new OverheadRun.Piece[curves.Length];
            for (int i = 0; i < curves.Length; i++) pieces[i] = new OverheadRun.Piece { Curve = curves[i] };
            return new OverheadRun(pieces, false);
        }

        /// <summary>A quarter circle of this radius from the origin, turning left from +Z.</summary>
        static Bezier3 QuarterArc(float radius)
        {
            const float Kappa = 0.5522847f;
            return new Bezier3(new float3(0f, 0f, 0f), new float3(0f, 0f, radius * Kappa),
                new float3(-radius + radius * Kappa, 0f, radius), new float3(-radius, 0f, radius));
        }

        [Test]
        public void StraightTrackHasRailwaySpans()
        {
            OverheadRun run = Run(Bezier3.Line(float3.zero, new float3(0f, 0f, 550f)));
            float spacing = OverheadWirePresenter.RailSpacing(run);
            Assert.AreEqual(OverheadWirePresenter.RailMastSpacing, spacing);
            List<OverheadRun.Station> stations = run.Stations(spacing, OverheadWirePresenter.RailContactHeight, 0);
            Assert.AreEqual(11, stations.Count, "550 m of straight track: ten 55 m spans");
            Assert.Greater(OverheadWirePresenter.RailMastSpacing, OverheadWirePresenter.MastSpacing * 1.5f);
        }

        [Test]
        public void GentleCurveKeepsRailwaySpans()
        {
            Assert.AreEqual(OverheadWirePresenter.RailMastSpacing, OverheadWirePresenter.RailSpacing(Run(QuarterArc(1200f))));
        }

        [Test]
        public void TighterCurveHasShorterSpansThatKeepTheWireOverTheTrack()
        {
            OverheadRun run = Run(Bezier3.Line(new float3(0f, 0f, -200f), float3.zero), QuarterArc(600f));
            float spacing = OverheadWirePresenter.RailSpacing(run);
            Assert.Less(spacing, OverheadWirePresenter.RailMastSpacing);
            Assert.Greater(spacing, OverheadWirePresenter.MastSpacing);
            Assert.LessOrEqual(OverheadWirePresenter.LargestSweep(run, spacing), OverheadWirePresenter.RailMaxSweep);
            Assert.Greater(OverheadWirePresenter.LargestSweep(run, OverheadWirePresenter.RailMastSpacing), OverheadWirePresenter.RailMaxSweep);
        }

        [Test]
        public void TightCurveFallsBackToStreetSpacing()
        {
            Assert.AreEqual(OverheadWirePresenter.MastSpacing, OverheadWirePresenter.RailSpacing(Run(QuarterArc(150f))));
        }

        /// <summary>The line's path as the presenter samples it for its wires (#1135).</summary>
        static ContactWireLine Path(params Bezier3[] curves)
        {
            var pieces = new System.Numerics.Vector3[curves.Length][];
            for (int i = 0; i < curves.Length; i++)
            {
                const int Steps = 256;
                pieces[i] = new System.Numerics.Vector3[Steps + 1];
                for (int s = 0; s <= Steps; s++)
                {
                    float3 p = curves[i].Position(s / (float)Steps);
                    pieces[i][s] = new System.Numerics.Vector3(p.x, p.y, p.z);
                }
            }

            return new ContactWireLine(pieces, false);
        }

        [Test]
        public void TheWirePathSpacesMastsAsTheRunDoes()
        {
            Assert.AreEqual(OverheadWirePresenter.RailMastSpacing, OverheadWirePresenter.RailSpacing(Path(Bezier3.Line(float3.zero, new float3(0f, 0f, 550f)))));
            Assert.AreEqual(OverheadWirePresenter.RailMastSpacing, OverheadWirePresenter.RailSpacing(Path(QuarterArc(1200f))));
            Assert.AreEqual(OverheadWirePresenter.MastSpacing, OverheadWirePresenter.RailSpacing(Path(QuarterArc(150f))));
            float spacing = OverheadWirePresenter.RailSpacing(Path(Bezier3.Line(new float3(0f, 0f, -200f), float3.zero), QuarterArc(600f)));
            Assert.Less(spacing, OverheadWirePresenter.RailMastSpacing);
            Assert.Greater(spacing, OverheadWirePresenter.MastSpacing);
        }

        [Test]
        public void StreetWiresKeepTheirSpacingAndZigzag()
        {
            Assert.AreEqual(30f, OverheadWirePresenter.MastSpacing);
            Assert.AreEqual(0.2f, OverheadWirePresenter.TramStagger);
            Assert.AreEqual(0.3f, OverheadWirePresenter.RailStagger);
        }
    }
}
