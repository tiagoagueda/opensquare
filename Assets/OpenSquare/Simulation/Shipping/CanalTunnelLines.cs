using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Simulation.Shipping
{
    /// <summary>A canal tunnel (#1679, <see cref="CanalTunnels"/>); its line is in <see cref="CanalTunnelPoint"/>, its bores in <see cref="LineTunnel"/>.</summary>
    public struct CanalTunnel : IComponentData
    {
        /// <summary>Shown to the player: canal tunnel 1, 2...</summary>
        public int Number;

        /// <summary>Its boats: an index into <see cref="TunnelLineProfiles.CanalBoats"/>.</summary>
        public byte Boat;

        public bool TwoWay, Towpath;

        /// <summary>Its water's height, the same from end to end.</summary>
        public float Level;

        public long CostCents;
    }

    [InternalBufferCapacity(0)]
    public struct CanalTunnelPoint : IBufferElementData
    {
        public float2 At;
    }

    /// <summary>
    /// Canal tunnels: checked, dug, put on the boats' network once they are open and kept there while the waters outside
    /// change. Main thread.
    /// </summary>
    public static class CanalTunnelLines
    {
        /// <summary>Budget line of their upkeep.</summary>
        public const string UpkeepId = "waterworks.canal-tunnels";

        /// <summary>Changes whenever one is built, opened, taken out or loaded.</summary>
        public static uint Version { get; private set; }

        public static void Touch() => Version++;

        /// <summary>Every canal tunnel, by number.</summary>
        public static List<(Entity entity, CanalTunnel tunnel)> All(EntityManager em)
        {
            var list = new List<(Entity, CanalTunnel)>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<CanalTunnel>());
            if (query.IsEmpty) return list;
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities) list.Add((e, em.GetComponentData<CanalTunnel>(e)));
            list.Sort((a, b) => a.Item2.Number.CompareTo(b.Item2.Number));
            return list;
        }

        public static Entity Find(EntityManager em, int number)
        {
            foreach ((Entity e, CanalTunnel t) in All(em))
            {
                if (t.Number == number) return e;
            }

            return Entity.Null;
        }

        public static List<Vector2> Line(EntityManager em, Entity e)
        {
            var line = new List<Vector2>();
            foreach (CanalTunnelPoint p in em.GetBuffer<CanalTunnelPoint>(e, true)) line.Add(new Vector2(p.At.x, p.At.y));
            return line;
        }

        /// <summary>A built one's water from end to end, points a few metres apart, and half the width of its cuttings (#1763).</summary>
        internal static List<Vector3> Surface(EntityManager em, Entity e, out float half)
        {
            CanalTunnel t = em.GetComponentData<CanalTunnel>(e);
            half = CanalTunnels.IsClass(t.Boat) ? HalfWidth(t.Boat, t.TwoWay, t.Towpath) : 4f;
            return CanalTunnels.Route(Line(em, e), t.Level, 5f);
        }

        /// <summary>Half the width dug in the cuttings: the water, and the towpath on both sides.</summary>
        static float HalfWidth(int boat, bool twoWay, bool towpath) =>
            TunnelLineProfiles.CanalWaterWidth(TunnelLineProfiles.CanalBoats[boat], twoWay) * 0.5f + (towpath ? TunnelLineProfiles.TowpathWidth : 0.5f);

        /// <summary>
        /// Why a canal tunnel cannot be dug along a line (English, marked for translation), or null; its bores, the water's
        /// height and its whole price as they would be.
        /// </summary>
        public static string Check(EntityManager em, IReadOnlyList<float2> points, int boat, bool twoWay, bool towpath, out LineTunnelPlan plan, out float level, out long cents,
            LineTunnelWish wish = default)
        {
            plan = null;
            level = float.NaN;
            cents = 0;
            if (!MapSession.HasMap) return Translations.Mark("No map is open.");
            if (wish.Problem(TunnelUse.Canal) is string choice) return choice;
            TerrainMap map = MapSession.Current;
            var line = new List<Vector2>();
            foreach (float2 p in points)
            {
                if (!map.Definition.Contains(p)) return Translations.Mark("Outside the map.");
                line.Add(new Vector2(p.x, p.y));
            }

            float a = points.Count > 0 ? StillWater(map, points[0]) : float.NaN, b = points.Count > 0 ? StillWater(map, points[points.Count - 1]) : float.NaN;
            string no = CanalTunnels.Refusal(line, boat, a, b);
            if (no != null) return no;
            if (map.Definition.IsTidal(a) || map.Definition.IsTidal(b))
            {
                // TRANSLATORS: Why a canal tunnel cannot be dug.
                return Translations.Mark("The tide would rise and fall in the tunnel: join it to still water.");
            }

            level = (a + b) * 0.5f;
            List<Vector3> route = CanalTunnels.Route(line, level, 5f);
            float[] along = LineTunnelPlanner.Along(route);
            plan = LineTunnels.Plan(em, route, TunnelUse.Canal, CanalTunnels.Speed * 3.6f, CanalTunnels.TunnelFrom(boat, twoWay, towpath), CanalTunnels.Bore(boat, twoWay, towpath), null, wish);
            no = CanalTunnels.Refusal(plan, along[along.Length - 1], twoWay);
            if (no != null) return no;
            float half = HalfWidth(boat, twoWay, towpath);
            no = LineCuttings.Refusal(em, route, plan, float.PositiveInfinity, half, wet: true);
            if (no != null) return no;
            if (BuildingInTheWay(em, route, along, plan, half)) return Translations.Mark("Buildings are in the way.");
            cents = plan.CostCents + LineCuttings.Dig(route, plan, TunnelLineProfiles.CanalDepth(TunnelLineProfiles.CanalBoats[boat]), half, false, apply: false, wish.Walls);
            return null;
        }

        static float StillWater(TerrainMap map, float2 at) => map.WaterDepthAt(at) > 0.05f ? map.WaterSurfaceAt(at) : float.NaN;

        static bool BuildingInTheWay(EntityManager em, List<Vector3> route, float[] along, LineTunnelPlan plan, float half)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>());
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            var open = new List<float2>();
            for (int i = 0; i < route.Count; i++)
            {
                if (!plan.Buried(along[i])) open.Add(new float2(route[i].X, route[i].Z));
            }

            foreach (Building b in buildings)
            {
                Rect2 f = b.Footprint;
                float reach = math.length(f.HalfSize) + half;
                foreach (float2 p in open)
                {
                    if (math.distance(f.Centre, p) <= reach && TransportEditor.DistanceToRect(f, p) < half) return true;
                }
            }

            return false;
        }

        /// <summary>Digs one; Entity.Null and the reason when it cannot be. <paramref name="cents"/> is what it cost (0 in the scenario editor).</summary>
        public static Entity Build(EntityManager em, IReadOnlyList<float2> points, int boat, bool twoWay, bool towpath, bool editor, out string reason, out long cents,
            LineTunnelWish wish = default)
        {
            reason = Check(em, points, boat, twoWay, towpath, out LineTunnelPlan plan, out float level, out cents, wish);
            if (reason != null) return Entity.Null;
            if (editor) cents = 0;
            int number = 1;
            foreach ((Entity _, CanalTunnel t) in All(em)) number = math.max(number, t.Number + 1);
            Entity e = em.CreateEntity();
            PersistentIds.Assign(em, e);
            em.AddComponentData(e, new CanalTunnel { Number = number, Boat = (byte)boat, TwoWay = twoWay, Towpath = towpath, Level = level, CostCents = cents });
            DynamicBuffer<CanalTunnelPoint> line = em.AddBuffer<CanalTunnelPoint>(e);
            foreach (float2 p in points) line.Add(new CanalTunnelPoint { At = p });
            LineTunnels.Build(em, e, plan, editor);
            LineCuttings.Dig(em, e, CanalTunnels.Route(Line(em, e), level, 5f), plan, TunnelLineProfiles.CanalDepth(TunnelLineProfiles.CanalBoats[boat]), HalfWidth(boat, twoWay, towpath), editor);
            Touch();
            return e;
        }

        /// <summary>Closes and fills one in. Boats under way through it are sent another way by the network's change.</summary>
        public static bool Remove(EntityManager em, int number)
        {
            Entity e = Find(em, number);
            if (e == Entity.Null) return false;
            LineTunnels.Removing(em, e);
            em.DestroyEntity(e);
            if (ShippingSession.HasNetwork)
            {
                ShippingSession.Network.RemoveAdded(CanalTunnels.ShippingKey(number));
                ShippingSession.Network.RemoveCrossings(CanalTunnels.ShippingKey(number));
            }

            LineTunnels.Touch();
            Touch();
            return true;
        }

        internal static void TunnelOpened(EntityManager em, Entity e)
        {
            if (em.HasComponent<CanalTunnel>(e)) Touch();
        }

        /// <summary>The roofs of the open tunnels, with the bridges over the water (<see cref="ShippingSession.CollectCrossings"/>).</summary>
        internal static void AddRoofs(EntityManager em, List<WaterwayCrossing> into)
        {
            WaterwayRules rules = ShippingSession.HasNetwork ? ShippingSession.Network.Rules : WaterwayRules.Default();
            foreach ((Entity e, CanalTunnel t) in All(em))
            {
                if (CanalTunnels.IsClass(t.Boat)) into.Add(CanalTunnels.Roof(t.Number, Line(em, e), t.Boat, t.TwoWay, rules));
            }
        }

        /// <summary>Puts the open tunnels on the boats' network, and again where the water outside was dug anew.</summary>
        public static void Sync(EntityManager em)
        {
            List<(Entity entity, CanalTunnel tunnel)> all = All(em);
            if (all.Count == 0) return;
            WaterwayNetwork net = ShippingSession.Network;
            if (net == null) return;
            bool changed = false;
            foreach ((Entity e, CanalTunnel t) in all)
            {
                if (LineTunnels.UnderConstruction(em, e) || CanalTunnels.Joined(net, t.Number)) continue;
                CanalTunnels.Link(net, t.Number, Line(em, e), t.Boat, t.TwoWay);
                changed = true;
            }

            if (changed) ShippingSession.RefreshCrossings(em, force: true);
        }

        /// <summary>The height of a canal tunnel's water at a place, or NaN where there is none: the map's own water does not reach into it.</summary>
        public static float WaterAt(EntityManager em, float2 xz)
        {
            foreach ((Entity e, CanalTunnel t) in All(em))
            {
                if (!CanalTunnels.IsClass(t.Boat)) continue;
                float half = TunnelLineProfiles.CanalWaterWidth(TunnelLineProfiles.CanalBoats[t.Boat], t.TwoWay) * 0.5f + 1f;
                DynamicBuffer<CanalTunnelPoint> line = em.GetBuffer<CanalTunnelPoint>(e, true);
                for (int i = 1; i < line.Length; i++)
                {
                    if (FunicularLines.DistanceToSegment(xz, line[i - 1].At, line[i].At) <= half) return t.Level;
                }
            }

            return float.NaN;
        }

        /// <summary>What they cost the city a month, cents.</summary>
        public static long MonthlyUpkeepCents(EntityManager em)
        {
            long year = 0;
            foreach ((Entity e, CanalTunnel _) in All(em))
            {
                // The boats a day are not counted by tunnel: upkeep by length, equipment and age only.
                if (!LineTunnels.UnderConstruction(em, e)) year += LineTunnels.YearCents(em, e, 0.0);
            }

            return year / 12;
        }
    }

    /// <summary>Keeps the canal tunnels on the boats' network and in the budget.</summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateBefore(typeof(ShippingSystem))]
    public sealed partial class CanalTunnelSystem : SystemBase
    {
        uint m_Version = uint.MaxValue, m_Revision = uint.MaxValue;
        MunicipalBudget m_Budget;

        protected override void OnCreate() => RequireForUpdate<SimClock>();

        protected override void OnUpdate()
        {
            uint version = CanalTunnelLines.Version, revision = ShippingSession.HasNetwork ? ShippingSession.Network.Revision : 0u;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            bool newDay = SystemAPI.GetSingleton<SimClock>().StartedNewDay;
            if (version == m_Version && revision == m_Revision && budget == m_Budget && !newDay) return;
            CompleteDependency();
            if (version != m_Version || revision != m_Revision) CanalTunnelLines.Sync(EntityManager);
            m_Version = version;
            m_Revision = ShippingSession.HasNetwork ? ShippingSession.Network.Revision : 0u;
            long upkeep = CanalTunnelLines.MonthlyUpkeepCents(EntityManager);
            // TRANSLATORS: A line of the city's budget: the upkeep of canal tunnels. Short text: keep the translation short too
            if (upkeep > 0 || m_Budget == budget) budget?.SetRecurring(CanalTunnelLines.UpkeepId, Translations.Mark("Canal tunnels"), upkeep);
            m_Budget = budget;
        }
    }

    /// <summary>
    /// Canal tunnels (#1679): every one by persistent id with its number, class of boats, whether two pass, its towpath,
    /// water level, cost and line, then its bores (<see cref="LineTunnels.Write"/>). Its lane on the boats' network is
    /// saved with the boats, and made again when it is missing. A save without the section opens with none.
    /// </summary>
    [SaveSection]
    public sealed class CanalTunnelSaveSection : SaveSection
    {
        public override string Id => "water.canal-tunnels";
        public override int Version => 1;

        /// <summary>Before the boats (175), whose routes run through them.</summary>
        public override int Order => 174;

        public override ComponentType[] OwnedComponents => new[] { ComponentType.ReadOnly<CanalTunnel>() };

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            List<Entity> all = w.Owned(ComponentType.ReadOnly<CanalTunnel>());
            w.Out.Write(all.Count);
            foreach (Entity e in all)
            {
                CanalTunnel t = em.GetComponentData<CanalTunnel>(e);
                w.WriteOwned(e);
                w.Out.Write(t.Number);
                w.Out.Write(t.Boat);
                w.Out.Write(t.TwoWay);
                w.Out.Write(t.Towpath);
                w.Out.Write(t.Level);
                w.Out.Write(t.CostCents);
                DynamicBuffer<CanalTunnelPoint> line = em.GetBuffer<CanalTunnelPoint>(e, true);
                w.Out.Write(line.Length);
                foreach (CanalTunnelPoint p in line) w.Write(p.At);
                LineTunnels.Write(w, e);
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                em.AddComponentData(e, new CanalTunnel
                {
                    Number = r.In.ReadInt32(), Boat = r.In.ReadByte(), TwoWay = r.In.ReadBoolean(), Towpath = r.In.ReadBoolean(), Level = r.In.ReadSingle(), CostCents = r.In.ReadInt64(),
                });
                int points = r.In.ReadInt32();
                DynamicBuffer<CanalTunnelPoint> line = em.AddBuffer<CanalTunnelPoint>(e);
                for (int k = 0; k < points; k++) line.Add(new CanalTunnelPoint { At = r.ReadFloat2() });
                LineTunnels.Read(r, e);
            }

            LineTunnels.Loaded();
            CanalTunnelLines.Touch();
        }

        public override void ReadMissing(SaveReader r) => CanalTunnelLines.Touch();
    }
}
