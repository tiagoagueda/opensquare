using System;
using Unity.Mathematics;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// The track under a train of several cars, back from its front, also where its lane or its route begins under it
    /// (#1345): a train at a stop is known by the lane its front is on, and one that has just set off by the route from
    /// there on, so further back its cars have no place of their own and all stood at the lane's start. They stand on the way
    /// the train came by, as last seen, or straight behind where that is not known (<see cref="VehiclePath"/>). Drawing only.
    /// </summary>
    public sealed class TrainWay
    {
        /// <summary>How much more than the train's length is remembered, metres: it moves on a little between two frames.</summary>
        public const float Margin = 10f;

        readonly VehiclePath _came = new();
        readonly VehiclePath _now = new();
        Func<float, (float3 at, float3 dir)> _track;
        float _begins;

        /// <summary>The frame it was last asked for, for whoever keeps it.</summary>
        public int LastFrame;

        public TrainWay() => Behind = At;

        /// <summary>The place and heading so many metres behind the front, after <see cref="Follow"/>.</summary>
        public Func<float, (float3 at, float3 dir)> Behind { get; }

        /// <summary>Whether it remembers a way.</summary>
        public bool Known => _came.Count > 1;

        /// <summary>
        /// Remembers the way of a train that is whole on it. <paramref name="track"/> gives the place so many metres behind its
        /// front, down to <paramref name="begins"/> metres, where what is known of it begins.
        /// </summary>
        public void Remember(Func<float, (float3 at, float3 dir)> track, float begins, float length) => Take(_came, track, math.min(begins, length + Margin));

        /// <summary>Lengthens the way of a train of <paramref name="length"/> metres that is not whole on it: <see cref="Behind"/> then gives all of it.</summary>
        public void Follow(Func<float, (float3 at, float3 dir)> track, float begins, float length)
        {
            _track = track;
            _begins = math.max(0f, begins);
            Take(_now, track, _begins);
            float3 heading = track(0f).dir;
            _now.Continue(_came, heading, length);
            _now.Close(heading);
        }

        /// <summary>The points of a way every whole metre from the front, and its beginning.</summary>
        static void Take(VehiclePath path, Func<float, (float3 at, float3 dir)> track, float begins)
        {
            path.Clear();
            float3 last = default;
            for (int i = 0; i * VehiclePath.Spacing <= begins && !path.Ended; i++) path.Add(last = track(i * VehiclePath.Spacing).at);
            path.Add(last); // the same again: here it begins
        }

        (float3 at, float3 dir) At(float back)
        {
            if (back <= _begins) return _track(back);
            const float half = VehiclePath.Spacing * 0.5f;
            return (_now.At(back), math.normalizesafe(_now.At(back - half) - _now.At(back + half), _track(_begins).dir));
        }

        /// <summary>As <see cref="Behind"/> for one who remembers nothing: straight on back from where the way begins.</summary>
        public static (float3 at, float3 dir) Straight(Func<float, (float3 at, float3 dir)> track, float begins, float back)
        {
            begins = math.max(0f, begins);
            if (back <= begins) return track(back);
            (float3 at, float3 dir) = track(begins);
            return (at - dir * (back - begins), dir);
        }
    }
}
