using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Freight
{
    /// <summary>A terminal a new part is within reach of (#2123).</summary>
    public struct NearTerminal
    {
        public int Number;

        /// <summary>Metres between the new part and its nearest one.</summary>
        public float Distance;

        /// <summary>The organisation that runs it; empty: the game does.</summary>
        public string Operator;

        /// <summary>It is for parcels alone.</summary>
        public bool Parcels;

        /// <summary>It is a sorting yard, found by a track of its own.</summary>
        public bool Yard;
    }

    /// <summary>
    /// Which terminals a part drawn within reach of several makes one (#2123). The nearest is joined as ever, and says of what
    /// sort the part is: with it go all others for whole goods that the same organisation runs. A parcel terminal stays as it
    /// is, and so does a second sorting yard, for a terminal has the tracks of one. Firms' sidings are never asked about.
    /// </summary>
    public static class TerminalJoins
    {
        /// <summary>The indices of those that are one from now on, by number: the first, the oldest, stays. Empty when none is near.</summary>
        public static List<int> Of(IReadOnlyList<NearTerminal> near)
        {
            var joined = new List<int>();
            int nearest = -1;
            for (int i = 0; i < near.Count; i++)
            {
                if (nearest < 0 || near[i].Distance < near[nearest].Distance || (near[i].Distance == near[nearest].Distance && near[i].Number < near[nearest].Number)) nearest = i;
            }

            if (nearest < 0) return joined;
            for (int i = 0; i < near.Count; i++)
            {
                if (i == nearest || (!near[i].Parcels && !near[nearest].Parcels && (near[i].Operator ?? string.Empty) == (near[nearest].Operator ?? string.Empty))) joined.Add(i);
            }

            joined.Sort((a, b) => near[a].Number.CompareTo(near[b].Number));
            int yard = near[nearest].Yard ? nearest : joined.Find(i => near[i].Yard);
            joined.RemoveAll(i => near[i].Yard && i != yard);
            return joined;
        }

        /// <summary>The dearer of two connections to the line: what was paid for stays.</summary>
        public static YardConnection Better(YardConnection a, YardConnection b) => a > b ? a : b;
    }

    /// <summary>
    /// What the undo of a part that made several terminals one needs to take them apart again (#2123): each as it was, with the
    /// parts and the goods it had. Kept with the undo's proof, so a player who joins a shared game has it too. Ids are
    /// persistent ones, 0 for none.
    /// </summary>
    public sealed class TerminalJoinRecord
    {
        const byte Layout = 1;

        /// <summary>The most shipments noted of one terminal; those beyond stay with the terminal that stayed.</summary>
        public const int MaxShipments = 8_192;

        const int MaxTerminals = 1_024, MaxParts = 1 << 16, MaxSkills = 64;

        /// <summary>A terminal that went.</summary>
        public sealed class Gone
        {
            public FreightTerminalState.Terminal Terminal;

            /// <summary>Its places, stores and gates.</summary>
            public readonly List<ulong> Parts = new List<ulong>();

            /// <summary>The shipments that were booked there, lay there or were on their way, rising.</summary>
            public readonly List<long> Shipments = new List<long>();

            /// <summary>The changes of its sorting switch an undo may still take back: when, and how it was.</summary>
            public readonly List<(long Ms, bool Before)> Switched = new List<(long, bool)>();

            /// <summary>The old yard it was made from, where that went with it; its type is empty for none.</summary>
            public string YardType = string.Empty;
            public float YardX, YardY, YardZ, YardYaw;
            public byte YardLevels;

            /// <summary>The gauge and power the player set for that yard, and its own train; a gauge of 0 and empty names for none.</summary>
            public int TrackGaugeMm;
            public bool TrackWired, TrackThirdRail;
            public string YardLocomotive = string.Empty, YardWagons = string.Empty;

            /// <summary>The people who worked there, by skill: as many come back with it, if they still work at the one that stayed.</summary>
            public int[] Staff = Array.Empty<int>();

            /// <summary>Its lorry trains' line took the number of the terminal that stayed, which had none.</summary>
            public bool Ramp;
        }

        /// <summary>The terminal that stayed, as it was.</summary>
        public FreightTerminalState.Terminal Stays;

        /// <summary>The places, stores and gates it had itself.</summary>
        public readonly List<ulong> Had = new List<ulong>();

        public readonly List<Gone> Went = new List<Gone>();

        public byte[] ToBytes()
        {
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            w.Write(Layout);
            w.Write((byte)FreightTerminalState.Version);
            var terminals = new FreightTerminalState { NextNumber = FreightTerminalState.MaxNumber + 1 };
            terminals.Terminals.Add(Stays);
            foreach (Gone g in Went) terminals.Terminals.Add(g.Terminal);
            terminals.Write(w);
            w.Write(Had.Count);
            foreach (ulong id in Had) w.Write(id);
            foreach (Gone g in Went)
            {
                w.Write(g.Parts.Count);
                foreach (ulong id in g.Parts) w.Write(id);
                w.Write(g.Shipments.Count);
                foreach (long shipment in g.Shipments) w.Write(shipment);
                w.Write(g.Switched.Count);
                foreach ((long ms, bool before) in g.Switched)
                {
                    w.Write(ms);
                    w.Write(before);
                }

                w.Write(g.YardType ?? string.Empty);
                w.Write(g.YardX);
                w.Write(g.YardY);
                w.Write(g.YardZ);
                w.Write(g.YardYaw);
                w.Write(g.YardLevels);
                w.Write(g.TrackGaugeMm);
                w.Write(g.TrackWired);
                w.Write(g.TrackThirdRail);
                w.Write(g.YardLocomotive ?? string.Empty);
                w.Write(g.YardWagons ?? string.Empty);
                w.Write(g.Staff.Length);
                foreach (int people in g.Staff) w.Write(people);
                w.Write(g.Ramp);
            }

            w.Flush();
            return stream.ToArray();
        }

        /// <summary>Reads what <see cref="ToBytes"/> wrote; null for nothing, and for bytes that are no such record: the terminals then stay one.</summary>
        public static TerminalJoinRecord Of(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                using var r = new BinaryReader(new MemoryStream(bytes));
                if (r.ReadByte() != Layout) return null;
                FreightTerminalState terminals = FreightTerminalState.Read(r, r.ReadByte());
                if (terminals.Terminals.Count < 2 || terminals.Terminals.Count > MaxTerminals) return null;
                var record = new TerminalJoinRecord { Stays = terminals.Terminals[0] };
                for (int n = BoundedRead.Count(r, 8, MaxParts, "a terminal's parts"); n > 0; n--) record.Had.Add(r.ReadUInt64());
                for (int i = 1; i < terminals.Terminals.Count; i++)
                {
                    var g = new Gone { Terminal = terminals.Terminals[i] };
                    for (int n = BoundedRead.Count(r, 8, MaxParts, "a terminal's parts"); n > 0; n--) g.Parts.Add(r.ReadUInt64());
                    for (int n = BoundedRead.Count(r, 8, MaxShipments, "a terminal's shipments"); n > 0; n--) g.Shipments.Add(r.ReadInt64());
                    for (int n = BoundedRead.Count(r, 9, MaxParts, "a terminal's changes"); n > 0; n--) g.Switched.Add((r.ReadInt64(), r.ReadBoolean()));
                    g.YardType = BoundedRead.String(r, 256);
                    g.YardX = r.ReadSingle();
                    g.YardY = r.ReadSingle();
                    g.YardZ = r.ReadSingle();
                    g.YardYaw = r.ReadSingle();
                    g.YardLevels = r.ReadByte();
                    g.TrackGaugeMm = r.ReadInt32();
                    g.TrackWired = r.ReadBoolean();
                    g.TrackThirdRail = r.ReadBoolean();
                    g.YardLocomotive = BoundedRead.String(r, 512);
                    g.YardWagons = BoundedRead.String(r, 512);
                    g.Staff = new int[BoundedRead.Count(r, 4, MaxSkills, "a terminal's staff")];
                    for (int s = 0; s < g.Staff.Length; s++) g.Staff[s] = r.ReadInt32();
                    g.Ramp = r.ReadBoolean();
                    record.Went.Add(g);
                }

                return record;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException)
            {
                return null;
            }
        }
    }
}
