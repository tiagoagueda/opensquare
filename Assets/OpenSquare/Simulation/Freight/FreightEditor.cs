using System.Collections.Generic;
using OpenSquare.Core.Freight;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// Changes to freight terminals (#1363): yards, roles, places, stores and parts, and what the road editor does to track
    /// that has them. The commands check first; nothing here asks for money. Nothing is drawn yet: every change answers
    /// <see cref="NotBuilt"/>, and an edit of track finds nothing to carry over.
    /// </summary>
    public static class FreightEditor
    {
        /// <summary>The reason every freight command gives until it does its work. No tool sends one before, so no player reads it.</summary>
        public const string NotBuilt = "not built yet";

        /// <summary>Lays the tracks of a plan and gives each its role; the segments, first track first.</summary>
        public static List<Entity> LayYard(EntityManager em, YardPlan plan, out string reason)
        {
            reason = NotBuilt;
            return new List<Entity>();
        }

        public static bool SetRole(EntityManager em, Entity segment, FreightTrackRole role, out string reason)
        {
            reason = NotBuilt;
            return false;
        }

        /// <summary>Builds a checked loading place; it joins the terminal near it or starts one.</summary>
        public static Entity AddPlace(EntityManager em, Entity segment, LoadingPlacePlan plan, long valueCents, long paidCents, long firmBuilding = 0) => Entity.Null;

        public static Entity AddStorage(EntityManager em, in FreightStorage storage) => Entity.Null;

        public static Entity AddPart(EntityManager em, in TerminalPart part) => Entity.Null;

        /// <summary>Takes a place, a store or a part away; a terminal left with none goes too.</summary>
        public static void Remove(EntityManager em, Entity placeStorageOrPart)
        {
        }

        /// <summary>The terminal a part put at a point would join, or <see cref="Entity.Null"/> for a new one.</summary>
        public static Entity TerminalNear(EntityManager em, float2 at, float reach) => Entity.Null;

        // ---------------------------------------------------------------- edits of the track, called by the road editor

        /// <summary>Takes the role and the loading places off a segment about to be split; null when it has neither.</summary>
        public static FreightTaken TakeFrom(EntityManager em, Entity segment) => null;

        /// <summary>
        /// Puts what <see cref="TakeFrom"/> took on the two pieces of a segment cut <paramref name="splitAt"/> metres along
        /// its <paramref name="length"/>: a place across the cut is a place on each side, together as long as before.
        /// </summary>
        public static void CarryOverSplit(EntityManager em, FreightTaken taken, float splitAt, float length, Entity left, float leftLength, Entity right, float rightLength)
        {
        }

        /// <summary>Puts what was on two segments on the one they were joined into.</summary>
        public static void CarryOverJoin(EntityManager em, FreightTaken first, FreightTaken second, float firstLength, Entity joined)
        {
        }

        /// <summary>A segment is about to go: the loading places still beside it go with it.</summary>
        public static void SegmentGone(EntityManager em, Entity segment)
        {
        }
    }
}
