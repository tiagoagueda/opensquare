using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// Asks what is below ground before a landmark or a building is put down by hand, proposed, moved or placed by a new
    /// game (issue #1688, decided 25 and 28 Dec 2026): the room it keeps below ground (<see cref="AssetUnderground"/>)
    /// may not cut into a tunnel, a station, a car park, a mall or a gallery that is there, whoever places it, in god mode
    /// and in the scenario editor too. Pipes and cables are moved at a price. The rule is <see cref="SitingCheck"/>;
    /// <see cref="PlacedUnderground"/> is the other direction, later works against what stands. One is made for one
    /// command or one look of a tool: it reads the underground once, and only when something takes room there. Nothing
    /// that stands is ever asked, so an older save keeps what overlaps in it. Main thread only.
    /// </summary>
    public sealed class PlacingUnderground
    {
        readonly EntityManager m_Em;
        readonly ICollection<int> m_Going;
        readonly bool m_Upgrade;
        List<UndergroundVolume> m_Existing, m_Held;
        Dictionary<long, List<float3>> m_Mouths;

        /// <param name="em">The world.</param>
        /// <param name="going">Placed assets whose place is taken (the units a landmark is built over, the asset being moved), or null: their own decks' tunnels and lines are not in the way, and lines through their rooms are not moved a second time.</param>
        /// <param name="upgrade">Whether only the rooms that <paramref name="going"/> does not have already count: what runs through those stays as it is.</param>
        public PlacingUnderground(EntityManager em, ICollection<int> going = null, bool upgrade = false)
        {
            m_Em = em;
            m_Going = going != null && going.Count > 0 ? going : null;
            m_Upgrade = upgrade;
        }

        /// <summary>The ground as it lies, for <see cref="AddRooms"/>; null without a map.</summary>
        public static Func<double, double, double> Ground => MapSession.HasMap ? (x, z) => MapSession.GroundHeight((float)x, (float)z) : (Func<double, double, double>)null;

        /// <summary>Adds the rooms an asset would keep below ground at a place; none for most props. <paramref name="ground"/> is the ground as it will be under it.</summary>
        public static void AddRooms(AssetDefinition d, float2 p, float yaw, PlacementFrame frame, float size, Func<double, double, double> ground, List<UndergroundVolume> into) =>
            AssetUnderground.Volumes(d, -1, p.x, p.y, yaw, frame, size, ground, into);

        /// <summary>What is in the way of these rooms and what moving the lines through them costs; null when there are none.</summary>
        public SitingVerdict Check(List<UndergroundVolume> rooms)
        {
            if (rooms == null || rooms.Count == 0) return null;
            Read();
            return SitingCheck.Judge(rooms, m_Existing, m_Held, m_Upgrade, PassesAt);
        }

        /// <summary>
        /// The same for something that stands already, whose placed assets are <paramref name="units"/>: its own decks'
        /// tunnels and lines are not in its way.
        /// </summary>
        public SitingVerdict CheckStanding(List<UndergroundVolume> rooms, ICollection<int> units)
        {
            if (rooms == null || rooms.Count == 0) return null;
            Read();
            HashSet<long> own = OwnOf(units);
            return SitingCheck.Judge(rooms, own.Count == 0 ? m_Existing : m_Existing.FindAll(v => !IsOwn(v, own)), passes: PassesAt);
        }

        /// <summary>The same against tunnels that are only planned (a real map's, before they are dug), with where each has its mouths, by owner id.</summary>
        public static SitingVerdict CheckPlanned(List<UndergroundVolume> rooms, List<UndergroundVolume> tunnels, Dictionary<long, List<float3>> mouths) =>
            rooms == null || rooms.Count == 0 ? null : SitingCheck.Judge(rooms, tunnels, passes: (there, room) => Passes(there, room, mouths));

        static bool IsOwn(UndergroundVolume v, HashSet<long> own) =>
            (v.Kind == UndergroundKind.Tunnel || v.Kind == UndergroundKind.UtilityLine) && own.Contains(v.Owner.Id);

        /// <summary>The owners of what lies along placed assets' own decks: a deck that dips below ground, and what is buried along it.</summary>
        HashSet<long> OwnOf(ICollection<int> ids)
        {
            var own = new HashSet<long>(); // looked up, never walked
            using (EntityQuery query = m_Em.CreateEntityQuery(ComponentType.ReadOnly<LandmarkDeck>()))
            using (NativeArray<Entity> decks = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in decks)
                {
                    if (ids.Contains(m_Em.GetComponentData<LandmarkDeck>(e).AssetId)) own.Add(UndergroundIndex.OwnerId(m_Em, e));
                }
            }

            using (EntityQuery query = m_Em.CreateEntityQuery(ComponentType.ReadOnly<LandmarkUtilityRun>()))
            using (NativeArray<Entity> runs = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in runs)
                {
                    if (ids.Contains(m_Em.GetComponentData<LandmarkUtilityRun>(e).AssetId)) own.Add(UndergroundIndex.OwnerId(m_Em, e));
                }
            }

            return own;
        }

        void Read()
        {
            if (m_Existing != null) return;
            m_Existing = UndergroundIndex.Collect(m_Em, null, SitingCheck.Relevant);
            m_Held = new List<UndergroundVolume>();
            if (m_Going == null) return;
            foreach (PlacedAsset a in PlacedAssets.All(m_Em))
            {
                if (m_Going.Contains(a.Id)) AddRooms(AssetCatalog.Current?.Find(a.AssetKey)?.Definition, a.Position, a.Yaw, a.MapFrame, a.SizeFactor, Ground, m_Held);
            }

            HashSet<long> own = OwnOf(m_Going); // they go with the asset
            if (own.Count > 0) m_Existing.RemoveAll(v => IsOwn(v, own));
        }

        /// <summary>
        /// A tunnel whose mouth is at a bridge's end is built with its abutment, and a gallery that ends there goes round
        /// it, as when they are built after the bridge (<see cref="BuiltBridgeFoundations.LeaveOut"/>, #1686).
        /// </summary>
        bool PassesAt(UndergroundVolume there, UndergroundVolume room) => Passes(there, room, m_Mouths ??= Mouths());

        static bool Passes(UndergroundVolume there, UndergroundVolume room, Dictionary<long, List<float3>> mouths)
        {
            if (there.Kind != UndergroundKind.Tunnel && there.Kind != UndergroundKind.Gallery || !AssetUnderground.IsBridge(room.Owner)) return false;
            if (!mouths.TryGetValue(there.Owner.Id, out List<float3> ends)) return false;
            foreach (float3 at in ends)
            {
                if (BridgeUnderground.MeetsAt(room, at.x, at.z)) return true;
            }

            return false;
        }

        /// <summary>Where each road's or railway's tunnel comes out of the ground or goes on in a landmark's deck, and each gallery ends, by owner.</summary>
        Dictionary<long, List<float3>> Mouths()
        {
            var mouths = new Dictionary<long, List<float3>>(); // looked up, never walked
            using (EntityQuery query = m_Em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<Entity> segments = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in segments)
                {
                    if (!UndergroundTunnels.IsTunnel(m_Em, e)) continue;
                    RoadSegment s = m_Em.GetComponentData<RoadSegment>(e);
                    var ends = new List<float3>(2);
                    if (UndergroundTunnels.PortalAtEnd(m_Em, e, false) || MeetsADeck(e, s.Start)) ends.Add(s.Curve.Position(0f));
                    if (UndergroundTunnels.PortalAtEnd(m_Em, e, true) || MeetsADeck(e, s.End)) ends.Add(s.Curve.Position(1f));
                    if (ends.Count > 0) mouths[UndergroundIndex.OwnerId(m_Em, e)] = ends;
                }
            }

            using (EntityQuery query = m_Em.CreateEntityQuery(ComponentType.ReadOnly<UtilityGallery>()))
            using (NativeArray<Entity> galleries = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in galleries)
                {
                    UtilityGallery g = m_Em.GetComponentData<UtilityGallery>(e);
                    mouths[UndergroundIndex.OwnerId(m_Em, e)] = new List<float3> { g.A, g.B };
                }
            }

            return mouths;
        }

        /// <summary>Whether a tunnel goes on in a landmark's own deck at a node: it was built up to it.</summary>
        bool MeetsADeck(Entity segment, Entity node)
        {
            if (m_Em.HasComponent<LandmarkDeck>(segment) || !m_Em.HasBuffer<NodeSegment>(node)) return false;
            foreach (NodeSegment arm in m_Em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (arm.Segment != segment && m_Em.HasComponent<LandmarkDeck>(arm.Segment)) return true;
            }

            return false;
        }

        /// <summary>Why it cannot stand there: what is in the way first (English, marked for translation), or null.</summary>
        public static string Reason(EntityManager em, SitingVerdict verdict) => verdict == null || !verdict.Blocked ? null : Text(em, verdict.Blocking[0].Owner);

        /// <summary>What an owner's volume is, as a landmark's refusal names it (English, marked for translation).</summary>
        public static string Text(EntityManager em, UndergroundOwner owner)
        {
            switch (owner.Kind)
            {
                case UndergroundKind.Tunnel:
                    return Text(UseOf(em, owner.Id));
                case UndergroundKind.Station when owner.Detail == UndergroundMalls.OwnerDetail:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): its foundations or cellars would cut into this
                    return Translations.Mark("An underground shopping level is in the way below ground.");
                case UndergroundKind.Station when IsRescue(em, owner):
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): the platforms in a very long railway tunnel where a burning train stops and people leave it are where its foundations or cellars would be
                    return Translations.Mark("The rescue platforms of a railway tunnel are in the way below ground.");
                case UndergroundKind.Station:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): its foundations or cellars would cut into this
                    return Translations.Mark("An underground station is in the way below ground.");
                case UndergroundKind.CarPark:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): its foundations or cellars would cut into this
                    return Translations.Mark("An underground car park is in the way below ground.");
                case UndergroundKind.Gallery:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): a walk-through tunnel for pipes and cables is where its foundations or cellars would be
                    return Translations.Mark("A utility gallery is in the way below ground.");
                default:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): something is where its foundations or cellars would be
                    return Translations.Mark("Something is in the way below ground.");
            }
        }

        /// <summary>Whether a station's volume is that of rescue platforms in a railway tunnel, or of the ways out of them: no train stops there otherwise.</summary>
        static bool IsRescue(EntityManager em, UndergroundOwner owner)
        {
            if (owner.Detail != TunnelHalls.Detail && owner.Detail != TunnelHalls.WayOutDetail) return false;
            foreach (Entity e in TunnelHallEditor.All(em))
            {
                if (UndergroundIndex.OwnerId(em, e) == owner.Id) return em.GetComponentData<TunnelHall>(e).Shape.Kind == TunnelHallKind.Rescue;
            }

            return false;
        }

        /// <summary>The same for a tunnel by what runs in it; null when that is not known.</summary>
        public static string Text(TunnelUse? use)
        {
            switch (use)
            {
                case TunnelUse.Road:
                case TunnelUse.BusRoad:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): its foundations or cellars would cut into this
                    return Translations.Mark("A road tunnel is in the way below ground.");
                case TunnelUse.Tram:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): its foundations or cellars would cut into this
                    return Translations.Mark("A tram tunnel is in the way below ground.");
                case TunnelUse.Metro:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): its foundations or cellars would cut into this
                    return Translations.Mark("A metro tunnel is in the way below ground.");
                case TunnelUse.LightRail:
                case TunnelUse.MainLine:
                case TunnelUse.HighSpeed:
                case TunnelUse.Rack:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): its foundations or cellars would cut into this
                    return Translations.Mark("A railway tunnel is in the way below ground.");
                case TunnelUse.Maglev:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): the tunnel of a magnetic levitation train is where its foundations or cellars would be
                    return Translations.Mark("A maglev tunnel is in the way below ground.");
                case TunnelUse.VacuumTube:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): the tunnel of a line whose trains run in an airless tube is where its foundations or cellars would be
                    return Translations.Mark("A vacuum tube's tunnel is in the way below ground.");
                case TunnelUse.Monorail:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): its foundations or cellars would cut into this
                    return Translations.Mark("A monorail tunnel is in the way below ground.");
                case TunnelUse.Funicular:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): its foundations or cellars would cut into this
                    return Translations.Mark("A funicular tunnel is in the way below ground.");
                case TunnelUse.FootCycle:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): a tunnel for walking and cycling is where its foundations or cellars would be
                    return Translations.Mark("A path's tunnel is in the way below ground.");
                case TunnelUse.Canal:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): its foundations or cellars would cut into this
                    return Translations.Mark("A canal tunnel is in the way below ground.");
                default:
                    // TRANSLATORS: Why a landmark or building cannot be placed here (#1688): its foundations or cellars would cut into this
                    return Translations.Mark("A tunnel is in the way below ground.");
            }
        }

        /// <summary>What runs in the tunnel an owner id names: a road's or railway's, or a line's; null when neither is found.</summary>
        static TunnelUse? UseOf(EntityManager em, long id)
        {
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<Entity> segments = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in segments)
                {
                    if (UndergroundIndex.OwnerId(em, e) == id) return UndergroundTunnels.UseOf(SegmentCrossSection.Read(em, e));
                }
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<LineTunnel>()))
            using (NativeArray<Entity> lines = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in lines)
                {
                    if (UndergroundIndex.OwnerId(em, e) != id) continue;
                    DynamicBuffer<LineTunnel> pieces = em.GetBuffer<LineTunnel>(e, true);
                    if (pieces.Length > 0) return pieces[0].Use;
                }
            }

            return null;
        }
    }
}
