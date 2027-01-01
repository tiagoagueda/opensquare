using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The station tool's parts mode (#1390, plan P4): a plain object the tool owns and feeds the pointer to, so the tool
    /// keeps its own input, Esc ladder and panels. With a kind picked from <see cref="Catalog"/> (pictures first:
    /// <see cref="StationPartCatalog.Icon"/>; name and price only on mouse-over, <see cref="Tooltip"/>), <see cref="Hover"/>
    /// lays the part out where the pointer is and judges it with <see cref="StationPartPlacer.Plan"/> (the command's
    /// answer); <see cref="Click"/> gives the command to send, or nothing for the first click of a footbridge, underpass,
    /// crossing or concourse over the tracks (they go from where the first click was to the second); <see cref="Draw"/>
    /// draws the preview, green where it can go and red where it cannot. What a part links is found for the player:
    /// a way up or down links the nearest footbridge, underpass, hall or entrance; a hall or entrance the nearest platform
    /// and hall; gates and machines the hall they stand in. A platform's end takes a ramp where the end is reached at track
    /// level, else a barrier (decided). The tool's hook: arm with <see cref="Arm"/>, call <see cref="Hover"/> each frame
    /// with the ground hit, <see cref="Click"/> on a left click and enqueue what it returns, <see cref="RemoveAt"/> for the
    /// bulldozer, <see cref="Draw"/> in LateUpdate, and show <see cref="Tooltip"/> over the catalog and the preview.
    /// </summary>
    public sealed class StationPartsMode
    {
        /// <summary>How far a hall or an entrance looks for a platform to link, m; a way up or down for a part above or below.</summary>
        public const float HallReach = 30f, WayReach = 12f;

        static Mesh s_Cube;
        static Material s_Good, s_Bad;

        float3? m_From;
        float m_Yaw;

        /// <summary>The kinds the catalog shows, in order.</summary>
        public static IReadOnlyList<StationPartKind> Catalog => StationPartChecks.Placeable;

        /// <summary>The kind a click places, or 0 when the mode is off.</summary>
        public StationPartKind Kind { get; private set; }

        public bool Armed => Kind != 0;

        /// <summary>The plan where the pointer is, or null.</summary>
        public StationPartPlan Preview { get; private set; }

        /// <summary>The first click's point of a part placed with two, or null.</summary>
        public float3? From => m_From;

        /// <summary>A stretch's or hall's length and a hall's width the player set (0: the defaults).</summary>
        public float Length { get; set; }

        public float Width { get; set; }

        /// <summary>Picks a kind (0, or one the player does not place, stops the mode).</summary>
        public void Arm(StationPartKind kind)
        {
            Kind = StationPartChecks.IsPlaceable(kind) ? kind : 0;
            m_From = null;
            Preview = null;
        }

        /// <summary>Turns a part standing on its own by 15° steps (R).</summary>
        public void Turn(int steps) => m_Yaw = math.radians(math.round(math.degrees(m_Yaw) / 15f) * 15f + 15f * steps) % (2f * math.PI);

        /// <summary>Esc: drops the first click, else stops; false when there was nothing to drop.</summary>
        public bool StepBack()
        {
            if (m_From != null)
            {
                m_From = null;
                return true;
            }

            if (!Armed) return false;
            Arm(0);
            return true;
        }

        /// <summary>The request for the pointer at <paramref name="hit"/>, with what it links.</summary>
        public PartRequest RequestAt(EntityManager em, float3 hit)
        {
            StationPartKind kind = Kind;
            var links = new List<float3>();
            var request = PartRequest.At(kind, hit);
            request.Yaw = m_Yaw;
            request.Length = Length;
            request.Width = Width;
            if (StationPartCatalog.TwoClicks(kind))
            {
                float3 a = m_From ?? hit;
                links.Add(a);
                links.Add(hit);
                request.Point = (a + hit) * 0.5f;
            }
            else if (StationPartChecks.IsVertical(kind))
            {
                Entity platform = StationQueries.PlatformAt(em, hit, StationPartPlacer.PlatformReach);
                if (platform != Entity.Null) links.Add(StationPartPlacer.PointOn(em, platform));
                Entity way = NearestPart(em, hit, WayReach, k => StationPartChecks.IsCrossing(k) || StationPartChecks.IsHall(k) || StationPartChecks.ReachesStreet(k));
                if (way != Entity.Null) links.Add(em.GetComponentData<StationPart>(way).Position);
            }
            else if (StationPartChecks.IsHall(kind) || StationPartChecks.ReachesStreet(kind))
            {
                Entity platform = StationQueries.PlatformAt(em, hit, HallReach);
                if (platform != Entity.Null) links.Add(StationPartPlacer.PointOn(em, platform));
                Entity hall = NearestPart(em, hit, HallReach, StationPartChecks.IsHall);
                if (hall != Entity.Null) links.Add(em.GetComponentData<StationPart>(hall).Position);
            }
            else if (!StationPartChecks.StandsOnPlatform(kind) || StationQueries.PlatformAt(em, hit, StationPartPlacer.PlatformReach) == Entity.Null)
            {
                // Gates, machines, the control room, the vacuum plant: the hall they stand in, else the nearest platform.
                Entity hall = NearestPart(em, hit, StationPartPlacer.PartReach, StationPartChecks.IsHall);
                if (hall != Entity.Null) links.Add(em.GetComponentData<StationPart>(hall).Position);
                else
                {
                    Entity platform = StationQueries.PlatformAt(em, hit, HallReach);
                    if (platform != Entity.Null) links.Add(StationPartPlacer.PointOn(em, platform));
                }
            }

            request.Links = links.ToArray();
            return request;
        }

        static Entity NearestPart(EntityManager em, float3 point, float reach, System.Func<StationPartKind, bool> wanted)
        {
            Entity best = Entity.Null;
            float bestD = reach;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>());
            using Unity.Collections.NativeArray<Entity> all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in all)
            {
                StationPart p = em.GetComponentData<StationPart>(e);
                if (!wanted(p.Kind)) continue;
                float d = StationPartPlacer.DistanceToFootprint(p, point.xz);
                if (d < bestD)
                {
                    best = e;
                    bestD = d;
                }
            }

            return best;
        }

        /// <summary>Lays out and judges the part where the pointer is; a platform's end takes a ramp only where it may (else a barrier).</summary>
        public StationPartPlan Hover(EntityManager em, float3 hit)
        {
            if (!Armed)
            {
                Preview = null;
                return null;
            }

            PartRequest request = RequestAt(em, hit);
            if (StationPartChecks.AtPlatformEnd(request.Kind))
            {
                request.Kind = StationPartKind.EndRamp;
                StationPartPlan ramp = StationPartPlacer.Plan(em, request);
                if (ramp.Allowed || (Kind == StationPartKind.EndRamp && !RefusedFor(ramp, PartCheck.Level)))
                {
                    Preview = ramp;
                    return ramp;
                }

                request.Kind = StationPartKind.EndBarrier;
            }

            Preview = StationPartPlacer.Plan(em, request);
            return Preview;
        }

        static bool RefusedFor(StationPartPlan plan, PartCheck check)
        {
            PartJudgement? refusal = plan.Checks.Refusal;
            return refusal != null && refusal.Value.Check == check;
        }

        /// <summary>
        /// A left click at <paramref name="hit"/>: the command to enqueue, or null (the first click of a part placed with
        /// two, or a part that cannot go there: <see cref="Preview"/> says why).
        /// </summary>
        public PlacePartCommand Click(EntityManager em, float3 hit)
        {
            if (!Armed) return null;
            if (StationPartCatalog.TwoClicks(Kind) && m_From == null)
            {
                m_From = hit;
                return null;
            }

            StationPartPlan plan = Hover(em, hit);
            if (plan == null || !plan.Allowed) return null;
            m_From = null;
            return new PlacePartCommand(plan.Request);
        }

        /// <summary>The bulldozer on a part: the command to enqueue, or null when no part is there.</summary>
        public static RemovePartCommand RemoveAt(EntityManager em, float3 hit) =>
            StationPartPlacer.PartAt(em, hit) != Entity.Null ? new RemovePartCommand(hit) : null;

        /// <summary>The mouse-over of a catalog button or the preview: the name, then the price or why it cannot go there.</summary>
        public static string Tooltip(StationPartKind kind, StationPartPlan plan = null)
        {
            string name = StationPartCatalog.Name(kind);
            if (plan == null) return name;
            if (!plan.Allowed) return name + "\n" + Translations.T(plan.Reason);
            string price = plan.Cents > 0 ? MunicipalBudget.Money(plan.Cents) : string.Empty;
            string warning = string.IsNullOrEmpty(plan.Reason) ? string.Empty : "\n" + Translations.T(plan.Reason);
            return price.Length > 0 ? name + " · " + price + warning : name + warning;
        }

        /// <summary>Draws the preview: the part's box, green where it can go, red where it cannot.</summary>
        public void Draw(bool refused = false)
        {
            StationPartPlan plan = Preview;
            if (plan == null) return;
            EnsureAssets();
            Matrix4x4 m = StationPartsView.BoxMatrix(plan.Part);
            Graphics.RenderMesh(new RenderParams(plan.Allowed && !refused ? s_Good : s_Bad), s_Cube, 0, m);
        }

        static void EnsureAssets()
        {
            if (s_Cube == null) s_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            if (s_Good == null) s_Good = ViewColours.Unlit(Core.Setup.ViewTone.Valid);
            if (s_Bad == null) s_Bad = ViewColours.Unlit(Core.Setup.ViewTone.Invalid);
        }
    }
}
