using System;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// A command that may act on a network the ruleset gives the intermunicipal level
    /// (issue #1408: <see cref="TransportOwner.Regional"/>, <see cref="UtilityOwner.Regional"/>).
    /// While a player holds <c>region.networks</c>, such a command needs that permission
    /// instead of the town's (<see cref="RegionalNetworks.Route"/>).
    /// </summary>
    public interface IRegionalNetworkCommand
    {
        /// <summary>Whether it acts on a regional network in the world as it is now.</summary>
        bool OnRegionalNetwork(EntityManager em);
    }

    /// <summary>
    /// The region's networks (issue #1408): what the ruleset marks intermunicipal (a
    /// metropolitan transport authority's buses or trains, a regional bulk-water or power
    /// operator's layer). While nobody plays the region they are not the town's to build or
    /// run, as before (a regional transport facility is refused; a regional utility layer is
    /// the town's to build with the region's share of the cost). While a player holds
    /// <c>region.networks</c> they are that player's: the commands that act on them need it
    /// instead of <c>transport.*</c> or <c>utilities.*</c>, and the town's offices may not.
    /// The town's budget pays, as for everything built in one game.
    /// </summary>
    public static class RegionalNetworks
    {
        /// <summary>Whether a player plays the region's networks in this game.</summary>
        public static bool Played => RegionalOffice.Played(Permissions.RegionNetworks);

        /// <summary>
        /// The permission a command needs: <c>region.networks</c> when it would need a town's
        /// transport or utility permission but acts on a regional network while the region is
        /// played; else <paramref name="town"/>. <paramref name="regional"/> is only asked then.
        /// </summary>
        public static string Route(string town, Func<bool> regional)
        {
            if (town == null || !(town.StartsWith("transport.", StringComparison.Ordinal) || town.StartsWith("utilities.", StringComparison.Ordinal)))
            {
                return town;
            }

            return Played && regional() ? Permissions.RegionNetworks : town;
        }

        /// <summary>Whether a transport facility type is the region's to build (its owner in the rules).</summary>
        public static bool IsRegional(TransportFacilityType type) => type != null && TransportRules.Current.OwnerOf(type) == TransportOwner.Regional;

        /// <summary>Whether a utility layer is the region's.</summary>
        public static bool IsRegional(UtilityLayer layer) => UtilityRules.Current.Layer(layer).Owner == UtilityOwner.Regional;

        /// <summary>Whether the transport facility near <paramref name="point"/> (one <paramref name="accept"/> takes, if given) is the region's.</summary>
        public static bool FacilityIsRegional(EntityManager em, float3 point, float radius, Func<TransportFacilityType, bool> accept = null)
        {
            Entity e = TransportEditor.FindFacility(em, point, radius, accept);
            return e != Entity.Null && IsRegional(TransportCatalog.Type(em.GetComponentData<TransportFacility>(e).Type.ToString()));
        }

        /// <summary>Whether line <paramref name="number"/> runs from a depot of the region's.</summary>
        public static bool LineIsRegional(EntityManager em, int number)
        {
            Entity line = TransportEditor.FindLine(em, number);
            if (line == Entity.Null) return false;
            Entity depot = em.GetComponentData<BusLine>(line).Depot;
            return depot != Entity.Null && em.HasComponent<TransportFacility>(depot) &&
                   IsRegional(TransportCatalog.Type(em.GetComponentData<TransportFacility>(depot).Type.ToString()));
        }

        /// <summary>Whether the buses (and their fares) are the region's: the rules' bus owner.</summary>
        public static bool BusesAreRegional => TransportRules.Current.BusOwner == TransportOwner.Regional;
    }
}
