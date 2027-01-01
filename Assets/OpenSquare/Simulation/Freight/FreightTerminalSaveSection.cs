using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Roads;
using OpenSquare.Simulation.Roads;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// Freight terminals (#1363): the freight role of each track that has one, the terminals with their numbers, then
    /// their loading places, stores and parts, each by persistent id (<see cref="FreightTerminalState"/> is the layout,
    /// tested without the engine). What is in the stores is not here: it follows from the freight trains' goods
    /// (transport.runs). Version 2: the sorting switch and the track of a sorting yard (#1364); in a save of version 1 no terminal sorts, and its yards get
    /// terminals of their own, switched off. A place, store or part whose terminal is gone, or a place whose track is, is left out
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
            var s = new FreightTerminalState { NextNumber = FreightNumbers.PeekNext(em), OldYards = FreightNumbers.OldYards(em) };
            foreach (Entity e in w.Owned(ComponentType.ReadOnly<FreightTrack>()))
            {
                FreightTrackRole role = em.GetComponentData<FreightTrack>(e).Role;
                if (role != FreightTrackRole.None) s.Roles.Add(new FreightTerminalState.Role { Segment = PersistentIds.Of(em, e), Use = role });
            }

            foreach (Entity e in w.Owned(ComponentType.ReadOnly<FreightTerminal>())) s.Terminals.Add(FreightRecords.OfTerminal(em, e));
            foreach (Entity e in w.Owned(ComponentType.ReadOnly<LoadingPlace>())) s.Places.Add(FreightRecords.OfPlace(em, e));
            foreach (Entity e in w.Owned(ComponentType.ReadOnly<FreightStorage>())) s.Stores.Add(FreightRecords.OfStore(em, e));
            foreach (Entity e in w.Owned(ComponentType.ReadOnly<TerminalPart>())) s.Parts.Add(FreightRecords.OfPart(em, e));
            s.Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            FreightTerminalState s = FreightTerminalState.Read(r.In, r.Version);
            FreightNumbers.Set(em, s.NextNumber, s.OldYards);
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

                (FreightTerminal terminal, FreightTerminalTrain train) = FreightRecords.ToTerminal(t, r.Find(t.Facility), r.Find(t.YardTrack));
                em.AddComponentData(e, terminal);
                em.AddComponentData(e, train);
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

                em.AddComponentData(e, FreightRecords.ToPlace(p, terminal, segment, r.Find(p.Platform)));
            }

            foreach (FreightTerminalState.Store p in s.Stores)
            {
                if (!Belongs(r, p.Id, p.Terminal, "A freight store", out Entity e, out Entity terminal)) continue;
                em.AddComponentData(e, FreightRecords.ToStore(p, terminal));
            }

            foreach (FreightTerminalState.Part p in s.Parts)
            {
                if (!Belongs(r, p.Id, p.Terminal, "A freight terminal's part", out Entity e, out Entity terminal)) continue;
                em.AddComponentData(e, FreightRecords.ToPart(p, terminal));
            }

            FreightQueries.Changed();
        }

        /// <summary>A save without the section has no terminals: their numbers start again.</summary>
        public override void ReadMissing(SaveReader r)
        {
            FreightNumbers.Set(r.EntityManager, 1, false);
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
