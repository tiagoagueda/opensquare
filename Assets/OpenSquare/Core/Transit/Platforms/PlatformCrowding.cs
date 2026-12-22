using System;

namespace OpenSquare.Core.Transit
{
    /// <summary>Where a rider who comes to a platform waits (#1399, A14).</summary>
    public enum WaitingPlace : byte
    {
        /// <summary>On the platform.</summary>
        Platform,
        /// <summary>The platform is full: in the station's concourse.</summary>
        Concourse,
        /// <summary>Nowhere to wait: they leave.</summary>
        Leave,
    }

    /// <summary>
    /// Crowding on a drawn platform (#1399, plan decision A14): how many people the platform holds from its area and the
    /// bands in <see cref="CrowdingRules"/>, the band and the slower boarding for a number waiting, and where an extra
    /// rider goes. Unity-free. 35 % of the waiting stand on the busiest 25 % of the platform (near the stairs), so that
    /// stretch sets the density (<see cref="CrowdingRules.BusiestSpace"/>). An area of 0 or less means "no limit": an old
    /// station's legacy platform, or a stop that is not a platform, behaves as before.
    /// </summary>
    public static class PlatformCrowding
    {
        /// <summary>
        /// The area people wait on, m²: the platform's length times its width less the danger zone along the edge (nobody
        /// waits there). Width is the mean of the platform's width and end width where it tapers (end width 0: none).
        /// </summary>
        public static float WaitingArea(float length, float width, float endWidth, float dangerZone)
        {
            float mean = endWidth > 0f ? (width + endWidth) * 0.5f : width;
            return Math.Max(0f, length) * Math.Max(0f, mean - Math.Max(0f, dangerZone));
        }

        /// <summary>
        /// The most people who can wait on <paramref name="area"/> m² before the busiest stretch drops below the "full"
        /// space (0.28 m² a person): past it nobody more goes onto the platform. <see cref="int.MaxValue"/> for no area.
        /// </summary>
        public static int Capacity(float area, CrowdingRules rules)
        {
            if (area <= 0f || float.IsNaN(area)) return int.MaxValue;
            float busy = rules.BusyShare * rules.Full > 0f ? area * rules.BusyLength / (rules.BusyShare * rules.Full) : float.PositiveInfinity;
            float rest = (1f - rules.BusyShare) * rules.Full > 0f ? area * (1f - rules.BusyLength) / ((1f - rules.BusyShare) * rules.Full) : float.PositiveInfinity;
            float most = Math.Min(busy, rest);
            return float.IsInfinity(most) || most >= int.MaxValue ? int.MaxValue : Math.Max(0, (int)Math.Floor(most + 1e-4f));
        }

        /// <summary>The band for <paramref name="people"/> waiting on <paramref name="area"/> m²; Comfortable without an area.</summary>
        public static CrowdingBand Band(float area, int people, CrowdingRules rules)
        {
            if (area <= 0f || people <= 0) return CrowdingBand.Comfortable;
            return rules.Band(rules.BusiestSpace(area, people));
        }

        /// <summary>Seconds each boarding takes longer at this crowding (the band's extra, from the rules).</summary>
        public static float ExtraBoardingSeconds(float area, int people, CrowdingRules rules) => rules.ExtraBoardingSeconds(Band(area, people, rules));

        /// <summary>
        /// Where <paramref name="count"/> more people go when <paramref name="onPlatform"/> already wait on the platform
        /// (<paramref name="capacity"/>, from <see cref="Capacity"/>) and <paramref name="inConcourse"/> in the concourse
        /// (<paramref name="concourseCapacity"/>; 0 when the station has none). The platform first; people are not split.
        /// </summary>
        public static WaitingPlace Place(int capacity, int onPlatform, int concourseCapacity, int inConcourse, int count)
        {
            if (capacity == int.MaxValue || (long)onPlatform + count <= capacity) return WaitingPlace.Platform;
            return concourseCapacity > 0 && (long)inConcourse + count <= concourseCapacity ? WaitingPlace.Concourse : WaitingPlace.Leave;
        }

        /// <summary>
        /// Splits everyone waiting at a platform into those on it and those in the concourse: the platform fills first.
        /// </summary>
        public static (int platform, int concourse) Split(int waiting, int capacity)
        {
            if (capacity == int.MaxValue || waiting <= capacity) return (waiting, 0);
            return (Math.Max(0, capacity), waiting - Math.Max(0, capacity));
        }
    }
}
