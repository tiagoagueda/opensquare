using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Motorcycles filtering between two queues going the same way (issue #935; docs/design/TRAFFIC.md,
    /// "Motorcycles"), as far as the region's rule allows (<see cref="MotorcycleRules.Filtering"/>).
    /// <list type="bullet">
    /// <item><b>Where</b>: on a lane with another beside it the same way, not on turns, turn pockets'
    /// own pairs, tapers or lanes that share the road past a tram stop.</item>
    /// <item><b>Passing</b>: on lanes moved every tick a motorcycle follows the first vehicle it may not
    /// pass, or the stop line, and rides no faster past the others than the rule says. Beside a vehicle
    /// that has become too fast to pass it drops back into the queue.</item>
    /// <item><b>Order</b>: two vehicles beside each other stand in the queue by their tails, so whoever
    /// comes behind follows the nearer tail. A motorcycle at the line asks for its turn in place of the
    /// vehicle beside it, unless that one was already let go.</item>
    /// <item><b>Vehicles moved by events</b>: a motorcycle that reaches the end of its run behind a
    /// standing queue takes its place at the front of it.</item>
    /// </list>
    /// All of it follows from where vehicles are, so nothing is saved. With no rule (none before a
    /// ruleset sets one) nothing here runs, and traffic is as it was.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>The rule in force this step.</summary>
        FilteringRule m_Filter;

        /// <summary>A front this close to another's tail, metres, counts as beside it: less than <see cref="CollisionMargin"/>, which followers keep.</summary>
        const float BesideMargin = 0.2f;

        /// <summary>How far to the side of its lane's middle a motorcycle filtering is drawn, metres: about on the line between the lanes.</summary>
        const float AsideMetres = 1.4f;

        /// <summary>How fast it is drawn moving across, metres a second.</summary>
        const float AsideSpeed = 2f;

        /// <summary>What <see cref="FilterAhead"/> found last: the most the agent may ride past those it passes, and whether a motorcycle is what it follows.</summary>
        float m_FilterCap = float.PositiveInfinity;
        bool m_FollowsRider;

        /// <summary>At the start of a step, and of new traffic (whose vehicles take their places before one): the rule in force (the country's cannot change within one).</summary>
        void FindFiltering() => m_Filter = MotorcycleRules.Filtering;

        static bool IsRider(TrafficAgent agent) => (agent.Profile.Class & VehicleClasses.Motorcycle) != 0;

        static float TailOf(TrafficAgent agent) => agent.Distance - agent.Profile.Length;

        /// <summary>Whether there is a line to ride along on a lane: another lane beside it, the same way.</summary>
        bool CanFilterOn(int trav)
        {
            if (IsTurn(trav))
            {
                return false;
            }

            Lane lane = m_Network.Lanes[trav];
            return (HasLaneBeside(trav, lane.LeftLane) || HasLaneBeside(trav, lane.RightLane)) && !IsShared(trav) && !IsTapered(trav);
        }

        bool HasLaneBeside(int lane, int next) => next >= 0 && !m_Network.IsPocketPair(lane, next);

        /// <summary>Whether a motorcycle may pass a vehicle of its lane now; <paramref name="beside"/> when it is beside it already.</summary>
        bool MayPass(TrafficAgent rider, TrafficAgent ahead, bool beside) =>
            ahead.Mode is TravelMode.Car or TravelMode.Bus && !ahead.Granted
            && MotorcycleFiltering.MayPass(m_Filter, LeaderSpeed(ahead), beside)
            && !IsStoppedByIncident(ahead) && !IsEmergencyNow(ahead.Id) // never past a wreck (#580)
            && LaneChangeTarget(rider) < 0;

        /// <summary>
        /// The place in the queue of <paramref name="trav"/> of the vehicle the one at <paramref name="index"/>
        /// (above 0, moved every tick) follows: the one ahead, but for a motorcycle the first it does not pass,
        /// and never one it is beside; -1 when nothing in the queue is in its way. Sets
        /// <see cref="m_FilterCap"/> and <see cref="m_FollowsRider"/>.
        /// </summary>
        int FilterAhead(TrafficAgent agent, int trav, int index)
        {
            m_FilterCap = float.PositiveInfinity;
            m_FollowsRider = false;
            List<int> queue = m_Queues[trav];
            bool rider = IsRider(agent);
            TrafficAgent next = m_Agents[queue[index - 1]];
            if (rider == IsRider(next) && !rider || !agent.Ticked || !next.Ticked || !CanFilterOn(trav))
            {
                return index - 1; // most vehicles: a car behind a car
            }

            float front = agent.Distance;
            for (int i = index - 1; i >= 0; i--)
            {
                TrafficAgent ahead = m_Agents[queue[i]];
                if (!ahead.Ticked)
                {
                    return i;
                }

                float tail = TailOf(ahead);
                bool other = IsRider(ahead) != rider;
                bool beside = other && MotorcycleFiltering.Beside(front, tail - BesideMargin);
                if (other && rider)
                {
                    bool may = tail - front <= MotorcycleFiltering.LookAhead && MayPass(agent, ahead, beside);
                    if (may)
                    {
                        // Slowing down in time to pass it at the rule's speed.
                        float passing = MotorcycleFiltering.PassingSpeed(m_Filter, LeaderSpeed(ahead));
                        float left = math.max(0f, tail - front);
                        m_FilterCap = math.min(m_FilterCap, math.sqrt(passing * passing + 2f * MotorcycleFiltering.DropBack * left));
                        continue;
                    }

                    if (beside)
                    {
                        m_FilterCap = math.min(m_FilterCap, math.max(0.01f, LeaderSpeed(ahead) - MotorcycleFiltering.DropBackDifference));
                        continue;
                    }
                }
                else if (beside)
                {
                    continue; // a car beside a motorcycle drives on in its lane
                }

                if (IsRider(ahead) && i > 0)
                {
                    // That motorcycle may be beside a vehicle whose tail is nearer.
                    TrafficAgent side = m_Agents[queue[i - 1]];
                    if (side.Ticked && TailOf(side) < tail && TailOf(side) >= front && !(rider && MayPass(agent, side, beside: false))) i--;
                }

                m_FollowsRider = !rider && IsRider(m_Agents[queue[i]]);
                return i;
            }

            return -1;
        }

        /// <summary>
        /// The car-following inputs with filtering: the most a motorcycle rides past those beside it, and a
        /// driver behind a motorcycle that has just come in ahead and is no slower eases off rather than braking.
        /// </summary>
        void Filtered(TrafficAgent agent, int trav, ref float gap, float leaderSpeed, ref float v0)
        {
            AgentProfile p = agent.Profile;
            if (m_FilterCap < v0)
            {
                // Down to it at no more than DropBack: the formula brakes ever harder the further over its free speed a vehicle is.
                float eased = agent.Speed * math.sqrt(math.sqrt(p.Accel / (p.Accel + MotorcycleFiltering.DropBack)));
                v0 = math.min(v0, math.max(m_FilterCap, eased));
            }

            if (m_FollowsRider && leaderSpeed >= agent.Speed)
            {
                gap = math.max(gap, p.MinGap + agent.Speed * p.Headway * HeadwayOf(agent.Mode, trav));
            }
        }

        /// <summary>
        /// After everyone moved: vehicles beside each other take their places in the queue by their tails, a
        /// motorcycle past a vehicle ahead of it, or that vehicle on again past the motorcycle. Each motorcycle
        /// also moves on towards where across its lane it is drawn (<see cref="DrawnAside"/>).
        /// </summary>
        void OrderRiders()
        {
            if (!m_Filter.Allowed)
            {
                return;
            }

            for (int k = 0; k < m_Active.Count; k++)
            {
                TrafficAgent rider = m_Agents[m_Active[k]];
                if (!rider.Ticked || rider.Finished || !rider.Spawned || !rider.IsVehicle || !IsRider(rider))
                {
                    continue;
                }

                int trav = rider.CurrentStep.Traversable;
                bool filters = CanFilterOn(trav);
                float aside = filters ? AsideOf(rider, trav) : 0f;
                rider.DrawAside += math.clamp(aside - rider.DrawAside, -AsideSpeed * Dt, AsideSpeed * Dt);
                if (!filters)
                {
                    continue;
                }

                List<int> queue = m_Queues[trav];
                int index = QueueIndexOf(rider, trav);
                bool ahead = false;
                while (index > 0)
                {
                    TrafficAgent other = m_Agents[queue[index - 1]];
                    if (!other.Ticked || IsRider(other) || other.Granted || !MotorcycleFiltering.TakesPlace(TailOf(rider), TailOf(other)))
                    {
                        break;
                    }

                    ChangePlaces(trav, index - 1);
                    index--;
                    ahead = true;
                }

                while (!ahead && index >= 0 && index + 1 < queue.Count)
                {
                    TrafficAgent other = m_Agents[queue[index + 1]];
                    if (!other.Ticked || IsRider(other) || rider.Granted || !MotorcycleFiltering.TakesPlace(TailOf(other), TailOf(rider)))
                    {
                        break;
                    }

                    ChangePlaces(trav, index);
                    index++;
                }
            }
        }

        /// <summary>The vehicle at <paramref name="index"/> of a queue and the one behind it change places; the front gives up what it asked for, and the new one asks.</summary>
        void ChangePlaces(int trav, int index)
        {
            TrafficAgent front = m_Agents[m_Queues[trav][index]];
            CancelRequest(front);
            QueueRemoveAt(trav, index);
            QueueInsert(trav, index + 1, front.Id);
        }

        /// <summary>
        /// Where a vehicle with its front at <paramref name="front"/> stands in the queue of <paramref name="trav"/>:
        /// ahead of the first whose front is behind it; by their tails where motorcycles may be beside others.
        /// </summary>
        int PlaceInQueue(int trav, float front, float length)
        {
            List<int> queue = m_Queues[trav];
            bool byTail = m_Filter.Allowed && CanFilterOn(trav);
            for (int i = 0; i < queue.Count; i++)
            {
                TrafficAgent other = m_Agents[queue[i]];
                float at = CurrentDistance(other);
                if (byTail ? at - other.Profile.Length < front - length : at < front) return i;
            }

            return queue.Count;
        }

        /// <summary>
        /// Whether nobody in a queue, but <paramref name="except"/>, stands between <paramref name="rear"/> and
        /// <paramref name="front"/>. Asked only where motorcycles may be beside others: elsewhere the vehicles next to a place in the queue tell, and this says yes.
        /// </summary>
        bool ClearInQueue(int trav, float front, float rear, TrafficAgent except = null)
        {
            if (!m_Filter.Allowed || !CanFilterOn(trav))
            {
                return true;
            }

            foreach (int id in m_Queues[trav])
            {
                TrafficAgent other = m_Agents[id];
                float at = CurrentDistance(other);
                if (other != except && at > rear && at - other.Profile.Length < front) return false;
            }

            return true;
        }

        /// <summary>
        /// A motorcycle moved by events at the end of its run: it rides up past those standing ahead of it, to
        /// the front of the queue or behind the first it may not pass.
        /// </summary>
        void RideUpTheQueue(TrafficAgent agent, int trav)
        {
            if (!agent.IsVehicle || !IsRider(agent) || !MotorcycleRules.Filtering.Allowed || !CanFilterOn(trav))
            {
                return;
            }

            List<int> queue = m_Queues[trav];
            int index = QueueIndexOf(agent, trav);
            int to = index;
            while (to > 0)
            {
                TrafficAgent ahead = m_Agents[queue[to - 1]];
                if (IsRider(ahead) || ahead.Ticked || !ahead.Queued || ahead.Granted || !(ahead.Mode is TravelMode.Car or TravelMode.Bus)
                    || IsStoppedByIncident(ahead) || IsEmergencyNow(ahead.Id))
                {
                    break;
                }

                to--;
            }

            if (to == index)
            {
                return;
            }

            CancelRequest(m_Agents[queue[to]]);
            QueueRemoveAt(trav, index);
            QueueInsert(trav, to, agent.Id);
        }

        /// <summary>Whether the car-following job must leave a vehicle to the managed step: a motorcycle, or one behind a motorcycle, where they may filter.</summary>
        bool NearRider(CarTable cars, int car, int trav)
        {
            TrafficAgent agent = cars.Agents[car];
            int ahead = cars.States[car].Ahead;
            return agent != null && (IsRider(agent) || ahead >= 0 && cars.Agents[ahead] != null && IsRider(cars.Agents[ahead])) && CanFilterOn(trav);
        }

        /// <summary>
        /// How far to the right of its lane's middle a vehicle is drawn, metres (left below 0): a motorcycle
        /// beside another vehicle, or coming up to pass one, rides along the line to the next lane, and comes
        /// back to the middle after it. For drawing only: the simulation never reads it, and it is not saved.
        /// </summary>
        public float DrawnAside(TrafficAgent agent) => m_Filter.Allowed && agent.Ticked ? agent.DrawAside : 0f;

        /// <summary>Where across its lane a motorcycle is making for, as <see cref="DrawnAside"/> counts it.</summary>
        float AsideOf(TrafficAgent agent, int trav)
        {
            List<int> queue = m_Queues[trav];
            int index = QueueIndexOf(agent, trav);
            float share = 0f;
            if (index > 0 && !IsRider(m_Agents[queue[index - 1]]))
            {
                TrafficAgent ahead = m_Agents[queue[index - 1]];
                float room = TailOf(ahead) - agent.Distance;
                if (room < 0f || MayPass(agent, ahead, beside: false)) share = math.saturate(1f - room / 6f);
            }

            if (index >= 0 && index + 1 < queue.Count && !IsRider(m_Agents[queue[index + 1]]))
            {
                share = math.max(share, math.saturate(1f - (TailOf(agent) - m_Agents[queue[index + 1]].Distance) / 1.5f));
            }

            return HasLaneBeside(trav, m_Network.Lanes[trav].LeftLane) ? -AsideMetres * share : AsideMetres * share;
        }

        /// <summary>A drawn place moved aside by <see cref="DrawnAside"/>.</summary>
        void MoveAside(TrafficAgent agent, ref float3 position, float3 direction)
        {
            float aside = DrawnAside(agent);
            if (aside != 0f)
            {
                position += math.normalizesafe(new float3(direction.z, 0f, -direction.x)) * aside;
            }
        }
    }
}
