using System;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The road users a lane can be signed for (issue #926): motorcycles only, buses
    /// only, no lorries. A lane carries these in <c>LaneSpec.Vehicles</c>, within
    /// those its kind allows (<see cref="LaneRules.KindVehicles"/>). Part of the save
    /// format: append only.
    /// </summary>
    [Flags]
    public enum LaneVehicles : ushort
    {
        None = 0,

        /// <summary>Cars and vans up to 3.5 t.</summary>
        Car = 1 << 0,

        /// <summary>Motorcycles and mopeds.</summary>
        Motorcycle = 1 << 1,

        /// <summary>Goods vehicles over 3.5 t (OSM's <c>hgv</c>).</summary>
        Lorry = 1 << 2,

        /// <summary>Buses and coaches (OSM's <c>bus</c>, <c>psv</c>).</summary>
        Bus = 1 << 3,

        /// <summary>Taxis.</summary>
        Taxi = 1 << 4,

        /// <summary>Bicycles.</summary>
        Bike = 1 << 5,

        /// <summary>Every road user a lane can be signed for.</summary>
        All = Car | Motorcycle | Lorry | Bus | Taxi | Bike,
    }

    /// <summary>
    /// A lane's own speed limit and vehicle classes (issues #923 and #926), kept on
    /// each lane (<c>LaneSpec.SpeedLimit</c>, <c>LaneSpec.Vehicles</c>) of a cross-section.
    /// A lane identifies itself by its road segment and its strip index in the segment's
    /// cross-section (left to right, looking from the segment's Start to its End;
    /// <c>NetLane.Segment</c> and <c>NetLane.Index</c>, and <c>NetLane.Key</c> while the
    /// lane network runs).
    /// <para>
    /// Both default to nothing set: a lane with no limit of its own keeps its kind's
    /// limit on its road (<c>RoadSpeedRules.LaneLimitFor</c>, the road's limit
    /// unless the ruleset signs that kind of lane otherwise), and a lane with no classes
    /// of its own carries every road user its kind allows. A road with neither on any
    /// lane behaves exactly as before lanes had them. Unity-free.
    /// </para>
    /// </summary>
    public static class LaneRules
    {
        /// <summary>The highest limit a lane may be signed at, m/s (200 km/h).</summary>
        public const float MaxSpeedLimit = 200f / 3.6f;

        /// <summary>The road users a lane of this kind can be signed for: a bus lane also for motorcycles (issue #935).</summary>
        public static LaneVehicles KindVehicles(LaneType type) => type switch
        {
            LaneType.Driving or LaneType.SharedLeftTurn => LaneVehicles.All,
            LaneType.Bus => LaneVehicles.Bus | LaneVehicles.Taxi | LaneVehicles.Motorcycle,
            LaneType.Biking or LaneType.Shoulder => LaneVehicles.Bike,
            _ => LaneVehicles.None,
        };

        /// <summary>
        /// The road users a lane of this kind carries when it names none of its own: all it can be signed for,
        /// except that a bus lane takes motorcycles only where the region opens them
        /// (<see cref="Core.Traffic.MotorcycleRules.BusLanesOpen"/>, issue #935).
        /// </summary>
        public static LaneVehicles DefaultVehicles(LaneType type) =>
            type == LaneType.Bus && !Core.Traffic.MotorcycleRules.BusLanesOpen ? KindVehicles(type) & ~LaneVehicles.Motorcycle : KindVehicles(type);

        /// <summary>Whether a lane of this kind can be signed for these users alone: one it can carry, and on a bus lane not only motorcycles.</summary>
        public static bool CanSign(LaneType type, LaneVehicles users)
        {
            LaneVehicles within = users & KindVehicles(type);
            return within != LaneVehicles.None && !(type == LaneType.Bus && within == LaneVehicles.Motorcycle);
        }

        /// <summary>Whether a lane of this kind can be signed for some road users (and so can be narrowed).</summary>
        public static bool TakesVehicles(LaneType type) => KindVehicles(type) != LaneVehicles.None;

        /// <summary>Whether a lane of this kind can carry a speed limit of its own: lanes vehicles move on.</summary>
        public static bool TakesSpeedLimit(LaneType type) => type.IsForMovingVehicles();

        /// <summary>
        /// The road users a lane carries: its own classes within its kind's, or its
        /// kind's usual ones (<see cref="DefaultVehicles"/>) when it names none.
        /// </summary>
        public static LaneVehicles VehiclesOf(LaneType type, LaneVehicles own) =>
            own == LaneVehicles.None ? DefaultVehicles(type) : own & KindVehicles(type);

        /// <summary>Whether the lane names road users of its own (other than its kind's usual ones).</summary>
        public static bool HasOwnVehicles(LaneType type, LaneVehicles own) =>
            own != LaneVehicles.None && (own & KindVehicles(type)) != DefaultVehicles(type);

        /// <summary>
        /// Classes to keep on a lane: none (its kind's) when they are its kind's usual
        /// ones, otherwise those of its kind among <paramref name="vehicles"/>.
        /// </summary>
        public static LaneVehicles Normalised(LaneType type, LaneVehicles vehicles)
        {
            if (!CanSign(type, vehicles)) return LaneVehicles.None;
            LaneVehicles within = vehicles & KindVehicles(type);
            return within == DefaultVehicles(type) ? LaneVehicles.None : within;
        }

        /// <summary>
        /// The users the lane network lets on a lane, <paramref name="allowed"/> (what its kind
        /// and the road's rules allow), narrowed to the lane's own classes. Motorcycles have
        /// no bit of their own there: a lane for motorcycles only lets no other road vehicle on.
        /// Pedestrians, trams and trains are never narrowed.
        /// </summary>
        public static VehicleMask Narrow(VehicleMask allowed, LaneVehicles own)
        {
            if (own == LaneVehicles.None)
            {
                return allowed;
            }

            const VehicleMask others = VehicleMask.Pedestrian | VehicleMask.Tram | VehicleMask.Train;
            return allowed & (MaskOf(own) | others);
        }

        /// <summary>
        /// The lane network's users for some classes. Motorcycles drive as cars, so they count as
        /// <see cref="VehicleMask.Car"/> here; the traffic keeps cars off a lane kept for motorcycles
        /// (<see cref="TrafficClosedTo"/>).
        /// </summary>
        public static VehicleMask MaskOf(LaneVehicles vehicles)
        {
            var mask = VehicleMask.None;
            if ((vehicles & (LaneVehicles.Car | LaneVehicles.Motorcycle)) != 0) mask |= VehicleMask.Car;
            if ((vehicles & LaneVehicles.Lorry) != 0) mask |= VehicleMask.Lorry;
            if ((vehicles & LaneVehicles.Bus) != 0) mask |= VehicleMask.Bus;
            if ((vehicles & LaneVehicles.Taxi) != 0) mask |= VehicleMask.Taxi;
            if ((vehicles & LaneVehicles.Bike) != 0) mask |= VehicleMask.Bike;
            return mask;
        }

        /// <summary>
        /// A lane's own speed limit to keep, m/s: 0 (its kind's on its road) for none, for a
        /// kind that takes none, or for one equal to <paramref name="kindLimit"/>; otherwise
        /// the limit within (0, <see cref="MaxSpeedLimit"/>].
        /// </summary>
        public static float NormalisedLimit(LaneType type, float limit, float kindLimit)
        {
            if (!TakesSpeedLimit(type) || !(limit > 0f)) return 0f;
            if (Math.Abs(limit - kindLimit) < 0.01f) return 0f;
            return Math.Min(limit, MaxSpeedLimit);
        }

        /// <summary>A problem with a lane's own limit and classes, or null when they are fine.</summary>
        public static string Problem(LaneType type, float speedLimit, LaneVehicles own, int index)
        {
            if (float.IsNaN(speedLimit) || speedLimit < 0f || speedLimit > MaxSpeedLimit + 1e-3f)
            {
                return $"lane {index} ({type}) has a speed limit out of range";
            }

            if (speedLimit > 0f && !TakesSpeedLimit(type))
            {
                return $"lane {index} ({type}) takes no speed limit of its own";
            }

            if (own != LaneVehicles.None && !CanSign(type, own))
            {
                return $"lane {index} ({type}) is signed for no road user it can carry";
            }

            return null;
        }
    }
}
