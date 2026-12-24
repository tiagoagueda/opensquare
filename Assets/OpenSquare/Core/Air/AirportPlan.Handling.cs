using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Air
{
    /// <summary>How an airport of parts' ground vehicles are found (issue #1417). Part of the save format (by value).</summary>
    public enum AirportGround : byte
    {
        /// <summary>From its ground vehicle yards over its apron roads (the follow-up): a stand no apron road reaches does not open, and each turn waits for the vehicles its yard has.</summary>
        Yards = 0,

        /// <summary>
        /// Version 1's counted vehicles (decision AS6): enough of every kind but the
        /// refuellers, no apron roads needed. Plans saved before the follow-up and old
        /// airports converted to parts keep this (decision AC14) until a yard is added.
        /// </summary>
        Counted = 1,
    }

    /// <summary>Who a ground handler is (decision AC7). Part of the save format (by value).</summary>
    public enum HandlerKind : byte
    {
        /// <summary>The airport company: the operator's own handling (the default), earning the fee for the operator.</summary>
        AirportCompany = 0,

        /// <summary>A private handler licensed by the airport: it keeps its fees, pays its staff and fleet, and pays the airport a licence fee.</summary>
        Licensed = 1,

        /// <summary>An airline handling its own flights (at its hub): as a licensed handler, but it charges itself no fee.</summary>
        SelfHandling = 2,
    }

    /// <summary>A ground handler at an airport of parts (decision AC7).</summary>
    public sealed class AirportHandler
    {
        /// <summary>0 is the airport company, always there; the others from 1, never reused in the plan.</summary>
        public int Id;

        public HandlerKind Kind;

        /// <summary>Its name as the player gave it (empty: by its kind).</summary>
        public string Name = string.Empty;

        /// <summary>Its colour on its vehicles, 0xRRGGBB (<see cref="AirportHandling.LiveryOf"/>, #1432; 0: the airport company's).</summary>
        public uint Colour;

        public AirportHandler Clone() => (AirportHandler)MemberwiseClone();

        public override string ToString() => $"{Kind} #{Id}";
    }

    /// <summary>A ground vehicle yard's settings, kept by the plan beside its part (<see cref="AirportPartKind.GseYard"/>).</summary>
    public struct YardSetting
    {
        /// <summary>Its handler's id (0: the airport company).</summary>
        public int HandlerId;

        /// <summary>The share of its fleet that is electric, percent (decision AG4).</summary>
        public int ElectricPct;

        /// <summary>Its fleet against the standard fleet for its stands, percent (100: the standard; less waits more, costs less).</summary>
        public int FleetPct;

        public static YardSetting Default => new YardSetting { FleetPct = 100 };
    }

    /// <summary>
    /// The ground handling an airport of parts keeps besides its parts (issue
    /// #1417 follow-up; docs/AVIATION.md "Ground handling"): how its vehicles are
    /// found (<see cref="Ground"/>), its handlers (the airport company and any
    /// licensed ones) and each yard's handler, electric share and fleet size.
    /// Written after the parts from plan format 2 (<see cref="WriteHandling"/>).
    /// </summary>
    public sealed partial class AirportPlan
    {
        /// <summary>The airport company's colours unless the player sets others: apron yellow.</summary>
        public const uint CompanyColour = 0xF2C200;

        /// <summary>How its ground vehicles are found: from yards (a new plan) or counted (an older plan, a converted old airport).</summary>
        public AirportGround Ground;

        readonly List<AirportHandler> m_Handlers = new List<AirportHandler> { new AirportHandler { Id = 0, Kind = HandlerKind.AirportCompany, Colour = CompanyColour } };
        readonly Dictionary<int, YardSetting> m_Yards = new Dictionary<int, YardSetting>();
        int m_NextHandlerId = 1;

        /// <summary>Its handlers in id order, the airport company (id 0) first.</summary>
        public IReadOnlyList<AirportHandler> Handlers => m_Handlers;

        public AirportHandler Handler(int id)
        {
            foreach (AirportHandler h in m_Handlers)
            {
                if (h.Id == id) return h;
            }

            return null;
        }

        /// <summary>Licenses a handler (or lets an airline handle itself); returns it. The airport company is always there and is not added.</summary>
        public AirportHandler AddHandler(HandlerKind kind, string name = null, uint colour = 0)
        {
            if (kind == HandlerKind.AirportCompany) return m_Handlers[0];
            var h = new AirportHandler { Id = m_NextHandlerId++, Kind = kind, Name = name ?? string.Empty, Colour = colour & 0xFFFFFF };
            m_Handlers.Add(h);
            return h;
        }

        /// <summary>Withdraws a handler's licence; its yards go to the airport company. Never the airport company. Whether it was there.</summary>
        public bool RemoveHandler(int id)
        {
            if (id == 0) return false;
            int n = m_Handlers.RemoveAll(h => h.Id == id);
            if (n == 0) return false;
            var keys = new List<int>(m_Yards.Keys);
            keys.Sort();
            foreach (int k in keys)
            {
                YardSetting y = m_Yards[k];
                if (y.HandlerId != id) continue;
                y.HandlerId = 0;
                m_Yards[k] = y;
            }

            return true;
        }

        /// <summary>A yard's settings (the default for a part without any: the airport company, diesel, the standard fleet).</summary>
        public YardSetting YardOf(int partId) => m_Yards.TryGetValue(partId, out YardSetting y) ? y : YardSetting.Default;

        /// <summary>Sets a yard's settings: an unknown handler is the airport company; the shares are clamped.</summary>
        public void SetYard(int partId, YardSetting setting)
        {
            if (Handler(setting.HandlerId) == null) setting.HandlerId = 0;
            setting.ElectricPct = Math.Max(0, Math.Min(100, setting.ElectricPct));
            setting.FleetPct = Math.Max(0, Math.Min(400, setting.FleetPct));
            m_Yards[partId] = setting;
        }

        /// <summary>How many bytes the handling block (<see cref="Write"/>'s last, format 3) takes for this plan: what a test cuts off to make an older plan.</summary>
        public int HandlingBlockBytes()
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) WriteHandling(w);
            return (int)ms.Length;
        }

        void CopyHandlingTo(AirportPlan copy)
        {
            copy.Ground = Ground;
            copy.m_Handlers.Clear();
            foreach (AirportHandler h in m_Handlers) copy.m_Handlers.Add(h.Clone());
            copy.m_NextHandlerId = m_NextHandlerId;
            foreach (KeyValuePair<int, YardSetting> kv in m_Yards) copy.m_Yards[kv.Key] = kv.Value;
        }

        /// <summary>
        /// Writes the handling block (plan format 2): the ground mode, the next
        /// handler id, each handler in id order, the airport company first (id,
        /// kind, name, colours), then each yard's settings in part
        /// id order (part id, handler id, electric share, fleet share).
        /// </summary>
        void WriteHandling(BinaryWriter w)
        {
            w.Write((byte)Ground);
            w.Write(m_NextHandlerId);
            w.Write(m_Handlers.Count);
            foreach (AirportHandler h in m_Handlers)
            {
                w.Write(h.Id);
                w.Write((byte)h.Kind);
                w.Write(h.Name ?? "");
                w.Write(h.Colour);
            }

            var ids = new List<int>(m_Yards.Keys);
            ids.Sort();
            w.Write(ids.Count);
            foreach (int id in ids)
            {
                YardSetting y = m_Yards[id];
                w.Write(id);
                w.Write(y.HandlerId);
                w.Write((byte)y.ElectricPct);
                w.Write((short)y.FleetPct);
            }
        }

        void ReadHandling(BinaryReader r)
        {
            Ground = (AirportGround)Math.Min((byte)1, r.ReadByte());
            m_NextHandlerId = Math.Max(1, r.ReadInt32());
            int handlers = r.ReadInt32();
            if (handlers < 0 || handlers > 1_000) throw new InvalidDataException("airport parts: bad handler count");
            m_Handlers.Clear();
            for (int i = 0; i < handlers; i++)
            {
                var h = new AirportHandler { Id = r.ReadInt32(), Kind = (HandlerKind)Math.Min((byte)2, r.ReadByte()), Name = r.ReadString(), Colour = r.ReadUInt32() & 0xFFFFFF };
                if (h.Id == 0) h.Kind = HandlerKind.AirportCompany;
                m_Handlers.Add(h);
                m_NextHandlerId = Math.Max(m_NextHandlerId, h.Id + 1);
            }

            if (Handler(0) == null) m_Handlers.Insert(0, new AirportHandler { Id = 0, Kind = HandlerKind.AirportCompany, Colour = CompanyColour });
            m_Handlers.Sort((a, b) => a.Id.CompareTo(b.Id));
            int yards = r.ReadInt32();
            if (yards < 0 || yards > 100_000) throw new InvalidDataException("airport parts: bad yard count");
            for (int i = 0; i < yards; i++)
            {
                int id = r.ReadInt32();
                var y = new YardSetting { HandlerId = r.ReadInt32(), ElectricPct = r.ReadByte(), FleetPct = r.ReadInt16() };
                SetYard(id, y);
            }
        }
    }
}
