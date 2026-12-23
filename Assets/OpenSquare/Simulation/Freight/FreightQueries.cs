using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Traffic;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// What the other systems, the tools and the cards ask about freight terminals (#1363). A city without any pays one
    /// empty query. There are none yet, so every list stays empty and every check says it cannot be built.
    /// </summary>
    public static class FreightQueries
    {
        /// <summary>Changes with every edit of a terminal, its places, stores, parts and tracks.</summary>
        public static int Version { get; private set; }

        /// <summary>Notes an edit: whoever kept something worked out from the terminals works it out again.</summary>
        internal static void Changed() => Version++;

        public static bool Any(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<FreightTerminal>());
            return !q.IsEmptyIgnoreFilter;
        }

        /// <summary>Every terminal as the economy and the trains know it, by key.</summary>
        public static void Models(EntityManager em, List<TerminalModel> into)
        {
        }

        public static bool TryModel(EntityManager em, Entity terminal, out TerminalModel model)
        {
            model = null;
            return false;
        }

        /// <summary>The check of a loading place beside a track, for the tool and the command alike.</summary>
        public static LoadingPlacePlan Check(EntityManager em, Entity segment, in LoadingPlaceRequest request) => Refused(request);

        /// <summary>The check of one on the ground by a road.</summary>
        public static LoadingPlacePlan CheckGround(EntityManager em, in LoadingPlaceRequest request) => Refused(request);

        /// <summary>The check of one on the drawn platform beside a track there.</summary>
        public static LoadingPlacePlan CheckPlatform(EntityManager em, Entity segment, in LoadingPlaceRequest request) => Refused(request);

        static LoadingPlacePlan Refused(in LoadingPlaceRequest request) => new LoadingPlacePlan { Request = request, Allowed = false, Reason = FreightEditor.NotBuilt };

        /// <summary>Metres of a parcel place still on its platform; under the least, why it is closed.</summary>
        public static float PlatformStretch(EntityManager em, in LoadingPlace place, out string closed)
        {
            closed = null;
            return 0f;
        }

        /// <summary>Every place and store that keeps others at a distance.</summary>
        public static void HazardSites(EntityManager em, List<HazardSite> into)
        {
        }

        /// <summary>The loading places beside a segment.</summary>
        public static void PlacesOn(EntityManager em, Entity segment, List<Entity> into)
        {
        }

        /// <summary>
        /// A loading place beside a segment on a side that a platform from <paramref name="from"/> to <paramref name="to"/>
        /// would stand on; null for none. Never a parcel place: that is on a platform itself, which must stay free to change.
        /// </summary>
        public static Entity Overlapping(EntityManager em, Entity segment, int side, float from, float to) => Entity.Null;

        /// <summary>The noise of the cranes, the shunting and the loading, for the noise map.</summary>
        public static void AddNoise(EntityManager em, List<NoiseLine> into)
        {
        }
    }
}
