namespace OpenSquare.Core.People
{
    /// <summary>How one notice of a disaster stands against the warning it belongs to (<see cref="NoticePlacement.Judge"/>).</summary>
    public enum NoticePlacementVerdict : byte
    {
        /// <summary>Within <see cref="EvacuationNotices.SamePlaceM"/> of the warning, and offers Evacuate (or Lift): as it should be.</summary>
        NearWithButton,

        /// <summary>Farther than that, and offers no Evacuate for the warning: allowed, as the button would be at the wrong place.</summary>
        FarWithoutButton,

        /// <summary>Within reach of the warning but with no Evacuate: a fault.</summary>
        NearWithoutButton,

        /// <summary>Farther than that yet offering Evacuate for the warning: a fault.</summary>
        FarWithButton,
    }

    /// <summary>The rule of issue #829 (from #615) for a disaster's notices: within 50 m of their warning, or no Evacuate button. Pure.</summary>
    public static class NoticePlacement
    {
        public static NoticePlacementVerdict Judge(float distanceM, bool offersForWarning)
        {
            bool near = distanceM <= EvacuationNotices.SamePlaceM;
            if (near) return offersForWarning ? NoticePlacementVerdict.NearWithButton : NoticePlacementVerdict.NearWithoutButton;
            return offersForWarning ? NoticePlacementVerdict.FarWithButton : NoticePlacementVerdict.FarWithoutButton;
        }

        /// <summary>Whether the verdict is one the rule allows.</summary>
        public static bool Allowed(NoticePlacementVerdict v) => v == NoticePlacementVerdict.NearWithButton || v == NoticePlacementVerdict.FarWithoutButton;
    }
}
