using System.Collections.Generic;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Saves the state of the bridges (<see cref="BridgeUpkeepSession"/>, #153):
    /// the day last stepped, what inspections and repairs have cost, and each
    /// bridged segment (built day, last inspection, decay, repairs called for,
    /// works under way) in persistent-id order. The works themselves are road
    /// works, saved with them. A save from before has bridges as new as the day
    /// it is loaded. Version 2 (#1765) adds whether old spans are still to be looked at, the
    /// hour the wind was last looked at, and for each bridge the days its parts were renewed, the
    /// renewal planned and how it closes the bridge, the limits on it, hours it is shut for, the widths it was built,
    /// pier guards, scour, whether it is of an older save and the utility lines being laid over it, and then the orders paid for and not begun; a bridge of
    /// version 1 has parts as old as itself and none of the rest, and is of an older save.
    /// </summary>
    [SaveSection]
    public sealed class BridgeUpkeepSaveSection : SaveSection
    {
        public override string Id => "roads.bridges";
        public override int Version => 2;

        /// <summary>After the roads and their wear.</summary>
        public override int Order => 159;

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            w.Out.Write(BridgeUpkeepSession.LastDay);
            w.Out.Write(BridgeUpkeepSession.PaidCents);
            w.Out.Write(BridgeUpkeepSession.CheckOldSpans);
            w.Out.Write(BridgeUpkeepSession.WindHour);

            var bridges = new List<(ulong id, Entity e)>();
            foreach (Entity e in BridgeUpkeepSession.Cells.Keys)
            {
                if (em.Exists(e))
                {
                    bridges.Add((PersistentIds.Of(em, e), e));
                }
            }

            bridges.Sort((a, b) => a.id.CompareTo(b.id)); // unique
            w.Out.Write(bridges.Count);
            foreach ((ulong _, Entity e) in bridges)
            {
                BridgeUpkeepSession.TryGet(e, out BridgeCell c);
                w.WriteEntity(e);
                w.Out.Write(c.BuiltDay);
                w.Out.Write(c.InspectedDay);
                w.Out.Write(c.Decay);
                w.Out.Write(c.RepairFound);
                w.Out.Write((byte)c.Works);
                w.Out.Write(c.DeckDay);
                w.Out.Write(c.JointsDay);
                w.Out.Write(c.MachineryDay);
                w.Out.Write((byte)c.Renewing);
                w.Out.Write((byte)c.Planned);
                w.Out.Write(c.RenewalDay);
                w.Out.Write((byte)c.PlannedWay);
                w.Out.Write((byte)c.Posted);
                w.Out.Write((byte)c.Found);
                w.Out.Write(c.ShutUntilMs);
                w.Out.Write((byte)c.Shut);
                w.Out.Write(c.BuiltWidth);
                w.Out.Write(c.WidenedTo);
                w.Out.Write(c.BuiltBefore);
                w.Out.Write(c.GuardsDay);
                w.Out.Write(c.Scour);
                w.Out.Write(c.Frozen);
                w.Out.Write(c.Old);
                w.Out.Write(c.Tapped);
                w.Out.Write((ushort)c.LinesPending);
            }

            w.Out.Write(BridgeUpkeepSession.Waiting.Count);
            foreach (WaitingBridgeOrder o in BridgeUpkeepSession.Waiting)
            {
                w.WriteEntity(em.Exists(o.Segment) ? o.Segment : Entity.Null);
                w.Out.Write(o.At.x);
                w.Out.Write(o.At.y);
                w.Out.Write(o.At.z);
                w.Out.Write((byte)o.Order.Kind);
                w.Out.Write((byte)o.Order.Way);
                w.Out.Write((byte)o.Order.Parts);
                w.Out.Write((byte)o.Order.Style);
                w.Out.Write((byte)o.Order.Form);
                w.Out.Write((byte)o.Order.Piers);
                w.Out.Write(o.Paid.City);
                w.Out.Write(o.Paid.State);
                w.Out.Write(o.Day);
            }
        }

        public override void Read(SaveReader r)
        {
            BridgeUpkeepSession.Reset();
            long lastDay = r.In.ReadInt64();
            long paid = r.In.ReadInt64();
            bool check = r.Version < 2 || r.In.ReadBoolean();
            long wind = r.Version < 2 ? long.MinValue : r.In.ReadInt64();
            int count = r.ReadCount(8 + 8 + 8 + 4 + 1 + 1, what: "the bridges");
            var cells = new Dictionary<Entity, BridgeCell>(count);
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                var c = new BridgeCell
                {
                    BuiltDay = r.In.ReadInt64(),
                    InspectedDay = r.In.ReadInt64(),
                    Decay = r.In.ReadSingle(),
                    RepairFound = r.In.ReadBoolean(),
                    Works = (BridgeWorksKind)r.In.ReadByte(),
                };
                c.DeckDay = c.JointsDay = c.MachineryDay = c.BuiltDay;
                if (r.Version >= 2)
                {
                    c.DeckDay = r.In.ReadInt64();
                    c.JointsDay = r.In.ReadInt64();
                    c.MachineryDay = r.In.ReadInt64();
                    c.Renewing = (BridgeParts)r.In.ReadByte() & BridgeParts.All;
                    c.Planned = (BridgeParts)r.In.ReadByte() & BridgeParts.All;
                    c.RenewalDay = r.In.ReadInt64();
                    c.PlannedWay = (BridgeWorksWay)System.Math.Min(r.In.ReadByte(), (byte)BridgeWorksWay.Nights);
                    c.Posted = Limit(r.In.ReadByte());
                    c.Found = Limit(r.In.ReadByte());
                    c.ShutUntilMs = r.In.ReadInt64();
                    c.Shut = (BridgeShut)r.In.ReadByte();
                    c.BuiltWidth = r.In.ReadSingle();
                    c.WidenedTo = r.In.ReadSingle();
                    c.BuiltBefore = r.In.ReadSingle();
                    c.GuardsDay = r.In.ReadInt64();
                    c.Scour = r.In.ReadSingle();
                    c.Frozen = r.In.ReadBoolean();
                    c.Old = r.In.ReadBoolean();
                    c.Tapped = r.In.ReadBoolean();
                    c.LinesPending = BridgeOperations.Known((Core.Underground.BoreLineSet)r.In.ReadUInt16());
                }

                if (e != Entity.Null)
                {
                    cells[e] = c;
                }
            }

            BridgeUpkeepSession.Set(cells);
            BridgeUpkeepSession.LastDay = lastDay;
            BridgeUpkeepSession.PaidCents = paid;
            BridgeUpkeepSession.CheckOldSpans = check;
            BridgeUpkeepSession.WindHour = wind;
            if (r.Version < 2)
            {
                BridgeOperations.KeepRulesOfOldSaves(r.EntityManager);
                return;
            }

            int waiting = r.ReadCount(8 + 3 * 4 + 6 + 3 * 8, what: "the orders for bridges");
            for (int i = 0; i < waiting; i++)
            {
                BridgeUpkeepSession.Waiting.Add(new WaitingBridgeOrder
                {
                    Segment = r.ReadEntity(),
                    At = new Unity.Mathematics.float3(r.In.ReadSingle(), r.In.ReadSingle(), r.In.ReadSingle()),
                    Order = new BridgeOrder
                    {
                        Kind = (BridgeOrderKind)r.In.ReadByte(),
                        Way = (BridgeWorksWay)r.In.ReadByte(),
                        Parts = (BridgeParts)r.In.ReadByte() & BridgeParts.All,
                        Style = (BridgeStyle)r.In.ReadByte(),
                        Form = (BridgeForm)r.In.ReadByte(),
                        Piers = (BridgePierForm)r.In.ReadByte(),
                    },
                    Paid = new BridgeOperations.Cents { City = r.In.ReadInt64(), State = r.In.ReadInt64() },
                    Day = r.In.ReadInt64(),
                });
            }
        }

        public override void ReadMissing(SaveReader r)
        {
            BridgeUpkeepSession.Reset();
            BridgeUpkeepSession.CheckOldSpans = true;
            BridgeOperations.KeepRulesOfOldSaves(r.EntityManager);
        }

        /// <summary>A limit as saved; one of a newer game counts as closed.</summary>
        static BridgeLimit Limit(byte saved) => saved > (byte)BridgeLimit.Closed ? BridgeLimit.Closed : (BridgeLimit)saved;
    }
}
