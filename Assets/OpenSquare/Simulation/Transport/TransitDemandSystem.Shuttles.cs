using OpenSquare.Core.People;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class TransitDemandSystem
    {
        /// <summary>
        /// A car shuttle for a car trip (#1197, <see cref="CarShuttleSystem.QuoteCar"/>): drive to a
        /// terminal, onto a train, off at the other end and on, when that beats the road (or there is
        /// no road) and beats the car ferry the trip could take. Not Ok otherwise.
        /// </summary>
        ShuttleQuote ShuttleFor(in TripRequest t, float3 from, float3 to, float carSeconds, in FerryCarQuote ferry, TrafficTravelTimes driving, long valueOfTimeCentsPerHour, ulong nowTick)
        {
            CarShuttleSystem shuttles = CarShuttleSystem.Of(World);
            if (t.CarAvailable == 0 || shuttles == null || driving == null || shuttles.Shuttles.Lines.Count == 0)
            {
                return default;
            }

            ShuttleQuote q = shuttles.QuoteCar(from, to, CarriedVehicles.PlacesAtMost(t.Weight, shuttles.TimeScale), driving, valueOfTimeCentsPerHour, nowTick);
            if (!CarShuttles.BeatsRoad(q, carSeconds, 0, valueOfTimeCentsPerHour) || (ferry.Ok && ferry.GeneralisedSeconds <= q.GeneralisedSeconds))
            {
                return default;
            }

            return q;
        }

        /// <summary>
        /// Sends a car trip by its shuttle (#1197): it drives to the terminal through traffic, is booked
        /// there, rides and drives on; every car it stands for pays its fare to the line, though only one
        /// in <see cref="CarShuttleSystem.TimeScale"/> takes a place on a train (#1581). False when the shuttle is gone.
        /// </summary>
        bool TakeShuttle(in ShuttleQuote q, in TripRequest trip, int weight, ulong nowTick, BusService buses)
        {
            CarShuttleSystem shuttles = CarShuttleSystem.Of(World);
            if (shuttles == null || !shuttles.TakeCar(q, trip, nowTick))
            {
                return false;
            }

            buses?.ChargeFare(q.Line, q.FareCents * weight);
            return true;
        }

        /// <summary>
        /// A car trip of someone from outside who came in, or leaves, by a car shuttle to beyond the
        /// map edge (#1197): one of its ends is that shuttle's road gate. It goes by the shuttle with no
        /// mode choice (they are in their car on the train); true when it does.
        /// </summary>
        bool ShuttleBeyond(in TripRequest t, ulong nowTick)
        {
            if (t.CarAvailable == 0 || (t.PersonId & OutsideVisitors.PersonTag) == 0) return false;
            CarShuttleSystem shuttles = CarShuttleSystem.Of(World);
            return shuttles != null && shuttles.Shuttles.Lines.Count > 0 && shuttles.TakeBeyond(t, nowTick);
        }
    }
}
