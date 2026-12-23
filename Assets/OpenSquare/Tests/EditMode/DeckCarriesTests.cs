using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads.Bridges;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What of a road a landmark's deck carries (#1238, <see cref="DeckCarries"/>): from an end that is on the deck, as far as
    /// the road stays on it, and nothing of a road that only passes over, under or across it.
    /// </summary>
    public class DeckCarriesTests
    {
        const float Margin = 3.5f, Join = 2f;

        // A deck along x from 0 to 300 in three pieces, 15 m to each side, its underside at 37 and its top (lamps and all) at 50.
        static readonly ClearanceDeckPiece[] Deck =
        {
            new ClearanceDeckPiece(0f, 0f, 100f, 0f, 15f, 37f, 50f),
            new ClearanceDeckPiece(100f, 0f, 200f, 0f, 15f, 37f, 50f),
            new ClearanceDeckPiece(200f, 0f, 300f, 0f, 15f, 37f, 50f),
        };

        /// <summary>A line from a to b in points 2 m apart.</summary>
        static List<float3> Line(float3 a, float3 b)
        {
            var points = new List<float3>();
            int n = math.max(1, (int)math.ceil(math.distance(a, b) / 2f));
            for (int i = 0; i <= n; i++) points.Add(math.lerp(a, b, i / (float)n));
            return points;
        }

        static int Count(bool[] carried)
        {
            int n = 0;
            for (int i = 0; carried != null && i < carried.Length; i++)
            {
                if (carried[i]) n++;
            }

            return n;
        }

        [Test]
        public void ARoadThatStartsOnTheDeckIsCarriedUntilItLeavesTheDecksSide()
        {
            // From the deck's line at its road's height, away at 20 degrees over two of its pieces, falling 4 m.
            float2 way = new float2(math.cos(math.radians(20f)), math.sin(math.radians(20f)));
            List<float3> road = Line(new float3(80f, 40f, 0f), new float3(80f + way.x * 100f, 36f, way.y * 100f));
            bool[] carried = DeckCarries.Points(road, Deck, Margin, Join);
            Assert.That(carried, Is.Not.Null);
            Assert.That(carried[0], Is.True, "where it starts");
            Assert.That(carried[carried.Length - 1], Is.False, "where it has left the deck");
            for (int k = 0; k < road.Count; k++)
            {
                // 18.5 m from the deck's line is the side of the deck and the margin.
                Assert.That(carried[k], Is.EqualTo(math.abs(road[k].z) <= 15f + Margin), $"point {k}, {road[k].z:0.0} m from the deck's line");
                if (k > 0 && carried[k]) Assert.That(carried[k - 1], Is.True, "one stretch from the start");
            }

            Assert.That(road[Count(carried) - 1].x, Is.GreaterThan(100f), "on from the piece it starts on to the next");
        }

        [Test]
        public void ARoadThatEndsOnTheDeckIsCarriedFromWhereItComesOverIt()
        {
            List<float3> road = Line(new float3(150f, 34f, -60f), new float3(210f, 40f, -4f));
            bool[] carried = DeckCarries.Points(road, Deck, Margin, Join);
            Assert.That(carried, Is.Not.Null);
            Assert.That(carried[0], Is.False);
            Assert.That(carried[carried.Length - 1], Is.True, "where it ends");
            for (int k = 0; k < road.Count; k++) Assert.That(carried[k], Is.EqualTo(road[k].z >= -(15f + Margin)), $"point {k}");
        }

        [Test]
        public void ARoadAcrossTheDeckJoinedToNothingIsNotCarried()
        {
            // At the deck's own height, from one side to the other: it runs through the deck, and keeps every rule.
            Assert.That(DeckCarries.Points(Line(new float3(150f, 40f, -60f), new float3(160f, 40f, 60f)), Deck, Margin, Join), Is.Null);
        }

        [Test]
        public void ARoadOverTheDecksTopOrWellUnderItIsNotOnIt()
        {
            // Over the top: a bridge over the landmark, which keeps its clearance over it.
            Assert.That(DeckCarries.Points(Line(new float3(80f, 50.5f, 0f), new float3(80f, 50.5f, 60f)), Deck, Margin, Join), Is.Null, "over its top");
            // More than the join height under the underside: a road under the landmark, which keeps its headroom.
            Assert.That(DeckCarries.Points(Line(new float3(80f, 34.9f, 0f), new float3(80f, 34.9f, 60f)), Deck, Margin, Join), Is.Null, "under its underside");
            // Within the join height of the underside it is on it: a road up to a deck's edge.
            Assert.That(DeckCarries.Points(Line(new float3(80f, 35.1f, 0f), new float3(80f, 35.1f, 60f)), Deck, Margin, Join), Is.Not.Null, "at its underside");
            // Beyond the deck's end, along its line: beside it, not on it.
            Assert.That(DeckCarries.Points(Line(new float3(-10f, 40f, 0f), new float3(-60f, 40f, 0f)), Deck, Margin, Join), Is.Null, "off its end");
        }

        [Test]
        public void ARoadThatLeavesTheDeckAndComesBackOverItIsCarriedOnlyUntilItLeaves()
        {
            // Off the side, round, and back across the deck 100 m on.
            var road = new List<float3>();
            road.AddRange(Line(new float3(40f, 40f, 0f), new float3(70f, 40f, 40f)));
            road.AddRange(Line(new float3(72f, 40f, 40f), new float3(140f, 40f, 40f)));
            road.AddRange(Line(new float3(142f, 40f, 38f), new float3(170f, 40f, -40f)));
            bool[] carried = DeckCarries.Points(road, Deck, Margin, Join);
            Assert.That(carried, Is.Not.Null);
            int first = Count(carried);
            Assert.That(first, Is.GreaterThan(5));
            for (int k = 0; k < road.Count; k++) Assert.That(carried[k], Is.EqualTo(k < first), $"point {k}");
            Assert.That(road[first].z, Is.GreaterThan(15f + Margin), "it has left the deck where the carrying ends");
            bool back = false;
            for (int k = first; k < road.Count; k++) back |= DeckCarries.On(Deck[1], road[k], Margin, Join);
            Assert.That(back, Is.True, "what the road was drawn for: it is over the deck again further on");
        }

        [Test]
        public void ARoadWithBothEndsOnTheDeckIsCarriedFromBoth()
        {
            // All on it.
            bool[] all = DeckCarries.Points(Line(new float3(40f, 40f, -5f), new float3(120f, 40.5f, 8f)), Deck, Margin, Join);
            Assert.That(all, Is.Not.Null);
            Assert.That(Count(all), Is.EqualTo(all.Length));

            // Off one side and back: carried at both ends, not between.
            var loop = new List<float3>();
            loop.AddRange(Line(new float3(40f, 40f, 0f), new float3(70f, 40f, 40f)));
            loop.AddRange(Line(new float3(72f, 40f, 40f), new float3(140f, 40f, 40f)));
            loop.AddRange(Line(new float3(142f, 40f, 38f), new float3(160f, 40f, 0f)));
            bool[] ends = DeckCarries.Points(loop, Deck, Margin, Join);
            Assert.That(ends[0] && ends[ends.Length - 1], Is.True);
            Assert.That(Count(ends), Is.LessThan(ends.Length));
            for (int k = 0; k < loop.Count; k++) Assert.That(ends[k], Is.EqualTo(math.abs(loop[k].z) <= 15f + Margin), $"point {k}");
        }

        [Test]
        public void NothingIsCarriedWhereThereIsNoDeck()
        {
            Assert.That(DeckCarries.Points(Line(new float3(0f, 40f, 0f), new float3(50f, 40f, 0f)), new ClearanceDeckPiece[0], Margin, Join), Is.Null);
            Assert.That(DeckCarries.Points(new List<float3>(), Deck, Margin, Join), Is.Null);
        }
    }
}
