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
    }

    /// <summary>
    /// The undos each player may send (issue #1070), proved from state every
    /// machine has, never from the sender's own tick. As a build, an edit or a
    /// removal applies, every machine notes the undo of it here: a fingerprint
    /// of the undo command the player's own machine keeps (<see cref="BuildUndo"/>),
    /// with the player and the tick. The undo that has no road or network
    /// stamp to go by (a public service building, zoning, a network piece
    /// edit, a canal lock placed by hand, an old street stop drawn again, an area bulldoze's stops, walls, canals and freight parts) applies only when
    /// it matches a proof of its sender's, no older than
    /// <see cref="UndoBuildCommand.MaxTicks"/>, and uses it up. So a peer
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
                    if (stop.Remake != null) Keep(em, issuer, clock.Tick, stop.Remake);
                    return;
                case RemoveWallCommand wall:
                    if (wall.Remake != null) Keep(em, issuer, clock.Tick, wall.Remake);
                    return;
                case RemoveCanalCommand canal:
                    if (canal.Remake != null) Keep(em, issuer, clock.Tick, canal.Remake);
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
            if (entry != null && NeedsProof(entry.Inverse)) Keep(em, issuer, clock.Tick, entry.Inverse);
        }

        /// <summary>Whether an undo applies only with a proof: those with no stamp on what they take back to go by.</summary>
        public static bool NeedsProof(ISimCommand undo) =>
            undo is UndoNetworkEditCommand
            || undo is UndoPresetCommand // a station preset (#1381): no stamp on its platforms and parts
            || undo is UndoReplacedAssetsCommand || undo is UndoWoodlandSwapCommand // #692
            || undo is RemoveCanalLockCommand lockUndo && lockUndo.BuiltTick > 0
            || undo is UndoBuildCommand build && (build.Kind == Core.Undo.UndoKind.ServiceBuilding || build.Kind == Core.Undo.UndoKind.Zoning
                || build.Kind == Core.Undo.UndoKind.StreetStop && build.Points != null && build.Points.Length == 3 // an old stop drawn again (#1401): where it stood is only in the undo
                || build.Kind == Core.Undo.UndoKind.TransitLine); // a line is named by its number alone (#715)

        /// <summary>Keeps a proof that <paramref name="issuer"/> may send <paramref name="undo"/> (or build it again, for a removal's remake), from <paramref name="tick"/>.</summary>
        public static void Keep(EntityManager em, int issuer, ulong tick, ISimCommand undo)
        {
            if (!Fingerprint(undo, out ulong a, out ulong b)) return;
            DynamicBuffer<UndoProof> proofs = Proofs(em);
            Expire(proofs, tick);
            if (proofs.Length >= MaxProofs) proofs.RemoveAt(0);
            proofs.Add(new UndoProof { Issuer = issuer, Tick = tick, HashA = a, HashB = b });
        }

        /// <summary>
        /// Whether <paramref name="issuer"/> holds a proof for <paramref name="undo"/>
        /// at <paramref name="tick"/>; if so it is used up. False for any other.
        /// </summary>
        public static bool Take(EntityManager em, int issuer, ulong tick, ISimCommand undo)
        {
            if (!Fingerprint(undo, out ulong a, out ulong b)) return false;
            DynamicBuffer<UndoProof> proofs = Proofs(em);
            Expire(proofs, tick);
            for (int i = 0; i < proofs.Length; i++)
            {
                UndoProof p = proofs[i];
                if (p.Issuer != issuer || p.HashA != a || p.HashB != b || tick < p.Tick) continue;
                proofs.RemoveAt(i);
                return true;
            }

            return false;
        }

        /// <summary>The proofs kept, oldest first (for tests and the save).</summary>
        public static List<UndoProof> All(EntityManager em)
        {
            var list = new List<UndoProof>();
            foreach (UndoProof p in Proofs(em)) list.Add(p);
            return list;
        }

        /// <summary>Forgets every proof (a load with none).</summary>
        public static void Clear(EntityManager em) => Proofs(em).Clear();

        static void Expire(DynamicBuffer<UndoProof> proofs, ulong tick)
        {
            int old = 0;
            while (old < proofs.Length && tick > proofs[old].Tick && tick - proofs[old].Tick > UndoBuildCommand.MaxTicks) old++;
            if (old > 0) proofs.RemoveRange(0, old);
        }

        internal static DynamicBuffer<UndoProof> Proofs(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<UndoProof>());
            Entity e = q.IsEmpty ? em.CreateEntity(typeof(UndoProof)) : q.GetSingletonEntity();
            return em.GetBuffer<UndoProof>(e);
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
    /// count, then each one's issuer, tick and fingerprint. A save without it
    /// (before #1070) opens with none: an undo sent across it is refused.
    /// </summary>
    [SaveSection]
    public sealed class UndoLedgerSaveSection : SaveSection
    {
        public override string Id => "commands.undo-proofs";
        public override int Version => 1;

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
        }

        public override void Read(SaveReader r)
        {
            DynamicBuffer<UndoProof> proofs = UndoLedger.Proofs(r.EntityManager);
            proofs.Clear();
            int n = r.ReadCount(4 + 8 + 8 + 8, UndoLedger.MaxProofs, "undo proofs");
            for (int i = 0; i < n; i++)
            {
                proofs.Add(new UndoProof { Issuer = r.In.ReadInt32(), Tick = r.In.ReadUInt64(), HashA = r.In.ReadUInt64(), HashB = r.In.ReadUInt64() });
            }
        }

        public override void ReadMissing(SaveReader r) => UndoLedger.Clear(r.EntityManager);
    }
}
