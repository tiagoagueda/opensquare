using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A train braking ahead of a lower speed (#1002): the most it may run before
    /// it, how far ahead that reaches, and the running time over a stretch it
    /// leaves at the lower speed.
    /// </summary>
    public class RailBrakingTests
    {
        const float Kmh = 1f / 3.6f;

        [Test]
        public void ATrainIsDownToTheLowerSpeedWhereItStarts()
        {
            float limit = 60f * Kmh, decel = 0.9f;
            Assert.That(RailBraking.ApproachSpeed(limit, 0f, decel), Is.EqualTo(limit), "at the start: the limit");
            Assert.That(RailBraking.ApproachSpeed(limit, -5f, decel), Is.EqualTo(limit));
            Assert.That(RailBraking.ApproachSpeed(limit, 200f, decel), Is.EqualTo((float)System.Math.Sqrt(limit * limit + 2f * decel * 200f)).Within(1e-4f));
            Assert.That(RailBraking.ApproachSpeed(limit, 400f, decel), Is.GreaterThan(RailBraking.ApproachSpeed(limit, 200f, decel)), "further off, faster");
            Assert.That(RailBraking.ApproachSpeed(limit, 400f, 0f), Is.EqualTo(limit), "no braking given: the limit");

            // From 120 km/h it brakes for 60 about 460 m before.
            float line = 120f * Kmh;
            float from = (line * line - limit * limit) / (2f * decel);
            Assert.That(from, Is.EqualTo(463f).Within(1f));
            Assert.That(RailBraking.ApproachSpeed(limit, from, decel), Is.EqualTo(line).Within(1e-3f));
            Assert.That(RailBraking.Reach(line, decel), Is.EqualTo(line * line / 1.8f).Within(1e-3f));
            Assert.That(RailBraking.Reach(0f, decel), Is.Zero);
            Assert.That(RailBraking.Reach(line, 0f), Is.Zero);
        }

        [Test]
        public void BrakingAtTheEndTakesLonger()
        {
            float free = 120f * Kmh, exit = 60f * Kmh, decel = 0.9f;
            Assert.That(RailBraking.RunSeconds(1000f, free, free, decel), Is.EqualTo(1000f / free).Within(1e-3f), "nothing lower ahead");
            Assert.That(RailBraking.RunSeconds(1000f, free, 200f, decel), Is.EqualTo(1000f / free).Within(1e-3f));
            float braked = RailBraking.RunSeconds(1000f, free, exit, decel);
            // 463 m of braking from 33.3 to 16.7 m/s take 18.5 s instead of 13.9 s.
            Assert.That(braked - 1000f / free, Is.EqualTo(4.6f).Within(0.1f));
            Assert.That(RailBraking.RunSeconds(0f, free, exit, decel), Is.Zero);

            // Too short to brake from the free speed: it comes in at the approach speed and brakes all the way.
            float start = RailBraking.ApproachSpeed(exit, 100f, decel);
            Assert.That(RailBraking.RunSeconds(100f, free, exit, decel), Is.EqualTo((start - exit) / decel).Within(1e-3f));
            Assert.That(RailBraking.MeanSpeed(100f, free, exit, decel), Is.EqualTo((start + exit) / 2f).Within(1e-3f));
            Assert.That(RailBraking.MeanSpeed(1000f, free, exit, decel), Is.EqualTo(1000f / braked).Within(1e-3f));
            Assert.That(RailBraking.MeanSpeed(1000f, free, free, decel), Is.EqualTo(free).Within(1e-4f));
            Assert.That(RailBraking.MeanSpeed(0f, free, exit, decel), Is.EqualTo(free));
        }
    }
}
