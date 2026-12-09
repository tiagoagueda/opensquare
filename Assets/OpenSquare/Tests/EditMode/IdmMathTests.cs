using System;
using NUnit.Framework;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The car-following formula shared by the managed traffic step and its Burst job (#565,
    /// <see cref="IdmMath"/>): it rounds every operation to a float, in a fixed order.
    /// </summary>
    public class IdmMathTests
    {
        static int Bits(float f) => BitConverter.SingleToInt32Bits(f);

        /// <summary><c>math.max</c>'s own rule: the second unless it is NaN or the first is larger.</summary>
        static float Max(float x, float y) => float.IsNaN(y) || x > y ? x : y;

        /// <summary>Seeded inputs across the ranges the traffic step gives: free roads, queues, stop lines, closing in fast.</summary>
        public static IdmInput[] Inputs(int count, ulong seed)
        {
            ulong state = seed;
            float Next(float min, float max)
            {
                ulong z = state += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                return min + (max - min) * ((z >> 40) / (float)(1UL << 24));
            }

            var inputs = new IdmInput[count];
            for (int i = 0; i < count; i++)
            {
                float accel = Next(0.3f, 3f), decel = Next(1f, 9f), v = Next(0f, 35f), v0 = Next(4f, 36f);
                float ratio = v / v0;
                inputs[i] = new IdmInput
                {
                    Accel = accel,
                    Decel = decel,
                    MinGap = Next(0.5f, 5f),
                    Headway = Next(0.5f, 2.5f),
                    HeadwayFactor = i % 3 == 0 ? 1f : Next(1f, 3f),
                    V = v,
                    LeaderSpeed = i % 4 == 0 ? 0f : Next(0f, 35f),
                    Gap = i % 11 == 0 ? float.PositiveInfinity : i % 13 == 0 ? Next(-2f, 0.02f) : Next(0f, 250f),
                    Free = 1f - ratio * ratio * ratio * ratio,
                    Braking = IdmMath.Braking(accel, decel),
                    Desired = i % 17 == 0 ? Next(5f, 120f) : float.NaN,
                };
            }

            return inputs;
        }

        /// <summary>
        /// The formula as the managed step wrote it before #565, in one expression, with the casts
        /// that make every runtime round each operation to a float (without them this is what
        /// CoreCLR, IL2CPP and Burst gave already; a JIT that widens floats could give otherwise).
        /// </summary>
        static float AsBefore(IdmInput x)
        {
            if (x.Gap == float.PositiveInfinity)
            {
                return (float)(x.Accel * x.Free);
            }

            float s = Max(x.Gap, 0.01f);
            float desired = !float.IsNaN(x.Desired)
                ? x.Desired
                : (float)(x.MinGap + Max(0f, (float)((float)((float)(x.V * x.Headway) * x.HeadwayFactor)
                    + (float)((float)(x.V * (float)(x.V - x.LeaderSpeed)) / (float)(2f * (float)Math.Sqrt((float)(x.Accel * x.Decel)))))));
            float accel = (float)(x.Accel * (float)(x.Free - (float)((float)(desired / s) * (float)(desired / s))));
            return Max(accel, -9f);
        }

        /// <summary>The same with every intermediate kept in double and rounded once at the end, as a JIT that widens floats may do.</summary>
        static float InDoubles(IdmInput x)
        {
            if (x.Gap == float.PositiveInfinity)
            {
                return (float)((double)x.Accel * x.Free);
            }

            double s = Math.Max((double)x.Gap, 0.01f);
            double desired = !float.IsNaN(x.Desired)
                ? x.Desired
                : x.MinGap + Math.Max(0.0, (double)x.V * x.Headway * x.HeadwayFactor + (double)x.V * ((double)x.V - x.LeaderSpeed) / (2.0 * Math.Sqrt((double)x.Accel * x.Decel)));
            double accel = x.Accel * (x.Free - (desired / s) * (desired / s));
            return (float)Math.Max(accel, -9.0);
        }

        [Test]
        public void GivesTheFloatsTheStepGaveBefore()
        {
            IdmInput[] inputs = Inputs(200_000, 565);
            for (int i = 0; i < inputs.Length; i++)
            {
                float expected = AsBefore(inputs[i]), actual = IdmMath.Accel(inputs[i]);
                if (Bits(actual) != Bits(expected))
                {
                    Assert.Fail($"input {i}: {actual:R} against {expected:R} before");
                }
            }
        }

        [Test]
        public void WideningTheIntermediatesWouldChangeTheLastBit()
        {
            // Why every operation is rounded explicitly: a runtime that keeps the intermediates in
            // doubles gives a different last bit for some vehicles, as #565's first Burst run saw.
            IdmInput[] inputs = Inputs(200_000, 1565);
            int differ = 0;
            foreach (IdmInput x in inputs)
            {
                if (Bits(InDoubles(x)) != Bits(IdmMath.Accel(x)))
                {
                    differ++;
                }
            }

            TestContext.Out.WriteLine($"[idm] {differ} of {inputs.Length} differ when worked out in doubles");
            Assert.That(differ, Is.GreaterThan(0));
        }

        /// <summary>The free term as the gather wrote it before round 4: always through the power (math.pow is Math.Pow of the floats).</summary>
        static float FreeAsBefore(float v, float v0) => (float)(1f - (float)Math.Pow((float)(v / v0), 4f));

        [Test]
        public void TheFreeTermGivesThePowersFloats()
        {
            // Round 4 skips the power for a stopped vehicle and one at its free speed; every answer must be the power's.
            ulong state = 4565;
            float Next(float max)
            {
                ulong z = state += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                return max * ((z >> 40) / (float)(1UL << 24));
            }

            for (int i = 0; i < 200_000; i++)
            {
                float v0 = 0.5f + Next(40f);
                float v = (i % 4) switch { 0 => 0f, 1 => v0, 2 => Next(v0), _ => Next(45f) };
                if (Bits(IdmMath.Free(v, v0)) != Bits(FreeAsBefore(v, v0)))
                {
                    Assert.Fail($"v {v:R}, v0 {v0:R}: {IdmMath.Free(v, v0):R} against {FreeAsBefore(v, v0):R} through the power");
                }
            }

            foreach (float v0 in new[] { 0.5f, 1f, 4.17f, 13.9f, 16.7f, 44.4f })
            {
                Assert.That(Bits(IdmMath.Free(-0f, v0)), Is.EqualTo(Bits(FreeAsBefore(-0f, v0))), "minus zero, stopped");
                Assert.That(IdmMath.Free(0f, v0), Is.EqualTo(1f));
                Assert.That(Bits(IdmMath.Free(v0, v0)), Is.EqualTo(Bits(0f)), "at the free speed: plus zero");
            }
        }

        [Test]
        public void TheGapStepsGiveTheFloatsOfTheSumsTheyReplace()
        {
            // Round 5 (#565): the gap search rounds each sum to a float (IdmMath.GapBehind, Plus, Minus), so the
            // Burst job and a runtime that widens floats agree. Worked out in floats, as .NET and IL2CPP do, the
            // gaps are the ones the step's own sums gave before.
            ulong state = 5565;
            float Next(float min, float max)
            {
                ulong z = state += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                return min + (max - min) * ((z >> 40) / (float)(1UL << 24));
            }

            for (int i = 0; i < 200_000; i++)
            {
                float leader = Next(0f, 400f), length = Next(0.5f, 100f), distance = Next(0f, 400f), more = Next(0f, 300f), gap = Next(0f, 20f);
                float before = leader - length;
                before -= distance;
                Assert.That(Bits(IdmMath.GapBehind(leader, length, distance)), Is.EqualTo(Bits(before)), $"behind {leader:R} {length:R} {distance:R}");
                float sum = distance + more;
                Assert.That(Bits(IdmMath.Plus(distance, more)), Is.EqualTo(Bits(sum)));
                float twoSteps = distance + leader;
                twoSteps -= length;
                Assert.That(Bits(IdmMath.Minus(IdmMath.Plus(distance, leader), length)), Is.EqualTo(Bits(twoSteps)));
                float ahead = more - distance;
                Assert.That(Bits(IdmMath.Minus(more, distance)), Is.EqualTo(Bits(ahead)));
                float line = ahead + gap;
                Assert.That(Bits(IdmMath.Plus(ahead, gap)), Is.EqualTo(Bits(line)));
            }

            Assert.That(IdmMath.Plus(float.PositiveInfinity, 3f), Is.EqualTo(float.PositiveInfinity));
            Assert.That(IdmMath.GapBehind(10f, 4.5f, 2f), Is.EqualTo(3.5f));
        }

        [Test]
        public void FreeRoadAccelerationIsTheFreeTermAlone()
        {
            var x = new IdmInput { Accel = 1.5f, Free = 0.75f, Gap = float.PositiveInfinity, Desired = float.NaN };
            Assert.That(IdmMath.Accel(x), Is.EqualTo(1.125f));
        }

        [Test]
        public void BrakingIsCappedAndTheGapNeverBelowACentimetre()
        {
            var x = new IdmInput
            {
                Accel = 2f, Decel = 4f, MinGap = 2f, Headway = 1.5f, HeadwayFactor = 1f, V = 20f, LeaderSpeed = 0f,
                Gap = -3f, Free = 0.5f, Braking = IdmMath.Braking(2f, 4f), Desired = float.NaN,
            };
            Assert.That(IdmMath.Accel(x), Is.EqualTo(IdmMath.MaxBraking));
            Assert.That(IdmMath.Braking(2f, 8f), Is.EqualTo(8f));
        }

        [Test]
        public void AGivenDesiredGapIsUsedAsItIs()
        {
            var x = new IdmInput
            {
                Accel = 1f, Decel = 3f, MinGap = 2f, Headway = 1f, HeadwayFactor = 1f, V = 10f, LeaderSpeed = 10f,
                Gap = 40f, Free = 0.5f, Braking = IdmMath.Braking(1f, 3f), Desired = 20f,
            };
            Assert.That(IdmMath.Accel(x), Is.EqualTo(1f * (0.5f - 0.25f)));
        }
    }
}
