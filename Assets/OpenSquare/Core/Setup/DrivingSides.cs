using System;

namespace OpenSquare.Core.Setup
{
    /// <summary>The side asked for on an area or a piece of road or track (issue #1729): the map's own, one of the two, or the other than the map's.</summary>
    public enum DrivingSide : byte
    {
        Default,
        Right,
        Left,
        Reverse,
    }

    /// <summary>
    /// The sides an administrative area asks for, per kind of network as the map's (<see cref="TrafficSides"/>; issue #1729):
    /// what is built in the area is laid out for them. All default: as the map.
    /// </summary>
    [Serializable]
    public struct DrivingSides : IEquatable<DrivingSides>
    {
        public DrivingSide Road;
        public DrivingSide HeavyRail;
        public DrivingSide LightRail;
        public DrivingSide Tram;
        public DrivingSide Metro;

        public readonly bool IsDefault => Equals(default);

        /// <summary>The same for every kind of network.</summary>
        public static DrivingSides All(DrivingSide side) =>
            new DrivingSides { Road = side, HeavyRail = side, LightRail = side, Tram = side, Metro = side };

        /// <summary>The sides in force where the map has <paramref name="map"/>.</summary>
        public readonly TrafficSides Over(TrafficSides map) => new TrafficSides
        {
            Road = Over(Road, map.Road),
            HeavyRail = Over(HeavyRail, map.HeavyRail),
            LightRail = Over(LightRail, map.LightRail),
            Tram = Over(Tram, map.Tram),
            Metro = Over(Metro, map.Metro),
        };

        /// <summary>One side in force where the map has <paramref name="map"/>.</summary>
        public static TrafficSide Over(DrivingSide asked, TrafficSide map) => asked switch
        {
            DrivingSide.Right => TrafficSide.Right,
            DrivingSide.Left => TrafficSide.Left,
            DrivingSide.Reverse => map == TrafficSide.Left ? TrafficSide.Right : TrafficSide.Left,
            _ => map,
        };

        public readonly bool Equals(DrivingSides o) =>
            Road == o.Road && HeavyRail == o.HeavyRail && LightRail == o.LightRail && Tram == o.Tram && Metro == o.Metro;

        public override readonly bool Equals(object obj) => obj is DrivingSides o && Equals(o);

        public override readonly int GetHashCode() =>
            (int)Road | (int)HeavyRail << 2 | (int)LightRail << 4 | (int)Tram << 6 | (int)Metro << 8;
    }
}
