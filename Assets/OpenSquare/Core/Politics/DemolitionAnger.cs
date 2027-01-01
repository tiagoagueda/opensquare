using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// How the neighbours take it when the city pulls down a building in use
    /// (issue #1792): a local story against the mayor's party, stronger the
    /// more people lose their home or their work there, that fades over
    /// <see cref="DecayDays"/>. Several on one day in one neighbourhood are one
    /// story that grows, so clearing a block does not fill the news. The story
    /// is ordinary news, saved with it.
    /// </summary>
    public static class DemolitionAnger
    {
        /// <summary>How far it is felt, metres.</summary>
        public const int RadiusM = 300;

        public const int DecayDays = 120;

        /// <summary>The story's weight at least and at most, as <see cref="NewsItem.Sentiment"/> (below zero there).</summary>
        public const int Least = 1_000, Most = 8_000;

        [Localised]
        internal const string Headline = "Neighbours are angry: homes and businesses near them were pulled down";

        /// <summary>How strongly a neighbourhood takes the loss of this many households' homes and jobs.</summary>
        public static int Weight(int households, int jobs) =>
            (int)Math.Min(Most, Least + Math.Max(0L, households) * 250 + Math.Max(0L, jobs) * 40);

        /// <summary>The neighbours of a building in use at <paramref name="at"/> react to its demolition; the story, or null with no politics running.</summary>
        public static NewsItem React(PoliticsWorld w, MapPoint at, int households, int jobs)
        {
            if (w == null) return null;
            int weight = Weight(households, jobs);
            for (int i = w.News.Items.Count - 1; i >= 0; i--)
            {
                NewsItem n = w.News.Items[i];
                if (n.Day != w.Day) break;
                if (n.Headline != Headline || n.PartyId != w.MayorPartyId || n.Location.DistanceTo(at) > RadiusM) continue;
                n.Sentiment = -Math.Min(Most, -n.Sentiment + weight);
                return n;
            }

            return w.News.Publish(new NewsItem
            {
                Day = w.Day,
                Kind = NewsKind.Protest,
                Headline = Headline,
                PartyId = w.MayorPartyId,
                Sentiment = -weight,
                HasLocation = true,
                Location = at,
                RadiusM = RadiusM,
                DecayDays = DecayDays,
                Importance = 1,
            });
        }
    }
}
