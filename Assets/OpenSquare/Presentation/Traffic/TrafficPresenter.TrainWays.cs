using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// The track under the cars of a train, whole, also where its lane or its route begins under it (#1345,
    /// <see cref="TrainWay"/>): at a stop near the start of a lane, and as it sets off from one. Kept by its run, running or
    /// standing, as a tram's bend is (TrafficPresenter.Sections.cs). Reads the simulation only.
    /// </summary>
    public sealed partial class TrafficPresenter
    {
        readonly Dictionary<long, TrainWay> m_TrainWays = new();
        readonly List<long> m_OldTrainWays = new();

        /// <summary>The way behind a running train's front, now at <paramref name="front"/>.</summary>
        Func<float, (float3 at, float3 dir)> TrainBehind(TrafficSim sim, TrafficAgent train, float3 front, bool tube)
        {
            float length = train.Profile.Length;
            // It is asked for again at the stop the train comes to: its last lanes are soon enough to look.
            bool comingIn = train.Step >= train.Route.Steps.Count - 3 && Near(front, BendWithin);
            return Whole(TailKey(train.Id), back =>
            {
                sim.GetDrawPoseBehind(train, back, out float3 p, out float3 dir, out int traversable);
                float3 at = OnGround(p, sim.Network.OnSurface(traversable));
                return (tube ? Lifted(at) : at, dir);
            }, sim.WayBehind(train, length + TrainWay.Margin), length, comingIn);
        }

        /// <summary>The way behind the front of a train standing <paramref name="d"/> metres along a lane.</summary>
        Func<float, (float3 at, float3 dir)> TrainBehind(long key, Lane lane, float d, float length, bool tube)
        {
            Polyline path = lane.Path;
            bool onSurface = lane.OnSurface;
            return Whole(key, back =>
            {
                float b = math.clamp(d - back, 0f, path.Length);
                float3 at = OnGround(path.PointAt(b), onSurface);
                return (tube ? Lifted(at) : at, path.DirectionAt(b));
            }, d, length, false);
        }

        /// <summary>The cars of a train on its own tracks (<see cref="Simulation.Transport.BusService.StandingPose"/>) as they are drawn; null for null.</summary>
        static Func<float, (float3 at, float3 dir)> Standing(Func<float, (float3 at, float3 dir, bool onSurface)> pose, bool tube) => pose == null ? null : back =>
        {
            (float3 p, float3 dir, bool onSurface) = pose(back);
            float3 at = OnGround(p, onSurface);
            return (tube ? Lifted(at) : at, dir);
        };

        /// <summary><paramref name="track"/>, known for <paramref name="begins"/> metres behind the front, for the whole of a train; it is remembered while the train is whole on it and <paramref name="remember"/>.</summary>
        Func<float, (float3 at, float3 dir)> Whole(long key, Func<float, (float3 at, float3 dir)> track, float begins, float length, bool remember)
        {
            if (!m_TrainWays.TryGetValue(key, out TrainWay way)) m_TrainWays[key] = way = new TrainWay();
            way.LastFrame = Time.frameCount;
            if (begins >= length)
            {
                if (remember || !way.Known) way.Remember(track, begins, length);
                return track;
            }

            way.Follow(track, begins, length);
            return way.Behind;
        }

        void ForgetOldTrainWays()
        {
            if (m_TrainWays.Count == 0 || Time.frameCount % 120 != 0) return;
            m_OldTrainWays.Clear();
            foreach (KeyValuePair<long, TrainWay> pair in m_TrainWays)
            {
                if (pair.Value.LastFrame < Time.frameCount - ForgetTrainFrames) m_OldTrainWays.Add(pair.Key);
            }

            foreach (long key in m_OldTrainWays) m_TrainWays.Remove(key);
        }
    }
}
