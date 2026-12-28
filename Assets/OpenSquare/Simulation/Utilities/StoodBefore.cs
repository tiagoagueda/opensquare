using System;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using Unity.Entities;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// What stood in the city as a wall or canal was taken away (issue #1808):
    /// putting it back within the minute asks only about what was built since.
    /// Roads and works are numbered as they are built, so the next numbers of
    /// that moment say it. Kept with the undo's proof (<c>UndoLedger</c>), the
    /// same on every machine.
    /// </summary>
    public sealed class StoodBefore
    {
        const int Bytes = 8 + 4 + 4;

        /// <summary>Roads and works numbered lower stood already.</summary>
        public readonly ulong NextRoad;
        public readonly int NextWork;

        /// <summary>The number the work had; it gets it back, so it stood before for the next undo too.</summary>
        public readonly int WorkId;

        StoodBefore(ulong nextRoad, int nextWork, int workId)
        {
            NextRoad = nextRoad;
            NextWork = nextWork;
            WorkId = workId;
        }

        public static StoodBefore Now(EntityManager em, Waterworks works, int workId) => new StoodBefore(PersistentIds.PeekNext(em), works.NextWorkId, workId);

        public byte[] Write()
        {
            var bytes = new byte[Bytes];
            BitConverter.GetBytes(NextRoad).CopyTo(bytes, 0);
            BitConverter.GetBytes(NextWork).CopyTo(bytes, 8);
            BitConverter.GetBytes(WorkId).CopyTo(bytes, 12);
            return bytes;
        }

        /// <summary>What was kept, or null when nothing was (an undo from an older save): then everything there is asked about.</summary>
        public static StoodBefore Read(byte[] bytes) =>
            bytes == null || bytes.Length != Bytes ? null : new StoodBefore(BitConverter.ToUInt64(bytes, 0), BitConverter.ToInt32(bytes, 8), BitConverter.ToInt32(bytes, 12));
    }
}
