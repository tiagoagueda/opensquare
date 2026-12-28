using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Simulation.Underground
{
    // The bores of a standing tunnel against the lanes in it (#1758): what the lanes need, what is dug, the brief the
    // rules equip it by, and what a wider bore would run into.
    public static partial class UndergroundTunnels
    {
        /// <summary>
        /// The bores the lanes of a section need in a tunnel built as <paramref name="how"/>, before its form adds to
        /// them (a service bore) and whatever was dug: its method, layout and form, and room for its sidewalks where it
        /// keeps them. By today's rule, every strip it carries; with <paramref name="before"/> by the rule tunnels
        /// were dug by before that (#1744, <see cref="TunnelStrips.Before"/>).
        /// </summary>
        public static TunnelSection NeededBores(CrossSection section, in RoadTunnel how, float length, bool before = false)
        {
            TunnelForm form = TunnelForms.Built(how.Form);
            RoadTunnelNeeds needs = NeedsOf(section, TunnelSidewalkRules.Sized(how.Sidewalks), before: before);
            needs.JetFans = HasFans(section, length);
            return Bores(section, needs, TunnelForms.ShapeOf(how.Method, form), how.Layout, length, DigClass.Soil, form, how.OverheadBore, before,
                WideOf(section, how.Fittings));
        }

        /// <summary>
        /// The bores as they stand, before the form adds to them: the ones dug where they are more than the lanes
        /// need (#1758). A tunnel that stays as it was dug before every strip counted (<see cref="TunnelDugBore.Pinned"/>,
        /// #1744) is measured by the rule of then.
        /// </summary>
        public static TunnelSection DugBores(CrossSection section, in RoadTunnel how, float length) =>
            TunnelLaneChanges.Cover(how.Dug, NeededBores(section, how, length, how.Dug.Pinned));

        /// <summary>
        /// Marks every tunnel as dug by the rule of before every strip counted (#1744): for a city saved before that
        /// rule, whose tunnels stay as they were dug, with their upkeep and their room below ground, and are not
        /// billed. Nothing else changes on them. With <paramref name="railwaysOnly"/> the railways' alone, for a city
        /// saved between that rule and the one that sizes a railway's bores for its loading gauge (#1763).
        /// </summary>
        public static int PinAsDugBefore(EntityManager em, bool railwaysOnly = false)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<RoadTunnel>());
            using Unity.Collections.NativeArray<Entity> tunnels = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            int pinned = 0;
            foreach (Entity e in tunnels)
            {
                if (railwaysOnly && !IsRailway(SegmentCrossSection.Read(em, e))) continue;
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                how.Dug.Pinned = true;
                em.SetComponentData(e, how);
                pinned++;
            }

            return pinned;
        }

        /// <summary>
        /// A standing tunnel as the rules equip it (<see cref="TunnelSafety.Equip"/>): its whole length with these lanes
        /// in these bores, so that the equipment of two sets of lanes can be told apart. Its ends are not looked at:
        /// entrances are priced each by itself.
        /// </summary>
        public static TunnelBrief BriefOf(CrossSection section, in TunnelSection bores, in RoadTunnel how, float length, float underWater, float depth, float grade) => new TunnelBrief
        {
            Length = length,
            UnderWater = underWater,
            MeanDepth = depth,
            MaxDepth = depth,
            Grade = grade,
            Section = bores,
            Rail = IsRailway(section),
            Use = UseOf(section),
            SpeedKmh = SpeedOf(section),
            TwoWayBore = !IsOneWay(section, how.Dug.Pinned) && bores.Bores < 2 && bores.Decks < 2,
            HardShoulder = HasShoulder(section, how.Dug.Pinned),
            Fittings = how.Fittings,
        };

        /// <summary>The steepest grade of a segment, as a fraction.</summary>
        public static float SteepestGrade(in RoadSegment s)
        {
            float3[] profile = RoadGrading.CurveProfile(s.Curve);
            float steepest = 0f;
            for (int k = 1; k < profile.Length; k++)
            {
                float run = math.distance(profile[k - 1].xz, profile[k].xz);
                if (run > 0.5f) steepest = math.max(steepest, math.abs(profile[k].y - profile[k - 1].y) / run);
            }

            return steepest;
        }

        /// <summary>
        /// Why a segment's tunnel cannot be widened to <paramref name="after"/>, in English for the UI to translate,
        /// or null: something below the city that cannot be moved lies where the wider bores would be, and does not
        /// lie in the way of the bores that stand (<paramref name="dug"/>). Utility lines in the way are moved at a
        /// price, <paramref name="relocateCents"/>. The tunnel's own segments (<paramref name="tunnel"/>), the roads
        /// that meet this one and their lines are not in its way; nor is a station box its track runs through.
        /// </summary>
        public static string WideningClash(EntityManager em, Entity segment, CrossSection section, in TunnelSection dug, in TunnelSection after,
            IReadOnlyList<Entity> tunnel, out long relocateCents)
        {
            relocateCents = 0;
            if (!MapSession.HasMap) return null;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            float3[] profile = RoadGrading.CurveProfile(s.Curve);
            bool[] inside = InTunnel(em, segment, MapSession.Current, profile);
            var owner = new UndergroundOwner(UndergroundKind.Tunnel, UndergroundIndex.OwnerId(em, segment));
            var wide = new List<UndergroundVolume>();
            var now = new List<UndergroundVolume>();
            var route = new List<Vector3>();
            for (int k = 0; k < profile.Length; k++)
            {
                if (!inside[k]) continue;
                route.Add(new Vector3(profile[k].x, profile[k].y, profile[k].z));
                if (k == 0 || !inside[k - 1]) continue;
                Volumes(owner, profile[k - 1], profile[k], after, wide);
                Volumes(owner, profile[k - 1], profile[k], dug, now);
            }

            if (wide.Count == 0) return null;
            var own = new HashSet<long> { owner.Id };
            if (tunnel != null)
            {
                foreach (Entity e in tunnel) own.Add(UndergroundIndex.OwnerId(em, e));
            }

            foreach (Entity node in new[] { s.Start, s.End })
            {
                if (!em.HasBuffer<NodeSegment>(node)) continue;
                DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                for (int i = 0; i < arms.Length; i++) own.Add(UndergroundIndex.OwnerId(em, arms[i].Segment));
            }

            bool railway = IsRailway(section);
            var others = new List<UndergroundVolume>();
            foreach (UndergroundVolume v in UndergroundIndex.Collect(em))
            {
                if ((v.Kind == UndergroundKind.Tunnel || v.Kind == UndergroundKind.UtilityLine) && own.Contains(v.Owner.Id)) continue;
                if (railway && v.Kind == UndergroundKind.Station && v.Owner.Detail == UndergroundStations.BoxDetail && UndergroundStations.RunsThrough(v, route, section.HalfWidth)) continue;
                others.Add(v);
            }

            ClashResolution clash = ClashCheck.Resolve(wide, others, Surface, RoadEngineering.TunnelMinCover);
            if (clash.Clear) return null;
            ClashResolution before = ClashCheck.Resolve(now, others, Surface, RoadEngineering.TunnelMinCover);
            if (clash.CanRelocate)
            {
                relocateCents = math.max(0L, clash.RelocateCents - (before.Clear || !before.CanRelocate ? 0L : before.RelocateCents));
                return null;
            }

            // What the standing bores run into already (a save from other rules) does not stop them growing.
            if (!before.Clear && !before.CanRelocate) return null;
            foreach (Clash c in ClashCheck.Find(wide, others))
            {
                if (c.Owner.Kind == UndergroundKind.UtilityLine) continue;
                return AssetUnderground.IsNamed(c.Owner) ? UndergroundIndex.BlockedText(c.Owner) : BlockedText(c.Owner.Kind);
            }

            return null;
        }
    }
}
