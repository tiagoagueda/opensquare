using System;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Where a drawn street stop's boarding stands across its street (#1401, C2: one layout for trams and buses). Saved as a
    /// byte: append only.
    /// </summary>
    public enum StreetStopLayout : byte
    {
        /// <summary>At the kerb: the pavement is the platform (a tram stop with traffic lanes between it and the track: C1's kerbside stop, traffic held while doors are open).</summary>
        Kerbside,
        /// <summary>A boarding cape: the pavement brought out to the track, taking the lanes between (C1).</summary>
        Cape,
        /// <summary>An island in the carriageway beside the lane or track it serves, between it and the traffic lanes (T2).</summary>
        Island,
        /// <summary>A platform on a median, used from one side or both (C10: at least 2.0 m when from both).</summary>
        Median,
    }

    /// <summary>Who stops at a drawn street stop (#1401): buses, trams or both. Saved as a byte: append only.</summary>
    [Flags]
    public enum StreetStopServes : byte
    {
        None = 0,
        Buses = 1,
        Trams = 2,
    }

    /// <summary>What a drawn street stop has besides its place (#1401). Saved as a byte: append only.</summary>
    [Flags]
    public enum StreetStopFlags : byte
    {
        None = 0,
        /// <summary>
        /// It has step-free boarding: a raised kerb or platform with its ramps and crossing (set by the island and kerbside
        /// stops of T2 and T3, #1402, #1403). Without it a street stop is not step-free (C11, #1401: "not step-free until T2/T3
        /// give it step-free boarding").
        /// </summary>
        StepFreeBoarding = 1,
        /// <summary>Its pole stands under a shelter (the shelter part, not a pole).</summary>
        Shelter = 2,
        /// <summary>Ticket validators stand on it, one a berth (#1557): lines that check fares at the stop check their riders here.</summary>
        Validators = 4,
    }

    /// <summary>The words and mappings of street stops (#1401).</summary>
    public static class StreetStopLayouts
    {
        /// <summary>The layout a tram stop's form (#1262, <see cref="TramStops.Layout(CrossSection, Setup.TrafficSide, Setup.TrafficSide, float, out TramStopLayout)"/>) stands for.</summary>
        public static StreetStopLayout Of(TramStopForm form) => form switch
        {
            TramStopForm.Cape => StreetStopLayout.Cape,
            TramStopForm.SideIsland => StreetStopLayout.Island,
            TramStopForm.CentralPlatform => StreetStopLayout.Median,
            _ => StreetStopLayout.Kerbside,
        };

        /// <summary>Whether a saved byte is a layout this game knows.</summary>
        public static bool IsKnown(byte layout) => layout <= (byte)StreetStopLayout.Median;

        /// <summary>The platform kind a stop's widths, heights and boarding are judged as (A15, A5): a bus's or a tram's.</summary>
        public static PlatformKind KindOf(StreetStopServes serves) => (serves & StreetStopServes.Trams) != 0 ? PlatformKind.Tram : PlatformKind.Bus;

        /// <summary>Whether the platform stands in the carriageway (an island or a median), so people cross lanes to reach it (T2's crossing).</summary>
        public static bool InTheCarriageway(StreetStopLayout layout) => layout == StreetStopLayout.Island || layout == StreetStopLayout.Median;

        /// <summary>A layout's name, translated (the street stop tool's card, the stop's card).</summary>
        public static string Name(StreetStopLayout layout) => layout switch
        {
            // TRANSLATORS: A kind of street stop (#1401): the pavement brought out to the tram track.
            StreetStopLayout.Cape => Localization.Translations.T("Boarding cape"),
            // TRANSLATORS: A kind of street stop (#1401): a raised island in the street beside the track or lane.
            StreetStopLayout.Island => Localization.Translations.T("Island stop"),
            // TRANSLATORS: A kind of street stop (#1401): a platform on the street's median.
            StreetStopLayout.Median => Localization.Translations.T("Stop on the median"),
            // TRANSLATORS: A kind of street stop (#1401): at the kerb, the pavement as its platform.
            _ => Localization.Translations.T("Kerbside stop"),
        };
    }
}
