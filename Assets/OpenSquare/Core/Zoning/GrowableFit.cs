using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Zoning
{
    /// <summary>Why a building model cannot stand on a plot (issue #707); <see cref="None"/> when it can.</summary>
    public enum GrowableRefusal : byte
    {
        None = 0,

        /// <summary>Not a model that grows: a landmark, a prop, a service building.</summary>
        NotGrowable,

        /// <summary>Not made for the zone's kind of land.</summary>
        WrongZone,
        TooWide,
        TooDeep,
        TooTall,

        /// <summary>Covers more of the plot than the zone allows.</summary>
        CoversTooMuch,

        /// <summary>More floor area than the zone allows on the plot.</summary>
        TooMuchFloor,

        /// <summary>Less than a quarter of the floor area the zone allows.</summary>
        TooLittleFloor,

        /// <summary>Its homes and businesses are not the mix the zone allows.</summary>
        WrongUses,

        /// <summary>Its parking has no room on the plot or under it.</summary>
        NoParking,

        /// <summary>A corner or end-of-row model on a plot that is neither.</summary>
        WrongPlaceInRow,

        /// <summary>The calendar, or the game's world regions, do not offer it today.</summary>
        NotOffered,

        /// <summary>The ground is too steep for it, or something over or under the plot is in its way.</summary>
        NoRoom,

        /// <summary>Homes where an airport is too loud for new ones (#1422).</summary>
        TooLoud,

        /// <summary>The plot lies inside an airport's grounds (#1728).</summary>
        AirportGround,
    }

    /// <summary>
    /// Whether a package model of a given size fits a plot under its zone's
    /// rules, in plain numbers: the test zoning grows by
    /// (<c>PackBuildings.TryFit</c>), which says why not when a player chose
    /// the model (issue #707). Unity-free, so it is tested in .NET.
    /// </summary>
    public static class GrowableFit
    {
        /// <summary>Metres and square metres a model may be over a limit: rounding, not room.</summary>
        public const float Tolerance = 0.01f;

        /// <summary>How far a use's share of the floor may be outside the zone's.</summary>
        public const float ShareTolerance = 0.001f;

        /// <summary>What the zone leaves free on a plot.</summary>
        public readonly struct Room
        {
            /// <summary>Inside the setbacks, metres.</summary>
            public readonly float Width, Depth;
            public readonly float MaxHeight;

            /// <summary>The whole plot, m2, and the zone's limits on it.</summary>
            public readonly float PlotArea, MaxSiteCoverage, MaxFloorAreaRatio;

            public Room(float width, float depth, float maxHeight, float plotArea, float maxSiteCoverage, float maxFloorAreaRatio)
            {
                Width = width;
                Depth = depth;
                MaxHeight = maxHeight;
                PlotArea = plotArea;
                MaxSiteCoverage = maxSiteCoverage;
                MaxFloorAreaRatio = maxFloorAreaRatio;
            }
        }

        /// <summary>A model of this size against the room there is; <paramref name="minUse"/> is the least share of the floor area allowed it must use.</summary>
        public static GrowableRefusal Size(float width, float depth, float height, int storeys, in Room room, float minUse)
        {
            if (!(width > 0f) || !(depth > 0f) || !(height > 0f)) return GrowableRefusal.NotGrowable;
            if (width > room.Width + Tolerance) return GrowableRefusal.TooWide;
            if (depth > room.Depth + Tolerance) return GrowableRefusal.TooDeep;
            if (height > room.MaxHeight + Tolerance) return GrowableRefusal.TooTall;
            float footprint = width * depth;
            if (footprint > room.MaxSiteCoverage * room.PlotArea + Tolerance) return GrowableRefusal.CoversTooMuch;
            float floor = footprint * Math.Max(1, storeys);
            float allowed = room.MaxFloorAreaRatio * room.PlotArea;
            if (floor > allowed + Tolerance) return GrowableRefusal.TooMuchFloor;
            return floor < allowed * minUse ? GrowableRefusal.TooLittleFloor : GrowableRefusal.None;
        }

        /// <summary>
        /// The floor area of each use against the zone's least and most share of it, 0 to 1
        /// (0 and 0 for a use the zone does not allow); the three arrays go by the same uses.
        /// </summary>
        public static GrowableRefusal Uses(float[] area, float floorArea, float[] least, float[] most)
        {
            for (int u = 0; u < area.Length; u++)
            {
                float share = area[u] / floorArea;
                if (share < least[u] - ShareTolerance || share > most[u] + ShareTolerance) return GrowableRefusal.WrongUses;
            }

            return GrowableRefusal.None;
        }

        /// <summary>The reason as a player reads it (marked for translation), or null for <see cref="GrowableRefusal.None"/>.</summary>
        public static string Text(GrowableRefusal refusal) => refusal switch
        {
            GrowableRefusal.None => null,
            // TRANSLATORS: Why a building the player chose cannot be put on a plot; so are the next ones
            GrowableRefusal.NotGrowable => Translations.Mark("This building does not grow on zoned land."),
            GrowableRefusal.WrongZone => Translations.Mark("This building is not made for this zone."),
            GrowableRefusal.TooWide => Translations.Mark("The plot is too narrow for this building."),
            GrowableRefusal.TooDeep => Translations.Mark("The plot is not deep enough for this building."),
            GrowableRefusal.TooTall => Translations.Mark("This building is taller than the zone or the height limits allow here."),
            GrowableRefusal.CoversTooMuch => Translations.Mark("This building would cover more of the plot than the zone allows."),
            GrowableRefusal.TooMuchFloor => Translations.Mark("This building has more floor area than the zone allows on this plot."),
            GrowableRefusal.TooLittleFloor => Translations.Mark("This building is too small for what the zone is planned for here."),
            GrowableRefusal.WrongUses => Translations.Mark("The zone does not allow this building's mix of homes and businesses."),
            GrowableRefusal.NoParking => Translations.Mark("There is no room for the parking this building needs."),
            GrowableRefusal.WrongPlaceInRow => Translations.Mark("This building goes at another place in the row: a corner, an end or between neighbours."),
            GrowableRefusal.NotOffered => Translations.Mark("This building is not offered at this date or in this game's regions."),
            // TRANSLATORS: Also on the card by the cursor, where land inside an airport's grounds is zoned or a plot there is pointed at
            GrowableRefusal.AirportGround => Translations.Mark("Nothing new is built inside an airport's grounds."),
            GrowableRefusal.TooLoud => Translations.Mark("The airport is too loud here for new homes."),
            _ => Translations.Mark("The ground is too steep, or something above or below is in the way."),
        };
    }
}
