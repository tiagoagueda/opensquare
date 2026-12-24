using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>What the street stop tool shows and, released, sends (<see cref="TransportEditor.AskStreetStop"/>).</summary>
    public struct StreetStopAsk
    {
        public StreetStopPlan Plan;

        /// <summary>The old stop it draws again, or Null.</summary>
        public Entity Redraws;

        /// <summary>The plan takes the parking lane, as offered (#1403, C9).</summary>
        public bool TakeParking;

        /// <summary>The stretch the plan was made for, metres along the street, never negative: what the command is given.</summary>
        public float From, To;
    }

    public static partial class TransportEditor
    {
        /// <summary>
        /// The plan of a street stop as <c>DrawStreetStopCommand</c> would judge it (#1401): the street's
        /// (<see cref="PlanStreetStop"/>), with the parking lane taken where that is offered (#1403, C9), and for a new stop
        /// the place's (<see cref="Check(EntityManager, TransportFacilityType, float3, float, bool, int)"/>: the feature
        /// unlocked, on the map, stopping allowed, nothing in the way), so the preview never promises what the command
        /// refuses. With <paramref name="mayMove"/> (a click, not a drag) a stretch cut short at one end is moved along the
        /// street to its whole length where that is allowed too and draws no other old stop again.
        /// <paramref name="callers"/> keeps the lines calling at the old stops from one ask to the next.
        /// </summary>
        public static StreetStopAsk AskStreetStop(EntityManager em, Entity segment, StreetStopRequest request, bool editor, bool mayMove, StopCallers callers = null)
        {
            callers ??= new StopCallers(); // up to four plans
            StreetStopAsk asked = AskAt(em, segment, request, editor, callers);
            if (!mayMove || !asked.Plan.Allowed ||
                !StreetStopStretch.TryMove(request.From, request.To, asked.Plan.From, asked.Plan.To, out float from, out float to)) return asked;
            request.From = from;
            request.To = to;
            StreetStopAsk moved = AskAt(em, segment, request, editor, callers);
            return moved.Plan.Allowed && moved.Redraws == asked.Redraws && moved.Plan.Length > asked.Plan.Length + StreetStopStretch.Slack ? moved : asked;
        }

        static StreetStopAsk AskAt(EntityManager em, Entity segment, StreetStopRequest request, bool editor, StopCallers callers)
        {
            request.From = math.max(0f, request.From);
            request.To = math.max(0f, request.To);
            var ask = new StreetStopAsk { From = request.From, To = request.To };
            ask.Plan = PlanStreetStop(em, segment, request, out ask.Redraws, callers);
            // Too narrow a pavement for the ramps and a clear footway, with a parking lane beside it: offered, taken on release (#1403, C9).
            if (ask.Plan.ParkingOffer)
            {
                request.TakeParking = true;
                StreetStopPlan taking = PlanStreetStop(em, segment, request, out Entity redraws, callers);
                if (taking.Allowed)
                {
                    ask.Plan = taking;
                    ask.Redraws = redraws;
                    ask.TakeParking = true;
                }
            }

            if (ask.Plan.Allowed && ask.Redraws == Entity.Null)
            {
                StreetStopPose(em, segment, ask.Plan, out float3 position, out float yaw, out float _);
                TransportFacilityType type = TransportCatalog.Type(request.Shelter ? "bus.shelter" : "bus.stop");
                if (Check(em, type, position, yaw, editor) is string refused) ask.Plan.Refuse(refused);
            }

            return ask;
        }
    }
}
