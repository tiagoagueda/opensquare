using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>The records the station sections write, one per platform, station and part; and one per drawn street stop (#1401, transport.street-stops).</summary>
    public enum StationRecord : byte
    {
        Platform,
        Station,
        Part,
        StreetStop,
    }

    /// <summary>
    /// More saved state on a platform, station or part (#1388), for the lanes after the base: a block of bytes after the
    /// record's own fields, under a key of its own, with its own version. Subclass it, mark it with
    /// <see cref="StationSaveBlockAttribute"/>, give it a parameterless constructor: it is found in every loaded assembly,
    /// as save sections are. The record's section keeps its version 1; a save written without the block reads with
    /// none (<see cref="Read"/> is not called; set the state of an old save in your own code), and a block this game does
    /// not know, or of a newer version than it reads, is skipped with a warning. Blocks are written in key order, so a
    /// city always saves the same bytes.
    /// </summary>
    public abstract class StationSaveBlock
    {
        public abstract StationRecord Record { get; }

        /// <summary>Unique and stable, lower case with a dot: <c>lines.calls</c>, <c>staff.budget</c>.</summary>
        public abstract string Key { get; }

        /// <summary>The layout this build writes; <see cref="Read"/> gets the one it was written with.</summary>
        public virtual int Version => 1;

        /// <summary>Whether the entity has anything to write (no block is written when not).</summary>
        public abstract bool Has(EntityManager em, Entity entity);

        public abstract void Write(SaveWriter w, Entity entity);

        /// <summary>Reads what <see cref="Write"/> wrote, of <paramref name="version"/>, onto the entity (it has its record's components already).</summary>
        public abstract void Read(SaveReader r, Entity entity, int version);
    }

    /// <summary>Marks a <see cref="StationSaveBlock"/> to be found and used by every save and load.</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class StationSaveBlockAttribute : Attribute
    {
    }

    /// <summary>The blocks of each record, found and written, read or skipped (#1388).</summary>
    public static class StationSaveBlocks
    {
        static List<StationSaveBlock> s_Discovered;
        static readonly List<StationSaveBlock> s_Registered = new List<StationSaveBlock>();

        /// <summary>The blocks of a record, in key order.</summary>
        public static List<StationSaveBlock> For(StationRecord record)
        {
            s_Discovered ??= Discover();
            var byKey = new Dictionary<string, StationSaveBlock>(StringComparer.Ordinal);
            foreach (StationSaveBlock b in s_Discovered.Concat(s_Registered))
            {
                if (b.Record == record) byKey[b.Key] = b;
            }

            return byKey.Values.OrderBy(b => b.Key, StringComparer.Ordinal).ToList();
        }

        /// <summary>Adds a block (or replaces the one of its record and key) until the handle is disposed: for tests and mods.</summary>
        public static IDisposable Register(StationSaveBlock block)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));
            s_Registered.Add(block);
            return new Handle(() => s_Registered.Remove(block));
        }

        static List<StationSaveBlock> Discover()
        {
            var found = new List<StationSaveBlock>();
            string mine = typeof(StationSaveBlock).Assembly.GetName().Name;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != mine && assembly.GetReferencedAssemblies().All(a => a.Name != mine)) continue;
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types.Where(t => t != null).ToArray();
                }

                foreach (Type type in types)
                {
                    if (type.IsAbstract || !typeof(StationSaveBlock).IsAssignableFrom(type) ||
                        type.GetCustomAttribute<StationSaveBlockAttribute>() == null || type.GetConstructor(Type.EmptyTypes) == null)
                    {
                        continue;
                    }

                    found.Add((StationSaveBlock)Activator.CreateInstance(type));
                }
            }

            return found;
        }

        /// <summary>Writes the record's blocks for an entity: their count, then each key, version, length in bytes and bytes.</summary>
        public static void Write(SaveWriter w, StationRecord record, Entity entity)
        {
            EntityManager em = w.EntityManager;
            List<StationSaveBlock> blocks = For(record).Where(b => b.Has(em, entity)).ToList();
            w.Out.Write(blocks.Count);
            foreach (StationSaveBlock b in blocks)
            {
                w.Out.Write(b.Key);
                w.Out.Write(b.Version);
                w.Out.Flush();
                Stream s = w.Out.BaseStream;
                long lengthAt = s.Position;
                w.Out.Write(0);
                b.Write(w, entity);
                w.Out.Flush();
                long end = s.Position;
                s.Position = lengthAt;
                w.Out.Write(checked((int)(end - lengthAt - sizeof(int))));
                w.Out.Flush();
                s.Position = end;
            }
        }

        /// <summary>Reads the record's blocks onto an entity (null: read past them), skipping unknown and newer ones with a warning.</summary>
        public static void Read(SaveReader r, StationRecord record, Entity entity)
        {
            int count = r.ReadCount(9, 256, "a station record's blocks");
            if (count == 0) return;
            List<StationSaveBlock> known = For(record);
            for (int i = 0; i < count; i++)
            {
                string key = r.In.ReadString();
                int version = r.In.ReadInt32();
                int length = r.In.ReadInt32();
                if (length < 0 || length > r.Remaining) throw new InvalidDataException($"A station block '{key}' is longer than the save.");
                Stream s = r.In.BaseStream;
                long start = s.Position;
                StationSaveBlock block = known.FirstOrDefault(b => b.Key == key);
                if (block == null)
                {
                    r.Warnings.Add($"The save has station data '{key}', which this game does not know; it was left out.");
                }
                else if (version > block.Version)
                {
                    r.Warnings.Add($"The save's station data '{key}' is newer (version {version}) than this game reads ({block.Version}); it was left out.");
                }
                else if (entity != Entity.Null)
                {
                    block.Read(r, entity, version);
                    if (s.Position > start + length) throw new InvalidDataException($"The station block '{key}' read past its end.");
                }

                s.Position = start + length;
            }
        }

        sealed class Handle : IDisposable
        {
            Action m_Dispose;
            public Handle(Action dispose) => m_Dispose = dispose;

            public void Dispose()
            {
                m_Dispose?.Invoke();
                m_Dispose = null;
            }
        }
    }

    /// <summary>
    /// Stations (#1388): by persistent id, each one's number, name, kinds, accessibility mark, staffing state, the old
    /// transport facility it stands for (legacy, A4), the fare mode of each line calling (B4), then its blocks
    /// (<see cref="StationSaveBlock"/>). Version 1. A save without it has no drawn stations.
    /// </summary>
    [SaveSection]
    public sealed class StationSaveSection : SaveSection
    {
        public override string Id => "transport.stations";
        public override int Version => 1;

        /// <summary>After the transport facilities and lines it refers to.</summary>
        public override int Order => 165;

        public override ComponentType[] OwnedComponents => new[] { ComponentType.ReadOnly<Station>() };

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            List<Entity> stations = w.Owned(ComponentType.ReadOnly<Station>());
            w.Out.Write(stations.Count);
            foreach (Entity e in stations)
            {
                Station s = em.GetComponentData<Station>(e);
                w.WriteOwned(e);
                w.Out.Write(s.Number);
                w.Out.Write(s.Name.ToString());
                w.Out.Write(s.KindMask);
                w.Out.Write((byte)s.Access);
                w.Out.Write(s.Staffing);
                w.WriteEntityOrGone(s.Facility);
                var fares = new List<StationLineFare>();
                if (em.HasBuffer<StationLineFare>(e))
                {
                    foreach (StationLineFare f in em.GetBuffer<StationLineFare>(e, true))
                    {
                        if (f.Line != Entity.Null && em.Exists(f.Line)) fares.Add(f);
                    }
                }

                w.Out.Write(fares.Count);
                foreach (StationLineFare f in fares)
                {
                    w.WriteEntity(f.Line);
                    w.Out.Write((byte)f.Mode);
                }

                StationSaveBlocks.Write(w, StationRecord.Station, e);
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(8 + 4 + 1 + 4 + 2 + 8 + 4 + 4, 1 << 20, "stations");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                var s = new Station { Number = r.In.ReadInt32() };
                string name = r.In.ReadString();
                s.KindMask = r.In.ReadUInt32();
                byte access = r.In.ReadByte();
                s.Access = access <= (byte)StationAccess.Assisted ? (StationAccess)access : StationAccess.Unknown;
                s.Staffing = r.In.ReadByte();
                s.Facility = r.ReadEntity();
                int fares = r.ReadCount(9, 4096, "a station's fares");
                var list = new List<StationLineFare>(fares);
                for (int k = 0; k < fares; k++)
                {
                    Entity line = r.ReadEntity();
                    byte mode = r.In.ReadByte();
                    if (line != Entity.Null && mode <= (byte)StationFare.Validators) list.Add(new StationLineFare { Line = line, Mode = (StationFare)mode });
                }

                bool keep = e != Entity.Null && em.Exists(e);
                if (keep)
                {
                    s.Name = new FixedString128Bytes(Fit(name));
                    em.AddComponentData(e, s);
                    DynamicBuffer<StationLineFare> buffer = em.AddBuffer<StationLineFare>(e);
                    foreach (StationLineFare f in list) buffer.Add(f);
                }

                StationSaveBlocks.Read(r, StationRecord.Station, keep ? e : Entity.Null);
            }
        }

        /// <summary>A saved name cut to what a station keeps (a hostile save may carry a long one).</summary>
        internal static string Fit(string name)
        {
            name ??= string.Empty;
            while (System.Text.Encoding.UTF8.GetByteCount(name) > 120) name = name.Substring(0, name.Length - 1);
            if (name.Length > 0 && char.IsHighSurrogate(name[name.Length - 1])) name = name.Substring(0, name.Length - 1);
            return name;
        }
    }

    /// <summary>
    /// Drawn platforms (#1388): by persistent id, each one's segment, station, ends (metres along the segment), side,
    /// kind, width and end width, height (mm), flags (exempt, legacy), cost, then its blocks. Version 1. A platform whose
    /// segment is not in the save is dropped with a warning; one whose station is not gets a station of its own.
    /// </summary>
    [SaveSection]
    public sealed class PlatformSaveSection : SaveSection
    {
        public override string Id => "transport.platforms";
        public override int Version => 1;

        /// <summary>After the roads (their segments) and the stations.</summary>
        public override int Order => 166;

        public override ComponentType[] OwnedComponents => new[] { ComponentType.ReadOnly<Platform>() };

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            List<Entity> platforms = w.Owned(ComponentType.ReadOnly<Platform>());
            w.Out.Write(platforms.Count);
            foreach (Entity e in platforms)
            {
                Platform p = em.GetComponentData<Platform>(e);
                w.WriteOwned(e);
                w.WriteEntityOrGone(p.Segment);
                w.WriteEntityOrGone(p.Station);
                w.Out.Write(p.From);
                w.Out.Write(p.To);
                w.Out.Write(p.Side);
                w.Out.Write((byte)p.Kind);
                w.Out.Write(p.Width);
                w.Out.Write(p.EndWidth);
                w.Out.Write(p.HeightMm);
                w.Out.Write((byte)p.Flags);
                w.Out.Write(p.CostCents);
                StationSaveBlocks.Write(w, StationRecord.Platform, e);
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(8 * 3 + 4 * 2 + 1 + 1 + 4 * 2 + 2 + 1 + 8 + 4, 1 << 20, "platforms");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                var p = new Platform
                {
                    Segment = r.ReadEntity(),
                    Station = r.ReadEntity(),
                    From = r.In.ReadSingle(),
                    To = r.In.ReadSingle(),
                    Side = r.In.ReadSByte(),
                };
                byte kind = r.In.ReadByte();
                p.Kind = kind < PlatformKinds.All.Length ? (PlatformKind)kind : PlatformKind.Heavy;
                p.Width = r.In.ReadSingle();
                p.EndWidth = r.In.ReadSingle();
                p.HeightMm = r.In.ReadUInt16();
                p.Flags = (PlatformFlags)(r.In.ReadByte() & (byte)(PlatformFlags.Exempt | PlatformFlags.Legacy));
                p.CostCents = r.In.ReadInt64();

                bool keep = e != Entity.Null && em.Exists(e);
                if (keep && (p.Segment == Entity.Null || !em.Exists(p.Segment)))
                {
                    r.Warnings.Add("A platform beside track the save does not have was left out.");
                    keep = false;
                }

                if (keep && !(math.isfinite(p.From) && math.isfinite(p.To) && math.isfinite(p.Width) && math.isfinite(p.EndWidth) && p.Width > 0f && p.Width < 200f))
                {
                    r.Warnings.Add("A platform with a broken shape was left out.");
                    keep = false;
                }

                if (keep)
                {
                    p.Side = (sbyte)(p.Side < 0 ? -1 : 1);
                    float lo = math.max(0f, math.min(p.From, p.To)), hi = math.max(p.From, p.To);
                    p.From = lo;
                    p.To = hi;
                    p.EndWidth = math.clamp(p.EndWidth, 0f, p.Width);
                    if (p.Station == Entity.Null || !em.Exists(p.Station) || !em.HasComponent<Station>(p.Station)) p.Station = StationEditor.CreateStation(em, assignId: false);
                    em.AddComponentData(e, p);
                }

                StationSaveBlocks.Read(r, StationRecord.Platform, keep ? e : Entity.Null);
            }

            IslandFaces.Settle(em);   // #1397: a face whose other face did not load is a side platform
        }
    }

    /// <summary>
    /// Station parts (#1388): by persistent id, each one's kind, station, place (position, yaw, level), size (length,
    /// width, rise), the platform it stands on or along and its stretch, its unit's asset (pre-modelled units), cost, what it
    /// links, then its blocks. Version 1. A part of a kind this game does not know, or whose station is gone, is left out.
    /// </summary>
    [SaveSection]
    public sealed class StationPartSaveSection : SaveSection
    {
        public override string Id => "transport.parts";
        public override int Version => 1;

        /// <summary>After the platforms and stations it stands on and in.</summary>
        public override int Order => 167;

        public override ComponentType[] OwnedComponents => new[] { ComponentType.ReadOnly<StationPart>() };

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            List<Entity> parts = w.Owned(ComponentType.ReadOnly<StationPart>());
            w.Out.Write(parts.Count);
            foreach (Entity e in parts)
            {
                StationPart p = em.GetComponentData<StationPart>(e);
                w.WriteOwned(e);
                w.Out.Write((byte)p.Kind);
                w.WriteEntityOrGone(p.Station);
                w.Write(p.Position);
                w.Out.Write(p.Yaw);
                w.Out.Write(p.Level);
                w.Out.Write(p.Length);
                w.Out.Write(p.Width);
                w.Out.Write(p.Rise);
                w.WriteEntityOrGone(p.Platform);
                w.Out.Write(p.From);
                w.Out.Write(p.To);
                w.Out.Write(p.Unit.ToString());
                w.Out.Write(p.CostCents);
                var links = new List<Entity>();
                if (em.HasBuffer<StationPartLink>(e))
                {
                    foreach (StationPartLink l in em.GetBuffer<StationPartLink>(e, true))
                    {
                        if (l.Target != Entity.Null && em.Exists(l.Target)) links.Add(l.Target);
                    }
                }

                w.Out.Write(links.Count);
                foreach (Entity l in links) w.WriteEntity(l);
                StationSaveBlocks.Write(w, StationRecord.Part, e);
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(8 + 1 + 8 + 12 + 4 + 1 + 12 + 8 + 8 + 1 + 8 + 4 + 4, 1 << 20, "station parts");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                var kind = (StationPartKind)r.In.ReadByte();
                var p = new StationPart
                {
                    Kind = kind,
                    Station = r.ReadEntity(),
                    Position = r.ReadFloat3(),
                    Yaw = r.In.ReadSingle(),
                    Level = r.In.ReadSByte(),
                    Length = r.In.ReadSingle(),
                    Width = r.In.ReadSingle(),
                    Rise = r.In.ReadSingle(),
                    Platform = r.ReadEntity(),
                    From = r.In.ReadSingle(),
                    To = r.In.ReadSingle(),
                };
                string unit = r.In.ReadString();
                p.CostCents = r.In.ReadInt64();
                int links = r.ReadCount(8, 4096, "a part's links");
                var targets = new List<Entity>(links);
                for (int k = 0; k < links; k++)
                {
                    Entity t = r.ReadEntity();
                    if (t != Entity.Null) targets.Add(t);
                }

                bool keep = e != Entity.Null && em.Exists(e);
                if (keep && !StationPartKinds.IsKnown(kind))
                {
                    r.Warnings.Add($"A station part of a kind this game does not know ({(byte)kind}) was left out.");
                    keep = false;
                }

                if (keep && (p.Station == Entity.Null || !em.Exists(p.Station) || !em.HasComponent<Station>(p.Station)))
                {
                    r.Warnings.Add("A station part whose station the save does not have was left out.");
                    keep = false;
                }

                if (keep && !(math.all(math.isfinite(p.Position)) && math.isfinite(p.Yaw) && math.isfinite(p.From) && math.isfinite(p.To)))
                {
                    r.Warnings.Add("A station part with a broken place was left out.");
                    keep = false;
                }

                if (keep)
                {
                    if (p.Platform != Entity.Null && (!em.Exists(p.Platform) || !em.HasComponent<Platform>(p.Platform))) p.Platform = Entity.Null;
                    p.Unit = new FixedString64Bytes(FitUnit(unit));
                    em.AddComponentData(e, p);
                    DynamicBuffer<StationPartLink> buffer = em.AddBuffer<StationPartLink>(e);
                    foreach (Entity t in targets) buffer.Add(new StationPartLink { Target = t });
                }

                StationSaveBlocks.Read(r, StationRecord.Part, keep ? e : Entity.Null);
            }
        }

        static string FitUnit(string unit)
        {
            unit ??= string.Empty;
            while (System.Text.Encoding.UTF8.GetByteCount(unit) > 61) unit = unit.Substring(0, unit.Length - 1);
            return unit;
        }
    }
}
