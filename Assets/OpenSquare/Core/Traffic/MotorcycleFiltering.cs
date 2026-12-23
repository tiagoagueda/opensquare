using System;

namespace OpenSquare.Core.Traffic
{
    /// <summary>
    /// How motorcycles filter between two queues the same way (issue #935; see docs/design/TRAFFIC.md,
    /// "Motorcycles"): not at all, or past traffic going no faster than <see cref="UpToKmh"/>, themselves
    /// no more than <see cref="DifferenceKmh"/> faster than it. From the ruleset's
    /// <c>traffic.motorcycle_filtering</c>, by country (<see cref="MotorcycleRules.Filtering"/>).
    /// </summary>
    public readonly struct FilteringRule : IEquatable<FilteringRule>
    {
        /// <summary>Traffic slower than this counts as stopped, km/h: a queue creeping up to its line.</summary>
        public const int StoppedKmh = 5;

        /// <summary>The speed difference where a rule gives none, km/h.</summary>
        public const int UsualDifferenceKmh = 20;

        /// <summary>The fastest traffic a rule may let motorcycles filter past, km/h.</summary>
        public const int MostKmh = 130;

        /// <summary>Whether motorcycles filter at all.</summary>
        public readonly bool Allowed;

        /// <summary>The fastest traffic they pass, km/h.</summary>
        public readonly int UpToKmh;

        /// <summary>How much faster than that traffic they ride, km/h.</summary>
        public readonly int DifferenceKmh;

        FilteringRule(int upToKmh, int differenceKmh)
        {
            Allowed = true;
            UpToKmh = Math.Clamp(upToKmh, StoppedKmh, MostKmh);
            DifferenceKmh = Math.Clamp(differenceKmh, 5, 50);
        }

        /// <summary>No filtering: a motorcycle keeps its place in the queue like a car.</summary>
        public static FilteringRule None => default;

        /// <summary>Past stopped traffic only.</summary>
        public static FilteringRule Stopped => new FilteringRule(StoppedKmh, UsualDifferenceKmh);

        /// <summary>Past traffic going up to <paramref name="upToKmh"/>.</summary>
        public static FilteringRule UpTo(int upToKmh, int differenceKmh = UsualDifferenceKmh) => new FilteringRule(upToKmh, differenceKmh);

        public bool Equals(FilteringRule o) => Allowed == o.Allowed && UpToKmh == o.UpToKmh && DifferenceKmh == o.DifferenceKmh;
        public override bool Equals(object obj) => obj is FilteringRule o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Allowed, UpToKmh, DifferenceKmh);

        public override string ToString() => !Allowed ? "none" : $"up to {UpToKmh} km/h, {DifferenceKmh} km/h faster";
    }

    /// <summary>
    /// The arithmetic of filtering (issue #935). Everything follows from where two vehicles are on their
    /// lane and how fast they go, so nothing about a pass is kept or saved. Metres and metres a second;
    /// a vehicle's place is its front.
    /// </summary>
    public static class MotorcycleFiltering
    {
        /// <summary>A pass under way goes on until the traffic is this much faster than a pass may start past, so it does not stop and start.</summary>
        public const float Hysteresis = 2f;

        /// <summary>The slowdown of a motorcycle that drops back into the queue from beside a vehicle, m/s².</summary>
        public const float DropBack = 1.5f;

        /// <summary>How much slower than the vehicle beside it a motorcycle dropping back rides, m/s.</summary>
        public const float DropBackDifference = 1.5f;

        /// <summary>The hardest a driver brakes for a motorcycle that has just come in ahead and is no slower, m/s².</summary>
        public const float EaseOff = 2f;

        /// <summary>How far ahead a motorcycle looks past the vehicles it filters by, metres.</summary>
        public const float LookAhead = 60f;

        /// <summary>Whether two vehicles on one lane are beside each other: the one behind (by its tail) has its front past the other's tail.</summary>
        public static bool Beside(float frontOfBehind, float tailOfAhead) => frontOfBehind > tailOfAhead;

        /// <summary>Whether a motorcycle may pass a vehicle going <paramref name="speed"/>; <paramref name="beside"/> when it is beside it already.</summary>
        public static bool MayPass(in FilteringRule rule, float speed, bool beside) =>
            rule.Allowed && speed <= rule.UpToKmh / 3.6f + (beside ? Hysteresis : 0f);

        /// <summary>The fastest a motorcycle rides past a vehicle going <paramref name="speed"/>.</summary>
        public static float PassingSpeed(in FilteringRule rule, float speed) => speed + rule.DifferenceKmh / 3.6f;

        /// <summary>Whether a vehicle whose tail is at <paramref name="tail"/> has come level with the one ahead of it in the queue, and takes its place there.</summary>
        public static bool TakesPlace(float tail, float tailOfAhead) => tail > tailOfAhead;
    }
}
