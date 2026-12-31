using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>The ground of the terminals no wild tree is drawn on (#1749).</summary>
    public static partial class FreightQueries
    {
        /// <summary>
        /// Clears the ground of every loading place, store, gate, other part and hump tower of the terminals, <paramref name="margin"/>
        /// metres round each, for the drawing and for the stands (issue #1823).
        /// </summary>
        public static void Clear(EntityManager em, GroundClearing into, float margin)
        {
            // A hump's tower is no part of a terminal: it stands wherever the track has that role.
            foreach (Entity track in All<FreightTrack>(em))
            {
                if (!TryTower(em, track, out float2 at, out float yaw)) continue;
                Core.Terrain.Layers.GreenCover.SinCosDegrees(yaw, out float sin, out float cos); // the stands save what it clears: the same on every machine
                into.AddRect(at.x, at.y, FreightPartModels.HumpTower.Length * 0.5f + margin, FreightPartModels.HumpTower.Width * 0.5f + margin, sin, cos);
            }

            if (!Any(em)) return;
            var ground = new List<Rect2>();
            Footprints<LoadingPlace>(em, ground);
            Footprints<FreightStorage>(em, ground);
            Footprints<TerminalPart>(em, ground);
            foreach (Rect2 r in ground)
            {
                if (r.HalfSize.x > 0f && r.HalfSize.y > 0f) into.AddRect(r.Centre.x, r.Centre.y, r.HalfSize.y + margin, r.HalfSize.x + margin, r.Forward.x, r.Forward.y);
            }
        }

        /// <summary>The ground of a drawn platform; one in a tunnel leaves the wood over it standing.</summary>
        static void PlatformGround(EntityManager em, Entity segment, float from, float to, int side, float width, List<Rect2> into)
        {
            if (Stations.StationPartPlacer.LevelAt(em, segment, from, to, out _, out _) == Core.Transit.StationLevel.Underground) return;
            Strip(Stations.StationQueries.Track(em, segment), from, to, side, width, into);
        }

        /// <summary>The wood on the ground of platforms beside tracks (issue #1823), what they share once.</summary>
        public static Core.Forestry.ForestStands.Felling WoodOfPlatforms(EntityManager em, params (Entity segment, float from, float to, int side, float width)[] platforms)
        {
            var ground = new List<Rect2>();
            foreach ((Entity segment, float from, float to, int side, float width) in platforms) PlatformGround(em, segment, from, to, side, width, ground);
            return Zoning.WoodlandWorks.OfRects(ground);
        }

        /// <summary>The same for a platform as it was checked.</summary>
        public static Core.Forestry.ForestStands.Felling WoodOf(EntityManager em, Entity segment, Core.Transit.PlatformPlan plan) =>
            WoodOfPlatforms(em, (segment, plan.From, plan.To, plan.Side, plan.Width));

        /// <summary>The same for the two faces of an island between two tracks.</summary>
        public static Core.Forestry.ForestStands.Felling WoodOf(EntityManager em, Entity near, Entity far, Core.Transit.IslandPlan plan) =>
            WoodOfPlatforms(em, (near, plan.Near.From, plan.Near.To, plan.Near.Side, plan.FaceWidth), (far, plan.Far.From, plan.Far.To, plan.Far.Side, plan.FaceWidth));

        /// <summary>Clears the ground of the platforms of drawn stations, <paramref name="margin"/> metres round each.</summary>
        public static void ClearPlatforms(EntityManager em, GroundClearing into, float margin)
        {
            var ground = new List<Rect2>();
            foreach (Entity e in All<Stations.Platform>(em))
            {
                Stations.Platform p = em.GetComponentData<Stations.Platform>(e);
                if (!p.Legacy) PlatformGround(em, p.Segment, p.From, p.To, p.Side, p.Width, ground); // an old one stands on its facility's ground
            }

            foreach (Rect2 r in ground) into.AddRect(r.Centre.x, r.Centre.y, r.HalfSize.y + margin, r.HalfSize.x + margin, r.Forward.x, r.Forward.y);
        }

        /// <summary>The wood on the ground a loading place would take (issue #1823): its rectangle, or its strip beside the track <paramref name="segment"/>. One on a platform takes none.</summary>
        public static Core.Forestry.ForestStands.Felling WoodOf(EntityManager em, Entity segment, LoadingPlacePlan plan)
        {
            LoadingPlaceRequest r = plan.Request;
            var ground = new List<Rect2>();
            if (r.Host == LoadingHost.Ground) ground.Add(r.Ground);
            else if (r.Host != LoadingHost.Platform && segment != Entity.Null) Strip(Stations.StationQueries.Track(em, segment), r.From, r.To, r.Side, r.Width, ground);
            return Zoning.WoodlandWorks.OfRects(ground);
        }

        /// <summary>The wood on the ground of a terminal's part or store.</summary>
        public static Core.Forestry.ForestStands.Felling WoodOf(FreightPartPlan plan) => Zoning.WoodlandWorks.OfRects(new[] { plan.Ground });

        static void Footprints<T>(EntityManager em, List<Rect2> into) where T : unmanaged, IComponentData
        {
            foreach (Entity e in All<T>(em)) Footprint(em, e, into);
        }
    }
}
