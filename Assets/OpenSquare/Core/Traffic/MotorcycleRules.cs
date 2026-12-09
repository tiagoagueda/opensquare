namespace OpenSquare.Core.Traffic
{
    /// <summary>
    /// Who rides a motorcycle (issue #926; see docs/design/TRAFFIC.md, "Motorcycles"). The ruleset's
    /// <c>traffic.motorcycle_share</c> gives the share of the people who drive that ride a motorcycle
    /// or moped instead of a car: none in most of Europe's rulesets, most of them in Hanoi or Taipei.
    /// Which people do is fixed by their household and their own id, so the same person always rides
    /// the same vehicle and every machine picks alike. Set from the ruleset in force
    /// (<see cref="SharePermille"/>); 0, no one, before a game starts and in tests, so a city with no
    /// share runs as it did before motorcycles.
    /// </summary>
    public static class MotorcycleRules
    {
        /// <summary>The share of drivers that ride a motorcycle, in thousandths (0 to 1000), from the ruleset in force.</summary>
        public static int SharePermille { get; set; }

        /// <summary>Whether the person <paramref name="person"/> of household <paramref name="household"/> rides a motorcycle when the share is <paramref name="sharePermille"/>.</summary>
        public static bool Rides(int sharePermille, uint household, ulong person)
        {
            if (sharePermille <= 0)
            {
                return false;
            }

            if (sharePermille >= 1000)
            {
                return true;
            }

            ulong z = (household * 0x9E3779B97F4A7C15UL) ^ (person + 0xD1B54A32D192ED03UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (int)(z % 1000UL) < sharePermille;
        }

        /// <summary><see cref="Rides(int, uint, ulong)"/> with the ruleset's share in force.</summary>
        public static bool Rides(uint household, ulong person) => Rides(SharePermille, household, person);
    }
}
