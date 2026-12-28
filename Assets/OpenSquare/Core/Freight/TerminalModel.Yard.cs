using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Freight
{
    /// <summary>A terminal that sorts wagons (#1364): a yard of arrival, sorting and departure tracks, with or without loading places.</summary>
    public sealed partial class TerminalModel
    {
        /// <summary>It is found by a track of its own (<see cref="YardTracks.NewYards"/>), so it needs no part.</summary>
        public bool Yard;

        /// <summary>The player's switch: single wagons are sorted there. A saved choice, never read off its tracks: a goods terminal has arrival and departure tracks for its trains to wait on.</summary>
        public bool Sorts;

        /// <summary>An arrival track reaches a running line.</summary>
        public bool ArrivalsConnected;

        /// <summary>A sorting yard and nothing else: no goods change to the road there.</summary>
        public bool IsYard => Yard && Places.Count == 0;

        /// <summary>A yard that is switched off: nobody works there, and its hump and brakes are out of use.</summary>
        public bool YardIdle => IsYard && !Sorts;

        /// <summary>Whether its tracks can sort wagons: one they come in on, and one to sort them onto.</summary>
        public bool CanSort => WholeTracks(FreightTrackRole.Arrival) > 0 && WholeTracks(FreightTrackRole.Departure) + WholeTracks(FreightTrackRole.Bowl) > 0;

        /// <summary>What it needs before wagons can be sorted there, English, translated when shown; null when nothing.</summary>
        public string SortingMissing => !CanSort ? NoSorting : !ArrivalsConnected ? YardNotConnected : NeedsConnection ? NoConnection : null;

        /// <summary>Its tracks with a role, each once however many pieces it is cut into.</summary>
        internal int WholeTracks(FreightTrackRole role)
        {
            int tracks = 0;
            for (int i = 0; i < Tracks.Count; i++)
            {
                if (Tracks[i].Role != role) continue;
                bool counted = false;
                for (int j = 0; Tracks[i].Track != 0 && !counted && j < i; j++) counted = Tracks[j].Role == role && Tracks[j].Track == Tracks[i].Track;
                if (!counted) tracks++;
            }

            return tracks;
        }

        // TRANSLATORS: what a railway yard still needs before wagons are sorted there: a track where trains come in, and tracks for the wagons sorted by destination or for the trains made of them.
        public static readonly string NoSorting = Translations.Mark("It needs an arrival track, and a sorting or departure track");
        // TRANSLATORS: what a railway yard where wagons are sorted still needs before it opens: its tracks must join a railway line.
        static readonly string YardNotConnected = Translations.Mark("Its arrival tracks do not reach a railway line");
    }
}
