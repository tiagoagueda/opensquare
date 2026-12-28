using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// The city's freight terminals as saved (section <c>transport.freight-terminals</c>, #1363): the tracks' roles, the
    /// terminals with their numbers, places, stores and parts. Stocks are not here: they follow from the trains' goods.
    /// Pure, so its layout is tested without the engine; ids are the simulation's persistent ids, 0 for none.
    /// </summary>
    public sealed class FreightTerminalState
    {
        /// <summary>The layout written now. 2 (#1364): a terminal's sorting switch and the track a yard is found by.</summary>
        public const int Version = 2;

        /// <summary>Terminal numbers go up to this (a number is part of its trains' line number).</summary>
        public const int MaxNumber = FreightRouting.MaxTerminalNumber;

        const int NameBytes = 256, TrainBytes = 1_024, OperatorBytes = 32;

        public struct Role
        {
            public ulong Segment;
            public FreightTrackRole Use;
        }

        public struct Terminal
        {
            public ulong Id;
            public int Number;
            public string Name;

            /// <summary>The old yard it was made from.</summary>
            public ulong Facility;
            public int GateX, GateZ;
            public YardConnection Connection;
            public bool LegacyAccess;
            public ushort OpenMinute, CloseMinute;
            public byte Days;

            /// <summary>The building of the firm whose siding it is.</summary>
            public ulong FirmBuilding;

            /// <summary>The chosen train, and whether the game picks it.</summary>
            public string Train;
            public bool Automatic;

            /// <summary>The organisation that runs it, as a bus line's operator; empty: the game does, by its rules (#1407). Kept, never read here.</summary>
            public string Operator;

            /// <summary>Wagons are sorted there (#1364): the player's switch.</summary>
            public bool Sorts;

            /// <summary>It is a sorting yard, found by a track of its own: that track, and its middle, for when it is another piece by now.</summary>
            public bool Yard;
            public ulong YardTrack;
            public float YardX, YardZ;
        }

        public struct Place
        {
            public ulong Id, Terminal, Segment;
            public LoadingPlaceKind Kind;
            public PlaceFlags Flags;
            public TankProduct Product;
            public LoadingHost Host;
            public float From, To;
            public sbyte Side;
            public float Width, CentreX, CentreZ, SizeX, SizeZ, Yaw;

            /// <summary>On a drawn platform: the platform and the place's two ends on the map, since an edit of its track may give the platform other metres or the other side.</summary>
            public ulong Platform;
            public float EndAX, EndAZ, EndBX, EndBZ;
            public ushort Positions;
            public long ValueCents, PaidCents;
        }

        public struct Store
        {
            public ulong Id, Terminal;
            public FreightStorageKind Kind;
            public PlaceFlags Flags;
            public TankProduct Product;
            public float CentreX, CentreZ, SizeX, SizeZ, Yaw;
            public int Step, CapTonnes;
            public long ValueCents, PaidCents;
        }

        public struct Part
        {
            public ulong Id, Terminal;
            public TerminalPartKind Kind;
            public float CentreX, CentreZ, Yaw;
            public byte Lanes;
            public long ValueCents, PaidCents;
        }

        /// <summary>The number the next terminal gets: numbers are never used again.</summary>
        public int NextNumber = 1;

        /// <summary>Yards without a terminal are from before they could have one (#1364): they get theirs switched off. So in every save of version 1.</summary>
        public bool OldYards;

        public readonly List<Role> Roles = new List<Role>();
        public readonly List<Terminal> Terminals = new List<Terminal>();
        public readonly List<Place> Places = new List<Place>();
        public readonly List<Store> Stores = new List<Store>();
        public readonly List<Part> Parts = new List<Part>();

        public void Write(BinaryWriter w)
        {
            w.Write(NextNumber);
            w.Write(OldYards);
            w.Write(Roles.Count);
            foreach (Role r in Roles)
            {
                w.Write(r.Segment);
                w.Write((byte)r.Use);
            }

            w.Write(Terminals.Count);
            foreach (Terminal t in Terminals)
            {
                w.Write(t.Id);
                w.Write(t.Number);
                w.Write(t.Name ?? string.Empty);
                w.Write(t.Facility);
                w.Write(t.GateX);
                w.Write(t.GateZ);
                w.Write((byte)t.Connection);
                w.Write(t.LegacyAccess);
                w.Write(t.OpenMinute);
                w.Write(t.CloseMinute);
                w.Write(t.Days);
                w.Write(t.FirmBuilding);
                w.Write(t.Train ?? string.Empty);
                w.Write(t.Automatic);
                w.Write(t.Operator ?? string.Empty);
                w.Write(t.Sorts);
                w.Write(t.Yard);
                w.Write(t.YardTrack);
                w.Write(t.YardX);
                w.Write(t.YardZ);
            }

            w.Write(Places.Count);
            foreach (Place p in Places)
            {
                w.Write(p.Id);
                w.Write(p.Terminal);
                w.Write(p.Segment);
                w.Write((byte)p.Kind);
                w.Write((byte)p.Flags);
                w.Write((byte)p.Product);
                w.Write((byte)p.Host);
                w.Write(p.From);
                w.Write(p.To);
                w.Write(p.Side);
                w.Write(p.Width);
                w.Write(p.CentreX);
                w.Write(p.CentreZ);
                w.Write(p.SizeX);
                w.Write(p.SizeZ);
                w.Write(p.Yaw);
                w.Write(p.Platform);
                w.Write(p.EndAX);
                w.Write(p.EndAZ);
                w.Write(p.EndBX);
                w.Write(p.EndBZ);
                w.Write(p.Positions);
                w.Write(p.ValueCents);
                w.Write(p.PaidCents);
            }

            w.Write(Stores.Count);
            foreach (Store s in Stores)
            {
                w.Write(s.Id);
                w.Write(s.Terminal);
                w.Write((byte)s.Kind);
                w.Write((byte)s.Flags);
                w.Write((byte)s.Product);
                w.Write(s.CentreX);
                w.Write(s.CentreZ);
                w.Write(s.SizeX);
                w.Write(s.SizeZ);
                w.Write(s.Yaw);
                w.Write(s.Step);
                w.Write(s.CapTonnes);
                w.Write(s.ValueCents);
                w.Write(s.PaidCents);
            }

            w.Write(Parts.Count);
            foreach (Part p in Parts)
            {
                w.Write(p.Id);
                w.Write(p.Terminal);
                w.Write((byte)p.Kind);
                w.Write(p.CentreX);
                w.Write(p.CentreZ);
                w.Write(p.Yaw);
                w.Write(p.Lanes);
                w.Write(p.ValueCents);
                w.Write(p.PaidCents);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote at a version; throws <see cref="InvalidDataException"/> for a newer one and for damaged bytes.</summary>
        public static FreightTerminalState Read(BinaryReader r, int version)
        {
            if (version < 1 || version > Version) throw new InvalidDataException($"The freight terminals were saved by a newer version of the game (layout {version}).");
            var s = new FreightTerminalState { NextNumber = r.ReadInt32() };
            if (s.NextNumber < 1 || s.NextNumber > MaxNumber + 1) throw Damaged("the next terminal's number");
            s.OldYards = version < 2 || r.ReadBoolean();
            for (int i = BoundedRead.Count(r, 9, what: "the track roles"); i > 0; i--)
            {
                var role = new Role { Segment = r.ReadUInt64(), Use = (FreightTrackRole)r.ReadByte() };
                if (!FreightTrackRoles.IsValid(role.Use)) throw Damaged("a track's role");
                s.Roles.Add(role);
            }

            for (int i = BoundedRead.Count(r, version < 2 ? 47 : 65, MaxNumber, "the freight terminals"); i > 0; i--)
            {
                var t = new Terminal
                {
                    Id = r.ReadUInt64(), Number = r.ReadInt32(), Name = BoundedRead.String(r, NameBytes), Facility = r.ReadUInt64(), GateX = r.ReadInt32(), GateZ = r.ReadInt32(),
                    Connection = (YardConnection)r.ReadByte(), LegacyAccess = r.ReadBoolean(), OpenMinute = r.ReadUInt16(), CloseMinute = r.ReadUInt16(), Days = r.ReadByte(),
                    FirmBuilding = r.ReadUInt64(), Train = BoundedRead.String(r, TrainBytes), Automatic = r.ReadBoolean(),
                    Operator = BoundedRead.String(r, OperatorBytes),
                };
                if (version >= 2)
                {
                    t.Sorts = r.ReadBoolean();
                    t.Yard = r.ReadBoolean();
                    t.YardTrack = r.ReadUInt64();
                    t.YardX = Finite(r);
                    t.YardZ = Finite(r);
                }

                if (t.Number < 1 || t.Number >= s.NextNumber) throw Damaged("a terminal's number");
                if (t.Connection > YardConnection.Signalled) throw Damaged("a terminal's connection");
                s.Terminals.Add(t);
            }

            for (int i = BoundedRead.Count(r, 103, what: "the loading places"); i > 0; i--)
            {
                var p = new Place
                {
                    Id = r.ReadUInt64(), Terminal = r.ReadUInt64(), Segment = r.ReadUInt64(), Kind = (LoadingPlaceKind)r.ReadByte(), Flags = (PlaceFlags)r.ReadByte(),
                    Product = (TankProduct)r.ReadByte(), Host = (LoadingHost)r.ReadByte(), From = Finite(r), To = Finite(r), Side = r.ReadSByte(), Width = Finite(r),
                    CentreX = Finite(r), CentreZ = Finite(r), SizeX = Finite(r), SizeZ = Finite(r), Yaw = Finite(r),
                    Platform = r.ReadUInt64(), EndAX = Finite(r), EndAZ = Finite(r), EndBX = Finite(r), EndBZ = Finite(r), Positions = r.ReadUInt16(),
                    ValueCents = r.ReadInt64(), PaidCents = r.ReadInt64(),
                };
                if (p.Kind == LoadingPlaceKind.None || !LoadingPlaceKinds.IsValid(p.Kind) || p.Host > LoadingHost.Platform || p.Product > TankProduct.Gas || p.Side < -1 || p.Side > 1)
                    throw Damaged("a loading place");
                s.Places.Add(p);
            }

            for (int i = BoundedRead.Count(r, 63, what: "the freight stores"); i > 0; i--)
            {
                var p = new Store
                {
                    Id = r.ReadUInt64(), Terminal = r.ReadUInt64(), Kind = (FreightStorageKind)r.ReadByte(), Flags = (PlaceFlags)r.ReadByte(), Product = (TankProduct)r.ReadByte(),
                    CentreX = Finite(r), CentreZ = Finite(r), SizeX = Finite(r), SizeZ = Finite(r), Yaw = Finite(r), Step = r.ReadInt32(), CapTonnes = r.ReadInt32(),
                    ValueCents = r.ReadInt64(), PaidCents = r.ReadInt64(),
                };
                if (p.Kind == FreightStorageKind.None || !FreightStorageKinds.IsValid(p.Kind) || p.Product > TankProduct.Gas || p.Step < 0 || p.CapTonnes < 0)
                    throw Damaged("a freight store");
                s.Stores.Add(p);
            }

            for (int i = BoundedRead.Count(r, 46, what: "the terminal parts"); i > 0; i--)
            {
                var p = new Part
                {
                    Id = r.ReadUInt64(), Terminal = r.ReadUInt64(), Kind = (TerminalPartKind)r.ReadByte(), CentreX = Finite(r), CentreZ = Finite(r), Yaw = Finite(r), Lanes = r.ReadByte(),
                    ValueCents = r.ReadInt64(), PaidCents = r.ReadInt64(),
                };
                if (p.Kind < TerminalPartKind.Gate || p.Kind > TerminalPartKind.Office) throw Damaged("a terminal part");
                s.Parts.Add(p);
            }

            return s;
        }

        static float Finite(BinaryReader r)
        {
            float f = r.ReadSingle();
            return float.IsNaN(f) || float.IsInfinity(f) ? throw Damaged("a length") : f;
        }

        static InvalidDataException Damaged(string what) => new InvalidDataException($"The save is damaged ({what}).");
    }
}
