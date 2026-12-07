using System.Collections.Generic;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;
using Unity.Entities;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// The waits on each road into a junction over the last few days (issue #411,
    /// <see cref="WaitHistorySystem"/>): the record (<see cref="WaitHistory{TKey}.Write"/>),
    /// roads in persistent-id order of their junction, then of the road. After the roads.
    /// A game saved before it starts with no waits kept.
    /// </summary>
    [SaveSection]
    public sealed class WaitHistorySaveSection : SaveSection
    {
        public override string Id => "traffic.junction-waits";
        public override int Version => 1;
        public override int Order => 176;

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            WaitHistorySystem system = em.World.GetExistingSystemManaged<WaitHistorySystem>();
            w.Out.Write(system != null);
            if (system == null)
            {
                return;
            }

            WaitHistory<Entity> history = system.History;
            var order = new List<(ulong junctionId, ulong roadId, Entity junction, Entity road)>();
            foreach ((Entity junction, Entity road) key in history.Approaches.Keys)
            {
                if (em.Exists(key.junction) && em.Exists(key.road))
                {
                    order.Add((PersistentIds.Of(em, key.junction), PersistentIds.Of(em, key.road), key.junction, key.road));
                }
            }

            order.Sort((a, b) => a.junctionId != b.junctionId ? a.junctionId.CompareTo(b.junctionId) : a.roadId.CompareTo(b.roadId));
            var keys = new List<(Entity junction, Entity road)>(order.Count);
            foreach (var o in order) keys.Add((o.junction, o.road));
            history.Write(w.Out, keys, w.WriteEntity);
        }

        public override void Read(SaveReader r)
        {
            WaitHistorySystem system = r.EntityManager.World.GetExistingSystemManaged<WaitHistorySystem>();
            if (!r.In.ReadBoolean())
            {
                system?.History.Clear();
                return;
            }

            WaitHistory<Entity> history = system != null ? system.History : new WaitHistory<Entity>();
            history.Read(r.In, () =>
            {
                Entity e = r.ReadEntity();
                return (e != Entity.Null && r.EntityManager.Exists(e), e);
            });
        }

        public override void ReadMissing(SaveReader r) =>
            r.EntityManager.World.GetExistingSystemManaged<WaitHistorySystem>()?.History.Clear();
    }
}
