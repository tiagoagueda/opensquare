using System.Collections.Generic;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Undo;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Undo of what the freight tools build (#1363), one of these for each of the six kinds: a yard's tracks, track roles, a
    /// loading place drawn (one point) or reshaped (two), a store, a gate, a preset. Named by where it stands and when it was
    /// built, never by entity ids. Nothing is built yet, so no build makes an entry and an undo takes nothing back.
    /// </summary>
    sealed class FreightUndo : IUndoKind
    {
        public UndoKind Kind { get; }

        public FreightUndo(UndoKind kind) => Kind = kind;

        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) => null;

        /// <summary>A role given back or a reshape builds; everything else is taken away.</summary>
        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            bool changes = Kind == UndoKind.TrackRole || (Kind == UndoKind.LoadingPlace && undo.Points != null && undo.Points.Length == 2);
            yield return changes ? Permissions.TransportFacilities : Permissions.TransportRemove;
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em)
        {
            if (undo.Points == null) yield break;
            foreach (float3 p in undo.Points) yield return p.xz;
        }

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em) => default;
    }
}
