using OpenSquare.Core.Roads.Lanes;
using Unity.Entities;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// A lane control on a road segment (issue #926, <see cref="LaneControlRules"/>): a reversible
    /// lane, named by its strip index in the segment's cross-section, with the hours it runs the
    /// other way and the way it runs now; or the whole road taken in turns. Absent means none.
    /// Saved by the core.lane-controls section; run by <c>LaneControlSystem</c>.
    /// </summary>
    [InternalBufferCapacity(2)]
    public struct LaneControlEntry : IBufferElementData
    {
        /// <summary>A road taken in turns names no strip.</summary>
        public const byte WholeRoad = byte.MaxValue;

        public LaneControlKind Kind;

        /// <summary>The strip (left to right looking from the segment's start); <see cref="WholeRoad"/> for a road taken in turns.</summary>
        public byte Strip;

        /// <summary>Reversible: what shows its way (lane signals or a moveable barrier).</summary>
        public ReversibleGear Gear;

        /// <summary>Reversible: the way it runs now, as its lanes are built (its drawn way until its hours first come).</summary>
        public LaneDirection Applied;

        /// <summary>Reversible: the hours it runs the other way, minutes of the day.</summary>
        public ushort From, To;

        /// <summary>Reversible: the simulated second its clearing began; -1 when it is not clearing.</summary>
        public long ClearingSince;

        public LaneWindow Window => new LaneWindow(From, To);
    }
}
