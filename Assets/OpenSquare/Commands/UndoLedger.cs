using System.Collections.Generic;
using System.Security.Cryptography;
using OpenSquare.Commands.Net;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>One undo a player may send: who, the tick it was made at, and a fingerprint of the undo command.</summary>
    public struct UndoProof : IBufferElementData
    {
        public int Issuer;
        public ulong Tick;
        public ulong HashA, HashB;

        /// <summary>How many bytes are kept with it (<see cref="UndoKeptByte"/>), 0 for most.</summary>
        public int Kept;
    }

    /// <summary>What undoing needs that the undo command does not carry (a removed street stop's drawing, #1552; what moving the lines in a building's way cost, #1688; what relaying for a canal lock cost, #1808): each proof's bytes (<see cref="UndoProof.Kept"/>), in the proofs' order.</summary>
    [InternalBufferCapacity(0)]
    public struct UndoKeptByte : IBufferElementData
    {
        public byte Value;
    }

    /// <summary>
    /// The undos each player may send (issue #1070), proved from state every
    /// machine has, never from the sender's own tick. As a build, an edit or a
    /// removal applies, every machine notes the undo of it here: a fingerprint
    /// of the undo command the player's own machine keeps (<see cref="BuildUndo"/>),
    /// with the player and the tick. The undo that has no road or network
    /// stamp to go by (a public service building, zoning, a network piece
    /// edit, a canal lock placed by hand, a moved building, an old street stop drawn again, an area bulldoze's stops, walls, canals and freight parts) applies only when
    /// it matches a proof of its sender's (the undo of placed buildings applies without one, but gives back what moving
    /// lines cost only with it, #1688), no older than
    /// <see cref="UndoBuildCommand.MaxTicks"/>, and uses it up as it takes
    /// something back; refused, it leaves the proof for another try (#2006).
    /// So a peer
    /// cannot make up an undo of something never built, built by someone
    /// else, built long ago, or built otherwise.
    ///
    /// Kept in the world (a buffer on one entity) and saved
    /// (<see cref="UndoLedgerSaveSection"/>), so a player who joins holds the
    /// same proofs. At most <see cref="MaxProofs"/>, the oldest dropped first.
    /// </summary>
    public static class UndoLedger
    {
        /// <summary>The most proofs kept: far more than a minute of building by every player.</summary>
        public const int MaxProofs = 4096;

        /// <summary>Why an undo with no proof is refused, marked for translation.</summary>
        public static string NotYours => Translations.Mark("Only what you built a moment ago can be undone.");

        // The layout the fingerprints are taken of: the wire's, without its limits, so a peer's copy gives the same bytes.
        static WireCodec s_Codec;

        /// <summary>
        /// Notes the undo of a command that applied, by <paramref name="issuer"/>
        /// (<see cref="ApplyCommandsSystem"/> calls it on every machine). Only a
        /// player's own: the rules' builds are not undone.
        /// </summary>
        public static void Note(EntityManager em, ISimCommand command, int issuer)
        {
            if (command == null || !GovernanceActors.IsHuman(issuer)) return;
            if (!TryClock(em, out SimClock clock)) return;

            switch (command)
            {
                case RemoveTransportFacilityCommand stop:
                    if (stop.Remake != null) Keep(em, issuer, clock.Tick, stop.Remake, stop.Drawing);
                    return;
                case RemoveWallCommand wall:
                    if (wall.Remake != null) Keep(em, issuer, clock.Tick, wall.Remake, wall.Stood);
                    return;
                case RemoveCanalCommand canal:
                    if (canal.Remake != null) Keep(em, issuer, clock.Tick, canal.Remake, canal.Stood);
                    return;
                case RemoveLoadingPlaceCommand place:
                    if (place.Remake != null) Keep(em, issuer, clock.Tick, place.Remake);
                    return;
                case RemoveFreightStorageCommand store:
                    if (store.Remake != null) Keep(em, issuer, clock.Tick, store.Remake);
                    return;
                case RemoveTerminalPartCommand gate:
                    if (gate.Remake != null) Keep(em, issuer, clock.Tick, gate.Remake);
                    return;
                case RemovePlacedAssetsCommand removed:
                    foreach (PlaceAssetsCommand remake in removed.Remakes) Keep(em, issuer, clock.Tick, remake); // #1688
                    return;
                case PasteBlueprintCommand paste:
                    // A paste's undo takes each part back as it would be alone: each part that needs a proof gets its own (#688).
                    foreach (ISimCommand part in paste.Done) Note(em, part, issuer);
                    return;
                case PlacePresetCommand preset:
                    // A preset's undo takes its pieces back each as alone (#1381): theirs first, then its own proof below.
                    if (preset.Pieces != null) foreach (ISimCommand part in preset.Pieces.Done) Note(em, part, issuer);
                    foreach (ISimCommand part in preset.TransportDone) Note(em, part, issuer);
                    break;
            }

            Core.Undo.UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(command, clock.CalendarMs, clock.Tick, 0.0);
            byte[] paid = command switch // what moving pipes and cables cost, by building (#1688); what a lock's relaying did (#1808)
            {
                PlaceAssetsCommand props => WriteCents(props.LinesPaid),
                PlaceServiceBuildingCommand service when service.LineCents > 0 => WriteCents(new[] { (service.Placed, service.LineCents) }),
                MovePlacedAssetCommand move when move.LineCents > 0 => WriteCents(new[] { (move.Id, move.LineCents) }),
                PlaceCanalLockCommand canalLock when canalLock.RelayCents > 0 => WriteCents(new[] { (0, canalLock.RelayCents) }),
                _ => null,
            };
            if (entry != null && (paid != null || NeedsProof(entry.Inverse))) Keep(em, issuer, clock.Tick, entry.Inverse, paid);
        }

        /// <summary>Amounts by id as bytes to keep with a proof; null for none.</summary>
        static byte[] WriteCents(IReadOnlyList<(int Id, long Cents)> paid)
        {
            if (paid == null || paid.Count == 0) return null;
            var bytes = new System.IO.MemoryStream(paid.Count * 12);
            using var w = new System.IO.BinaryWriter(bytes);
            foreach ((int id, long cents) in paid)
            {
                w.Write(id);
                w.Write(cents);
            }

            w.Flush();
            return bytes.ToArray();
        }

        /// <summary>What was paid for those of <paramref name="ids"/>, from the bytes kept with the undo of placing them; 0 for none.</summary>
        internal static long CentsFor(byte[] kept, ICollection<int> ids)
        {
            long cents = 0;
            if (kept == null || kept.Length % 12 != 0) return 0;
            using var r = new System.IO.BinaryReader(new System.IO.MemoryStream(kept));
            for (int i = 0; i < kept.Length / 12; i++)
            {
                int id = r.ReadInt32();
                long paid = r.ReadInt64();
                if (paid > 0 && ids.Contains(id)) cents += paid;
            }

            return cents;
        }

        /// <summary>What relaying roads and poles cost as a canal lock was placed (issue #1808), from the bytes kept with its undo; 0 for none, or an undo from before.</summary>
        internal static long LockRelay(byte[] kept) => CentsFor(kept, new[] { 0 });

        /// <summary>Whether an undo applies only with a proof: those with no stamp on what they take back to go by.</summary>
        public static bool NeedsProof(ISimCommand undo) =>
            undo is UndoNetworkEditCommand
            || undo is UndoRoundaboutBelowCommand || undo is UndoTunnelCrossoverCommand || undo is UndoTunnelPlatformsCommand // #1679
            || undo is UndoPresetCommand // a station preset (#1381): no stamp on its platforms and parts
            || undo is RestorePlatformsCommand // cleared platforms (#1580): what they were is only in the undo
            || undo is UndoReplacedAssetsCommand || undo is UndoWoodlandSwapCommand // #692
            || undo is UndoMoveAssetCommand // #1688: where it stood is only in the undo
            || undo is RemoveCanalLockCommand lockUndo && lockUndo.BuiltTick > 0
            || undo is UndoBuildCommand build && (build.Kind == Core.Undo.UndoKind.ServiceBuilding || build.Kind == Core.Undo.UndoKind.Zoning
                || build.Kind == Core.Undo.UndoKind.StreetStop && build.Points != null && build.Points.Length == 3 // an old stop drawn again (#1401): where it stood is only in the undo
                || build.Kind == Core.Undo.UndoKind.TransitLine); // a line is named by its number alone (#715)

        /// <summary>
        /// Keeps a proof that <paramref name="issuer"/> may send <paramref name="undo"/> (or build it again, for a removal's
        /// remake), from <paramref name="tick"/>, with what the undo will need besides (<paramref name="kept"/>, #1552; null for nothing).
        /// </summary>
        public static void Keep(EntityManager em, int issuer, ulong tick, ISimCommand undo, byte[] kept = null)
        {
            if (!Fingerprint(undo, out ulong a, out ulong b)) return;
            DynamicBuffer<UndoProof> proofs = Proofs(em);
            Expire(em, tick);
            if (proofs.Length >= MaxProofs) RemoveAt(em, 0);
            proofs.Add(new UndoProof { Issuer = issuer, Tick = tick, HashA = a, HashB = b, Kept = kept?.Length ?? 0 });
            if (kept == null) return;
            DynamicBuffer<UndoKeptByte> bytes = KeptBytes(em);
            foreach (byte value in kept) bytes.Add(new UndoKeptByte { Value = value });
        }

        /// <summary>
        /// Whether <paramref name="issuer"/> holds a proof for <paramref name="undo"/> at <paramref name="tick"/>; false for any
        /// other. The proof stays: once the undo took something back, and only then, it is used up with
        /// <see cref="Use"/>, so a refused undo can be tried again (#2006) and none gives its money back twice.
        /// </summary>
        public static bool Holds(EntityManager em, int issuer, ulong tick, ISimCommand undo, out UndoProof proof) => Holds(em, issuer, tick, undo, out proof, out _);

        /// <summary>As above; <paramref name="kept"/> is what was kept with the proof (<see cref="Keep"/>), or null.</summary>
        public static bool Holds(EntityManager em, int issuer, ulong tick, ISimCommand undo, out UndoProof proof, out byte[] kept)
        {
            proof = default;
            kept = null;
            if (!Fingerprint(undo, out ulong a, out ulong b)) return false;
            DynamicBuffer<UndoProof> proofs = Proofs(em);
            Expire(em, tick);
            for (int i = 0; i < proofs.Length; i++)
            {
                UndoProof p = proofs[i];
                if (p.Issuer != issuer || p.HashA != a || p.HashB != b || tick < p.Tick) continue;
                proof = p;
                kept = KeptWith(em, i, remove: false);
                return true;
            }

            return false;
        }

        /// <summary>Uses up a proof <see cref="Holds(EntityManager, int, ulong, ISimCommand, out UndoProof)"/> gave.</summary>
        public static void Use(EntityManager em, in UndoProof proof)
        {
            DynamicBuffer<UndoProof> proofs = Proofs(em);
            for (int i = 0; i < proofs.Length; i++)
            {
                UndoProof p = proofs[i];
                if (p.Issuer != proof.Issuer || p.Tick != proof.Tick || p.HashA != proof.HashA || p.HashB != proof.HashB || p.Kept != proof.Kept) continue;
                RemoveAt(em, i);
                return;
            }
        }

        /// <summary>Whether <paramref name="issuer"/> holds a proof, which is used up at once: for what cannot be refused any more.</summary>
        public static bool Take(EntityManager em, int issuer, ulong tick, ISimCommand undo) => Take(em, issuer, tick, undo, out _);

        /// <summary>As above; <paramref name="kept"/> is what was kept with the proof (<see cref="Keep"/>), or null.</summary>
        public static bool Take(EntityManager em, int issuer, ulong tick, ISimCommand undo, out byte[] kept)
        {
            if (!Holds(em, issuer, tick, undo, out UndoProof proof, out kept)) return false;
            Use(em, proof);
            return true;
        }

        /// <summary>The proofs kept, oldest first (for tests and the save).</summary>
        public static List<UndoProof> All(EntityManager em)
        {
            var list = new List<UndoProof>();
            foreach (UndoProof p in Proofs(em)) list.Add(p);
            return list;
        }

        /// <summary>Forgets every proof (a load with none).</summary>
        public static void Clear(EntityManager em)
        {
            Proofs(em).Clear();
            KeptBytes(em).Clear();
        }

        static void Expire(EntityManager em, ulong tick)
        {
            DynamicBuffer<UndoProof> proofs = Proofs(em);
            int old = 0, bytes = 0;
            while (old < proofs.Length && tick > proofs[old].Tick && tick - proofs[old].Tick > UndoBuildCommand.MaxTicks) bytes += proofs[old++].Kept;
            if (old > 0) proofs.RemoveRange(0, old);
            if (bytes > 0) KeptBytes(em).RemoveRange(0, bytes);
        }

        // Drops one proof, with what was kept with it.
        static void RemoveAt(EntityManager em, int index)
        {
            KeptWith(em, index, remove: true);
            Proofs(em).RemoveAt(index);
        }

        // What was kept with one proof, or null; taken out of the buffer or not.
        static byte[] KeptWith(EntityManager em, int index, bool remove)
        {
            DynamicBuffer<UndoProof> proofs = Proofs(em);
            int start = 0, length = proofs[index].Kept;
            for (int i = 0; i < index; i++) start += proofs[i].Kept;
            if (length == 0) return null;
            DynamicBuffer<UndoKeptByte> bytes = KeptBytes(em);
            var kept = new byte[length];
            for (int i = 0; i < length; i++) kept[i] = bytes[start + i].Value;
            if (remove) bytes.RemoveRange(start, length);
            return kept;
        }

        internal static DynamicBuffer<UndoProof> Proofs(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<UndoProof>());
            Entity e = q.IsEmpty ? em.CreateEntity(typeof(UndoProof), typeof(UndoKeptByte)) : q.GetSingletonEntity();
            return em.GetBuffer<UndoProof>(e);
        }

        internal static DynamicBuffer<UndoKeptByte> KeptBytes(EntityManager em)
        {
            Proofs(em);   // on the same entity
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<UndoKeptByte>());
            return em.GetBuffer<UndoKeptByte>(q.GetSingletonEntity());
        }

        static bool TryClock(EntityManager em, out SimClock clock)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.TryGetSingleton(out clock);
        }

        /// <summary>The first 128 bits of the SHA-256 of the command's wire bytes; false when it cannot be written.</summary>
        static bool Fingerprint(ISimCommand command, out ulong a, out ulong b)
        {
            a = b = 0;
            if (command == null) return false;
            byte[] bytes;
            try
            {
                s_Codec ??= new WireCodec(CommandCodec.Schema);
                bytes = s_Codec.Encode(command);
            }
            catch (CommandCodecException)
            {
                return false;
            }

            using SHA256 sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(bytes);
            a = System.BitConverter.ToUInt64(hash, 0);
            b = System.BitConverter.ToUInt64(hash, 8);
            return true;
        }
    }

    /// <summary>
    /// Saves the undo proofs (issue #1070, <see cref="UndoLedger"/>): their
    /// count, then each one's issuer, tick and fingerprint. Version 2 (#1552)
    /// then writes how many bytes are kept with each, and the bytes (a removed
    /// street stop's drawing); version 1 had none. A save without it
    /// (before #1070) opens with none: an undo sent across it is refused.
    /// </summary>
    [SaveSection]
    public sealed class UndoLedgerSaveSection : SaveSection
    {
        public override string Id => "commands.undo-proofs";
        public override int Version => 2;

        public override void Write(SaveWriter w)
        {
            List<UndoProof> proofs = UndoLedger.All(w.EntityManager);
            w.Out.Write(proofs.Count);
            foreach (UndoProof p in proofs)
            {
                w.Out.Write(p.Issuer);
                w.Out.Write(p.Tick);
                w.Out.Write(p.HashA);
                w.Out.Write(p.HashB);
            }

            // Version 2 (#1552).
            foreach (UndoProof p in proofs) w.Out.Write(p.Kept);
            foreach (UndoKeptByte b in UndoLedger.KeptBytes(w.EntityManager)) w.Out.Write(b.Value);
        }

        public override void Read(SaveReader r)
        {
            UndoLedger.Clear(r.EntityManager);
            DynamicBuffer<UndoProof> proofs = UndoLedger.Proofs(r.EntityManager);
            int n = r.ReadCount(4 + 8 + 8 + 8, UndoLedger.MaxProofs, "undo proofs");
            for (int i = 0; i < n; i++)
            {
                proofs.Add(new UndoProof { Issuer = r.In.ReadInt32(), Tick = r.In.ReadUInt64(), HashA = r.In.ReadUInt64(), HashB = r.In.ReadUInt64() });
            }

            if (r.Version < 2) return;
            DynamicBuffer<UndoKeptByte> bytes = UndoLedger.KeptBytes(r.EntityManager);
            for (int i = 0; i < n; i++)
            {
                UndoProof p = proofs[i];
                p.Kept = r.ReadCount(0, 1 << 20, "an undo's bytes");
                proofs[i] = p;
            }

            for (int i = 0; i < n; i++)
            {
                r.CheckCount(proofs[i].Kept, 1, what: "an undo's bytes");
                for (int k = 0; k < proofs[i].Kept; k++) bytes.Add(new UndoKeptByte { Value = r.In.ReadByte() });
            }
        }

        public override void ReadMissing(SaveReader r) => UndoLedger.Clear(r.EntityManager);
    }
}
