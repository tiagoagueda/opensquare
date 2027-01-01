using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Economy
{
    /// <summary>The working quarries and clay pits (issue #1811, <see cref="PitBook"/>) of the map open now.</summary>
    public static class OpenPitSession
    {
        static PitBook s_Book;
        static TerrainMap s_Map;

        public static PitBook Current
        {
            get
            {
                TerrainMap map = MapSession.Current;
                if (s_Book == null || s_Map != map)
                {
                    s_Book = new PitBook();
                    s_Map = map;
                }

                return s_Book;
            }
        }

        /// <summary>The pits read from a save, for the map open now.</summary>
        public static void Set(PitBook book)
        {
            s_Book = book ?? new PitBook();
            s_Map = MapSession.Current;
        }

        /// <summary>How deep a pit ever dug each terrain sample, metres below the original ground; null with no map.</summary>
        public static Func<int, int, float> EverDug
        {
            get
            {
                if (!MapSession.HasMap) return null;
                NumberLayer ever = MapSession.Current.NumberLayers.Get(PitBook.EverDugLayerName);
                return (i, j) => ever?.Get(i, j) ?? 0f;
            }
        }

        /// <summary>Whether a point is land a pit holds, or a hole one left: no house grows there.</summary>
        public static bool Holds(TerrainMap map, float2 at)
        {
            if (Current.Holds(at.x, at.y)) return true;
            NumberLayer ever = map.NumberLayers.Get(PitBook.EverDugLayerName);
            if (ever == null || ever.IsEmpty) return false;
            ever.CellOf(at.x, at.y, out int i, out int j);
            return PitBook.IsHole(ever.Get(i, j), map.Delta(i, j));
        }

        static (TerrainMap map, uint ground, NumberLayer ever, uint dug) s_HolesOf;
        static ulong s_Holes;

        /// <summary>
        /// Stands for the holes pits left in a map (<see cref="PitBook.HolesStamp"/>): what is laid out round them looks
        /// again when one is filled back, by whatever moves the ground, and not when the ground moves elsewhere.
        /// </summary>
        public static ulong HolesStamp(TerrainMap map)
        {
            NumberLayer ever = map.NumberLayers.Get(PitBook.EverDugLayerName);
            var of = (map, map.DeltaRevision, ever, ever?.Revision ?? 0u);
            if (!s_HolesOf.Equals(of))
            {
                s_Holes = PitBook.HolesStamp(ever, map.Delta);
                s_HolesOf = of;
            }

            return s_Holes;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Book = null;
            s_Map = null;
            s_HolesOf = default;
            s_Holes = 0;
        }
    }

    /// <summary>
    /// The working pits (issue #1811, <see cref="PitBook.Write"/>): each one's
    /// resource, position, plot, depth, reach and tonnes. A save without this
    /// section is from before: the pits dug in it are found on the first tick
    /// (<see cref="PitBook.Migrate"/>).
    /// </summary>
    [SaveSection]
    public sealed class OpenPitSaveSection : SaveSection
    {
        public override string Id => "geology.pits";
        public override int Version => 1;

        /// <summary>After the map and the permits.</summary>
        public override int Order => 173;

        public override void Write(SaveWriter w) => OpenPitSession.Current.Write(w.Out);

        public override void Read(SaveReader r) => OpenPitSession.Set(PitBook.Read(r.In));

        public override void ReadMissing(SaveReader r) => OpenPitSession.Set(PitBook.FromOlderSave());
    }

    /// <summary>Finds the pits of an older save, and each day closes those whose firm is gone. Keeps no state of its own.</summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    public partial class OpenPitSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<SimClock>();

        protected override void OnUpdate()
        {
            if (!MapSession.HasMap) return;
            PitBook book = OpenPitSession.Current;
            if (book.MigratePending) book.Migrate(new TerrainPitGround(MapSession.Current), ResourceSurveySession.Deposits);
            if (SystemAPI.GetSingleton<SimClock>().StartedNewDay && EconomySession.Current != null) book.CloseIdle(EconomySession.Current.Firms);
        }
    }

    /// <summary>The town round an open pit: its plot, the empty land beside it, and its firm's money (<see cref="IPitSurroundings"/>).</summary>
    public sealed class PitSurroundings : IPitSurroundings
    {
        /// <summary>Level ground kept behind the building, metres.</summary>
        const float BehindBuildingM = 8f;

        readonly EntityManager m_EntityManager;

        public PitSurroundings(EntityManager entityManager) => m_EntityManager = entityManager;

        /// <summary>Where a building's firm works, as <see cref="FirmSites"/> rounds it.</summary>
        static MapPoint Position(in Building b) => new MapPoint((int)math.round(b.Footprint.Centre.x), (int)math.round(b.Footprint.Centre.y));

        List<Building> Buildings(Func<Building, bool> wanted)
        {
            var found = new List<Building>();
            using EntityQuery query = m_EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Building>());
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            foreach (Building b in buildings)
            {
                if (wanted(b)) found.Add(b);
            }

            return found;
        }

        public bool FrameOf(MapPoint at, out PitFrame frame)
        {
            frame = default;
            List<Building> here = Buildings(b => Position(b).Equals(at) && b.Plot.Area > 0f);
            if (here.Count == 0) return false;
            Building b = here[0];
            foreach (Building other in here)
            {
                if (other.PlotKey < b.PlotKey) b = other;
            }

            // The yard runs from the street to a little behind the building.
            float2 across = new float2(math.abs(math.dot(b.Footprint.Right, b.Plot.Forward)), math.abs(math.dot(b.Footprint.Forward, b.Plot.Forward)));
            float back = math.dot(b.Footprint.Centre - b.Plot.Centre, b.Plot.Forward) - math.dot(across, b.Footprint.HalfSize);
            frame = new PitFrame(b.Plot, b.Plot.HalfSize.y - back + BehindBuildingM);
            return true;
        }

        public Func<float, float, bool> FreeLand(MapPoint at, float minX, float minZ, float maxX, float maxZ, float depthM)
        {
            var bounds = new float4(minX, minZ, maxX, maxZ);
            if (!MapSession.HasMap) return null;
            // The one check every tool that moves the ground asks (issue #1808).
            GroundStanding standing = StandingOnGround.NearWithLines(m_EntityManager, bounds);
            TerrainMap map = MapSession.Current;
            List<Building> plots = Buildings(b =>
            {
                float4 p = b.Plot.Bounds();
                return !Position(b).Equals(at) && p.x <= maxX && p.z >= minX && p.y <= maxZ && p.w >= minZ;
            });
            var index = new GroundIndex();
            foreach (Building b in plots)
            {
                float4 box = b.Plot.Bounds();
                index.Add(box.x, box.y, box.z, box.w);
            }

            return (x, z) =>
            {
                var p = new float2(x, z);
                foreach ((int thing, _) in index.Near(x, z))
                {
                    if (plots[thing].Plot.Contains(p)) return false;
                }

                return map.WaterDepthAt(p) <= 0f && ProtectedAreas.ZoneRefusal(map, "industrial", p) == null &&
                       standing.WhyNotDig(x, z, depthM, map.HeightAt(p)) == null;
            };
        }

        static Firm FirmAt(string resource, MapPoint at)
        {
            if (EconomySession.Current == null) return null;
            foreach (Firm f in EconomySession.Current.Firms)
            {
                if (f.State == FirmState.Active && f.Industry?.Resource == resource && f.Position.Equals(at)) return f;
            }

            return null;
        }

        /// <summary>Half of what the firm has: the rest pays its people.</summary>
        public long LandMoney(string resource, MapPoint at) => Math.Max(0, (FirmAt(resource, at)?.Cash ?? 0) / 2);

        public void BuyLand(string resource, MapPoint at, long cents) => EconomySession.Current?.BuyLand(FirmAt(resource, at), cents);
    }
}
