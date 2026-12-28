using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// What public service buildings (a hospital, a school, a shelter) keep below ground, for the underground index
    /// (issue #1688): what is dug later may not pass through their basements, and is told whose they are. The same room as
    /// the building answers for when it is put up (<c>PlaceServiceBuildingCommand.Below</c>), and, as a grown building's
    /// basement, with no way through: in god mode, in the scenario editor, in a new game and in a real map's import too
    /// (unlike <see cref="PlacedUnderground"/>). It is asked only of new works, so what runs through one in an
    /// older save stays. Main thread only.
    /// </summary>
    public static class ServiceUnderground
    {
        static readonly List<(ServiceBuilding building, AssetDefinition definition)> s_Taking = new List<(ServiceBuilding, AssetDefinition)>();
        static World s_World;
        static uint s_Version;
        static AssetCatalog s_Catalog;

        /// <summary>The index's source: the volumes of every service building that takes room below ground, by its id.</summary>
        public static void AddVolumes(EntityManager em, List<UndergroundVolume> into)
        {
            List<(ServiceBuilding building, AssetDefinition definition)> taking = Taking(em);
            if (taking.Count == 0) return;
            Func<double, double, double> ground = PlacingUnderground.Ground;
            foreach ((ServiceBuilding b, AssetDefinition d) in taking)
            {
                int start = into.Count;
                AssetUnderground.Volumes(d, b.Id, b.Position.x, b.Position.y, b.Yaw, PlacementFrame.Identity, 1.0, ground, into);
                var owner = new UndergroundOwner(UndergroundKind.Foundation, b.Id, AssetUnderground.ServiceDetail);
                for (int i = start; i < into.Count; i++) into[i] = into[i].OwnedBy(owner);
            }
        }

        /// <summary>
        /// Why works cannot go through a service building's basement: the building's name and its street (already in the
        /// player's language), from the buildings the index listed last. Null when it is not one of them.
        /// </summary>
        public static string BlockedText(UndergroundOwner owner)
        {
            if (!AssetUnderground.IsService(owner) || s_World == null || !s_World.IsCreated) return null;
            foreach ((ServiceBuilding b, AssetDefinition d) in s_Taking)
            {
                if (b.Id != owner.Id) continue;
                string name = Translations.T(ServiceRegistry.Current.Find(b.TypeKey)?.Name ?? d.Name);
                EntityManager em = s_World.EntityManager;
                string street = StreetNameEditor.Get(em, StreetOf(em, b));
                return street.Length > 0
                    // TRANSLATORS: Why a tunnel, a station, a car park or a pipe cannot be dug here (#1688). {0} is a public building ("Hospital"), {1} the street it stands on
                    ? Translations.T("Runs into the basement of a public building: {0}, {1}.", name, street)
                    // TRANSLATORS: Why a tunnel, a station, a car park or a pipe cannot be dug here (#1688). {0} is a public building ("Hospital")
                    : Translations.T("Runs into the basement of a public building: {0}.", name);
            }

            return null;
        }

        /// <summary>The street a service building stands on, as placing it looks for one: from the middle of its front, within <see cref="TransportEditor.EntranceReach"/> (#2006); null for none.</summary>
        public static Entity StreetOf(EntityManager em, in ServiceBuilding b)
        {
            math.sincos(math.radians(b.Yaw), out float sin, out float cos);
            float2 front = b.Position + new float2(sin, cos) * (ServiceExtensionSite.SizeOf(b).z * 0.5f);
            return RoadNetworkEditor.FindSegment(em, new float3(front.x, MapSession.GroundHeight(front.x, front.y), front.y), TransportEditor.EntranceReach, out _, TrackNetwork.Road);
        }

        /// <summary>The service buildings that take room below ground, by id; found again only when the service buildings or the catalog change.</summary>
        static List<(ServiceBuilding building, AssetDefinition definition)> Taking(EntityManager em)
        {
            AssetCatalog catalog = AssetCatalog.Current;
            uint version = ServiceBuildings.Version(em);
            if (catalog != null && s_World == em.World && s_Version == version && s_Catalog == catalog) return s_Taking;

            s_Taking.Clear();
            s_World = em.World;
            s_Version = version;
            s_Catalog = catalog;
            if (catalog == null) return s_Taking;
            foreach (ServiceBuilding b in ServiceBuildings.All(em))
            {
                AssetDefinition d = catalog.Find(b.AssetKey)?.Definition;
                if (AssetUnderground.TakesRoom(d)) s_Taking.Add((b, d));
            }

            return s_Taking;
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Taking.Clear();
            s_World = null;
            s_Version = 0;
            s_Catalog = null;
        }
    }
}
