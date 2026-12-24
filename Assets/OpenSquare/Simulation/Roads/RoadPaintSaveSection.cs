using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The markings a player set on roads that no older section has room for (issue #1406): the edge lines chosen for
    /// a road, and how much further back an approach's stop line lies. Read after the roads and junctions it refers
    /// to; a save from before it has neither, and every road follows the region's rules. What is painted freely on
    /// roads (words, boxes, islands, coloured lanes) is in <c>surfaces.layer</c>.
    /// </summary>
    [SaveSection]
    public sealed class RoadPaintSaveSection : SaveSection
    {
        public override string Id => "core.road-paint";
        public override int Version => 1;
        public override int Order => 104;

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            var lined = new List<Entity>();
            foreach (Entity segment in w.Owned(ComponentType.ReadOnly<RoadSegment>()))
            {
                if (em.HasComponent<RoadCrossSectionInfo>(segment) && em.GetComponentData<RoadCrossSectionInfo>(segment).EdgeLine != EdgeLineChoice.Auto) lined.Add(segment);
            }

            w.Out.Write(lined.Count);
            foreach (Entity segment in lined)
            {
                w.WriteEntity(segment);
                w.Out.Write((byte)em.GetComponentData<RoadCrossSectionInfo>(segment).EdgeLine);
            }

            var back = new List<(Entity node, Entity segment, byte half)>();
            foreach (Entity node in w.Owned(ComponentType.ReadOnly<RoadNode>()))
            {
                if (!em.HasBuffer<JunctionArmSetting>(node)) continue;
                foreach (JunctionArmSetting a in em.GetBuffer<JunctionArmSetting>(node, isReadOnly: true))
                {
                    if (a.Arm.StopBack > 0 && em.Exists(a.Segment) && em.HasComponent<RoadSegment>(a.Segment)) back.Add((node, a.Segment, a.Arm.StopBack));
                }
            }

            w.Out.Write(back.Count);
            foreach ((Entity node, Entity segment, byte half) in back)
            {
                w.WriteEntity(node);
                w.WriteEntity(segment);
                w.Out.Write(half);
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int lined = Count(r);
            for (int i = 0; i < lined; i++)
            {
                Entity segment = r.ReadEntity();
                EdgeLineChoice line = EdgeLineChoices.Known(r.In.ReadByte());
                if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadCrossSectionInfo>(segment)) continue;
                RoadCrossSectionInfo info = em.GetComponentData<RoadCrossSectionInfo>(segment);
                info.EdgeLine = line;
                em.SetComponentData(segment, info);
            }

            int back = Count(r);
            for (int i = 0; i < back; i++)
            {
                Entity node = r.ReadEntity(), segment = r.ReadEntity();
                byte half = r.In.ReadByte();
                if (node == Entity.Null || segment == Entity.Null || !em.Exists(node) || !em.HasComponent<RoadNode>(node)) continue;
                DynamicBuffer<JunctionArmSetting> arms = em.HasBuffer<JunctionArmSetting>(node) ? em.GetBuffer<JunctionArmSetting>(node) : em.AddBuffer<JunctionArmSetting>(node);
                bool found = false;
                for (int k = 0; k < arms.Length && !found; k++)
                {
                    if (arms[k].Segment != segment) continue;
                    arms[k] = new JunctionArmSetting { Segment = segment, Arm = arms[k].Arm.WithStopBack(half) };
                    found = true;
                }

                if (!found) arms.Add(new JunctionArmSetting { Segment = segment, Arm = default(ArmSettings).WithStopBack(half) });
            }
        }

        static int Count(SaveReader r)
        {
            int count = r.In.ReadInt32();
            if (count < 0 || count > 10_000_000) throw new InvalidDataException("The save is damaged (road markings).");
            return count;
        }
    }
}
