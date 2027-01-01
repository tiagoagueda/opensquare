using OpenSquare.Core.Saving;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// The rivers' water account (issue #393, <see cref="RiverFlowSession"/>):
    /// whether the rivers have started, the weather gathered since the last
    /// step, the month the land cover was read, the exchanges for the next
    /// step, the storm water let in and drained since the last one, then each stretch's soil, groundwater, quick and channel stores,
    /// flows and yearly figures (<see cref="Core.Terrain.RiverFlow.Write"/>).
    /// The network itself is worked out again from the map's river lines; a
    /// save made for other rivers (the map changed) starts them afresh. A
    /// save without it starts the rivers warm on the next solve.
    /// </summary>
    [SaveSection]
    public sealed class RiverFlowSaveSection : SaveSection
    {
        public override string Id => "utilities.river-flow";
        // 2 (#581): each stretch's runoff scale, from the map's real means (inside RiverFlow's own format 2; format 1 still reads).
        // 3 (#1814): the storm water let in and the rain drained off each stretch's land since the last step, litres; and what the towns' intakes take from it, m³/s (#1813).
        public override int Version => 3;

        /// <summary>After the map, the utility networks and the groundwater.</summary>
        public override int Order => 157;

        public override void Write(SaveWriter w) => RiverFlowSession.Write(w.Out);

        public override void Read(SaveReader r)
        {
            if (!RiverFlowSession.Read(r.In, r.Version))
            {
                r.Warnings?.Add("The rivers were saved for other river lines; their flow starts again from the season.");
            }
        }

        public override void ReadMissing(SaveReader r) => RiverFlowSession.Reset();
    }
}
