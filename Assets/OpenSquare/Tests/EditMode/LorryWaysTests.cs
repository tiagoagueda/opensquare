using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>The goods lens's ways of lorries that are not drawn (#2131): a frame's time for searches never keeps the other lorries waiting.</summary>
    public class LorryWaysTests
    {
        const int Lorries = 7;

        double m_Now;
        double m_SearchMs;
        List<int> m_Searched;
        LorryWays m_Ways;

        [SetUp]
        public void SetUp()
        {
            m_Now = 0;
            m_SearchMs = 2;
            m_Searched = new List<int>();
            m_Ways = new LorryWays(way =>
            {
                m_Searched.Add(way.from.X);
                m_Now += m_SearchMs;
                return way.from.X == 3 ? null : new Route();
            }, () => m_Now, 1.5, 4);
        }

        /// <summary>The lorries with a way after one pass, all read in one frame.</summary>
        List<int> Pass(int from = 0, int to = Lorries)
        {
            var known = new List<int>();
            m_Ways.BeginPass();
            m_Ways.BeginFrame();
            for (int i = from; i < to; i++)
            {
                if (m_Ways.TryGet(new MapPoint(i, 0), new MapPoint(100, 0), AgentProfile.Truck, out Route way) && way != null) known.Add(i);
            }

            return known;
        }

        [Test]
        public void AFrameOutOfTimePassesOverTheRestUntilALaterPass()
        {
            Assert.That(Pass(5), Is.EqualTo(new[] { 5 }), "one is always found");
            Assert.That(m_Ways.Left, Is.True);
            Assert.That(Pass(), Is.EqualTo(new[] { 0, 5 }), "one further on that is known is not kept waiting");
            for (int pass = 0; pass < 4; pass++) Pass();
            Assert.That(m_Ways.Left, Is.True);
            Assert.That(Pass(), Is.EqualTo(new[] { 0, 1, 2, 4, 5, 6 }));
            Assert.That(m_Ways.Left, Is.False, "nothing left: no further pass over the same map");
            Assert.That(m_Searched, Is.Unique.And.Count.EqualTo(Lorries), "each is looked for once, also the one that has none");
        }

        [Test]
        public void WhatAFrameHasTimeForIsFoundInOne()
        {
            m_SearchMs = 0.1;
            Assert.That(Pass().Count, Is.EqualTo(Lorries - 1));
            Assert.That(m_Ways.Left, Is.False);
        }

        [Test]
        public void WaysNoLongerUsedAreDroppedAboveTheLimit()
        {
            m_SearchMs = 0;
            Pass();
            Pass(5);
            Pass(5);
            Assert.That(m_Ways.Count, Is.EqualTo(2));
            m_Ways.Clear();
            Assert.That(m_Ways.Count, Is.Zero);
        }
    }
}
