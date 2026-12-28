using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Traffic;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the wagons that stand at the sorting yards (#1364): on the sorting tracks, those for one place together
    /// (<see cref="YardWagons"/>), each as its own wagon and as full as its goods make it. A yard whose wagons are sorted on its
    /// departure tracks shows none, for its trains stand there. While a train runs over a sorting track its wagons are not
    /// drawn. Counted every two seconds; reads the simulation only.
    /// </summary>
    public sealed class SortingYardView : MonoBehaviour
    {
        const float CountEvery = 2f;

        sealed class Track
        {
            public StandTrack Of;
            public readonly List<PlatformTrack> Pieces = new List<PlatformTrack>();
            public readonly ModelSet Wagons = new ModelSet();
            public float Metres;
        }

        sealed class Yard
        {
            public long Key;
            public readonly List<Track> Tracks = new List<Track>();
            public readonly List<float> Metres = new List<float>();
        }

        readonly List<Yard> m_Yards = new List<Yard>();
        readonly List<float> m_Fills = new List<float>();
        Func<int, ModelPose> m_PoseOf;
        World m_World;
        AssetCatalog m_Catalog;
        int m_Version = int.MinValue;
        float m_NextCount;

        void Awake() => m_PoseOf = tag => default(ModelPose).WithLoad(m_Fills[tag]);

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            bool edited = world != m_World || m_Version != FreightQueries.Version || m_Catalog != AssetCatalog.Current;
            if (edited)
            {
                m_World = world;
                m_Version = FreightQueries.Version;
                m_Catalog = AssetCatalog.Current;
                Rebuild(world.EntityManager);
            }

            if (m_Yards.Count == 0) return;
            BusService trains = TransportSystem.Of(world)?.Buses;
            if (trains == null) return;
            if (edited || Time.unscaledTime >= m_NextCount) Count(trains);
            foreach (Yard yard in m_Yards)
            {
                foreach (Track track in yard.Tracks)
                {
                    if (track.Wagons.Count > 0 && !track.Of.Pieces.Exists(p => trains.TrainOnTrack(p.Segment))) track.Wagons.Draw(default, m_PoseOf);
                }
            }
        }

        void Rebuild(EntityManager em)
        {
            m_Yards.Clear();
            var works = new List<TerminalModel>();
            FreightQueries.Models(em, works);
            foreach (TerminalModel work in works)
            {
                if (!work.Sorts) continue;
                var yard = new Yard { Key = work.Key };
                foreach (StandTrack of in TerminalStands.BowlTracks(work, FreightTrackRules.Current))
                {
                    var track = new Track { Of = of };
                    foreach (StandPiece piece in of.Pieces)
                    {
                        PlatformTrack on = StationQueries.Track(em, FreightQueries.TrackById(em, piece.Segment));
                        track.Pieces.Add(on);
                        track.Metres += on?.Length ?? 0f;
                    }

                    if (track.Pieces.Contains(null)) continue;
                    yard.Tracks.Add(track);
                    yard.Metres.Add(track.Metres);
                }

                if (yard.Tracks.Count > 0) m_Yards.Add(yard);
            }
        }

        void Count(BusService trains)
        {
            m_NextCount = Time.unscaledTime + CountEvery;
            m_Fills.Clear();
            foreach (Yard yard in m_Yards)
            {
                foreach (Track track in yard.Tracks) track.Wagons.Clear();
                WagonloadTrains made = trains.TrainsOfYard(yard.Key);
                if (made == null || trains.FreightBook == null) continue;
                foreach (StandingWagon wagon in YardWagons.Stand(yard.Metres, trains.FreightBook.BlocksAt(yard.Key), made.WagonKg, made.WagonMm, trains.FreightPace))
                {
                    Track track = yard.Tracks[wagon.Track];
                    float3 back = At(track, wagon.From), front = At(track, wagon.From + wagon.Metres), along = front - back;
                    if (math.lengthsq(along) < 1e-4f) continue;
                    track.Wagons.Add(m_Catalog?.Find(made.WagonId(wagon.Stock))?.Key ?? 0, Matrix4x4.TRS((back + front) * 0.5f, Quaternion.LookRotation(along), Vector3.one), tag: m_Fills.Count);
                    m_Fills.Add(wagon.Fill);
                }
            }
        }

        /// <summary>A point of a track, metres from its start, at the height its trains run at.</summary>
        static float3 At(Track track, float metres)
        {
            int i = 0;
            while (i < track.Pieces.Count - 1 && metres > track.Pieces[i].Length) metres -= track.Pieces[i++].Length;
            PlatformTrack piece = track.Pieces[i];
            float d = math.clamp(metres, 0f, piece.Length);
            return TrafficPresenter.OnGround(piece.Curve.Position(piece.Arc.TAt(track.Of.Pieces[i].Along ? d : piece.Length - d)));
        }
    }
}
