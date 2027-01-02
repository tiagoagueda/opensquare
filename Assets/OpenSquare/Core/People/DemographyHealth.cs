using Unity.Mathematics;

namespace OpenSquare.Core.People
{
    /// <summary>What health does to the chance of dying: the part of <see cref="Demography"/> that needs no world, so the .NET tests can check the life tables with it.</summary>
    public static partial class Demography
    {
        /// <summary>
        /// How much a person's health changes their chance of dying, in percent:
        /// 100 at the health expected for their age, more when sicker.
        /// </summary>
        public static int HealthMortalityPercent(int health, int age)
        {
            int expected = ExpectedHealth(age);
            return math.clamp(100 + (expected - health) * 4, 40, 400);
        }

        /// <summary>Typical health for an age: high in youth, falling slowly after 50.</summary>
        public static int ExpectedHealth(int age) =>
            age < 50 ? 90 : math.max(30, 90 - (age - 50) * 3 / 2);

        /// <summary>Scales a threshold by a percentage without overflowing.</summary>
        public static uint Scale(uint threshold, int percent) =>
            (uint)math.min((ulong)threshold * (ulong)math.max(0, percent) / 100ul, uint.MaxValue);
    }
}
