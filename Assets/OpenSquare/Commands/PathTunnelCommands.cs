using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The hours the foot or cycle tunnel nearest a point is shut at night (#1679), minutes of the day;
    /// the same minute twice keeps it open day and night. A traffic order like a tunnel's other rules.
    /// </summary>
    public sealed class SetPathTunnelHoursCommand : ISimCommand, IWorldGovernedCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly int ShutFrom, ShutTo;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        public SetPathTunnelHoursCommand(float3 point, int shutFrom, int shutTo)
        {
            Point = point;
            ShutFrom = math.clamp(shutFrom, 0, NightClosing.MinutesPerDay - 1);
            ShutTo = math.clamp(shutTo, 0, NightClosing.MinutesPerDay - 1);
        }

        public string Validate() =>
            CommandLimits.Range("ShutFrom", ShutFrom, 0, NightClosing.MinutesPerDay - 1) ?? CommandLimits.Range("ShutTo", ShutTo, 0, NightClosing.MinutesPerDay - 1);

        public string PermissionIn(EntityManager em) => RoadCharges.PermissionAt(em, Point, TunnelCommandRules.Radius, Permissions.RoadsTraffic);

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            Refusal = null;
            TunnelOperationsSystem.Tunnel tunnel = MapSession.HasMap ? PathTunnelHoursSystem.Find(em, Point, TunnelCommandRules.Radius) : null;
            if (tunnel == null)
            {
                // TRANSLATORS: Why hours cannot be set: no tunnel for walking or cycling is near the chosen point.
                Refusal = Translations.Mark("There is no foot or cycle tunnel there.");
                return;
            }

            PathTunnelHoursSystem.Set(em, tunnel, ShutFrom, ShutTo);
            Applied = true;
        }
    }
}
