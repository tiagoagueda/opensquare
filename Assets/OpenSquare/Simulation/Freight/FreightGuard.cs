using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// The track editor's guard for freight loading places (#1363), asked beside <see cref="Stations.PlatformGuard"/> and
    /// of the same shape: each answers null (allowed) or the reason, an English text marked for translation. There are no
    /// loading places yet, so everything is allowed.
    /// </summary>
    public static class FreightGuard
    {
        /// <summary>Why removing a segment is refused: a loading place stands beside it.</summary>
        public static string RemovalRefusal(EntityManager em, Entity segment) => null;

        /// <summary>Why a junction at <paramref name="t"/> on a segment is refused: it falls on a loading place, or too near one for a switch.</summary>
        public static string SplitRefusal(EntityManager em, Entity segment, float t) => null;

        /// <summary>Why a new road ending on a node is refused: the node would become a junction beside a loading place.</summary>
        public static string NodeRefusal(EntityManager em, Entity node) => null;

        /// <summary>Why rebuilding a segment as another section is refused: its loading places could not stay.</summary>
        public static string SectionRefusal(EntityManager em, Entity segment, CrossSection to) => null;

        /// <summary>The same for a deck built of several segments.</summary>
        public static string SectionRefusal(EntityManager em, IReadOnlyList<Entity> segments, CrossSection to)
        {
            foreach (Entity segment in segments)
            {
                if (SectionRefusal(em, segment, to) is string reason) return reason;
            }

            return null;
        }

        /// <summary>Why a road or track is refused: it would cross a loading place or a store on the level.</summary>
        public static string CrossingRefusal(EntityManager em, in Bezier3 curve, float startY, float endY, bool mayPassOverOrUnder) => null;

        /// <summary>Why a platform may not stand there: a loading place does; null when none does, and then it is another platform.</summary>
        public static string PlatformRefusal(EntityManager em, Entity segment, int side, float from, float to) => null;

        /// <summary>Why removing or moving placed assets is refused: a loading place stands beside the track of one of their decks.</summary>
        public static string DeckRemovalRefusal(EntityManager em, ICollection<int> assetIds) => null;

        /// <summary>Tells the player which terminal loses a loading place when its track goes by force.</summary>
        public static void NoticeForcedRemoval(EntityManager em, Entity segment)
        {
        }
    }
}
