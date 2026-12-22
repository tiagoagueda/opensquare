using System;
using Unity.Mathematics;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// The way a vehicle has just driven, behind its front (#1330): its points every
    /// <see cref="Spacing"/> metres, the first at the front. The view fills one buffer again
    /// for each vehicle it bends, so nothing is allocated. Between points it runs straight, and
    /// so it does past both ends: a vehicle that has only just set off has a straight tail.
    /// </summary>
    public sealed class VehiclePath
    {
        public const float Spacing = 1f;

        /// <summary>A step shorter than this share of the spacing means the way stands still: it has come to its beginning.</summary>
        const float Still = 0.05f;

        /// <summary>A step longer than this many spacings is a jump from one lane to the next, not driven.</summary>
        const float Jump = 1.5f;

        float3[] _points = new float3[64];
        float3 _aside;
        float _shift;
        bool _ended;

        public int Count { get; private set; }

        /// <summary>True once the way has come to its beginning: no more points are taken.</summary>
        public bool Ended => _ended;

        /// <summary>True when the way begins with another's (<see cref="Continue"/>).</summary>
        public bool Continued { get; private set; }

        public void Clear()
        {
            Count = 0;
            _shift = 0f;
            _aside = float3.zero;
            _ended = false;
            Continued = false;
        }

        /// <summary>
        /// The next point back. One that has not moved is where the way begins; that one and a half step before it are left out.
        /// Where a vehicle has just changed lanes the way behind it jumps to the lane it left: the rest is moved beside it, with no kink to trail through.
        /// </summary>
        public void Add(float3 point)
        {
            if (_ended || float.IsNaN(point.x + point.y + point.z)) return;
            point += _aside;
            if (Count > 1 && math.distance(_points[Count - 1].xz, point.xz) > Spacing * Jump)
            {
                float3 on = _points[Count - 1] * 2f - _points[Count - 2];
                var aside = new float3(on.x - point.x, 0f, on.z - point.z);
                _aside += aside;
                point += aside;
            }

            if (Count > 0 && math.distance(_points[Count - 1], point) < Spacing * Still)
            {
                _ended = true;
                if (Count > 2 && math.distance(_points[Count - 2], _points[Count - 1]) < Spacing * 0.95f) Count--;
                return;
            }

            if (Count == _points.Length) Array.Resize(ref _points, Count * 2);
            _points[Count++] = point;
        }

        /// <summary>
        /// Lengthens a way that has come to its beginning (a tram standing at a stop, or just setting off from it)
        /// with the one the same vehicle came by, up to <paramref name="length"/> metres, so its tail stays in the bend
        /// it pulled in through. <paramref name="before"/> may run either way: the vehicle may have turned back.
        /// <paramref name="heading"/> is the way its front points. Nothing changes when the two do not meet.
        /// </summary>
        public void Continue(VehiclePath before, float3 heading, float length)
        {
            if (!_ended || Count == 0 || before == null || before.Count < 2) return;
            float3 end = _points[Count - 1];
            float3 back = Count > 1 ? end - _points[Count - 2] : -heading;
            int near = 0;
            for (int i = 1; i < before.Count; i++)
            {
                if (math.distancesq(before._points[i].xz, end.xz) < math.distancesq(before._points[near].xz, end.xz)) near = i;
            }

            int other = near + 1 < before.Count ? near + 1 : near - 1;
            float3 step = before._points[other] - before._points[near];
            if (other < near) step = -step;
            float along = math.dot(end.xz - before._points[near].xz, step.xz) / math.max(1e-4f, math.lengthsq(step.xz));
            if (math.distance(before._points[near].xz + step.xz * along, end.xz) > Spacing || math.abs(along) > 2f) return;
            float way = math.dot(step.xz, back.xz) >= 0f ? 1f : -1f, at = near + along;
            _ended = false;
            while (Count * Spacing < length + Spacing)
            {
                at += way;
                if (at < 0f || at > before.Count - 1) break;
                Add(before.At(at * Spacing - before._shift));
                Continued = true;
            }

            _ended = true;
        }

        /// <summary>Makes sure there is a direction: a way of a single point runs straight back from a front that points along <paramref name="heading"/>.</summary>
        public void Close(float3 heading)
        {
            if (Count == 1) _points[Count++] = _points[0] - math.normalizesafe(heading, new float3(0f, 0f, 1f)) * Spacing;
            _ended = true;
        }

        /// <summary>Takes another's points.</summary>
        public void CopyFrom(VehiclePath other)
        {
            if (_points.Length < other.Count) _points = new float3[other._points.Length];
            Array.Copy(other._points, _points, other.Count);
            Count = other.Count;
            _shift = other._shift;
            _aside = other._aside;
            _ended = other._ended;
            Continued = other.Continued;
        }

        /// <summary>Moves the whole way on the map, as a vehicle slides across to the lane it has changed to.</summary>
        public void Move(float2 by)
        {
            for (int i = 0; i < Count; i++) _points[i] += new float3(by.x, 0f, by.y);
        }

        /// <summary>
        /// Turns the way round for a vehicle of <paramref name="length"/> metres that runs back to
        /// front (a train's car coupled the other way): 0 is then its own front, at the end last
        /// driven over, and distances run towards what was the way's start.
        /// </summary>
        public void Reverse(float length)
        {
            Array.Reverse(_points, 0, Count);
            _shift = (Count - 1) * Spacing - length;
        }

        /// <summary>The place <paramref name="back"/> metres behind the front; negative is ahead of it.</summary>
        public float3 At(float back)
        {
            if (Count == 0) return float3.zero;
            if (Count == 1) return _points[0];
            float at = (back + _shift) / Spacing;
            int i = math.clamp((int)math.floor(at), 0, Count - 2);
            return _points[i] + (_points[i + 1] - _points[i]) * (at - i);
        }
    }
}
