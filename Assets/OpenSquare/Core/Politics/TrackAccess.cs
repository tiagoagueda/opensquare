using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// Track access on a main-line leg that runs through companies' own tunnels (issue #1414): each owner is due the
    /// charge for the kilometres in its tunnel, a company's trains pay nothing in its own, and the rest of the leg is
    /// charged as on any main line. What is due is in whole cents, worked out once: the payer is charged and the owner
    /// is paid the same figure.
    /// </summary>
    public sealed class TrackAccess
    {
        /// <summary>What each tunnel's owner is due, by its transit operator's id, in id order.</summary>
        public readonly List<(string owner, long cents)> Due = new List<(string, long)>();

        /// <summary>The kilometres charged as on any main line: outside companies' tunnels, or in one whose owner keeps no books.</summary>
        public double OpenKm;

        /// <summary>What the train's operator pays the tunnels' owners together, cents.</summary>
        public long DueCents
        {
            get
            {
                long sum = 0;
                foreach ((string _, long cents) in Due) sum += cents;
                return sum;
            }
        }

        /// <summary>
        /// The share of a way's metres that is in each owner's tunnel, 0 to 1, by the owner's transit operator's id.
        /// <paramref name="way"/> is the way in pieces: each one's owner (null for none) and its metres.
        /// </summary>
        public static SortedDictionary<string, double> Shares(IEnumerable<(string owner, double metres)> way)
        {
            var shares = new SortedDictionary<string, double>(StringComparer.Ordinal);
            double all = 0;
            foreach ((string owner, double metres) in way)
            {
                if (metres <= 0) continue;
                all += metres;
                if (string.IsNullOrEmpty(owner)) continue;
                shares.TryGetValue(owner, out double sum);
                shares[owner] = sum + metres;
            }

            foreach (string owner in new List<string>(shares.Keys)) shares[owner] = Math.Min(1.0, shares[owner] / all);
            return shares;
        }

        /// <summary>
        /// The charge for a leg of <paramref name="km"/> train-km, <paramref name="kmOnMap"/> of them on the map, run by
        /// operator <paramref name="payer"/> at <paramref name="centsPerKm"/>. <paramref name="shares"/> are of the way on the
        /// map (<see cref="Shares"/>; null for no tunnel). <paramref name="companyOf"/> names the company that owns an
        /// operator, or null.
        /// </summary>
        public static TrackAccess Of(double km, double kmOnMap, IReadOnlyDictionary<string, double> shares, string payer, long centsPerKm,
            Func<string, string> companyOf)
        {
            var a = new TrackAccess { OpenKm = Math.Max(0, km) };
            if (shares == null || kmOnMap <= 0) return a;
            string own = companyOf(payer);
            foreach (KeyValuePair<string, double> s in shares)
            {
                string company = companyOf(s.Key);
                if (company == null) continue; // nobody to pay: as on any main line
                double inside = kmOnMap * s.Value;
                a.OpenKm = Math.Max(0, a.OpenKm - inside);
                if (s.Key == payer || company == own) continue;
                long cents = (long)Math.Round(centsPerKm * inside);
                if (cents > 0) a.Due.Add((s.Key, cents));
            }

            return a;
        }
    }
}
