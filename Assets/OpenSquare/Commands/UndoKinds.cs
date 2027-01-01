using System.Collections.Generic;
using OpenSquare.Core.Undo;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// One more kind of build that undo (issue #484) can take back, beyond the
    /// roads, grids, zoning, props and service buildings that
    /// <see cref="UndoBuildCommand"/> knows itself (issue #902). It makes the
    /// undo from the build command that applied (<see cref="EntryFor"/>, on
    /// the builder's machine), and does the undo on every machine: the
    /// permissions it needs, where it acts and what it takes back. It must
    /// read no clock, and name what it takes back by where it is and when it
    /// was built (<see cref="UndoBuildCommand.BuiltMs"/>), never by entity ids.
    /// </summary>
    public interface IUndoKind
    {
        UndoKind Kind { get; }

        /// <summary>The undo of <paramref name="command"/> when it is this kind's build and built something; null otherwise.</summary>
        UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now);

        /// <summary>The permissions the undo needs, as a bulldozer there would.</summary>
        IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em);

        /// <summary>Where it acts, for a territorial office (issue #327).</summary>
        IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em);

        /// <summary>Takes back what is still there, with its price; the tick was checked already.</summary>
        UndoOutcome Apply(UndoBuildCommand undo, EntityManager em);
    }

    /// <summary>An undo kind that may need more than the undo says (#2123): what was kept with its sender's proof (<see cref="UndoLedger"/>), null without one.</summary>
    public interface IKeptUndoKind : IUndoKind
    {
        /// <summary>As <see cref="IUndoKind.Apply"/>, in its place.</summary>
        UndoOutcome Apply(UndoBuildCommand undo, EntityManager em, byte[] kept);
    }

    /// <summary>An undo kind whose builds may be a company's own (issue #1412): only its offices take them back.</summary>
    public interface IOwnedUndoKind
    {
        /// <summary>Owner keys of what the undo would take back; empty for nobody's.</summary>
        IReadOnlyList<string> OwnersIn(UndoBuildCommand undo, EntityManager em);
    }

    /// <summary>What an <see cref="IUndoKind"/> took back: pieces, cents given back, and why not (marked for translation) or null.</summary>
    public readonly struct UndoOutcome
    {
        public readonly int Undone;
        public readonly long RefundCents;
        public readonly string Reason;

        public UndoOutcome(int undone, long refundCents, string reason = null)
        {
            Undone = undone;
            RefundCents = refundCents;
            Reason = reason;
        }

        /// <summary>Nothing taken back, and why.</summary>
        public static UndoOutcome Refused(string reason) => new UndoOutcome(0, 0, reason);
    }

    /// <summary>
    /// The undo kinds registered beside <see cref="UndoBuildCommand"/>'s own
    /// (issue #902). <see cref="BuildUndo.EntryFor"/> asks them for the
    /// builds it does not know, and the undo command hands them its kind. To
    /// add one, write an <see cref="IUndoKind"/>, give it an
    /// <see cref="UndoKind"/> with its words and pictogram in
    /// <see cref="UndoText"/>, and list it here.
    /// </summary>
    public static class UndoKinds
    {
        static readonly IUndoKind[] s_All =
        {
            new UtilityLineUndo(),
            new UtilityFacilityUndo(),
            new TransportFacilityUndo(),
            new PlatformUndo(), // the station tool's platforms (#1389)
            new StationPartUndo(),
            new StreetStopUndo(), // the street stop tool's stops (#1401)
            new StreetStopValidatorsUndo(), // validators put on them (#1557)
            // Freight terminals (#1363).
            new FreightUndo(UndoKind.YardTracks),
            new FreightUndo(UndoKind.TrackRole),
            new FreightUndo(UndoKind.LoadingPlace),
            new FreightUndo(UndoKind.FreightStorage),
            new FreightUndo(UndoKind.TerminalPart),
            new FreightUndo(UndoKind.TerminalPreset),
            new FreightUndo(UndoKind.DangerousGoodsMark), // #1695
            new FreightUndo(UndoKind.WagonSorting), // #1364
            new AirportCargoUndo(), // an airport's cargo parts and freighter stands (#1421)
            new TelecomMastUndo(),
            new TelecomCableUndo(),
            new SeaplaneUndo(UndoKind.SeaplaneBase),
            new SeaplaneUndo(UndoKind.SeaplanePart),
            new SeaplaneUndo(UndoKind.SeaplaneLine),
            new SurfaceUndo(), // painted ground and plazas (#701, #702)
            new TransitLineUndo(),
        };

        /// <summary>The registered kind, or null.</summary>
        public static IUndoKind Of(UndoKind kind)
        {
            foreach (IUndoKind k in s_All)
            {
                if (k.Kind == kind) return k;
            }

            return null;
        }

        public static bool Knows(UndoKind kind) => Of(kind) != null;

        /// <summary>The undo of a build command one of the registered kinds makes, or null.</summary>
        public static UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now)
        {
            foreach (IUndoKind k in s_All)
            {
                UndoEntry<UndoBuildCommand> entry = k.EntryFor(command, builtMs, builtTick, now);
                if (entry != null) return entry;
            }

            return null;
        }
    }
}
