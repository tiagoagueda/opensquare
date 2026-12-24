using OpenSquare.Core.Saving;
using OpenSquare.Core.Surfaces;

namespace OpenSquare.Simulation.Surfaces
{
    /// <summary>
    /// Everything painted or laid on the ground and the roads, plazas among it (issues #701
    /// and #702; <see cref="SurfaceLayer.Write"/>). Read before <c>traffic.agents</c>, so the
    /// walkways of plazas are there when the people on them are read. A save without it opens
    /// with nothing painted.
    /// </summary>
    [SaveSection]
    public sealed class SurfaceSaveSection : SaveSection
    {
        public override string Id => "surfaces.layer";
        public override int Version => SurfaceLayer.Layout;
        public override int Order => 110; // after the roads it lies on

        public override void Write(SaveWriter w) => (SurfaceLayerState.Find(w.EntityManager) ?? new SurfaceLayer()).Write(w.Out);

        public override void Read(SaveReader r) => SurfaceLayerState.Of(r.EntityManager).Read(r.In);

        public override void ReadMissing(SaveReader r) => SurfaceLayerState.Find(r.EntityManager)?.Clear();
    }
}
