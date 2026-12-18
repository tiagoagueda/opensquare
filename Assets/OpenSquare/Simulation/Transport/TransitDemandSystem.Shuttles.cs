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

            ShuttleQuote q = shuttles.QuoteCar(from, to, math.max(1, (int)t.Weight), driving, valueOfTimeCentsPerHour, nowTick);
            if (!CarShuttles.BeatsRoad(q, carSeconds, 0, valueOfTimeCentsPerHour) || (ferry.Ok && ferry.GeneralisedSeconds <= q.GeneralisedSeconds))
            {
                return default;
            }

            return q;
        }

        /// <summary>Books a car trip's cars onto its shuttle and charges their fares to the line (#1197); false when it no longer has room.</summary>
        bool TakeShuttle(in ShuttleQuote q, int weight, ulong nowTick, BusService buses)
        {
            CarShuttleSystem shuttles = CarShuttleSystem.Of(World);
            if (shuttles == null || !shuttles.TakeCar(q, weight, nowTick))
            {
                return false;
            }

            buses?.ChargeFare(q.Line, q.FareCents * weight);
            return true;
        }
    }
}
