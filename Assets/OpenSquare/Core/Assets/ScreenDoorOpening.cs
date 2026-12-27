using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// How far open a section of platform screen doors is (#1679): as far as the doors of the train standing at its edge.
    /// The leaves of <c>station-part-screen-doors-half</c> and <c>-full</c> are nodes that slide with a model's doors, so a
    /// section is drawn with the value found here. A section beyond the train's ends, or at another edge, stays shut.
    /// </summary>
    public static class ScreenDoorOpening
    {
        /// <summary>A train standing at a stop: its front and back on the track, how open its doors are (0 to 1) and on which side of its way ahead (+1 right, -1 left, 0 both).</summary>
        public readonly struct Train
        {
            public readonly float3 Front, Back;
            public readonly float Doors;
            public readonly sbyte Side;

            public Train(float3 front, float3 back, float doors, sbyte side)
            {
                Front = front;
                Back = back;
                Doors = doors;
                Side = side;
            }
        }

        /// <summary>How far from the track's middle a section still belongs to the train on it, m: half a wide train (1.75 m) and the room between train and doors. Less than to the next track's own edge. Estimate.</summary>
        public const float ReachAcross = 3f;

        /// <summary>How far a platform's floor may stand above or below the track's level, m: a high platform is 1.3 m up. Estimate.</summary>
        public const float ReachUp = 2.5f;

        /// <summary>Half of a section's opening, m: a train's end must cover the whole opening.</summary>
        public const float HalfOpening = 1f;

        /// <summary>How open the section with its middle at <paramref name="at"/> is, 0 to 1.</summary>
        public static float Of(float3 at, IReadOnlyList<Train> trains)
        {
            float open = 0f;
            if (trains == null) return open;
            for (int i = 0; i < trains.Count; i++)
            {
                Train t = trains[i];
                if (t.Doors <= open) continue;
                float2 along = t.Front.xz - t.Back.xz;
                float length = math.length(along);
                if (length < 0.1f) continue;
                along /= length;
                float2 from = at.xz - t.Back.xz;
                float s = math.dot(from, along);
                if (s < HalfOpening || s > length - HalfOpening) continue;
                float right = from.x * along.y - from.y * along.x;
                if (math.abs(right) > ReachAcross || (t.Side != 0 && right * t.Side < 0f)) continue;
                if (math.abs(at.y - math.lerp(t.Back.y, t.Front.y, s / length)) > ReachUp) continue;
                open = math.min(1f, t.Doors);
            }

            return open;
        }
    }
}
