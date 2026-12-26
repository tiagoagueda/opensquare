using System;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The cars of a train keep their distance where its lane or its route begins under it (#1345).</summary>
    public class TrainWayTests
    {
        const float Car = 25f, Length = 100f;

        /// <summary>A line by its distance: north (+z) up to 0, round to the right on a 200 m radius, then straight east.</summary>
        static (float3 at, float3 dir) Line(float s)
        {
            const float r = 200f;
            float quarter = r * math.PI / 2f, a = math.clamp(s, 0f, quarter) / r, past = math.max(0f, s - quarter);
            var dir = new float3(math.sin(a), 0f, math.cos(a));
            return (new float3(r - r * math.cos(a), 0f, r * math.sin(a) + math.min(s, 0f)) + dir * past, dir);
        }

        /// <summary>The track behind a front <paramref name="front"/> metres along the line, on a lane that begins at <paramref name="start"/>: nothing further back.</summary>
        static Func<float, (float3 at, float3 dir)> Lane(float front, float start) => back => Line(math.max(start, front - back));

        static void CarsKeepTheirDistance(Func<float, (float3 at, float3 dir)> behind)
        {
            for (float back = 0f; back < Length; back += Car)
            {
                Assert.That(math.distance(behind(back).at, behind(back + Car).at), Is.EqualTo(Car).Within(0.1f), $"the car from {back} m behind the front");
            }
        }

        [Test]
        public void ATrainAtAStopStandsOnTheWayItCameBy([Values(0f, 0.3f, 30f, 62.5f, 99f)] float onTheLane)
        {
            const float front = 220f;
            var way = new TrainWay();
            way.Remember(Lane(front - 1f, -1000f), 1000f, Length); // running in, a frame before
            Assert.That(way.Known, Is.True);
            way.Follow(Lane(front, front - onTheLane), onTheLane, Length);
            CarsKeepTheirDistance(way.Behind);
            for (float back = 0f; back <= Length; back += 5f)
            {
                (float3 at, float3 dir) = way.Behind(back);
                Assert.That(math.distance(at, Line(front - back).at), Is.LessThan(0.3f), $"{back} m behind the front, on the bend");
                Assert.That(math.dot(dir, Line(front - back).dir), Is.GreaterThan(0.999f), "and facing along it");
            }
        }

        [Test]
        public void ATrainNeverSeenRunningStandsStraightBehindTheLanesStart([Values(0f, 0.3f, 1f, 30.4f)] float onTheLane)
        {
            var way = new TrainWay();
            Assert.That(way.Known, Is.False);
            way.Follow(Lane(50f, 50f - onTheLane), onTheLane, Length);
            CarsKeepTheirDistance(way.Behind);
            CarsKeepTheirDistance(back => TrainWay.Straight(Lane(50f, 50f - onTheLane), onTheLane, back));
        }

        [Test]
        public void AWayThatDoesNotMeetTheLaneIsNotTaken()
        {
            var way = new TrainWay();
            way.Remember(back => (new float3(500f, 0f, -back), new float3(0f, 0f, 1f)), 1000f, Length); // somewhere else
            way.Follow(Lane(50f, 20f), 30f, Length);
            CarsKeepTheirDistance(way.Behind);
        }

        [Test]
        public void SettingOffItLeavesTheStopByTheSameWay()
        {
            var way = new TrainWay();
            way.Remember(Lane(220f, -1000f), 1000f, Length);
            for (float moved = 0f; moved < 70f; moved += 7f)
            {
                // Its route begins with the lane it stood on, 30 m behind where it stood.
                way.Follow(Lane(220f + moved, 190f), 30f + moved, Length);
                Assert.That(math.distance(way.Behind(Length).at, Line(220f + moved - Length).at), Is.LessThan(0.3f), $"its tail, {moved} m on");
            }
        }
    }
}
