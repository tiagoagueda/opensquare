using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The piers placed for the street or track below a bridge (#1765, <see cref="RoadBridgePier"/>): each segment
    /// with any, and where each stands, its form and its legs. After the roads, whose segments it refers to. A save from
    /// before has none: its bridges stand on ordinary piers, as they were built.
    /// </summary>
    [SaveSection]
    public sealed class BridgeSupportSaveSection : SaveSection
    {
        public override string Id => "roads.bridge-supports";
        public override int Version => 1;

        /// <summary>After the roads and the shared structures.</summary>
        public override int Order => 109;

        public override void Write(SaveWriter w)
        {
            List<Entity> segments = w.Owned(ComponentType.ReadOnly<RoadBridgePier>());
            w.Out.Write(segments.Count);
            foreach (Entity segment in segments)
            {
                DynamicBuffer<RoadBridgePier> piers = w.EntityManager.GetBuffer<RoadBridgePier>(segment, isReadOnly: true);
                w.WriteEntity(segment);
                w.Out.Write(piers.Length);
                foreach (RoadBridgePier p in piers)
                {
                    w.Out.Write(p.T);
                    w.Out.Write((byte)p.Form);
                    w.Out.Write(p.Left);
                    w.Out.Write(p.Right);
                }
            }
        }

        public override void Read(SaveReader r)
        {
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity segment = r.ReadEntity();
                int piers = r.In.ReadInt32();
                bool stands = segment != Entity.Null && r.EntityManager.Exists(segment);
                DynamicBuffer<RoadBridgePier> into = stands ? r.EntityManager.AddBuffer<RoadBridgePier>(segment) : default;
                if (stands) into.Clear();
                for (int k = 0; k < piers; k++)
                {
                    var p = new RoadBridgePier { T = r.In.ReadSingle(), Form = (PierForm)r.In.ReadByte(), Left = r.In.ReadSingle(), Right = r.In.ReadSingle() };
                    if (stands) into.Add(p);
                }
            }
        }
    }
}
