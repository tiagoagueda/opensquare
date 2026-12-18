using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a service helicopter in the air or landed at its call (issue #744,
    /// docs/design/SERVICES.md "Helicopters and heliports"): the same card as a
    /// ground service vehicle's (<see cref="ServiceCallPanel"/>), picked from the
    /// pose <see cref="ServiceFlight"/> gives it, as the flight presenter draws it.
    /// <see cref="InspectTarget.Id"/> is the <see cref="ServiceVehicle.Id"/>.
    /// </summary>
    public sealed class ServiceFlightInspector : IInspector
    {
        public static readonly ServiceFlightInspector Instance = new ServiceFlightInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            ServiceDispatcher dispatcher = ServiceDispatchSystem.Of(em.World);
            if (dispatcher == null || dispatcher.VehiclesOut == 0 || !MapSession.HasMap)
            {
                return false;
            }

            EntityQuery clock = em.CreateEntityQuery(typeof(SimClock));
            if (!clock.TryGetSingleton(out SimClock now))
            {
                return false;
            }

            Vector3 o = ray.origin, d = ray.direction;
            bool found = false;
            foreach (ServiceVehicle v in dispatcher.Vehicles)
            {
                ServiceVehicles spec = dispatcher.Registry.Find(v.TypeId)?.Vehicles;
                if (!ServiceFlight.TryPose(v, spec, now.Tick, out ServiceFlight.Pose pose))
                {
                    continue;
                }

                float ground = MapSession.GroundHeight(pose.X, pose.Z);
                float t = ServiceFlightPick.Hit(o.x, o.y, o.z, d.x, d.y, d.z, pose.X, ground + pose.Height, pose.Z, pose.Yaw);
                if (!InspectMaths.InFrontOfGround(t, groundDistance) || t >= distance)
                {
                    continue;
                }

                distance = t;
                target = new InspectTarget(Entity.Null, v.Id);
                found = true;
            }

            return found;
        }

        public bool Exists(EntityManager em, in InspectTarget target)
        {
            ServiceDispatcher dispatcher = ServiceDispatchSystem.Of(em.World);
            ServiceVehicle v = dispatcher?.Vehicle((int)target.Id);
            return v != null && dispatcher.Registry.Find(v.TypeId)?.Vehicles?.Flies == true;
        }

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            ServiceDispatcher dispatcher = ServiceDispatchSystem.Of(em.World);
            ServiceVehicle v = dispatcher?.Vehicle((int)target.Id);
            if (v == null)
            {
                return;
            }

            ServiceType type = dispatcher.Registry.Find(v.TypeId);
            // TRANSLATORS: Title of the card of a rescue or police helicopter on a call. Two words: a noun phrase.
            view.Title(IconKind.Warning, Translations.T("Service helicopter"), type != null ? Translations.T(type.Name) : null);
            ServiceCallPanel.Rows(em, dispatcher, v, view);
        }
    }

    /// <summary>
    /// What the vehicle panel says of a service vehicle's call, for ground vehicles and helicopters
    /// alike (issue #744): its building, what it is doing, why it was sent and where the call is.
    /// </summary>
    internal static class ServiceCallPanel
    {
        public static void Rows(EntityManager em, ServiceDispatcher dispatcher, ServiceVehicle vehicle, InspectView view)
        {
            ServiceJob job = dispatcher.Job(vehicle.Job);
            ServiceType type = ServiceRegistry.Current.Find(vehicle.TypeId);
            // TRANSLATORS: Section title in the inspector of a service vehicle (ambulance, fire engine...) heading what call it is answering; "call" is an emergency or help call, not a phone call.
            view.Section(IconKind.Warning, Translations.T("Service call"));
            if (type != null)
            {
                // TRANSLATORS: Row in the inspector of a service vehicle; {0} is the name of the service it belongs to (a station or depot type, e.g. a fire station).
                view.Row(IconKind.Building, Translations.T("From: {0}", Translations.T(type.Name)));
            }

            view.Row(vehicle.Leg == ServiceVehicleLeg.Returning ? IconKind.Home : IconKind.Pace, Translations.T(ServiceCallFacts.Doing(vehicle.Leg)), null,
                ServiceCallFacts.DoingTone(vehicle.Leg, job != null && job.Call.Emergency));
            if (job == null)
            {
                return;
            }

            view.Row(IconKind.Info, Translations.T(ServiceCallFacts.Why(job.Call)), Translations.T(ServiceCallFacts.Urgency(job.Call)),
                job.Call.Emergency ? FactTone.Warning : FactTone.Normal);
            var at = new float3(job.Call.X, MapSession.GroundHeight(job.Call.X, job.Call.Z), job.Call.Z);
            string address = Addresses.Of(em, at, at);
            if (!string.IsNullOrEmpty(address))
            {
                // TRANSLATORS: Row in the inspector of a service vehicle; {0} is the address of the place that called for help.
                view.Row(IconKind.Home, Translations.T("The call: {0}", address));
            }

            view.GoTo(at);
        }
    }
}
