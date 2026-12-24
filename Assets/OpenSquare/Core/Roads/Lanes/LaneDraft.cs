using System;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// A built road's lanes being changed in place (issue #733): the lanes as
    /// built, the lanes as the player has them so far, and what rebuilding the
    /// road with them would cost. The road's card (its Lanes page) keeps one
    /// per road; nothing changes on the map until the player rebuilds, which
    /// sends the draft as a <c>SetCrossSectionCommand</c>.
    /// </summary>
    public sealed class LaneDraft
    {
        /// <summary>The road's lanes as built (a copy).</summary>
        public CrossSection Built { get; private set; }

        /// <summary>The lanes as the player has them now (a copy of <see cref="Built"/> until changed).</summary>
        public CrossSection Draft { get; private set; }

        /// <summary>The road's length, metres, for the price.</summary>
        public double Metres { get; private set; }

        public LaneDraft(CrossSection built, double metres)
        {
            Reset(built, metres);
        }

        /// <summary>Whether the draft differs from what is built.</summary>
        public bool Changed => Built != null && Draft != null && !Same(Built, Draft);

        /// <summary>
        /// Starts again from the road as built: the first time, after the road
        /// was rebuilt, or when the player asks.
        /// </summary>
        public void Reset(CrossSection built, double metres)
        {
            Built = built?.Clone();
            Draft = built?.Clone();
            Metres = Math.Max(0.0, metres);
        }

        /// <summary>Back to the road as built, keeping its length.</summary>
        public void Reset() => Reset(Built, Metres);

        /// <summary>
        /// The road was rebuilt or changed by someone else: takes the new lanes
        /// as built. A draft not yet changed follows them; a changed one is kept.
        /// </summary>
        public void Follow(CrossSection built, double metres)
        {
            if (built == null) return;
            bool changed = Changed;
            // A changed draft whose gauge the player left alone takes the new one, or rebuilding would put the old gauge back (#1314).
            int gauge = changed && RailSections.ChangesGauge(Built, built) && RailSections.SameGauges(Built, Draft) ? built.TrackGaugeMm : Rail.TrackGauges.Unset;
            Built = built.Clone();
            Metres = Math.Max(0.0, metres);
            if (!changed || Draft == null) Draft = built.Clone();
            else if (Rail.TrackGauges.IsSet(gauge)) Draft = Draft.WithTrackGauge(gauge);
        }

        /// <summary>
        /// Applies a change, tidied as the lane editor tidies (wires and lines
        /// that no longer fit); false, and no change, when the result would
        /// leave the road unusable.
        /// </summary>
        public bool Edit(Func<CrossSection, CrossSection> change)
        {
            if (change == null || Draft == null) return false;
            CrossSection next = change(Draft.Clone())?.Tidy();
            if (next == null || next.Validate().Count > 0) return false;
            Draft = next;
            return true;
        }

        /// <summary>What the owner pays to rebuild the road with the draft (paving and supplements), in cents; 0 when unchanged.</summary>
        public long PriceCents => Changed ? RoadCosts.Upgrade(Built, Draft, Metres).Total : 0;

        /// <summary>Whether the draft would widen the road: the ground beside it is graded too, at a price of its own.</summary>
        public bool Widens => Changed && Draft.TotalWidth > Built.TotalWidth + 1e-3f;

        /// <summary>Two cross-sections with the same strips (type, direction, width, surface, markings), wires, lines under them, kerb layouts (#585), centre line (#1139), return rail (#1150) and track gauges (#1314).</summary>
        public static bool Same(CrossSection a, CrossSection b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Lanes.Count != b.Lanes.Count || a.Modules.Count != b.Modules.Count || a.Overhead != b.Overhead) return false;
            if (!a.Kerb.Equals(b.Kerb) || a.KerbPerSide != b.KerbPerSide || !a.LeftKerb.Equals(b.LeftKerb)) return false;
            if (a.EdgeLine != b.EdgeLine) return false; // #1406
            if (a.CentreLine != b.CentreLine || a.HasReturnRail != b.HasReturnRail) return false; // #1139, #1150
            if (a.ThirdRailSideChoice != b.ThirdRailSideChoice || a.ThirdRailContactChoice != b.ThirdRailContactChoice) return false; // #1177
            if (!RailSections.SameGauges(a, b)) return false; // #1314
            for (int i = 0; i < a.Lanes.Count; i++)
            {
                if (!a.Lanes[i].Equals(b.Lanes[i])) return false;
            }

            for (int i = 0; i < a.Modules.Count; i++)
            {
                if (!a.Modules[i].Equals(b.Modules[i])) return false;
            }

            return true;
        }
    }
}
