using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Puts back the loading places, stores and gates of freight terminals an area bulldoze took (undo kind 36, #1363), as
    /// they stood, in their old terminal or that terminal again: free, for the bulldoze gave nothing back. What stood beside
    /// track that went too stays gone, as the track does. Each comes back only when its sender removed it within the window
    /// (<see cref="UndoLedger"/>), and once: the proof is this command with that one part and no tick (<see cref="Of"/>).
    /// </summary>
    public sealed class RestoreAreaFreightCommand : IUndoCommand, IValidatedCommand, IMultiGovernedCommand, IPlacedCommand, IIssuedCommand
    {
        /// <summary>The most bytes the parts of one bulldoze take: under what the network carries in one command.</summary>
        const int MaxBytes = 400 * 1024;

        /// <summary>Who sent it: only what they removed comes back (issue #1070).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly ulong BuiltTick;

        /// <summary>The parts and their terminals, as the save writes them (<see cref="FreightTerminalState"/>).</summary>
        public readonly byte[] Record;

        /// <summary>The old yards those terminals were made from: persistent id, type, place, heading and levels.</summary>
        public readonly ulong[] YardIds;
        public readonly string[] YardTypes;
        public readonly float3[] YardPositions;
        public readonly float[] YardYaws;
        public readonly int[] YardLevels;

        public int Undone { get; private set; }

        /// <summary>Why nothing (or not all) was put back, marked for translation; null otherwise.</summary>
        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006).</summary>
        public UndoAnswer Answer { get; private set; }

        [Net.NotSent] bool m_Refused;

        public RestoreAreaFreightCommand(ulong builtTick, byte[] record, ulong[] yardIds, string[] yardTypes, float3[] yardPositions, float[] yardYaws, int[] yardLevels)
        {
            BuiltTick = builtTick;
            Record = record ?? Array.Empty<byte>();
            YardIds = yardIds ?? Array.Empty<ulong>();
            YardTypes = yardTypes ?? Array.Empty<string>();
            YardPositions = yardPositions ?? Array.Empty<float3>();
            YardYaws = yardYaws ?? Array.Empty<float>();
            YardLevels = yardLevels ?? Array.Empty<int>();
        }

        /// <summary>What puts one place, store or gate back as it stands now; null for anything else. Asked before it is removed.</summary>
        public static RestoreAreaFreightCommand Of(EntityManager em, Entity part)
        {
            Entity terminal = FreightQueries.TerminalOf(em, part);
            if (terminal == Entity.Null || terminal == part || !em.Exists(terminal)) return null;
            FreightTerminalState one = FreightRecords.Taken(em, part, out TransportFacility yard);
            var yards = new Dictionary<ulong, TransportFacility>();
            if (one.Terminals[0].Facility != 0) yards[one.Terminals[0].Facility] = yard;
            return Of(0, one, yards);
        }

        /// <summary>Several of <see cref="Of(EntityManager, Entity)"/> as one, from the tick they were removed at.</summary>
        internal static RestoreAreaFreightCommand Join(ulong builtTick, IReadOnlyList<RestoreAreaFreightCommand> ones)
        {
            FreightTerminalState all = Empty();
            var yards = new Dictionary<ulong, TransportFacility>();
            var seen = new HashSet<ulong>();
            foreach (RestoreAreaFreightCommand one in ones)
            {
                FreightTerminalState s = one.Read();
                if (s == null) continue;
                foreach (FreightTerminalState.Terminal t in s.Terminals)
                {
                    if (seen.Add(t.Id)) all.Terminals.Add(t);
                }

                all.Places.AddRange(s.Places);
                all.Stores.AddRange(s.Stores);
                all.Parts.AddRange(s.Parts);
                foreach (KeyValuePair<ulong, TransportFacility> yard in one.Yards()) yards[yard.Key] = yard.Value;
            }

            return Of(builtTick, all, yards);
        }

        static FreightTerminalState Empty() => new FreightTerminalState { NextNumber = FreightTerminalState.MaxNumber + 1 };

        static RestoreAreaFreightCommand Of(ulong builtTick, FreightTerminalState state, Dictionary<ulong, TransportFacility> yards)
        {
            var ids = new List<ulong>(yards.Keys);
            ids.Sort();
            int n = ids.Count;
            var types = new string[n];
            var positions = new float3[n];
            var yaws = new float[n];
            var levels = new int[n];
            for (int i = 0; i < n; i++)
            {
                TransportFacility f = yards[ids[i]];
                types[i] = f.Type.ToString();
                positions[i] = f.Position;
                yaws[i] = f.Yaw;
                levels[i] = f.Levels;
            }

            using var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) state.Write(w);
            return new RestoreAreaFreightCommand(builtTick, bytes.ToArray(), ids.ToArray(), types, positions, yaws, levels);
        }

        Dictionary<ulong, TransportFacility> Yards()
        {
            var yards = new Dictionary<ulong, TransportFacility>();
            for (int i = 0; i < YardIds.Length; i++)
            {
                var type = default(FixedString64Bytes);
                type.CopyFromTruncated(YardTypes[i] ?? string.Empty);
                yards[YardIds[i]] = new TransportFacility { Type = type, Position = YardPositions[i], Yaw = YardYaws[i], Levels = (byte)YardLevels[i] };
            }

            return yards;
        }

        /// <summary>The parts; null when the bytes are not right.</summary>
        FreightTerminalState Read()
        {
            try
            {
                using var bytes = new MemoryStream(Record, false);
                using var r = new BinaryReader(bytes);
                FreightTerminalState s = FreightTerminalState.Read(r, FreightTerminalState.Version);
                return bytes.Position == bytes.Length ? s : null;
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException)
            {
                return null;
            }
        }

        public string Validate()
        {
            if (Record == null || YardIds == null || YardTypes == null || YardPositions == null || YardYaws == null || YardLevels == null) return "The freight parts' details are missing";
            string problem = CommandLimits.First(CommandLimits.Count("Record", Record, MaxBytes), CommandLimits.Count("YardIds", YardIds, Core.Roads.AreaSelection.MaxItems),
                AreaRestoreRules.Same("yards'", YardIds.Length, YardTypes.Length, YardPositions.Length, YardYaws.Length, YardLevels.Length));
            if (problem != null) return problem;
            foreach (int level in YardLevels)
            {
                if (level < 0 || level > byte.MaxValue) return "A yard's levels are out of range";
            }

            FreightTerminalState s = Read();
            if (s == null) return "The freight parts cannot be read";
            return s.Roles.Count > 0 ? "Track roles cannot be restored with freight parts"
                : CommandLimits.Range("freight parts", (long)(s.Places.Count + s.Stores.Count + s.Parts.Count), 0, Core.Roads.AreaSelection.MaxItems);
        }

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return Permissions.TransportFacilities;
        }

        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            FreightTerminalState s = Read();
            if (s != null)
            {
                foreach (float2 p in FreightRecords.PointsOf(em, s)) yield return p;
            }

            foreach (float3 p in YardPositions) yield return p.xz;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Undone = 0;
            m_Refused = false;
            Answer = UndoAnswer.Gone;
            if ((Reason = AreaRestoreRules.TooLate(BuiltTick, tick)) != null) return;
            FreightTerminalState all = Validate() == null ? Read() : null;
            if (all == null) return;
            Dictionary<ulong, TransportFacility> yards = Yards();
            foreach (FreightTerminalState.Place p in all.Places)
            {
                if (Alone(all, p.Terminal) is FreightTerminalState one)
                {
                    one.Places.Add(p);
                    PutBack(entityManager, tick, one, yards);
                }
            }

            foreach (FreightTerminalState.Store s in all.Stores)
            {
                if (Alone(all, s.Terminal) is FreightTerminalState one)
                {
                    one.Stores.Add(s);
                    PutBack(entityManager, tick, one, yards);
                }
            }

            foreach (FreightTerminalState.Part p in all.Parts)
            {
                if (Alone(all, p.Terminal) is FreightTerminalState one)
                {
                    one.Parts.Add(p);
                    PutBack(entityManager, tick, one, yards);
                }
            }

            Answer = AreaRestoreRules.AnswerFor(Undone, m_Refused);
            if (Undone == 0) Reason ??= Translations.Mark("Nothing of it is left to undo.");
        }

        static FreightTerminalState Alone(FreightTerminalState all, ulong terminal)
        {
            FreightTerminalState one = Empty();
            foreach (FreightTerminalState.Terminal t in all.Terminals)
            {
                if (t.Id != terminal) continue;
                one.Terminals.Add(t);
                return one;
            }

            return null;
        }

        void PutBack(EntityManager em, ulong tick, FreightTerminalState one, Dictionary<ulong, TransportFacility> yards)
        {
            var its = new Dictionary<ulong, TransportFacility>();
            ulong facility = one.Terminals[0].Facility;
            TransportFacility yard = default;
            if (facility != 0 && yards.TryGetValue(facility, out yard)) its[facility] = yard;
            if (!UndoLedger.Holds(em, Issuer, tick, Of(0, one, its), out UndoProof proof))
            {
                Reason ??= UndoLedger.NotYours;
                return;
            }

            if (FreightRecords.PutBack(em, one, yard, out string reason))
            {
                Undone++;
                UndoLedger.Use(em, proof);
                return;
            }

            // What stands in the way is said first, before what has no proof.
            if (!m_Refused) Reason = reason ?? Reason;
            m_Refused = true;
        }
    }
}
