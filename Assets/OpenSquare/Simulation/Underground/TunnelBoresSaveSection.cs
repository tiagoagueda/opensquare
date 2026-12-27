using System.Collections.Generic;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Underground;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The bores of tunnels that were dug for more than their road or track needs now (#1758,
    /// <see cref="RoadTunnel.Dug"/>): a change of lanes that made it narrower left them as dug. By segment, after the
    /// tunnels themselves (<c>core.tunnels</c>), which make the <see cref="RoadTunnel"/> these figures go on. A city
    /// without any leaves the section out, so it saves as it did before; saves from before it have none, and every
    /// tunnel in them has the bores its lanes need.
    /// </summary>
    [SaveSection]
    public sealed class TunnelBoresSaveSection : SaveSection
    {
        public override string Id => "core.tunnel-bores";
        public override int Version => 1;
        public override int Order => 591;
        public override bool LeftOutWhenEmpty => true;

        public override void Write(SaveWriter w)
        {
            var kept = new List<Entity>();
            foreach (Entity segment in w.Owned(ComponentType.ReadOnly<RoadTunnel>()))
            {
                if (w.EntityManager.GetComponentData<RoadTunnel>(segment).Dug.Kept) kept.Add(segment);
            }

            if (kept.Count == 0) return;
            w.Out.Write(kept.Count);
            foreach (Entity segment in kept)
            {
                TunnelDugBore dug = w.EntityManager.GetComponentData<RoadTunnel>(segment).Dug;
                w.WriteEntity(segment);
                w.Out.Write(dug.Bores);
                w.Out.Write(dug.InnerWidth);
                w.Out.Write(dug.InnerHeight);
                w.Out.Write(dug.Lining);
                w.Out.Write(dug.OuterWidth);
                w.Out.Write(dug.OuterHeight);
                w.Out.Write(dug.CentreAbove);
                w.Out.Write(dug.BoreSpacing);
                w.Out.Write(dug.FreeArea);
                w.Out.Write(dug.ArchRise);
            }
        }

        public override void Read(SaveReader r)
        {
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity segment = r.ReadEntity();
                var dug = new TunnelDugBore
                {
                    Bores = r.In.ReadByte(),
                    InnerWidth = r.In.ReadSingle(),
                    InnerHeight = r.In.ReadSingle(),
                    Lining = r.In.ReadSingle(),
                    OuterWidth = r.In.ReadSingle(),
                    OuterHeight = r.In.ReadSingle(),
                    CentreAbove = r.In.ReadSingle(),
                    BoreSpacing = r.In.ReadSingle(),
                    FreeArea = r.In.ReadSingle(),
                    ArchRise = r.In.ReadSingle(),
                };
                // Figures that cannot be a bore's are left out: the tunnel then has the bores its lanes need.
                if (segment == Entity.Null || !r.EntityManager.Exists(segment) || !r.EntityManager.HasComponent<RoadTunnel>(segment) || !dug.Sound()) continue;
                RoadTunnel how = r.EntityManager.GetComponentData<RoadTunnel>(segment);
                how.Dug = dug;
                r.EntityManager.SetComponentData(segment, how);
            }
        }
    }
}
