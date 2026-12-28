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
    /// the rules a tunnel from an older save was dug by, which it stays measured by
    /// (<see cref="TunnelDugBore.Rule"/>).
    ///
    /// <para>Written by every city that has a tunnel, also when none of its tunnels has an entry, and left out by
    /// a city without tunnels, which saves as it did before. So a save with tunnels and without this section was
    /// made before every strip counted: every tunnel in it is marked as dug by the rules of then
    /// (<see cref="UndergroundTunnels.PinAsDugBefore"/>), and keeps its bores, its upkeep and its room below ground.
    /// A tunnel built since has no mark, in the save as in the game. The section's first version is from before #1763
    /// (<see cref="TunnelDugRule.BeforeLoadingGauge"/>): every tunnel in such a save, roads and railways alike, gets
    /// that mark as it is read, but for those it says are older.</para>
    /// </summary>
    [SaveSection]
    public sealed class TunnelBoresSaveSection : SaveSection
    {
        public override string Id => "core.tunnel-bores";
        // v2: the byte that said whether a tunnel is from before every strip counted (0 or 1) says which rules it was dug by
        // (TunnelDugRule, whose first two are those two); every tunnel of a v1 save is from before #1763.
        public override int Version => 2;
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
                w.Out.Write((byte)dug.Rule);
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
            // The first version tells only the older ones (#1744) apart: the rest are from before #1763 all the same.
            if (r.Version < 2) UndergroundTunnels.PinAsDugBefore(r.EntityManager, TunnelDugRule.BeforeLoadingGauge);
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity segment = r.ReadEntity();
                byte rule = r.In.ReadByte();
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
                dug.Rule = rule <= (byte)TunnelDugRule.BeforeLoadingGauge ? (TunnelDugRule)rule : TunnelDugRule.BeforeLoadingGauge;
                if (segment == Entity.Null || !r.EntityManager.Exists(segment) || !r.EntityManager.HasComponent<RoadTunnel>(segment) || (!dug.Kept && !dug.Pinned)) continue;
                RoadTunnel how = r.EntityManager.GetComponentData<RoadTunnel>(segment);
                if (!dug.Pinned) dug.Rule = how.Dug.Rule;   // from a first-version section
                how.Dug = dug;
                r.EntityManager.SetComponentData(segment, how);
            }
        }

        /// <summary>A save from before the section, so from before a bore was dug for every strip (#1744): its tunnels stay as they were dug.</summary>
        public override void ReadMissing(SaveReader r) => UndergroundTunnels.PinAsDugBefore(r.EntityManager);
    }
}
