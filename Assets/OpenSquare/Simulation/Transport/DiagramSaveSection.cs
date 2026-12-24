using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class TransitDemandSystem
    {
        /// <summary>Where players put the network diagram's stations (issue #675): kept with the city, read by the panel only.</summary>
        public DiagramPlaces Diagram { get; } = new DiagramPlaces();
    }

    /// <summary>The stations of the network diagram put in place by hand (issue #675, <see cref="DiagramPlaces.Write"/>). A save without it had none.</summary>
    [SaveSection]
    public sealed class DiagramSaveSection : SaveSection
    {
        public override string Id => "transport.diagram";
        public override int Version => DiagramPlaces.SaveVersion;
        public override int Order => 544;

        static DiagramPlaces Of(EntityManager em) => em.World.GetExistingSystemManaged<TransitDemandSystem>()?.Diagram;

        public override void Write(SaveWriter w) => (Of(w.EntityManager) ?? new DiagramPlaces()).Write(w.Out);

        public override void Read(SaveReader r) => (Of(r.EntityManager) ?? new DiagramPlaces()).Read(r.In, r.Version);

        public override void ReadMissing(SaveReader r) => Of(r.EntityManager)?.Clear();
    }
}
