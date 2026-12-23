using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Saves the low-traffic neighbourhoods drawn on the map (issue #735,
    /// <see cref="LowTrafficSchemes"/>, kept with the map). The filters themselves are the roads';
    /// this says which of them each neighbourhood put up. A save from before has none.
    /// </summary>
    [SaveSection]
    public sealed class LowTrafficSchemeSaveSection : SaveSection
    {
        public override string Id => "traffic.low-traffic-schemes";
        public override int Version => LowTrafficSchemes.Version;

        /// <summary>After the roads, beside the lorry orders.</summary>
        public override int Order => 159;

        public override void Write(SaveWriter w) =>
            (MapSession.HasMap ? MapSession.Current.LowTrafficSchemes : new LowTrafficSchemes()).Write(w.Out);

        public override void Read(SaveReader r) =>
            (MapSession.HasMap ? MapSession.Current.LowTrafficSchemes : new LowTrafficSchemes()).Read(r.In, r.Version);

        public override void ReadMissing(SaveReader r)
        {
            if (MapSession.HasMap) MapSession.Current.LowTrafficSchemes.Clear();
        }
    }
}
