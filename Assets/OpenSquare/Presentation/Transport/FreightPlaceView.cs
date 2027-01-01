using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Assets;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the freight terminals (#1363): the loading places, stores and gates with the models of core.freight-parts where
    /// <see cref="FreightPartPoses"/> puts them, and a tower at each hump. Each terminal is one <see cref="ModelSet"/>, so its
    /// containers and cars go to the graphics card in instanced batches and those out of view are left out. Everything is
    /// placed again when a terminal or the ground changes; what lies there is counted every two seconds and only a terminal
    /// that looks fuller or emptier is placed again. The trailers' beds stand swung out while a train is in. Reads the
    /// simulation only. The track, its ballast and its buffer stops are the railway's own.
    /// </summary>
    public sealed class FreightPlaceView : MonoBehaviour
    {
        /// <summary>Seconds between two counts of what lies at the terminals, between two placings while the ground is being shaped, and a trailer's bed takes to swing.</summary>
        const float CountEvery = 2f, GroundEvery = 0.5f, SwingSeconds = 20f;

        sealed class Part
        {
            public Entity Entity;
            public int Fill;
        }

        sealed class Yard
        {
            public long Key;
            public TerminalModel Work;
            public readonly ModelSet Models = new ModelSet();
            public readonly List<Part> Parts = new List<Part>();
            public bool HasBeds, TrainIn;
            public float Open;
        }

        readonly List<Yard> m_Yards = new List<Yard>();
        readonly ModelSet m_Towers = new ModelSet();
        readonly Dictionary<string, uint> m_Keys = new Dictionary<string, uint>();
        readonly List<PartPiece> m_Pieces = new List<PartPiece>();
        readonly List<PlacedPiece> m_Placed = new List<PlacedPiece>();
        readonly List<TerminalUse> m_Uses = new List<TerminalUse>();
        readonly TerminalStock m_Stock = new TerminalStock();
        Func<int, ModelPose> m_PoseOf;
        int m_Lorries;   // waiting at the terminal being counted
        World m_World;
        AssetCatalog m_Catalog;
        int m_Version = int.MinValue;
        uint m_Ground;
        float m_NextCount, m_NextGround;

        static readonly Func<float2, float> s_Height = p => MapSession.HasMap ? MapSession.GroundHeight(p.x, p.y) : 0f;

        void Awake() => m_PoseOf = PoseOf;

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            float now = Time.unscaledTime;
            uint ground = MapSession.Current?.DeltaRevision ?? 0;
            bool edited = world != m_World || m_Version != FreightQueries.Version || m_Catalog != AssetCatalog.Current;
            if (edited || (ground != m_Ground && now >= m_NextGround))
            {
                m_World = world;
                m_Version = FreightQueries.Version;
                m_Catalog = AssetCatalog.Current;
                m_Ground = ground;
                m_NextGround = now + GroundEvery;
                if (edited) Rebuild(world.EntityManager);
                else Settle(world.EntityManager);
            }

            if (m_Yards.Count > 0)
            {
                if (now >= m_NextCount) Count(world);
                for (int i = 0; i < m_Yards.Count; i++)
                {
                    Yard y = m_Yards[i];
                    if (y.HasBeds) y.Open = Mathf.MoveTowards(y.Open, y.TrainIn ? 1f : 0f, Time.deltaTime / SwingSeconds);
                    y.Models.Draw(default, m_PoseOf);
                }
            }

            // A hump may stand on track that belongs to no terminal yet.
            if (m_Towers.Count > 0) m_Towers.Draw();
        }

        ModelPose PoseOf(int yard) => new ModelPose(0, 0f, placeOpen: yard < m_Yards.Count ? m_Yards[yard].Open : 0f);

        uint KeyOf(string id)
        {
            if (!m_Keys.TryGetValue(id, out uint key)) m_Keys[id] = key = m_Catalog?.Find(id)?.Key ?? 0;
            return key;
        }

        void Rebuild(EntityManager em)
        {
            // The beds stay as they are when a terminal is only changed.
            var open = new Dictionary<long, float>();
            foreach (Yard y in m_Yards) open[y.Key] = y.Open;
            m_Yards.Clear();
            m_Keys.Clear();
            var works = new List<TerminalModel>();
            FreightQueries.Models(em, works);
            var byNumber = new Dictionary<int, Yard>();
            foreach (TerminalModel work in works)
            {
                var y = new Yard { Key = work.Key, Work = work, Open = open.TryGetValue(work.Key, out float o) ? o : 0f };
                m_Yards.Add(y);
                byNumber[work.Number] = y;
            }

            if (m_Yards.Count > 0)
            {
                Take<LoadingPlace>(em, byNumber);
                Take<FreightStorage>(em, byNumber);
                Take<TerminalPart>(em, byNumber);
                Count(em.World, all: true);
            }

            Towers(em);
        }

        /// <summary>The ground moved and nothing else: the same parts at its height now, without working the terminals out again.</summary>
        void Settle(EntityManager em)
        {
            for (int i = 0; i < m_Yards.Count; i++) Place(em, m_Yards[i], i);
            Towers(em);
        }

        void Towers(EntityManager em)
        {
            m_Towers.Clear();
            foreach (Entity track in FreightQueries.All<FreightTrack>(em))
            {
                if (FreightQueries.TryTower(em, track, out float2 at, out float yaw)) m_Towers.Add(KeyOf(FreightPartModels.HumpTower.Id), new Vector3(at.x, s_Height(at), at.y), yaw);
            }
        }

        static void Take<T>(EntityManager em, Dictionary<int, Yard> byNumber) where T : unmanaged, IComponentData
        {
            foreach (Entity e in FreightQueries.All<T>(em))
            {
                Entity terminal = FreightQueries.TerminalOf(em, e);
                if (terminal == Entity.Null || !em.Exists(terminal)) continue;
                if (byNumber.TryGetValue(em.GetComponentData<FreightTerminal>(terminal).Number, out Yard y)) y.Parts.Add(new Part { Entity = e });
            }
        }

        /// <summary>Counts what lies at every terminal, once for them all, and places again those that look different (<paramref name="all"/>: every one).</summary>
        void Count(World world, bool all = false)
        {
            m_NextCount = Time.unscaledTime + CountEvery;
            EntityManager em = world.EntityManager;
            var traffic = world.GetExistingSystemManaged<TrafficSystem>();
            TerminalRooms rooms = traffic?.Freight?.Rooms;
            BusService trains = TransportSystem.Of(world)?.Buses;
            m_Stock.Clear();
            rooms?.Recount(m_Stock, traffic.Tick);
            CarShuttleSystem shuttles = CarShuttleSystem.Of(world);
            for (int i = 0; i < m_Yards.Count; i++)
            {
                Yard y = m_Yards[i];
                if (y.HasBeds || all) y.TrainIn = trains != null && trains.TrainsInSidings(y.Key) > 0;
                m_Uses.Clear();
                TerminalRooms.Uses(y.Work, m_Stock, m_Uses);
                bool changed = all;
                // The lorries waiting for the rolling road (#1363) stand on its lorry park.
                m_Lorries = traffic != null && shuttles != null && shuttles.RollingRoadOf(y.Key, out ShuttleLine lorries, out int end, out RollingRoadFigures _)
                    ? RollingRoadLines.Queue(lorries.Ends[end], traffic.Tick).here : 0;
                foreach (Part p in y.Parts)
                {
                    int fill = FillOf(em, p.Entity, y.Work);
                    changed |= fill != p.Fill;
                    p.Fill = fill;
                }

                if (changed) Place(em, y, i);
            }
        }

        int FillOf(EntityManager em, Entity e, TerminalModel work)
        {
            if (!em.Exists(e)) return 0;
            if (em.HasComponent<FreightStorage>(e))
            {
                FreightStorage s = em.GetComponentData<FreightStorage>(e);
                if (s.Kind == FreightStorageKind.LorryPark) return RollingRoadLines.ParkFill(m_Lorries, RollingRoadLines.Bays(work));
                return FreightPartPoses.StoreFill(s.Kind, s.Product, work.Parcels, m_Uses);
            }

            if (!em.HasComponent<LoadingPlace>(e)) return 0;
            LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
            return FreightPartPoses.PlaceFill(FreightPlaceRules.Current.Of(p.Kind), p.Product, m_Uses);
        }

        /// <summary>Puts a terminal's pieces in its set; <paramref name="index"/> is its place in the list, by which its beds find their pose.</summary>
        void Place(EntityManager em, Yard y, int index)
        {
            y.Models.Clear();
            y.HasBeds = false;
            m_Placed.Clear();
            foreach (Part part in y.Parts)
            {
                int first = m_Placed.Count;
                Place(em, part.Entity, part.Fill / (float)FreightPartPoses.FillSteps);
                if (StandsOnPaving(em, part.Entity)) FreightPartPoses.Raise(m_Placed, first, TerminalGround.Lift);
            }

            foreach (PlacedPiece p in m_Placed)
            {
                bool bed = p.Id == FreightPartModels.TrailerModule.Id;
                y.HasBeds |= bed;
                y.Models.Add(KeyOf(p.Id), Matrix4x4.TRS(p.Position, Quaternion.Euler(0f, p.Yaw, 0f), p.Scale), tag: bed ? index : -1);
            }
        }

        /// <summary>Whether a part stands on the surface laid under it (#2068): not on a platform's deck, nor on the track as a rolling road's ramp does.</summary>
        static bool StandsOnPaving(EntityManager em, Entity e)
        {
            if (!em.Exists(e) || !em.HasComponent<LoadingPlace>(e)) return true;
            LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
            return p.Host != LoadingHost.Platform && p.Kind != LoadingPlaceKind.RollingRoadRamp;
        }

        void Place(EntityManager em, Entity e, float fill)
        {
            if (!em.Exists(e)) return;
            m_Pieces.Clear();
            if (em.HasComponent<LoadingPlace>(e))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (p.Host == LoadingHost.Ground)
                {
                    FreightPartModels.Pieces(p.Kind, p.Size.x, p.Size.y, PositionsOf(p, p.Size.x), p.Flags, fill, m_Pieces);
                    if (FreightPartModels.HasSign(p.Flags, p.Product)) FreightPartModels.Sign(p.Size.x, p.Size.y, m_Pieces);
                    FreightPartPoses.OnGround(FreightQueries.GroundOf(p.Centre, p.Size, p.Yaw), true, s_Height, m_Pieces, m_Placed);
                    return;
                }

                float raised = 0f;
                if (p.Host == LoadingHost.Platform)
                {
                    // Belts, lifts and cages stand on the deck of the platform, where the place is now; a closed one shows nothing.
                    ParcelStretch on = FreightQueries.ParcelsOn(em, p);
                    if (on.Closed != null) return;
                    raised = PlatformView.Top(em.GetComponentData<Platform>(on.Platform), StationQueries.Track(em, on.Segment)?.Section);
                    p = FreightQueries.Now(em, p);
                }

                int first = m_Placed.Count;
                PlatformTrack track = StationQueries.Track(em, p.Segment);
                float length = p.To - p.From;
                FreightPartModels.Pieces(p.Kind, length, p.Width, PositionsOf(p, length), p.Flags, fill, m_Pieces);
                FreightPartPoses.Masts(p.Kind, length, p.Width, m_Pieces);
                if (FreightPartModels.HasSign(p.Flags, p.Product)) FreightPartModels.Sign(length, p.Width, m_Pieces);
                // A rolling road's ramp lies on the last metres of the track, the train in line with it; the ground beside it is the lorries' way there.
                bool inLine = p.Kind == LoadingPlaceKind.RollingRoadRamp;
                if (inLine) FreightPartPoses.InLine(track, p.From, p.To, m_Pieces);
                else if (FreightPartPoses.IsRamp(p.Kind) && FreightPartPoses.RampLooksAway(track, p.From, p.To, p.Side)) FreightPartPoses.TurnRound(m_Pieces);
                FreightPartPoses.Beside(track, p.From, p.To, inLine ? 0 : p.Side, p.Width, m_Pieces, m_Placed);
                FreightPartPoses.Raise(m_Placed, first, raised);
            }
            else if (em.HasComponent<FreightStorage>(e))
            {
                FreightStorage s = em.GetComponentData<FreightStorage>(e);
                FreightPartModels.Pieces(s.Kind, s.Size.x, s.Size.y, s.Step, s.Product, fill, m_Pieces);
                if (s.Kind == FreightStorageKind.LorryPark) RollingRoadLines.Park(m_Pieces, fill);
                if (FreightPartModels.HasSign(s.Flags, s.Product)) FreightPartModels.Sign(s.Size.x, s.Size.y, m_Pieces);
                // A shed is one building; stacks, cars and tanks each stand on their own ground.
                FreightPartPoses.OnGround(FreightQueries.GroundOf(s.Centre, s.Size, s.Yaw), s.Kind == FreightStorageKind.Shed, s_Height, m_Pieces, m_Placed);
            }
            else if (em.HasComponent<TerminalPart>(e))
            {
                TerminalPart g = em.GetComponentData<TerminalPart>(e);
                if (g.Kind != TerminalPartKind.Gate) return;
                Rect2 ground = FreightPartChecks.GateGround(g.Centre, FreightQueries.GroundOf(g.Centre, default, g.Yaw).Forward, g.Lanes);
                FreightPartPoses.Gate(ground, g.Lanes, s_Height, m_Placed);
            }
        }

        static int PositionsOf(in LoadingPlace p, float length) => p.Positions > 0 ? p.Positions : FreightPlaceRules.Current.Of(p.Kind)?.Positions(length) ?? 1;
    }
}
