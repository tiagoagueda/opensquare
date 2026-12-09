namespace OpenSquare.Core.Traffic
{
    /// <summary>
    /// One vehicle's inputs to the Intelligent Driver Model, as the traffic step reads them
    /// (blittable, so a Burst job can read them too; #565).
    /// </summary>
    public struct IdmInput
    {
        public float Accel;
        public float Decel;
        public float MinGap;
        public float Headway;
        public float HeadwayFactor;
        public float V;
        public float LeaderSpeed;

        /// <summary>Bumper gap to the obstacle ahead; positive infinity for none.</summary>
        public float Gap;

        /// <summary>1 - (v / v0)^4, worked out by the caller (a power: not in the shared formula).</summary>
        public float Free;

        /// <summary>2 √(accel × decel), worked out by the caller (a square root: not in the shared formula).</summary>
        public float Braking;

        /// <summary>The desired gap when the caller worked it out (moving blocks), else NaN.</summary>
        public float Desired;
    }

    /// <summary>
    /// The Intelligent Driver Model's acceleration, the one formula the managed traffic step and
    /// its Burst job both run (#565; docs/PERFORMANCE.md, "Traffic step").
    /// </summary>
    /// <remarks>
    /// Bit for bit the same on every compiler, because:
    /// <list type="bullet">
    /// <item>It uses only additions, subtractions, products, quotients and comparisons, which IEEE 754
    /// rounds exactly. Powers and square roots, whose library versions differ (Burst's <c>pow</c> is
    /// not .NET's), are worked out by the caller in managed code and passed in.</item>
    /// <item>Every operation is rounded to a float by an explicit <c>(float)</c> cast. C# lets a
    /// runtime keep float intermediates in higher precision (Mono's JIT works floats out in doubles
    /// unless built for float32), and only an explicit cast (<c>conv.r4</c>) forces the rounding;
    /// Burst and IL2CPP work in floats anyway, where the cast costs nothing.</item>
    /// <item>The order is written out step by step, so nothing is reassociated, and no product
    /// feeds an addition in one expression, so a compiler that contracts <c>a * b + c</c> into a
    /// fused multiply-add only within an expression has nothing to fuse. The Burst job is compiled
    /// with <c>FloatMode.Deterministic</c>, which allows no contraction at all.</item>
    /// <item>Maxima are written as comparisons with <c>math.max</c>'s own answer for NaN and
    /// for minus zero, rather than calling a library maximum.</item>
    /// </list>
    /// Do not reorder, fold or "simplify" it: saves, replays and multiplayer peers depend on these floats.
    /// </remarks>
    public static class IdmMath
    {
        /// <summary>The hardest braking the model gives, in m/s².</summary>
        public const float MaxBraking = -9f;

        /// <summary>The smallest gap the model divides by, in metres.</summary>
        public const float MinGapDivisor = 0.01f;

        /// <summary>Acceleration towards the free speed behind the gap ahead.</summary>
        public static float Accel(in IdmInput x)
        {
            if (x.Gap == float.PositiveInfinity)
            {
                return (float)(x.Accel * x.Free);
            }

            float s = x.Gap > MinGapDivisor ? x.Gap : MinGapDivisor; // math.max(gap, 0.01)
            float desired;
            if (x.Desired == x.Desired)
            {
                desired = x.Desired; // not NaN: the caller's (moving blocks)
            }
            else
            {
                float headway = (float)(x.V * x.Headway);
                headway = (float)(headway * x.HeadwayFactor);
                float closing = (float)(x.V - x.LeaderSpeed);
                float approach = (float)(x.V * closing);
                approach = (float)(approach / x.Braking);
                float sum = (float)(headway + approach);
                float wanted = sum >= 0f ? sum : 0f; // math.max(0, sum): NaN gives 0, minus zero stays
                desired = (float)(x.MinGap + wanted);
            }

            float ratio = (float)(desired / s);
            float squared = (float)(ratio * ratio);
            float room = (float)(x.Free - squared);
            float accel = (float)(x.Accel * room);
            return accel > MaxBraking ? accel : MaxBraking; // math.max(accel, -9)
        }

        /// <summary>
        /// The free-road term 1 - (v / v0)^4 (<see cref="IdmInput.Free"/>), as the managed gather works it
        /// out: the ratio rounded to a float, <c>math.pow</c> (which is <c>System.Math.Pow</c> of the floats
        /// as doubles, rounded to a float), then the difference rounded to a float.
        /// </summary>
        /// <remarks>
        /// Round 4 of #565: a stopped vehicle (ratio ±0) and one at its free speed (ratio 1) skip the
        /// power, the commonest cases in a busy street. Both answers are exact in IEEE 754 and in C's
        /// <c>pow</c>, which Mono, IL2CPP and .NET all call: pow(±0, 4) is +0 and pow(1, y) is 1, so
        /// the floats are the ones the power gives (<c>IdmMathTests</c> checks it).
        /// </remarks>
        public static float Free(float v, float v0)
        {
            float ratio = (float)(v / v0);
            float power;
            if (ratio == 0f)
            {
                power = 0f; // pow(±0, 4) = +0
            }
            else if (ratio == 1f)
            {
                power = 1f; // pow(1, y) = 1
            }
            else
            {
                power = (float)System.Math.Pow(ratio, 4f); // math.pow(ratio, 4f), as Unity.Mathematics writes it
            }

            return (float)(1f - power);
        }

        /// <summary>
        /// The bumper gap behind a vehicle ahead in the same queue: its place less its length, less one's
        /// own place, each step rounded to a float (the gap search, managed and in the Burst job; #565 round 5).
        /// </summary>
        public static float GapBehind(float leaderDistance, float leaderLength, float distance)
        {
            float back = (float)(leaderDistance - leaderLength);
            return (float)(back - distance);
        }

        /// <summary>a + b rounded to a float: one step of the gap search (metres ahead, a line's stopping gap).</summary>
        public static float Plus(float a, float b) => (float)(a + b);

        /// <summary>a - b rounded to a float: one step of the gap search.</summary>
        public static float Minus(float a, float b) => (float)(a - b);

        /// <summary>2 √(accel × decel), each step rounded to a float (<see cref="IdmInput.Braking"/>).</summary>
        public static float Braking(float accel, float decel)
        {
            float product = (float)(accel * decel);
            float root = (float)System.Math.Sqrt(product); // correctly rounded in double, so correctly rounded as a float too
            return (float)(2f * root);
        }
    }
}
