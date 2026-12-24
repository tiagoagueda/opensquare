namespace OpenSquare.Core.People
{
    /// <summary>
    /// The draws of the citizens' news (issues #759, #789): splitmix64 of the
    /// world seed and two numbers, the same on every machine and apart from the
    /// simulation's own random streams, so telling news changes no result.
    /// </summary>
    public static class NewsDraw
    {
        public static uint Of(uint worldSeed, long a, ulong b)
        {
            ulong z = Mix(((ulong)worldSeed << 32) ^ (ulong)a);
            return (uint)(Mix(z ^ b) >> 16);
        }

        static ulong Mix(ulong z)
        {
            z += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}
