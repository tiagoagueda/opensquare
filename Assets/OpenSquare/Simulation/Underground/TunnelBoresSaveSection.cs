using System.Collections.Generic;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Underground;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The bores of tunnels as they were dug (<see cref="RoadTunnel.Dug"/>), by segment, after the tunnels themselves
    /// (<c>core.tunnels</c>), which make the <see cref="RoadTunnel"/> these figures go on: the bores of tunnels dug
    /// for more than their road or track needs now (#1758: a change of lanes that made it narrower left them), and
    /// the mark of tunnels that stay as they were dug before a bore was for every strip it carries (#1744,
    /// <see cref="TunnelDugBore.Pinned"/>).
    ///
    /// <para>Written by every city that has a tunnel, also when none of its tunnels has an entry, and left out by
    /// a city without tunnels, which saves as it did before. So a save with tunnels and without this section was
    /// made before that rule: every tunnel in it is marked as dug by the rule of then
    /// (<see cref="UndergroundTunnels.PinAsDugBefore"/>), and keeps its bores, its upkeep and its room below ground.
    /// A tunnel built since has no mark, in the save as in the game.</para>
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
            List<Entity> tunnels = w.Owned(ComponentType.ReadOnly<RoadTunnel>());
            if (tunnels.Count == 0) return;   // no tunnel: no section
            var kept = new List<Entity>();
            foreach (Entity segment in tunnels)
            {
                TunnelDugBore dug = w.EntityManager.GetComponentData<RoadTunnel>(segment).Dug;
                if (dug.Kept || dug.Pinned) kept.Add(segment);
            }

            // The count is written also when it is 0: the section says the save was made with every strip counted.
            w.Out.Write(kept.Count);
            foreach (Entity segment in kept)
            {
                TunnelDugBore dug = w.EntityManager.GetComponentData<RoadTunnel>(segment).Dug;
                w.WriteEntity(segment);
                w.Out.Write(dug.Pinned);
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
                bool pinned = r.In.ReadBoolean();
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
                if (!dug.Sound()) dug = default;
                dug.Pinned = pinned;
                if (segment == Entity.Null || !r.EntityManager.Exists(segment) || !r.EntityManager.HasComponent<RoadTunnel>(segment) || (!dug.Kept && !dug.Pinned)) continue;
                RoadTunnel how = r.EntityManager.GetComponentData<RoadTunnel>(segment);
                how.Dug = dug;
                r.EntityManager.SetComponentData(segment, how);
            }
        }

        /// <summary>A save from before the section, so from before a bore was dug for every strip (#1744): its tunnels stay as they were dug.</summary>
        public override void ReadMissing(SaveReader r) => UndergroundTunnels.PinAsDugBefore(r.EntityManager);
    }
}
