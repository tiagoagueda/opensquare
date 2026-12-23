using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Roads;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// Freight terminals (#1363): the freight role of each track that has one, the terminals with their numbers, then
    /// their loading places, stores and parts, each by persistent id (<see cref="FreightTerminalState"/> is the layout,
    /// tested without the engine). What is in the stores is not here: it follows from the freight trains' goods
    /// (transport.runs). Version 1. A place, store or part whose terminal is gone, or a place whose track is, is left out
    /// with a warning. A save without the section has no roles and no terminals.
    /// </summary>
    [SaveSection]
    public sealed class FreightTerminalSaveSection : SaveSection
    {
        public override string Id => "transport.freight-terminals";
        public override int Version => FreightTerminalState.Version;

        /// <summary>After the roads, the facilities and the drawn platforms it names; before the traffic (520) and the lines in motion (530), whose goods go by its services.</summary>
        public override int Order => 177;

        public override ComponentType[] OwnedComponents => new[]
        {
            ComponentType.ReadOnly<FreightTerminal>(), ComponentType.ReadOnly<LoadingPlace>(), ComponentType.ReadOnly<FreightStorage>(), ComponentType.ReadOnly<TerminalPart>(),
        };

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            ulong Id(Entity e) => PersistentIds.Of(em, e);
            var s = new FreightTerminalState { NextNumber = FreightNumbers.PeekNext(em) };
            foreach (Entity e in w.Owned(ComponentType.ReadOnly<FreightTrack>()))
            {
                FreightTrackRole role = em.GetComponentData<FreightTrack>(e).Role;
                if (role != FreightTrackRole.None) s.Roles.Add(new FreightTerminalState.Role { Segment = Id(e), Use = role });
            }

            foreach (Entity e in w.Owned(ComponentType.ReadOnly<FreightTerminal>()))
            {
                FreightTerminal t = em.GetComponentData<FreightTerminal>(e);
                FreightTerminalTrain train = em.HasComponent<FreightTerminalTrain>(e) ? em.GetComponentData<FreightTerminalTrain>(e) : new FreightTerminalTrain { Automatic = 1 };
                s.Terminals.Add(new FreightTerminalState.Terminal
                {
                    Id = Id(e), Number = t.Number, Name = t.Name.ToString(), Facility = Id(t.Facility), GateX = t.GateX, GateZ = t.GateZ,
                    Connection = t.Connection, LegacyAccess = t.LegacyAccess != 0, OpenMinute = t.OpenMinute, CloseMinute = t.CloseMinute, Days = t.Days,
                    FirmBuilding = (ulong)t.FirmBuilding, Train = train.Train.ToString(), Automatic = train.Automatic != 0, Operator = t.Operator.ToString(),
                });
            }

            foreach (Entity e in w.Owned(ComponentType.ReadOnly<LoadingPlace>()))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                s.Places.Add(new FreightTerminalState.Place
                {
                    Id = Id(e), Terminal = Id(p.Terminal), Segment = Id(p.Segment), Kind = p.Kind, Flags = p.Flags, Product = p.Product, Host = p.Host,
                    From = p.From, To = p.To, Side = p.Side, Width = p.Width, CentreX = p.Centre.x, CentreZ = p.Centre.y, SizeX = p.Size.x, SizeZ = p.Size.y, Yaw = p.Yaw,
                    Platform = Id(p.Platform), EndAX = p.EndA.x, EndAZ = p.EndA.y, EndBX = p.EndB.x, EndBZ = p.EndB.y,
                    Positions = p.Positions, ValueCents = p.ValueCents, PaidCents = p.PaidCents,
                });
            }

            foreach (Entity e in w.Owned(ComponentType.ReadOnly<FreightStorage>()))
            {
                FreightStorage p = em.GetComponentData<FreightStorage>(e);
                s.Stores.Add(new FreightTerminalState.Store
                {
                    Id = Id(e), Terminal = Id(p.Terminal), Kind = p.Kind, Flags = p.Flags, Product = p.Product, CentreX = p.Centre.x, CentreZ = p.Centre.y,
                    SizeX = p.Size.x, SizeZ = p.Size.y, Yaw = p.Yaw, Step = p.Step, CapTonnes = p.CapTonnes, ValueCents = p.ValueCents, PaidCents = p.PaidCents,
                });
            }

            foreach (Entity e in w.Owned(ComponentType.ReadOnly<TerminalPart>()))
            {
                TerminalPart p = em.GetComponentData<TerminalPart>(e);
                s.Parts.Add(new FreightTerminalState.Part
                {
                    Id = Id(e), Terminal = Id(p.Terminal), Kind = p.Kind, CentreX = p.Centre.x, CentreZ = p.Centre.y, Yaw = p.Yaw, Lanes = p.Lanes, ValueCents = p.ValueCents, PaidCents = p.PaidCents,
                });
            }

            s.Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            FreightTerminalState s = FreightTerminalState.Read(r.In, r.Version);
            FreightNumbers.SetNext(em, s.NextNumber);
            foreach (FreightTerminalState.Role role in s.Roles)
            {
                Entity e = r.Find(role.Segment);
                if (role.Use != FreightTrackRole.None && Is<RoadSegment>(em, e)) em.AddComponentData(e, new FreightTrack { Role = role.Use });
                else r.Warnings.Add("The freight role of a track the save does not have was left out.");
            }

            var numbers = new HashSet<int>();
            foreach (FreightTerminalState.Terminal t in s.Terminals)
            {
                Entity e = r.Find(t.Id);
                if (e == Entity.Null || !numbers.Add(t.Number))
                {
                    r.Warnings.Add($"Freight terminal {t.Number} is in the save twice or has no record of its own; it was left out.");
                    continue;
                }

                var name = default(FixedString64Bytes);
                name.CopyFromTruncated(t.Name);
                var train = default(FixedString512Bytes);
                train.CopyFromTruncated(t.Train);
                var by = default(FixedString32Bytes);
                by.CopyFromTruncated(t.Operator);
                em.AddComponentData(e, new FreightTerminal
                {
                    Number = t.Number, Name = name, Facility = r.Find(t.Facility), GateX = t.GateX, GateZ = t.GateZ, Connection = t.Connection,
                    LegacyAccess = (byte)(t.LegacyAccess ? 1 : 0), OpenMinute = t.OpenMinute, CloseMinute = t.CloseMinute, Days = t.Days, FirmBuilding = (long)t.FirmBuilding, Operator = by,
                });
                em.AddComponentData(e, new FreightTerminalTrain { Train = train, Automatic = (byte)(t.Automatic ? 1 : 0) });
            }

            foreach (FreightTerminalState.Place p in s.Places)
            {
                if (!Belongs(r, p.Id, p.Terminal, "A loading place", out Entity e, out Entity terminal)) continue;
                Entity segment = r.Find(p.Segment);
                if (p.Host == LoadingHost.Track && !Is<RoadSegment>(em, segment))
                {
                    r.Warnings.Add("A loading place beside track the save does not have was left out.");
                    continue;
                }

                em.AddComponentData(e, new LoadingPlace
                {
                    Kind = p.Kind, Flags = p.Flags, Product = p.Product, Host = p.Host, Terminal = terminal, Segment = segment, From = p.From, To = p.To, Side = p.Side, Width = p.Width,
                    Centre = new float2(p.CentreX, p.CentreZ), Size = new float2(p.SizeX, p.SizeZ), Yaw = p.Yaw,
                    Platform = r.Find(p.Platform), EndA = new float2(p.EndAX, p.EndAZ), EndB = new float2(p.EndBX, p.EndBZ),
                    Positions = p.Positions, ValueCents = p.ValueCents, PaidCents = p.PaidCents,
                });
            }

            foreach (FreightTerminalState.Store p in s.Stores)
            {
                if (!Belongs(r, p.Id, p.Terminal, "A freight store", out Entity e, out Entity terminal)) continue;
                em.AddComponentData(e, new FreightStorage
                {
                    Kind = p.Kind, Flags = p.Flags, Product = p.Product, Terminal = terminal, Centre = new float2(p.CentreX, p.CentreZ), Size = new float2(p.SizeX, p.SizeZ), Yaw = p.Yaw,
                    Step = p.Step, CapTonnes = p.CapTonnes, ValueCents = p.ValueCents, PaidCents = p.PaidCents,
                });
            }

            foreach (FreightTerminalState.Part p in s.Parts)
            {
                if (!Belongs(r, p.Id, p.Terminal, "A freight terminal's part", out Entity e, out Entity terminal)) continue;
                em.AddComponentData(e, new TerminalPart
                {
                    Kind = p.Kind, Terminal = terminal, Centre = new float2(p.CentreX, p.CentreZ), Yaw = p.Yaw, Lanes = p.Lanes, ValueCents = p.ValueCents, PaidCents = p.PaidCents,
                });
            }

            FreightQueries.Changed();
        }

        /// <summary>A save without the section has no terminals: their numbers start again.</summary>
        public override void ReadMissing(SaveReader r)
        {
            FreightNumbers.SetNext(r.EntityManager, 1);
            FreightQueries.Changed();
        }

        static bool Is<T>(EntityManager em, Entity e) where T : unmanaged, IComponentData => e != Entity.Null && em.Exists(e) && em.HasComponent<T>(e);

        /// <summary>The record's own entity and its terminal; false, with a warning, when either is missing.</summary>
        static bool Belongs(SaveReader r, ulong id, ulong terminalId, string what, out Entity e, out Entity terminal)
        {
            e = r.Find(id);
            terminal = r.Find(terminalId);
            if (e != Entity.Null && Is<FreightTerminal>(r.EntityManager, terminal)) return true;
            r.Warnings.Add($"{what} whose terminal the save does not have was left out.");
            return false;
        }
    }
}
